using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Keyviz.Models;
using Keyviz.Services;
using Keyviz.Windows;

namespace Keyviz
{
    public partial class App : Application
    {
        private SingleInstanceIpcService? _ipc;
        private ConfigService? _configService;
        private LocalizationService? _loc;
        private InputStateManager? _stateManager;
        private GlobalInputHookService? _inputHook;
        private GamepadService? _gamepadService;
        private InputTelemetryService? _telemetryService;
        private ObsServerService? _obsServer;
        private UpdateCheckService? _updateService;
        private GameDetectorService? _gameDetector;
        private TrayService? _trayService;
        private OverlayWindow? _overlayWindow;
        private SettingsWindow? _settingsWindow;
        private bool _listening = true;
        private GamepadSnapshot _latestGamepad = GamepadSnapshot.Disconnected;
        private long _lastObsMousePushMs;
        private GameKeysFullLayout? _cachedGameKeysLayout;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            string fullCmd = string.Join(" ", e.Args).Trim();
            string firstArg = e.Args.FirstOrDefault()?.Trim().ToLowerInvariant() ?? string.Empty;
            _ipc = new SingleInstanceIpcService();
            if (!_ipc.AcquireOrSendCommand(string.IsNullOrWhiteSpace(fullCmd) ? null : fullCmd))
            {
                Shutdown(0);
                return;
            }

            if (firstArg is "--quit" or "--close" or "--hud-off" or "--stream-stop")
            {
                Shutdown(0);
                return;
            }

            DiagLog.Reset();
            DispatcherUnhandledException += (_, ex) =>
            {
                DiagLog.Write($"DispatcherUnhandledException: {ex.Exception}");
                ex.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
            {
                DiagLog.Write($"UnhandledException: {ex.ExceptionObject}");
            };

            _configService = new ConfigService();
            _configService.Load();

            bool startHudOn = e.Args.Any(a => a.Equals("--hud-on", StringComparison.OrdinalIgnoreCase) || a.Equals("--stream-start", StringComparison.OrdinalIgnoreCase));
            if (startHudOn)
            {
                _configService.Current.GameKeys.Enabled = true;
                _configService.Current.Gamepad.ShowOverlay = true;
            }
            else if (_configService.Current.General.HideHudOnStartup)
            {
                _configService.Current.GameKeys.Enabled = false;
                _configService.Current.Gamepad.ShowOverlay = false;
            }

            _telemetryService = new InputTelemetryService(_configService);
            _telemetryService.LoadAndPrune();

            _obsServer = new ObsServerService();
            _obsServer.SetSnapshotProvider(BuildObsSnapshot);
            _obsServer.ApplyConfig(_configService.Current);

            _updateService = new UpdateCheckService();
            _updateService.CheckCompleted += result =>
            {
                if (result.Success)
                {
                    _configService?.Update(c => c.General.LastUpdateCheckUtc = DateTime.UtcNow.ToString("O"), saveImmediately: true);
                }
                Dispatcher.BeginInvoke(() => _settingsWindow?.ApplyUpdateCheckResult(result));
            };

            _gameDetector = new GameDetectorService();
            _gameDetector.InGameStateChanged += (inGame, _) => Dispatcher.BeginInvoke(() =>
            {
                _overlayWindow?.SetSuppressDesktopOverlaysForGame(inGame);
                UpdateMouseMoveTracking();
            });

            if (_configService.Current.General.SoftwareRendering)
            {
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            }

            _loc = new LocalizationService { CurrentLanguage = _configService.Current.General.Language };
            _stateManager = new InputStateManager(_configService.Current);
            _gamepadService = new GamepadService(_configService);
            _inputHook = new GlobalInputHookService
            {
                ToggleShortcut = _configService.Current.General.ToggleShortcut,
                EditPositionShortcut = _configService.Current.General.EditPositionShortcut,
                TrackMouseMove = _stateManager.NeedsMouseMoveTracking(_configService.Current, _obsServer.ConnectedClientCount > 0)
            };

            _overlayWindow = new OverlayWindow(_configService, _loc, _stateManager, _gamepadService);

            // Wire state manager -> overlay & OBS
            _stateManager.StateChanged += () =>
            {
                UpdateMouseMoveTracking();
                _overlayWindow?.RequestKeyRefresh();
                PublishObsSnapshot();
            };
            _stateManager.MouseMoved += () =>
            {
                _overlayWindow?.RequestMouseRefresh();
                long now = Environment.TickCount64;
                if (_obsServer != null && _obsServer.ConnectedClientCount > 0 && now - _lastObsMousePushMs >= 33)
                {
                    _lastObsMousePushMs = now;
                    PublishObsSnapshot();
                }
            };
            _stateManager.InputModeChanged += mode => Dispatcher.BeginInvoke(() =>
            {
                _overlayWindow?.OnInputModeChanged(mode);
                PublishObsSnapshot();
            });

            // Wire OBS client connect/disconnect
            _obsServer.ClientCountChanged += count => Dispatcher.BeginInvoke(() =>
            {
                if (_configService == null || _stateManager == null || _inputHook == null) return;
                var cfg = _configService.Current;
                UpdateMouseMoveTracking();
                _overlayWindow?.SetSuppressDesktopForObs(cfg.Obs.Enabled && cfg.Obs.HideDesktopWhenObsConnected && count > 0);
                PublishObsSnapshot();
            });

            // Wire config updates -> hooks, overlay, OBS, tray
            _configService.ConfigChanged += cfg => Dispatcher.BeginInvoke(() =>
            {
                _loc.CurrentLanguage = cfg.General.Language;
                _inputHook.ToggleShortcut = cfg.General.ToggleShortcut;
                _inputHook.EditPositionShortcut = cfg.General.EditPositionShortcut;
                bool obsClients = _obsServer != null && _obsServer.ConnectedClientCount > 0;
                UpdateMouseMoveTracking();
                _obsServer?.ApplyConfig(cfg);
                _cachedGameKeysLayout = null;
                _overlayWindow?.SetSuppressDesktopForObs(cfg.Obs.Enabled && cfg.Obs.HideDesktopWhenObsConnected && obsClients);
                _gameDetector?.Configure(cfg.General.HideDesktopOverlaysInGame, cfg.General.GameProcessWhitelist);
                _overlayWindow?.ApplyConfig();
                UpdateTray();
                PublishObsSnapshot();
            });

            // Wire global input hooks -> telemetry + state manager
            _inputHook.KeyEvent += ev =>
            {
                if (ev.Pressed) _telemetryService?.RecordPress("Keyboard", ev.Name);
                else _telemetryService?.RecordRelease("Keyboard", ev.Name);
                Dispatcher.BeginInvoke(() =>
                {
                    long now = Environment.TickCount64;
                    if (ev.Pressed) _stateManager.OnKeyPress(ev.Name, now);
                    else _stateManager.OnKeyRelease(ev.Name, now);
                });
            };
            _inputHook.MouseButtonEvent += ev =>
            {
                if (ev.Button != MouseButtonKind.Other)
                {
                    if (ev.Pressed) _telemetryService?.RecordPress("Mouse", ev.Button.ToString());
                    else _telemetryService?.RecordRelease("Mouse", ev.Button.ToString());
                }
                Dispatcher.BeginInvoke(() =>
                {
                    long now = Environment.TickCount64;
                    if (ev.Pressed) _stateManager.OnMouseButtonPress(ev.Button, now);
                    else _stateManager.OnMouseButtonRelease(ev.Button, now);
                    UpdateMouseMoveTracking();
                });
            };
            _inputHook.MouseMoveEvent += ev => Dispatcher.BeginInvoke(() =>
            {
                _stateManager.OnMouseMove(ev.X, ev.Y, Environment.TickCount64);
            });
            _inputHook.MouseWheelEvent += ev => Dispatcher.BeginInvoke(() =>
            {
                _stateManager.OnMouseWheel(ev.DeltaY, Environment.TickCount64);
                UpdateMouseMoveTracking();
            });
            _inputHook.ToggleShortcutPressed += () => Dispatcher.BeginInvoke(ToggleListening);
            _inputHook.EditPositionShortcutPressed += () => Dispatcher.BeginInvoke(() => ToggleEditMode(EditPositionTarget.All));
            _inputHook.OpenSettingsShortcutPressed += () => Dispatcher.BeginInvoke(OpenSettings);

            // Wire gamepad -> overlay, auto-switch & OBS
            _gamepadService.SnapshotsChanged += (list, primary) =>
            {
                _latestGamepad = primary;
                _overlayWindow?.RequestGamepadRefresh(list, primary);
                PublishObsSnapshot();
            };
            _gamepadService.GamepadActivityDetected += () =>
                Dispatcher.BeginInvoke(() => _stateManager.NotifyGamepadActivity());
            _gamepadService.ButtonChanged += (_, btn, pressed, _) =>
            {
                if (pressed) _telemetryService?.RecordPress("Gamepad", btn.ToString());
                else _telemetryService?.RecordRelease("Gamepad", btn.ToString());
                Dispatcher.BeginInvoke(() => _stateManager.OnGamepadButton(btn, pressed, Environment.TickCount64));
            };

            // Wire overlay events
            _overlayWindow.HasHookPressedKeysProvider = () => _inputHook?.HasPressedKeys == true;
            _overlayWindow.LastKeyboardActivityMsProvider = () => _inputHook?.LastKeyboardActivityMs ?? 0;
            _overlayWindow.ReconcileHookKeysHandler = isDown => _inputHook?.ReconcilePressedKeys(isDown) == true;
            _overlayWindow.EditModeChanged += _ => UpdateTray();
            _overlayWindow.MouseCursorVisibilityChanged += _ => UpdateMouseMoveTracking();
            _overlayWindow.GameKeysClosed += () => _settingsWindow?.RefreshFromConfig();
            _overlayWindow.GamepadClosed += () => _settingsWindow?.RefreshFromConfig();
            _overlayWindow.MascotClosed += () => _settingsWindow?.RefreshFromConfig();
            _overlayWindow.DisplaysChanged += () => _settingsWindow?.RefreshDisplays();
            _overlayWindow.MouseButtonsReconciled += () =>
            {
                _telemetryService?.CancelActiveDevicePresses("Mouse");
                UpdateMouseMoveTracking();
            };
            _overlayWindow.KeyboardKeysReconciled += keys =>
            {
                if (keys.Count > 0)
                {
                    _inputHook?.ReleaseKeys(keys);
                    foreach (var k in keys)
                    {
                        _telemetryService?.CancelActivePress("Keyboard", k);
                    }
                }
                else
                {
                    _inputHook?.ClearPressedKeys();
                    _telemetryService?.CancelActiveDevicePresses("Keyboard");
                }
            };
            _overlayWindow.AllInputsReleased += () =>
            {
                _inputHook?.ClearPressedKeys();
                _telemetryService?.ClearActivePresses();
                UpdateMouseMoveTracking();
            };

            // Wire IPC commands
            _ipc.CommandReceived += cmd => Dispatcher.BeginInvoke(() => HandleIpcCommand(cmd));

            // Tray
            _trayService = new TrayService(_loc);
            _trayService.ToggleListeningRequested += () => Dispatcher.BeginInvoke(ToggleListening);
            _trayService.ToggleEditPositionRequested += () => Dispatcher.BeginInvoke(() => ToggleEditMode(EditPositionTarget.All));
            _trayService.ToggleGameKeysRequested += () => Dispatcher.BeginInvoke(() =>
            {
                _configService.Update(c => c.GameKeys.Enabled = !c.GameKeys.Enabled);
                _settingsWindow?.RefreshFromConfig();
            });
            _trayService.ToggleGamepadRequested += () => Dispatcher.BeginInvoke(() =>
            {
                _configService.Update(c => c.Gamepad.ShowOverlay = !c.Gamepad.ShowOverlay);
                _settingsWindow?.RefreshFromConfig();
            });
            _trayService.ToggleMascotRequested += () => Dispatcher.BeginInvoke(() =>
            {
                _configService.Update(c => c.Mascot.Enabled = !c.Mascot.Enabled);
                _settingsWindow?.RefreshFromConfig();
            });
            _trayService.OpenSettingsRequested += () => Dispatcher.BeginInvoke(OpenSettings);
            _trayService.QuitRequested += () => Dispatcher.BeginInvoke(QuitApp);
            _trayService.Initialize();
            UpdateTray();

            // Start overlay & listeners
            _overlayWindow.Show();
            _inputHook.Start();
            _gamepadService.Start();
            _gameDetector.Configure(
                _configService.Current.General.HideDesktopOverlaysInGame,
                _configService.Current.General.GameProcessWhitelist);

            if (!string.IsNullOrWhiteSpace(fullCmd))
            {
                ParseAndApplyCommand(fullCmd, isStartup: true);
            }
            PublishObsSnapshot();

            if (UpdateCheckService.ShouldRunAutoCheck(_configService.Current.General, DateTime.UtcNow))
            {
                string repo = _configService.Current.General.UpdateRepo;
                var svc = _updateService;
                _ = Task.Run(async () =>
                {
                    await Task.Delay(4000).ConfigureAwait(false);
                    if (svc != null) await svc.CheckForUpdatesAsync(repo).ConfigureAwait(false);
                });
            }
        }

        private void UpdateMouseMoveTracking()
        {
            if (_inputHook == null || _stateManager == null || _configService == null) return;
            _inputHook.TrackMouseMove = _stateManager.NeedsMouseMoveTracking(
                _configService.Current,
                _obsServer != null && _obsServer.ConnectedClientCount > 0,
                _overlayWindow?.IsMouseCursorVisible == true,
                _overlayWindow?.IsDesktopSuppressed == true);
        }

        private void RestartAsAdministrator()
        {
            if (StartupService.TryRestartAsAdministrator("--relaunch --settings"))
            {
                QuitApp();
            }
        }

        private void HandleIpcCommand(string command)
        {
            ParseAndApplyCommand(command, isStartup: false);
        }

        private void ParseAndApplyCommand(string rawCmd, bool isStartup)
        {
            var tokens = TokenizeArgs(rawCmd);
            bool hudOn = false;
            bool hudOff = false;
            bool mascotOn = false;
            bool mascotOff = false;
            bool hasMonitor = false;
            string? monitorValue = null;

            for (int i = 0; i < tokens.Count; i++)
            {
                string t = tokens[i].ToLowerInvariant();
                switch (t)
                {
                    case "--quit":
                    case "--close":
                        QuitApp();
                        return;
                    case "--hud-on":
                    case "--stream-start":
                        hudOn = true;
                        break;
                    case "--hud-off":
                    case "--stream-stop":
                        hudOff = true;
                        break;
                    case "--mascot-on":
                        mascotOn = true;
                        break;
                    case "--mascot-off":
                        mascotOff = true;
                        break;
                    case "--monitor":
                        if (i + 1 < tokens.Count)
                        {
                            hasMonitor = true;
                            monitorValue = tokens[++i];
                        }
                        break;
                    case "--toggle":
                        if (!isStartup) ToggleListening();
                        break;
                    case "--settings":
                        OpenSettings();
                        break;
                    case "--relaunch":
                        break;
                    case "--edit-pos":
                        ToggleEditMode(EditPositionTarget.All);
                        break;
                }
            }

            if (hudOn)
            {
                if (!_listening) ToggleListening();
                string? pref = hasMonitor
                    ? monitorValue
                    : (string.Equals(_configService?.Current.Appearance.StreamingMonitorMode, "follow-appearance", StringComparison.OrdinalIgnoreCase)
                        ? null
                        : _configService?.Current.Appearance.StreamingMonitorMode);
                _overlayWindow?.SetRuntimeMonitorOverride(pref);
                _configService?.Update(c =>
                {
                    c.GameKeys.Enabled = true;
                    c.Gamepad.ShowOverlay = true;
                }, saveImmediately: false);
                _settingsWindow?.RefreshFromConfig();

                // Re-check displays 1.5s later in case Apollo/MTT virtual display finishes attaching right after Do command
                _ = Task.Run(async () =>
                {
                    await Task.Delay(1500).ConfigureAwait(false);
                    _ = Dispatcher.BeginInvoke(() => _overlayWindow?.ApplyConfig());
                });
            }
            else if (hudOff)
            {
                _overlayWindow?.SetRuntimeMonitorOverride(null);
                _configService?.Update(c =>
                {
                    c.GameKeys.Enabled = false;
                    c.Gamepad.ShowOverlay = false;
                }, saveImmediately: false);
                _settingsWindow?.RefreshFromConfig();
            }
            else if (hasMonitor)
            {
                _overlayWindow?.SetRuntimeMonitorOverride(monitorValue);
            }

            if (mascotOn)
            {
                _configService?.Update(c => c.Mascot.Enabled = true, saveImmediately: false);
                _settingsWindow?.RefreshFromConfig();
            }
            else if (mascotOff)
            {
                _configService?.Update(c => c.Mascot.Enabled = false, saveImmediately: false);
                _settingsWindow?.RefreshFromConfig();
            }
        }

        private static List<string> TokenizeArgs(string input)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(input)) return list;
            int i = 0;
            while (i < input.Length)
            {
                while (i < input.Length && char.IsWhiteSpace(input[i])) i++;
                if (i >= input.Length) break;
                if (input[i] == '"')
                {
                    i++;
                    int start = i;
                    while (i < input.Length && input[i] != '"') i++;
                    list.Add(input.Substring(start, i - start));
                    if (i < input.Length) i++;
                }
                else
                {
                    int start = i;
                    while (i < input.Length && !char.IsWhiteSpace(input[i])) i++;
                    list.Add(input.Substring(start, i - start));
                }
            }
            return list;
        }

        private void PublishObsSnapshot()
        {
            if (_obsServer == null || !_obsServer.IsRunning || _obsServer.ConnectedClientCount == 0) return;
            _obsServer.PublishSnapshot(BuildObsSnapshot());
        }

        private ObsInputSnapshot BuildObsSnapshot()
        {
            if (_configService == null || _stateManager == null) return ObsInputSnapshot.Empty;
            var cfg = _configService.Current;
            var dispBounds = _overlayWindow?.CurrentDisplay?.Bounds ?? DisplayService.GetPrimaryDisplay().Bounds;
            double normX = Math.Clamp((_stateManager.MouseX - dispBounds.Left) / Math.Max(1.0, dispBounds.Width), 0.0, 1.0);
            double normY = Math.Clamp((_stateManager.MouseY - dispBounds.Top) / Math.Max(1.0, dispBounds.Height), 0.0, 1.0);

            var gpButtons = new List<string>();
            if (_latestGamepad.Connected && _latestGamepad.Buttons != GamepadButton.None)
            {
                foreach (GamepadButton btn in Enum.GetValues(typeof(GamepadButton)))
                {
                    if (btn != GamepadButton.None && (_latestGamepad.Buttons & btn) != 0)
                    {
                        gpButtons.Add(btn.ToString());
                    }
                }
            }

            var gpLayoutResolved = KeyMaps.ResolveGamepadLayout(cfg.Gamepad.Layout, _latestGamepad.DetectedLayout);
            var kcGroups = _stateManager.Groups.Select(g => new ObsKeycapGroup(
                g.Id,
                g.Keys.Select(k =>
                {
                    if (k.IsGamepad && k.GamepadButton.HasValue)
                    {
                        var gpVis = KeyMaps.GetGamepadButtonVisual(k.GamepadButton.Value, gpLayoutResolved);
                        return new ObsKeycapItem(
                            gpVis.ShortLabel,
                            gpVis.Label,
                            cfg.Keycap.ShowPressCount ? k.PressedCount : 1,
                            false,
                            !g.ArchivedAtMs.HasValue && !k.IsReleased && _stateManager.PressedKeys.Contains(k.Name),
                            null);
                    }
                    var info = KeyMaps.GetDisplayInfo(k.Name);
                    string? svg = cfg.Keycap.ShowIcon ? Keyviz.Controls.KeycapIcons.TryGetSvgMarkup(k.Name) : null;
                    return new ObsKeycapItem(
                        info.ShortLabel ?? info.Label,
                        info.Glyph,
                        cfg.Keycap.ShowPressCount ? k.PressedCount : 1,
                        KeyMaps.IsModifier(k.Name),
                        !g.ArchivedAtMs.HasValue && !k.IsReleased && _stateManager.PressedKeys.Contains(k.Name),
                        svg);
                }).ToArray())).ToArray();

            var sprites = _obsServer?.GetAvailableCustomSprites() ?? Array.Empty<string>();
            var layout = _cachedGameKeysLayout ??= KeyboardLayout.ComputeGameKeysLayout(
                cfg.GameKeys.VisibleKeys,
                cfg.GameKeys.ShowNumberRow,
                cfg.GameKeys.ShowMouseButtons);

            return new ObsInputSnapshot(
                _stateManager.PressedKeys.ToArray(),
                _stateManager.PressedMouseButtons.Select(b => b.ToString()).ToArray(),
                _stateManager.WheelDirection,
                normX,
                normY,
                _stateManager.CurrentInputMode == ActiveInputMode.Gamepad ? "gamepad" : "keyboard",
                _latestGamepad.Connected,
                _latestGamepad.DetectedLayout.ToString().ToLowerInvariant(),
                _latestGamepad.DeviceName,
                _latestGamepad.SlotIndex,
                gpButtons.ToArray(),
                _latestGamepad.LeftStickX,
                _latestGamepad.LeftStickY,
                _latestGamepad.RightStickX,
                _latestGamepad.RightStickY,
                _latestGamepad.LeftTrigger,
                _latestGamepad.RightTrigger,
                kcGroups,
                cfg.Mascot.Theme,
                cfg.Mascot.AccentColor,
                cfg.Mascot.ShowKeyBadge,
                cfg.Mascot.FollowMouseOnPad,
                cfg.Mascot.SwitchToGamepadPose,
                sprites.Length > 0,
                sprites,
                cfg.GameKeys.VisibleKeys.ToArray(),
                cfg.GameKeys.ShowMouseButtons,
                cfg.GameKeys.Theme,
                cfg.GameKeys.AccentColor,
                cfg.GameKeys.Opacity,
                layout,
                cfg.Gamepad.Theme,
                cfg.Gamepad.AccentColor,
                cfg.Gamepad.UseFaceButtonColors);
        }

        private void ToggleListening()
        {
            _listening = !_listening;
            if (_inputHook != null) _inputHook.IsListening = _listening;
            if (!_listening)
            {
                _telemetryService?.ClearActivePresses();
                _stateManager?.ReleaseAllKeys(Environment.TickCount64);
                _overlayWindow?.SetListening(false);
            }
            else
            {
                _overlayWindow?.SetListening(true);
                _overlayWindow?.ReconcileInputsNow();
            }
            UpdateTray();
        }

        private void ToggleEditMode(EditPositionTarget target = EditPositionTarget.All)
        {
            if (_overlayWindow == null) return;
            if (!_listening) ToggleListening();
            if (_overlayWindow.IsEditMode && _overlayWindow.CurrentEditTarget == target)
            {
                _overlayWindow.SetEditPositionMode(false);
            }
            else
            {
                _overlayWindow.SetEditPositionMode(true, target);
            }
            UpdateTray();
        }

        private void OpenSettings()
        {
            if (_settingsWindow != null)
            {
                _settingsWindow.RefreshFromConfig();
                if (_settingsWindow.WindowState == WindowState.Minimized)
                    _settingsWindow.WindowState = WindowState.Normal;
                _settingsWindow.Activate();
                return;
            }

            if (_configService == null || _loc == null || _gamepadService == null || _telemetryService == null || _obsServer == null || _updateService == null) return;
            _settingsWindow = new SettingsWindow(
                _configService,
                _loc,
                _gamepadService,
                _telemetryService,
                _obsServer,
                _updateService,
                target => ToggleEditMode(target),
                () => (
                    _inputHook?.IsKeyboardHookActive == true,
                    _inputHook?.IsMouseHookActive == true,
                    _trayService?.IsRegistered == true),
                RestartAsAdministrator);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                _overlayWindow?.SetSettingsOpen(false);
                _telemetryService?.ReleaseReadCache();
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                OverlayWindow.TrimWorkingSet();
            };
            _overlayWindow?.SetSettingsOpen(true);
            _settingsWindow.Show();
        }

        private void UpdateTray()
        {
            if (_trayService == null || _configService == null) return;
            _trayService.UpdateState(
                _listening,
                _overlayWindow?.IsEditMode == true,
                _configService.Current.GameKeys.Enabled,
                _configService.Current.Gamepad.ShowOverlay,
                _configService.Current.Mascot.Enabled);
        }

        private void QuitApp()
        {
            _inputHook?.Dispose();
            _gamepadService?.Dispose();
            _gameDetector?.Dispose();
            _telemetryService?.Dispose();
            _obsServer?.Dispose();
            _updateService?.Dispose();
            _trayService?.Dispose();
            _settingsWindow?.Close();
            _overlayWindow?.Close();
            _ipc?.Dispose();
            Shutdown(0);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _inputHook?.Dispose();
            _gamepadService?.Dispose();
            _gameDetector?.Dispose();
            _telemetryService?.Dispose();
            _obsServer?.Dispose();
            _updateService?.Dispose();
            _trayService?.Dispose();
            _ipc?.Dispose();
            base.OnExit(e);
        }
    }
}
