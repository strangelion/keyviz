using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Keyviz.Controls;
using Keyviz.Helpers;
using Keyviz.Models;
using Keyviz.Native;
using Keyviz.Services;
using Microsoft.Win32;

namespace Keyviz.Windows
{
    public enum EditPositionTarget
    {
        All,
        KeycapStream,
        GameKeys,
        Gamepad,
        Mascot
    }

    public partial class OverlayWindow : Window
    {
        public const long VmGrabKeySilenceTimeoutMs = 1500;

        private static readonly HashSet<string> InputGrabbingVmProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "vmware", "vmplayer", "vmrc", "vmware-vmx", "vmware-kvm",
            "virtualboxvm", "virtualbox", "vmconnect", "mstsc",
            "qemu-system-x86_64", "qemu-system-aarch64", "qemu-system-i386",
            "parsec", "moonlight", "rustdesk", "anydesk", "todesk", "sunloginclient"
        };

        private readonly ConfigService _configService;
        private readonly LocalizationService _loc;
        private readonly InputStateManager _stateManager;
        private readonly GamepadService _gamepadService;
        private readonly OverlayTopmostKeeper _topmostKeeper = new OverlayTopmostKeeper();
        private KeycapStreamWindow? _keycapStreamWindow;
        private MouseCursorWindow? _mouseCursorWindow;
        private GamepadOverlayControl? _gamepadOverlay;
        private HudPanelWindow? _gamepadWindow;
        private MascotOverlayControl? _mascotOverlay;
        private HudPanelWindow? _mascotWindow;
        private readonly DispatcherTimer _tickTimer;

        private IntPtr _hwnd;
        private bool _editMode;
        private EditPositionTarget _editTarget = EditPositionTarget.All;
        private bool _listening = true;
        private bool _isShown;
        private bool _suppressNextGkReposition;
        private bool _hasConnectedGamepad;
        private DisplayInfo _currentDisplay = DisplayService.GetPrimaryDisplay();
        private string? _runtimeMonitorOverride;
        private bool _monitorUnavailable;
        private bool _suppressDesktopForObs;
        private bool _suppressDesktopForGame;
        private GamepadLayoutKind _activeGamepadLayout = GamepadLayoutKind.Xbox;
        private IntPtr _lastFgHwnd;
        private string _lastFgProcessName = string.Empty;

        // Coalescing flags so high-frequency input never floods the Dispatcher queue
        private int _keyRefreshPending;
        private int _mouseRefreshPending;
        private int _gamepadRefreshPending;
        private IReadOnlyList<GamepadSnapshot> _latestControllers = Array.Empty<GamepadSnapshot>();
        private GamepadSnapshot _latestPrimary = GamepadSnapshot.Disconnected;

        public bool IsEditMode => _editMode;
        public EditPositionTarget CurrentEditTarget => _editTarget;
        public bool IsMouseCursorVisible => _mouseCursorWindow?.IsPopupVisible == true;
        public bool IsDesktopSuppressed => _suppressDesktopForObs || _suppressDesktopForGame || _monitorUnavailable;
        public DisplayInfo? CurrentDisplay { get; private set; }

        public static void TrimWorkingSet()
        {
            try
            {
                Win32Native.SetProcessWorkingSetSize(Win32Native.GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }

        public event Action<bool>? EditModeChanged;
        public event Action<bool>? MouseCursorVisibilityChanged;
        public event Action? GameKeysClosed;
        public event Action? GamepadClosed;
        public event Action? MascotClosed;
        public event Action? DisplaysChanged;
        public event Action? MouseButtonsReconciled;
        public event Action<IReadOnlyList<string>>? KeyboardKeysReconciled;
        public event Action? AllInputsReleased;

        public Func<bool>? HasHookPressedKeysProvider { get; set; }
        public Func<long>? LastKeyboardActivityMsProvider { get; set; }
        public Func<Func<string, bool>, bool>? ReconcileHookKeysHandler { get; set; }

        public static bool IsInputGrabbingVmProcess(string? processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return false;
            string s = processName.Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 4).Trim();
            }
            return s.Length > 0 && InputGrabbingVmProcesses.Contains(s);
        }

        public static bool ShouldReleaseVmGrabbedKeys(
            bool isVmForeground,
            bool hasActiveKeyboardKeys,
            long nowMs,
            long lastKeyboardActivityMs,
            long silenceTimeoutMs = VmGrabKeySilenceTimeoutMs)
        {
            return isVmForeground &&
                   hasActiveKeyboardKeys &&
                   lastKeyboardActivityMs > 0 &&
                   nowMs - lastKeyboardActivityMs >= silenceTimeoutMs;
        }

        public OverlayWindow(
            ConfigService configService,
            LocalizationService loc,
            InputStateManager stateManager,
            GamepadService gamepadService)
        {
            InitializeComponent();
            _configService = configService;
            _loc = loc;
            _stateManager = stateManager;
            _gamepadService = gamepadService;

            // Panel close & lock actions
            GameKeysOverlay.CloseRequested += () =>
            {
                _configService.Update(c => c.GameKeys.Enabled = false);
                GameKeysClosed?.Invoke();
            };
            GameKeysOverlay.LockRequested += () => SetEditPositionMode(false);

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
            _topmostKeeper.ForegroundWindowChanged += OnForegroundWindowChanged;

            _tickTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            _tickTimer.Tick += OnTick;

            SourceInitialized += OnSourceInitialized;
            Closed += OnWindowClosed;
            PreviewKeyDown += (_, e) =>
            {
                if (_editMode && e.Key == Key.Escape)
                {
                    SetEditPositionMode(false);
                }
            };
        }

        private KeycapStreamWindow EnsureKeycapStreamWindow()
        {
            if (_keycapStreamWindow != null) return _keycapStreamWindow;
            var win = new KeycapStreamWindow(_topmostKeeper);
            win.CustomPositionChanged += (cx, by) =>
            {
                _configService.Update(c =>
                {
                    c.Appearance.UseCustomPosition = true;
                    c.Appearance.CustomX = cx;
                    c.Appearance.CustomY = by;
                });
            };
            win.ResetPositionRequested += () =>
            {
                _configService.Update(c =>
                {
                    c.Appearance.UseCustomPosition = false;
                    c.Appearance.Alignment = "bottom-center";
                    c.Appearance.MarginX = 24;
                    c.Appearance.MarginY = 24;
                });
                if (_editMode)
                {
                    win.SetEditMode(true, _configService.Current, _currentDisplay, forceShow: true);
                }
            };
            win.ExitEditModeRequested += () => SetEditPositionMode(false);
            win.Show();
            win.HideNative();
            _keycapStreamWindow = win;
            return win;
        }

        private MouseCursorWindow EnsureMouseCursorWindow()
        {
            if (_mouseCursorWindow != null) return _mouseCursorWindow;
            var win = new MouseCursorWindow(_topmostKeeper);
            win.PopupVisibilityChanged += visible => MouseCursorVisibilityChanged?.Invoke(visible);
            win.Show();
            win.HideNative();
            _mouseCursorWindow = win;
            return win;
        }

        private void ReleaseMouseCursorWindow()
        {
            if (_mouseCursorWindow == null) return;
            var win = _mouseCursorWindow;
            _mouseCursorWindow = null;
            win.Close();
        }

        private (HudPanelWindow Window, GamepadOverlayControl Control) EnsureGamepadWindow()
        {
            if (_gamepadWindow != null && _gamepadOverlay != null) return (_gamepadWindow, _gamepadOverlay);
            var ctrl = new GamepadOverlayControl();
            ctrl.CloseRequested += () =>
            {
                _configService.Update(c => c.Gamepad.ShowOverlay = false);
                GamepadClosed?.Invoke();
            };
            ctrl.LockRequested += () => SetEditPositionMode(false);

            var win = new HudPanelWindow(_topmostKeeper, ctrl, "Keyviz Gamepad");
            win.CustomPositionSaved += (rx, ry) =>
            {
                _configService.Update(c =>
                {
                    c.Gamepad.UseCustomPosition = true;
                    c.Gamepad.CustomX = rx;
                    c.Gamepad.CustomY = ry;
                });
            };
            win.ExitEditModeRequested += () => SetEditPositionMode(false);
            win.Show();
            win.HideNative();
            _gamepadOverlay = ctrl;
            _gamepadWindow = win;
            return (win, ctrl);
        }

        private void ReleaseGamepadWindow()
        {
            if (_gamepadWindow == null) return;
            var win = _gamepadWindow;
            _gamepadWindow = null;
            _gamepadOverlay = null;
            win.Close();
        }

        private (HudPanelWindow Window, MascotOverlayControl Control) EnsureMascotWindow()
        {
            if (_mascotWindow != null && _mascotOverlay != null) return (_mascotWindow, _mascotOverlay);
            var ctrl = new MascotOverlayControl();
            ctrl.CloseRequested += () =>
            {
                _configService.Update(c => c.Mascot.Enabled = false);
                MascotClosed?.Invoke();
            };
            ctrl.LockRequested += () => SetEditPositionMode(false);

            var win = new HudPanelWindow(_topmostKeeper, ctrl, "Keyviz Mascot");
            win.CustomPositionSaved += (rx, ry) =>
            {
                _configService.Update(c =>
                {
                    c.Mascot.UseCustomPosition = true;
                    c.Mascot.CustomX = rx;
                    c.Mascot.CustomY = ry;
                });
            };
            win.ExitEditModeRequested += () => SetEditPositionMode(false);
            win.Show();
            win.HideNative();
            _mascotOverlay = ctrl;
            _mascotWindow = win;
            return (win, ctrl);
        }

        private void ReleaseMascotWindow()
        {
            if (_mascotWindow == null) return;
            var win = _mascotWindow;
            _mascotWindow = null;
            _mascotOverlay = null;
            win.Close();
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ApplyConfig();
                DisplaysChanged?.Invoke();
            });
        }

        private void OnForegroundWindowChanged(IntPtr hwnd)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (hwnd == _hwnd) return;
                long nowMs = Environment.TickCount64;
                if (hwnd == IntPtr.Zero)
                {
                    if (HasAnyActiveInput())
                    {
                        ReleaseAllActiveInputs(nowMs, "SecureDesktop");
                    }
                    return;
                }

                string procName = ResolveProcessNameCached(hwnd);
                if (IsInputGrabbingVmProcess(procName) && HasAnyActiveInput())
                {
                    ReleaseAllActiveInputs(nowMs, $"VmForeground:{procName}");
                }
                else
                {
                    ReconcilePhysicalInputs(nowMs);
                }
                UpdateTimerState();
            });
        }

        private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ReleaseAllActiveInputs(Environment.TickCount64, $"SessionSwitch:{e.Reason}");
                UpdateTimerState();
            });
        }

        private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Suspend && e.Mode != PowerModes.Resume) return;
            Dispatcher.BeginInvoke(() =>
            {
                ReleaseAllActiveInputs(Environment.TickCount64, $"PowerMode:{e.Mode}");
                UpdateTimerState();
            });
        }

        public void ReconcileInputsNow()
        {
            ReconcilePhysicalInputs(Environment.TickCount64);
            UpdateTimerState();
        }

        private bool HasAnyActiveInput()
        {
            return _stateManager.HasActiveKeyboardKeys ||
                   _stateManager.HasActiveMouseButtons ||
                   (HasHookPressedKeysProvider?.Invoke() == true);
        }

        private bool HasAnyActiveKeyboardOrHookInput()
        {
            return _stateManager.HasActiveKeyboardKeys ||
                   (HasHookPressedKeysProvider?.Invoke() == true);
        }

        private void ReleaseAllActiveInputs(long nowMs, string reason)
        {
            bool hadAny = HasAnyActiveInput() || _stateManager.PressedKeys.Count > 0;
            _stateManager.ReleaseAllKeys(nowMs);
            AllInputsReleased?.Invoke();
            if (hadAny)
            {
                DiagLog.Write($"Stuck-input guard released all inputs ({reason})");
            }
        }

        private void ReconcilePhysicalInputs(long nowMs)
        {
            if (_stateManager.ReconcileMouseButtons(IsPhysicalMouseButtonDown, nowMs))
            {
                MouseButtonsReconciled?.Invoke();
            }

            var staleKeys = _stateManager.ReconcileKeyboardKeys(IsPhysicalKeyDown, nowMs);
            bool hookReconciled = ReconcileHookKeysHandler?.Invoke(IsPhysicalKeyDown) == true;
            if (staleKeys != null)
            {
                KeyboardKeysReconciled?.Invoke(staleKeys);
                DiagLog.Write($"Stuck-input guard reconciled keyboard key(s): {string.Join(", ", staleKeys)}");
            }
            else if (hookReconciled)
            {
                DiagLog.Write("Stuck-input guard reconciled stale hook key(s)");
            }
        }

        private string ResolveProcessNameCached(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return string.Empty;
            if (hwnd == _lastFgHwnd) return _lastFgProcessName;

            string procName = string.Empty;
            try
            {
                Win32Native.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid != 0)
                {
                    using var proc = Process.GetProcessById((int)pid);
                    procName = proc.ProcessName ?? string.Empty;
                }
            }
            catch
            {
                procName = string.Empty;
            }

            _lastFgHwnd = hwnd;
            _lastFgProcessName = procName;
            return procName;
        }

        private void OnTick(object? sender, EventArgs e)
        {
            long nowMs = Environment.TickCount64;
            IntPtr fgHwnd = Win32Native.GetForegroundWindow();
            if (fgHwnd == IntPtr.Zero)
            {
                if (HasAnyActiveInput())
                {
                    ReleaseAllActiveInputs(nowMs, "SecureDesktop");
                }
            }
            else
            {
                ReconcilePhysicalInputs(nowMs);
                if (HasAnyActiveKeyboardOrHookInput())
                {
                    string fgProc = ResolveProcessNameCached(fgHwnd);
                    long lastActivityMs = LastKeyboardActivityMsProvider?.Invoke() ?? 0;
                    if (ShouldReleaseVmGrabbedKeys(IsInputGrabbingVmProcess(fgProc), true, nowMs, lastActivityMs))
                    {
                        var released = _stateManager.ReleaseKeyboardKeys(nowMs);
                        KeyboardKeysReconciled?.Invoke(Array.Empty<string>());
                        DiagLog.Write(
                            $"Stuck-input guard released VM-grabbed keyboard key(s) ({fgProc}, silent {nowMs - lastActivityMs}ms): {(released != null ? string.Join(", ", released) : "hook-only")}");
                    }
                }
            }

            _stateManager.Tick(nowMs);
            if (GameKeysOverlay.Visibility == Visibility.Visible)
            {
                GameKeysOverlay.UpdateOpacity(nowMs);
            }
            if (_gamepadOverlay?.Visibility == Visibility.Visible)
            {
                _gamepadOverlay.UpdateOpacity(nowMs);
            }
            if (_mascotOverlay?.Visibility == Visibility.Visible)
            {
                _mascotOverlay.TickAnimation(nowMs);
            }
            UpdateTimerState();
        }

        private static bool IsPhysicalKeyDown(string keyName)
        {
            return KeyMaps.TryGetVirtualKey(keyName, out int vk) &&
                   (Win32Native.GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private static bool IsPhysicalMouseButtonDown(MouseButtonKind btn)
        {
            int vk = btn switch
            {
                MouseButtonKind.Left => Win32Native.VK_LBUTTON,
                MouseButtonKind.Right => Win32Native.VK_RBUTTON,
                MouseButtonKind.Middle => Win32Native.VK_MBUTTON,
                MouseButtonKind.Back => Win32Native.VK_XBUTTON1,
                MouseButtonKind.Forward => Win32Native.VK_XBUTTON2,
                _ => 0
            };
            return vk != 0 && (Win32Native.GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private void UpdateTimerState()
        {
            var cfg = _configService.Current;
            bool needsTimer = _stateManager.Groups.Count > 0 ||
                              _stateManager.WheelDirection != 0 ||
                              _stateManager.HasActiveMouseButtons ||
                              _stateManager.HasActiveKeyboardKeys ||
                              (HasHookPressedKeysProvider?.Invoke() == true) ||
                              (cfg.GameKeys.Enabled && cfg.GameKeys.AutoHideWhenIdle) ||
                              (cfg.Gamepad.ShowOverlay && cfg.Gamepad.AutoHideWhenIdle) ||
                              cfg.Mascot.Enabled;
            if (needsTimer && !_tickTimer.IsEnabled)
            {
                _tickTimer.Start();
            }
            else if (!needsTimer && _tickTimer.IsEnabled)
            {
                _tickTimer.Stop();
            }
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyWindowExStyles(clickThrough: !_editMode);
            _topmostKeeper.Start(_hwnd);

            // Companion independent windows are now created lazily inside ApplyConfig()
            ApplyConfig();
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _topmostKeeper.ForegroundWindowChanged -= OnForegroundWindowChanged;
            _tickTimer.Stop();
            _keycapStreamWindow?.Close();
            _mouseCursorWindow?.Close();
            _gamepadWindow?.Close();
            _mascotWindow?.Close();
            _topmostKeeper.Stop();
        }

        public void SetRuntimeMonitorOverride(string? monitorPreference)
        {
            _runtimeMonitorOverride = string.IsNullOrWhiteSpace(monitorPreference) ? null : monitorPreference.Trim();
            ApplyConfig();
        }

        public void SetSuppressDesktopForObs(bool suppress)
        {
            if (_suppressDesktopForObs == suppress) return;
            _suppressDesktopForObs = suppress;
            if (suppress)
            {
                HideNative();
                _gamepadWindow?.HideNative();
                _mascotWindow?.HideNative();
                _keycapStreamWindow?.HideNative();
                _mouseCursorWindow?.HideNative();
            }
            else
            {
                ApplyConfig();
            }
        }

        public void SetSuppressDesktopOverlaysForGame(bool suppress)
        {
            if (_suppressDesktopForGame == suppress) return;
            _suppressDesktopForGame = suppress;
            if (suppress)
            {
                _mouseCursorWindow?.HideNative();
                _keycapStreamWindow?.HideNative();
            }
            else if (_listening && !_suppressDesktopForObs && !_monitorUnavailable)
            {
                ApplyMouseWindowConfig();
                RefreshKeyStateNow();
            }
        }

        public void SetListening(bool listening)
        {
            _listening = listening;
            if (!listening)
            {
                HideNative();
                _gamepadWindow?.HideNative();
                _mascotWindow?.HideNative();
                _keycapStreamWindow?.HideNative();
                _mouseCursorWindow?.HideNative();
            }
            else
            {
                ApplyConfig();
            }
        }

        public void SetSettingsOpen(bool open)
        {
            _stateManager.SettingsOpen = open;
        }

        public void OnInputModeChanged(ActiveInputMode mode)
        {
            ApplyActiveHudVisibility();
        }

        public static (bool ShowGameKeys, bool ShowGamepad, bool ShowMascot, bool ShowKeycapStream) ComputeEditPanelVisibility(
            AppConfig cfg,
            EditPositionTarget target)
        {
            return target switch
            {
                EditPositionTarget.KeycapStream => (false, false, false, true),
                EditPositionTarget.GameKeys => (true, false, false, false),
                EditPositionTarget.Gamepad => (false, true, false, false),
                EditPositionTarget.Mascot => (false, false, true, false),
                _ => ComputeAllEditVisibility(cfg)
            };
        }

        private static (bool ShowGameKeys, bool ShowGamepad, bool ShowMascot, bool ShowKeycapStream) ComputeAllEditVisibility(AppConfig cfg)
        {
            bool showGk = cfg.GameKeys.Enabled || cfg.General.HideHudOnStartup;
            bool showGp = cfg.Gamepad.ShowOverlay || (cfg.Gamepad.Enabled && cfg.General.HideHudOnStartup);
            bool showMascot = cfg.Mascot.Enabled;
            bool showKc = cfg.General.ShowKeycapStream || (!showGk && !showGp && !showMascot);
            return (showGk, showGp, showMascot, showKc);
        }

        public void SetEditPositionMode(bool enabled, EditPositionTarget target = EditPositionTarget.All)
        {
            _editMode = enabled;
            _editTarget = enabled ? target : EditPositionTarget.All;
            _suppressNextGkReposition = false;

            var (editGk, editGp, editMascot, editKc) = enabled
                ? ComputeEditPanelVisibility(_configService.Current, _editTarget)
                : (false, false, false, false);

            Focusable = editGk;
            ApplyWindowExStyles(clickThrough: !editGk);
            if (editGp) EnsureGamepadWindow().Window.SetEditMode(true);
            else _gamepadWindow?.SetEditMode(false);
            if (editMascot) EnsureMascotWindow().Window.SetEditMode(true);
            else _mascotWindow?.SetEditMode(false);

            ApplyActiveHudVisibility();
            if (editKc)
            {
                EnsureKeycapStreamWindow().SetEditMode(true, _configService.Current, _currentDisplay, forceShow: true);
            }
            else
            {
                _keycapStreamWindow?.SetEditMode(false, _configService.Current, _currentDisplay, forceShow: false);
            }
            if (editGk && _isShown)
            {
                Activate();
            }
            EditModeChanged?.Invoke(enabled);
        }

        private void ApplyWindowExStyles(bool clickThrough)
        {
            if (_hwnd == IntPtr.Zero) return;
            long exStyle = Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE);
            exStyle |= Win32Native.WS_EX_LAYERED | Win32Native.WS_EX_TOOLWINDOW;

            if (clickThrough)
            {
                exStyle |= Win32Native.WS_EX_TRANSPARENT | Win32Native.WS_EX_NOACTIVATE;
            }
            else
            {
                exStyle &= ~(Win32Native.WS_EX_TRANSPARENT | Win32Native.WS_EX_NOACTIVATE);
            }

            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, exStyle);
            Win32Native.SetWindowPos(
                _hwnd,
                Win32Native.HWND_TOPMOST,
                0, 0, 0, 0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_FRAMECHANGED);
        }

        private void ResolveSelectedMonitor()
        {
            string? pref = _runtimeMonitorOverride ?? _configService.Current.Appearance.MonitorName;
            var (display, unavailable) = DisplayService.ResolveDisplay(pref);
            _monitorUnavailable = unavailable;
            CurrentDisplay = display;
            _currentDisplay = display ?? DisplayService.GetPrimaryDisplay();
        }

        private void PositionGameKeysWindow(bool visible)
        {
            if (!visible)
            {
                HideNative();
                return;
            }

            GameKeysOverlay.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double dipW = Math.Max(32, Math.Ceiling(GameKeysOverlay.DesiredSize.Width));
            double dipH = Math.Max(32, Math.Ceiling(GameKeysOverlay.DesiredSize.Height));
            if (Math.Abs(Width - dipW) > 0.5) Width = dipW;
            if (Math.Abs(Height - dipH) > 0.5) Height = dipH;

            if (_hwnd == IntPtr.Zero) return;

            ShowNative();

            if (_suppressNextGkReposition)
            {
                _suppressNextGkReposition = false;
                return;
            }

            var cfg = _configService.Current.GameKeys;
            var dpi = VisualTreeHelper.GetDpi(this);
            double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            int winW = Math.Max(1, (int)Math.Ceiling(dipW * scaleX));
            int winH = Math.Max(1, (int)Math.Ceiling(dipH * scaleY));

            var area = _currentDisplay.WorkingArea;
            int x, y;
            if (cfg.UseCustomPosition)
            {
                double headerDip = _editMode && GameKeysOverlay.Visibility == Visibility.Visible ? GameKeysOverlay.EditHeaderHeightDip : 0;
                x = area.Left + (int)Math.Round(cfg.CustomX * scaleX);
                y = area.Top + (int)Math.Round((cfg.CustomY - headerDip) * scaleY);
            }
            else
            {
                var (h, v) = UiHelpers.ParseAlignment(cfg.Alignment);
                int padX = (int)Math.Round(cfg.MarginX * scaleX);
                int padY = (int)Math.Round(cfg.MarginY * scaleY);

                x = h switch
                {
                    HorizontalAlignment.Left => area.Left + padX,
                    HorizontalAlignment.Center => area.Left + (area.Width - winW) / 2,
                    _ => area.Right - winW - padX
                };
                y = v switch
                {
                    VerticalAlignment.Top => area.Top + padY,
                    VerticalAlignment.Center => area.Top + (area.Height - winH) / 2,
                    _ => area.Bottom - winH - padY
                };
            }

            x = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - winW));
            y = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - winH));

            Win32Native.SetWindowPos(
                _hwnd,
                Win32Native.HWND_TOPMOST,
                x, y, 0, 0,
                Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
        }

        private void ApplyMouseWindowConfig()
        {
            var ms = _configService.Current.Mouse;
            bool mouseNeeded = ms.ShowClicks || ms.KeepHighlight || ms.ShowIndicator || ms.KeepIndicator;
            if (!mouseNeeded)
            {
                ReleaseMouseCursorWindow();
                return;
            }
            if (IsDesktopSuppressed)
            {
                _mouseCursorWindow?.HideNative();
                return;
            }
            EnsureMouseCursorWindow().ApplyConfig(_configService.Current);
        }

        public void ApplyConfig()
        {
            _stateManager.RefreshStreamFilter(_configService.Current);
            ResolveSelectedMonitor();
            ApplyMouseWindowConfig();
            if (IsDesktopSuppressed)
            {
                _keycapStreamWindow?.HideNative();
            }
            ApplyActiveHudVisibility();
            RefreshKeyStateNow();
            UpdateTimerState();
        }

        private void ApplyActiveHudVisibility()
        {
            var cfg = _configService.Current;
            _hasConnectedGamepad = _latestControllers.Count > 0 || _gamepadService.IsSimulating;

            bool showGk, showGp, showMascot;
            bool editGk = false, editGp = false, editMascot = false;

            if (_editMode)
            {
                (editGk, editGp, editMascot, _) = ComputeEditPanelVisibility(cfg, _editTarget);
                showGk = editGk;
                showGp = editGp;
                showMascot = editMascot;
            }
            else
            {
                (showGk, showGp) = InputStateManager.ComputeHudVisibility(
                    cfg,
                    _stateManager.CurrentInputMode,
                    _hasConnectedGamepad,
                    editMode: false,
                    _gamepadService.IsSimulating);
                showMascot = cfg.Mascot.Enabled;
            }

            bool allowPanels = _listening && !_monitorUnavailable && !_suppressDesktopForObs;

            // 1) Independent Game Keys window (OverlayWindow)
            GameKeysOverlay.ApplyConfig(cfg.GameKeys, editGk);
            bool gkVis = allowPanels && showGk;
            GameKeysOverlay.Visibility = gkVis ? Visibility.Visible : Visibility.Collapsed;
            PositionGameKeysWindow(gkVis);

            // 2) Independent Gamepad window (_gamepadWindow) — lazy created & released when disabled
            bool gpVis = allowPanels && showGp;
            if (gpVis)
            {
                var (gpWin, gpCtrl) = EnsureGamepadWindow();
                gpCtrl.ApplyConfig(cfg.Gamepad, editGp, _gamepadService.IsSimulating);
                gpCtrl.Visibility = Visibility.Visible;
                gpWin.UpdateBoundsAndPosition(
                    _currentDisplay,
                    cfg.Gamepad.Alignment,
                    cfg.Gamepad.MarginX,
                    cfg.Gamepad.MarginY,
                    cfg.Gamepad.UseCustomPosition,
                    cfg.Gamepad.CustomX,
                    cfg.Gamepad.CustomY,
                    editGp ? gpCtrl.EditHeaderHeightDip : 0,
                    true);
            }
            else if (!cfg.Gamepad.ShowOverlay && !_gamepadService.IsSimulating && !_editMode)
            {
                ReleaseGamepadWindow();
            }
            else if (_gamepadWindow != null && _gamepadOverlay != null)
            {
                _gamepadOverlay.ApplyConfig(cfg.Gamepad, editGp, _gamepadService.IsSimulating);
                _gamepadOverlay.Visibility = Visibility.Collapsed;
                _gamepadWindow.HideNative();
            }

            // 3) Independent Mascot window (_mascotWindow) — lazy created & released when disabled
            bool mascotVis = allowPanels && showMascot;
            if (mascotVis)
            {
                var (mWin, mCtrl) = EnsureMascotWindow();
                mCtrl.ApplyConfig(cfg.Mascot, editMascot);
                mCtrl.Visibility = Visibility.Visible;
                mWin.UpdateBoundsAndPosition(
                    _currentDisplay,
                    cfg.Mascot.Alignment,
                    cfg.Mascot.MarginX,
                    cfg.Mascot.MarginY,
                    cfg.Mascot.UseCustomPosition,
                    cfg.Mascot.CustomX,
                    cfg.Mascot.CustomY,
                    editMascot ? mCtrl.EditHeaderHeightDip : 0,
                    true);
            }
            else if (!cfg.Mascot.Enabled && !_editMode)
            {
                ReleaseMascotWindow();
            }
            else if (_mascotWindow != null && _mascotOverlay != null)
            {
                _mascotOverlay.ApplyConfig(cfg.Mascot, editMascot);
                _mascotOverlay.Visibility = Visibility.Collapsed;
                _mascotWindow.HideNative();
            }

            // Immediately re-apply pressed key/gamepad states so ApplyConfig never wipes live highlights
            if (gkVis)
            {
                GameKeysOverlay.UpdateState(_stateManager.PressedKeys, _stateManager.PressedMouseButtons, _stateManager.WheelDirection);
            }
            if (gpVis && _gamepadOverlay != null)
            {
                _gamepadOverlay.UpdateControllers(_latestControllers, _latestPrimary);
            }
            if (mascotVis)
            {
                UpdateMascotState();
            }
        }

        public void RequestKeyRefresh()
        {
            if (Interlocked.Exchange(ref _keyRefreshPending, 1) == 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    Interlocked.Exchange(ref _keyRefreshPending, 0);
                    RefreshKeyStateNow();
                    UpdateTimerState();
                });
            }
        }

        public void RequestMouseRefresh()
        {
            bool mascotWantsMouse = _mascotOverlay?.Visibility == Visibility.Visible && _configService.Current.Mascot.FollowMouseOnPad;
            if (_mouseCursorWindow?.IsPopupVisible != true && !mascotWantsMouse) return;
            if (Interlocked.Exchange(ref _mouseRefreshPending, 1) == 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    Interlocked.Exchange(ref _mouseRefreshPending, 0);
                    RefreshMousePosition();
                });
            }
        }

        public void RequestGamepadRefresh(IReadOnlyList<GamepadSnapshot> activeControllers, GamepadSnapshot primarySnapshot)
        {
            _latestControllers = activeControllers;
            _latestPrimary = primarySnapshot;
            if (Interlocked.Exchange(ref _gamepadRefreshPending, 1) == 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    Interlocked.Exchange(ref _gamepadRefreshPending, 0);
                    RefreshGamepadsNow(_latestControllers, _latestPrimary);
                });
            }
        }

        private (double NormX, double NormY) GetNormalizedMousePosition()
        {
            var bounds = _currentDisplay.Bounds;
            double w = Math.Max(1, bounds.Width);
            double h = Math.Max(1, bounds.Height);
            double nx = (_stateManager.MouseX - bounds.Left) / w;
            double ny = (_stateManager.MouseY - bounds.Top) / h;
            return (Math.Clamp(nx, 0.0, 1.0), Math.Clamp(ny, 0.0, 1.0));
        }

        private void UpdateMascotState()
        {
            if (_mascotOverlay?.Visibility != Visibility.Visible) return;
            var (nx, ny) = GetNormalizedMousePosition();
            _mascotOverlay.UpdateInputState(
                _stateManager.PressedKeys,
                _stateManager.PressedMouseButtons,
                _stateManager.WheelDirection,
                nx,
                ny,
                _stateManager.CurrentInputMode,
                _latestPrimary.Connected ? _latestPrimary : null,
                Environment.TickCount64);
        }

        private void RefreshKeyStateNow()
        {
            var cfg = _configService.Current;

            if (GameKeysOverlay.Visibility == Visibility.Visible)
            {
                GameKeysOverlay.UpdateState(_stateManager.PressedKeys, _stateManager.PressedMouseButtons, _stateManager.WheelDirection);
            }
            if (_mascotOverlay?.Visibility == Visibility.Visible)
            {
                UpdateMascotState();
            }

            if (IsDesktopSuppressed)
            {
                _mouseCursorWindow?.HideNative();
                _keycapStreamWindow?.HideNative();
                return;
            }

            if (_mouseCursorWindow != null)
            {
                bool l = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Left);
                bool r = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Right);
                bool m = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Middle);
                bool back = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Back);
                bool fwd = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Forward);
                _mouseCursorWindow.UpdateButtons(l, r, m, back, fwd, _stateManager.WheelDirection, _listening);
            }

            bool hasGroups = _stateManager.Groups.Count > 0;
            bool streamEnabled = cfg.General.ShowKeycapStream || cfg.Gamepad.ShowInKeycapStream;
            if (_keycapStreamWindow != null || (hasGroups && streamEnabled && _listening))
            {
                var kcWin = _keycapStreamWindow ?? EnsureKeycapStreamWindow();
                kcWin.Render(
                    _stateManager.Groups,
                    _stateManager.PressedKeys,
                    cfg,
                    _activeGamepadLayout,
                    _currentDisplay,
                    _listening);
            }
        }

        private void RefreshMousePosition()
        {
            if (_mouseCursorWindow?.IsPopupVisible == true)
            {
                _mouseCursorWindow.UpdateCursorPosition(
                    (int)Math.Round(_stateManager.MouseX),
                    (int)Math.Round(_stateManager.MouseY));
            }
            if (_mascotOverlay?.Visibility == Visibility.Visible && _configService.Current.Mascot.FollowMouseOnPad)
            {
                UpdateMascotState();
            }
        }

        private void RefreshGamepadsNow(IReadOnlyList<GamepadSnapshot> activeControllers, GamepadSnapshot primarySnapshot)
        {
            if (primarySnapshot.Connected)
            {
                _activeGamepadLayout = primarySnapshot.DetectedLayout;
            }

            bool nowConnected = activeControllers.Count > 0 || _gamepadService.IsSimulating;
            if (nowConnected != _hasConnectedGamepad)
            {
                _hasConnectedGamepad = nowConnected;
                if (!nowConnected)
                {
                    _stateManager.NotifyGamepadDisconnected();
                }
                ApplyActiveHudVisibility();
            }

            if (_gamepadOverlay?.Visibility == Visibility.Visible)
            {
                _gamepadOverlay.UpdateControllers(activeControllers, primarySnapshot);
            }
            if (_mascotOverlay?.Visibility == Visibility.Visible)
            {
                UpdateMascotState();
            }
        }

        private void ShowNative()
        {
            if (_hwnd == IntPtr.Zero || _isShown) return;
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
            _isShown = true;
            _topmostKeeper.NotifyVisibilityChanged();
        }

        private void HideNative()
        {
            if (_hwnd == IntPtr.Zero) return;
            bool wasShown = _isShown;
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
            _isShown = false;
            if (wasShown)
            {
                _topmostKeeper.NotifyVisibilityChanged();
            }
        }

        private void Draggable_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!_editMode) return;
            if (e.OriginalSource is DependencyObject dep && FindParentButton(dep) != null) return;

            try
            {
                DragMove();
                if (_hwnd != IntPtr.Zero && Win32Native.GetWindowRect(_hwnd, out var rect))
                {
                    var dpi = VisualTreeHelper.GetDpi(this);
                    double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                    double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
                    double headerDip = GameKeysOverlay.EditHeaderHeightDip;
                    var area = _currentDisplay.WorkingArea;
                    double maxX = Math.Max(0, (area.Width - (rect.Right - rect.Left)) / scaleX);
                    double maxY = Math.Max(0, (area.Height - (rect.Bottom - rect.Top)) / scaleY + headerDip);
                    double relX = Math.Clamp(Math.Round((rect.Left - area.Left) / scaleX), 0, maxX);
                    double relY = Math.Clamp(Math.Round((rect.Top - area.Top) / scaleY + headerDip), 0, maxY);
                    _suppressNextGkReposition = true;
                    _configService.Update(c =>
                    {
                        c.GameKeys.UseCustomPosition = true;
                        c.GameKeys.CustomX = relX;
                        c.GameKeys.CustomY = relY;
                    });
                }
            }
            catch { }
            e.Handled = true;
        }

        private static Button? FindParentButton(DependencyObject obj)
        {
            while (obj != null)
            {
                if (obj is Button b) return b;
                obj = VisualTreeHelper.GetParent(obj);
            }
            return null;
        }
    }
}
