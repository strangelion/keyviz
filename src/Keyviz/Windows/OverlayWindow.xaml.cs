using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Keyviz.Controls;
using Keyviz.Helpers;
using Keyviz.Models;
using Keyviz.Native;
using Keyviz.Services;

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
        private readonly ConfigService _configService;
        private readonly LocalizationService _loc;
        private readonly InputStateManager _stateManager;
        private readonly GamepadService _gamepadService;
        private readonly OverlayTopmostKeeper _topmostKeeper = new OverlayTopmostKeeper();
        private readonly KeycapStreamWindow _keycapStreamWindow;
        private readonly MouseCursorWindow _mouseCursorWindow;
        private readonly GamepadOverlayControl _gamepadOverlay;
        private readonly HudPanelWindow _gamepadWindow;
        private readonly MascotOverlayControl _mascotOverlay;
        private readonly HudPanelWindow _mascotWindow;
        private readonly DispatcherTimer _tickTimer;

        private IntPtr _hwnd;
        private bool _editMode;
        private EditPositionTarget _editTarget = EditPositionTarget.All;
        private bool _listening = true;
        private bool _isShown;
        private bool _suppressNextGkReposition;
        private bool _hasConnectedGamepad;
        private Forms.Screen _currentScreen = Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0];
        private string? _runtimeMonitorOverride;
        private bool _monitorUnavailable;
        private bool _suppressDesktopForObs;
        private bool _suppressDesktopForGame;
        private GamepadLayoutKind _activeGamepadLayout = GamepadLayoutKind.Xbox;

        // Coalescing flags so high-frequency input never floods the Dispatcher queue
        private int _keyRefreshPending;
        private int _mouseRefreshPending;
        private int _gamepadRefreshPending;
        private IReadOnlyList<GamepadSnapshot> _latestControllers = Array.Empty<GamepadSnapshot>();
        private GamepadSnapshot _latestPrimary = GamepadSnapshot.Disconnected;

        public bool IsEditMode => _editMode;
        public EditPositionTarget CurrentEditTarget => _editTarget;
        public bool IsMouseCursorVisible => _mouseCursorWindow.IsPopupVisible;
        public bool IsDesktopSuppressed => _suppressDesktopForObs || _suppressDesktopForGame || _monitorUnavailable;
        public DisplayInfo? CurrentDisplay { get; private set; }

        public event Action<bool>? EditModeChanged;
        public event Action<bool>? MouseCursorVisibilityChanged;
        public event Action? GameKeysClosed;
        public event Action? GamepadClosed;
        public event Action? MascotClosed;
        public event Action? DisplaysChanged;
        public event Action? MouseButtonsReconciled;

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

            _keycapStreamWindow = new KeycapStreamWindow(_topmostKeeper);
            _keycapStreamWindow.CustomPositionChanged += (cx, by) =>
            {
                _configService.Update(c =>
                {
                    c.Appearance.UseCustomPosition = true;
                    c.Appearance.CustomX = cx;
                    c.Appearance.CustomY = by;
                });
            };
            _keycapStreamWindow.ResetPositionRequested += () =>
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
                    _keycapStreamWindow.SetEditMode(true, _configService.Current, _currentScreen, forceShow: true);
                }
            };
            _keycapStreamWindow.ExitEditModeRequested += () => SetEditPositionMode(false);

            _mouseCursorWindow = new MouseCursorWindow(_topmostKeeper);
            _mouseCursorWindow.PopupVisibilityChanged += visible => MouseCursorVisibilityChanged?.Invoke(visible);

            // Independent Gamepad window
            _gamepadOverlay = new GamepadOverlayControl();
            _gamepadWindow = new HudPanelWindow(_topmostKeeper, _gamepadOverlay, "Keyviz Gamepad");
            _gamepadWindow.CustomPositionSaved += (rx, ry) =>
            {
                _configService.Update(c =>
                {
                    c.Gamepad.UseCustomPosition = true;
                    c.Gamepad.CustomX = rx;
                    c.Gamepad.CustomY = ry;
                });
            };
            _gamepadWindow.ExitEditModeRequested += () => SetEditPositionMode(false);

            // Independent Mascot window
            _mascotOverlay = new MascotOverlayControl();
            _mascotWindow = new HudPanelWindow(_topmostKeeper, _mascotOverlay, "Keyviz Mascot");
            _mascotWindow.CustomPositionSaved += (rx, ry) =>
            {
                _configService.Update(c =>
                {
                    c.Mascot.UseCustomPosition = true;
                    c.Mascot.CustomX = rx;
                    c.Mascot.CustomY = ry;
                });
            };
            _mascotWindow.ExitEditModeRequested += () => SetEditPositionMode(false);

            // Panel close & lock actions
            GameKeysOverlay.CloseRequested += () =>
            {
                _configService.Update(c => c.GameKeys.Enabled = false);
                GameKeysClosed?.Invoke();
            };
            GameKeysOverlay.LockRequested += () => SetEditPositionMode(false);

            _gamepadOverlay.CloseRequested += () =>
            {
                _configService.Update(c => c.Gamepad.ShowOverlay = false);
                GamepadClosed?.Invoke();
            };
            _gamepadOverlay.LockRequested += () => SetEditPositionMode(false);

            _mascotOverlay.CloseRequested += () =>
            {
                _configService.Update(c => c.Mascot.Enabled = false);
                MascotClosed?.Invoke();
            };
            _mascotOverlay.LockRequested += () => SetEditPositionMode(false);

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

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

        private void OnDisplaySettingsChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ApplyConfig();
                DisplaysChanged?.Invoke();
            });
        }

        private void OnTick(object? sender, EventArgs e)
        {
            long nowMs = Environment.TickCount64;
            if (_stateManager.HasActiveMouseButtons &&
                _stateManager.ReconcileMouseButtons(IsPhysicalMouseButtonDown, nowMs))
            {
                MouseButtonsReconciled?.Invoke();
            }
            _stateManager.Tick(nowMs);
            if (GameKeysOverlay.Visibility == Visibility.Visible)
            {
                GameKeysOverlay.UpdateOpacity(nowMs);
            }
            if (_gamepadOverlay.Visibility == Visibility.Visible)
            {
                _gamepadOverlay.UpdateOpacity(nowMs);
            }
            if (_mascotOverlay.Visibility == Visibility.Visible)
            {
                _mascotOverlay.TickAnimation(nowMs);
            }
            UpdateTimerState();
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
                              cfg.GameKeys.AutoHideWhenIdle ||
                              cfg.Gamepad.AutoHideWhenIdle ||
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

            // Create native HWNDs for companion independent windows once, kept SW_HIDE when idle
            _keycapStreamWindow.Show();
            _keycapStreamWindow.HideNative();
            _mouseCursorWindow.Show();
            _gamepadWindow.Show();
            _gamepadWindow.HideNative();
            _mascotWindow.Show();
            _mascotWindow.HideNative();

            if (!IsDesktopSuppressed)
            {
                _mouseCursorWindow.ApplyConfig(_configService.Current);
            }
            ApplyConfig();
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _tickTimer.Stop();
            _keycapStreamWindow.Close();
            _mouseCursorWindow.Close();
            _gamepadWindow.Close();
            _mascotWindow.Close();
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
                _gamepadWindow.HideNative();
                _mascotWindow.HideNative();
                _keycapStreamWindow.HideNative();
                _mouseCursorWindow.HideNative();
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
                _mouseCursorWindow.HideNative();
                _keycapStreamWindow.HideNative();
            }
            else if (_listening && !_suppressDesktopForObs && !_monitorUnavailable)
            {
                _mouseCursorWindow.ApplyConfig(_configService.Current);
                RefreshKeyStateNow();
            }
        }

        public void SetListening(bool listening)
        {
            _listening = listening;
            if (!listening)
            {
                HideNative();
                _gamepadWindow.HideNative();
                _mascotWindow.HideNative();
                _keycapStreamWindow.HideNative();
                _mouseCursorWindow.HideNative();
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
            _gamepadWindow.SetEditMode(editGp);
            _mascotWindow.SetEditMode(editMascot);

            ApplyActiveHudVisibility();
            _keycapStreamWindow.SetEditMode(editKc, _configService.Current, _currentScreen, forceShow: editKc);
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
            _currentScreen = display?.Screen ?? Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0];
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

            var area = _currentScreen.WorkingArea;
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

        public void ApplyConfig()
        {
            _stateManager.RefreshStreamFilter(_configService.Current);
            ResolveSelectedMonitor();
            if (IsDesktopSuppressed)
            {
                _mouseCursorWindow.HideNative();
                _keycapStreamWindow.HideNative();
            }
            else
            {
                _mouseCursorWindow.ApplyConfig(_configService.Current);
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

            // 2) Independent Gamepad window (_gamepadWindow)
            _gamepadOverlay.ApplyConfig(cfg.Gamepad, editGp, _gamepadService.IsSimulating);
            bool gpVis = allowPanels && showGp;
            _gamepadOverlay.Visibility = gpVis ? Visibility.Visible : Visibility.Collapsed;
            _gamepadWindow.UpdateBoundsAndPosition(
                _currentScreen,
                cfg.Gamepad.Alignment,
                cfg.Gamepad.MarginX,
                cfg.Gamepad.MarginY,
                cfg.Gamepad.UseCustomPosition,
                cfg.Gamepad.CustomX,
                cfg.Gamepad.CustomY,
                editGp ? _gamepadOverlay.EditHeaderHeightDip : 0,
                gpVis);

            // 3) Independent Mascot window (_mascotWindow)
            _mascotOverlay.ApplyConfig(cfg.Mascot, editMascot);
            bool mascotVis = allowPanels && showMascot;
            _mascotOverlay.Visibility = mascotVis ? Visibility.Visible : Visibility.Collapsed;
            _mascotWindow.UpdateBoundsAndPosition(
                _currentScreen,
                cfg.Mascot.Alignment,
                cfg.Mascot.MarginX,
                cfg.Mascot.MarginY,
                cfg.Mascot.UseCustomPosition,
                cfg.Mascot.CustomX,
                cfg.Mascot.CustomY,
                editMascot ? _mascotOverlay.EditHeaderHeightDip : 0,
                mascotVis);

            // Immediately re-apply pressed key/gamepad states so ApplyConfig never wipes live highlights
            if (gkVis)
            {
                GameKeysOverlay.UpdateState(_stateManager.PressedKeys, _stateManager.PressedMouseButtons, _stateManager.WheelDirection);
            }
            if (gpVis)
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
            bool mascotWantsMouse = _mascotOverlay.Visibility == Visibility.Visible && _configService.Current.Mascot.FollowMouseOnPad;
            if (!_mouseCursorWindow.IsPopupVisible && !mascotWantsMouse) return;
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
            var bounds = _currentScreen.Bounds;
            double w = Math.Max(1, bounds.Width);
            double h = Math.Max(1, bounds.Height);
            double nx = (_stateManager.MouseX - bounds.Left) / w;
            double ny = (_stateManager.MouseY - bounds.Top) / h;
            return (Math.Clamp(nx, 0.0, 1.0), Math.Clamp(ny, 0.0, 1.0));
        }

        private void UpdateMascotState()
        {
            if (_mascotOverlay.Visibility != Visibility.Visible) return;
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
            if (_mascotOverlay.Visibility == Visibility.Visible)
            {
                UpdateMascotState();
            }

            if (IsDesktopSuppressed)
            {
                _mouseCursorWindow.HideNative();
                _keycapStreamWindow.HideNative();
                return;
            }

            bool l = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Left);
            bool r = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Right);
            bool m = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Middle);
            bool back = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Back);
            bool fwd = _stateManager.PressedMouseButtons.Contains(MouseButtonKind.Forward);
            _mouseCursorWindow.UpdateButtons(l, r, m, back, fwd, _stateManager.WheelDirection, _listening);

            _keycapStreamWindow.Render(
                _stateManager.Groups,
                _stateManager.PressedKeys,
                cfg,
                _activeGamepadLayout,
                _currentScreen,
                _listening);
        }

        private void RefreshMousePosition()
        {
            if (_mouseCursorWindow.IsPopupVisible)
            {
                _mouseCursorWindow.UpdateCursorPosition(
                    (int)Math.Round(_stateManager.MouseX),
                    (int)Math.Round(_stateManager.MouseY));
            }
            if (_mascotOverlay.Visibility == Visibility.Visible && _configService.Current.Mascot.FollowMouseOnPad)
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

            if (_gamepadOverlay.Visibility == Visibility.Visible)
            {
                _gamepadOverlay.UpdateControllers(activeControllers, primarySnapshot);
            }
            if (_mascotOverlay.Visibility == Visibility.Visible)
            {
                UpdateMascotState();
            }
        }

        private void ShowNative()
        {
            if (_hwnd == IntPtr.Zero || _isShown) return;
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
            _isShown = true;
        }

        private void HideNative()
        {
            if (_hwnd == IntPtr.Zero) return;
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
            _isShown = false;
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
                    var area = _currentScreen.WorkingArea;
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
