using System;
using System.Collections.Generic;
using System.Linq;
using Keyviz.Models;

namespace Keyviz.Services
{
    public enum ActiveInputMode
    {
        Keyboard,
        Gamepad
    }

    public sealed class InputStateManager
    {
        private const int ScrollLingerMs = 300;

        private static readonly HashSet<string> GamingAllowedKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "KeyW", "KeyA", "KeyS", "KeyD",
            "KeyQ", "KeyE", "KeyR", "KeyF", "KeyC", "KeyV", "KeyG", "KeyZ", "KeyX", "KeyT",
            "ShiftLeft", "ShiftRight", "ControlLeft", "ControlRight", "Alt", "Space", "Tab", "Escape",
            "Num1", "Num2", "Num3", "Num4", "Num5",
            "UpArrow", "DownArrow", "LeftArrow", "RightArrow",
            "Left", "Right", "Middle", "Back", "Forward", "Drag", "ScrollUp", "ScrollDown"
        };

        private AppConfig _config;
        private bool _mergeRepeats;
        private readonly List<string> _pressedKeysOrder = new List<string>();
        private readonly HashSet<string> _pressedKeysSet = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<MouseButtonKind> _pressedMouseButtons = new HashSet<MouseButtonKind>();
        private readonly List<KeyGroup> _groups = new List<KeyGroup>();
        private long _nextGroupId = 1;

        private double _mouseX;
        private double _mouseY;
        private double _dragStartX;
        private double _dragStartY;
        private bool _hasDragStart;
        private bool _dragging;
        private MouseButtonKind? _activeDragButton;
        private int _wheelDirection;
        private long _lastScrollMs;

        public bool SettingsOpen { get; set; }
        public ActiveInputMode CurrentInputMode { get; private set; } = ActiveInputMode.Keyboard;
        public IReadOnlyCollection<string> PressedKeys => _pressedKeysSet;
        public IReadOnlyCollection<MouseButtonKind> PressedMouseButtons => _pressedMouseButtons;
        public IReadOnlyList<KeyGroup> Groups => _groups;
        public int WheelDirection => _wheelDirection;
        public double MouseX => _mouseX;
        public double MouseY => _mouseY;
        public bool IsMouseDragging => _dragging;

        public event Action? StateChanged;
        public event Action? MouseMoved;
        public event Action<ActiveInputMode>? InputModeChanged;

        public bool HasActiveMouseButtons => _pressedMouseButtons.Count > 0;
        public bool HasActiveKeyboardKeys
        {
            get
            {
                foreach (var k in _pressedKeysSet)
                {
                    if (!KeyMaps.IsMouseKey(k) && !KeyMaps.IsGamepadKey(k))
                        return true;
                }
                return false;
            }
        }

        public bool NeedsMouseMoveTracking(
            AppConfig cfg,
            bool obsClientsConnected = false,
            bool mousePopupVisible = false,
            bool desktopOverlaysSuppressed = false)
        {
            bool mascotMouse = (cfg.Mascot.Enabled && cfg.Mascot.FollowMouseOnPad) ||
                               (cfg.Obs.Enabled && obsClientsConnected && cfg.Mascot.FollowMouseOnPad);
            if (desktopOverlaysSuppressed)
            {
                return mascotMouse;
            }

            return mousePopupVisible ||
                   cfg.Mouse.KeepHighlight ||
                   cfg.Mouse.KeepIndicator ||
                   mascotMouse ||
                   (_wheelDirection != 0 && (cfg.Mouse.ShowClicks || cfg.Mouse.ShowIndicator)) ||
                   (_pressedMouseButtons.Count > 0 && (
                       cfg.Mouse.ShowClicks ||
                       cfg.Mouse.ShowIndicator ||
                       (cfg.General.ShowKeycapStream && cfg.General.ShowMouseEvents)));
        }

        public static bool NeedsFullscreenOverlay(AppConfig cfg) =>
            cfg.General.ShowKeycapStream ||
            cfg.Mouse.ShowClicks ||
            cfg.Mouse.KeepHighlight ||
            cfg.Mouse.ShowIndicator ||
            cfg.Mouse.KeepIndicator;

        public void NotifyGamepadActivity()
        {
            SetInputMode(ActiveInputMode.Gamepad);
        }

        public void NotifyGamepadDisconnected()
        {
            List<string>? gpKeys = null;
            foreach (var k in _pressedKeysSet)
            {
                if (KeyMaps.IsGamepadKey(k))
                {
                    gpKeys ??= new List<string>(4);
                    gpKeys.Add(k);
                }
            }
            if (gpKeys != null)
            {
                long nowMs = Environment.TickCount64;
                for (int i = 0; i < gpKeys.Count; i++)
                {
                    OnKeyRelease(gpKeys[i], nowMs);
                }
            }
            SetInputMode(ActiveInputMode.Keyboard);
        }

        public static (bool ShowGameKeys, bool ShowGamepad) ComputeHudVisibility(
            AppConfig cfg,
            ActiveInputMode inputMode,
            bool hasConnectedGamepad,
            bool editMode,
            bool simulating)
        {
            bool gkEnabled = cfg.GameKeys.Enabled;
            bool gpEnabled = cfg.Gamepad.Enabled && cfg.Gamepad.ShowOverlay;
            bool gpAvailable = gpEnabled && (hasConnectedGamepad || simulating);

            if (editMode)
            {
                return (gkEnabled, gpEnabled);
            }

            // Never show the gamepad silhouette when no controller is connected
            if (!gpAvailable)
            {
                return (gkEnabled, false);
            }

            if (cfg.General.AutoSwitchInputMode)
            {
                return inputMode == ActiveInputMode.Gamepad
                    ? (false, true)
                    : (gkEnabled, !gkEnabled);
            }

            return (gkEnabled, true);
        }

        private void SetInputMode(ActiveInputMode mode)
        {
            if (CurrentInputMode == mode) return;
            CurrentInputMode = mode;
            InputModeChanged?.Invoke(mode);
        }

        public InputStateManager(AppConfig config)
        {
            _config = config;
            _mergeRepeats = config.Keycap.ShowPressCount;
        }

        public void OnKeyPress(string keyName, long nowMs, GamepadButton? gamepadButton = null)
        {
            if (!_pressedKeysSet.Add(keyName))
            {
                return;
            }
            _pressedKeysOrder.Add(keyName);

            bool isGamepad = gamepadButton.HasValue;
            if (!isGamepad)
            {
                SetInputMode(ActiveInputMode.Keyboard);
            }
            if (!isGamepad && !_config.General.ShowKeycapStream)
            {
                StateChanged?.Invoke();
                return;
            }

            if (!isGamepad && ShouldIgnoreKey(keyName))
            {
                StateChanged?.Invoke();
                return;
            }

            AddKeyToStream(keyName, nowMs, gamepadButton);
            StateChanged?.Invoke();
        }

        public void OnKeyRelease(string keyName, long nowMs)
        {
            if (!_pressedKeysSet.Remove(keyName))
            {
                return;
            }
            _pressedKeysOrder.Remove(keyName);

            if (_groups.Count > 0)
            {
                var last = _groups[^1];
                last.Keys.LastOrDefault(k => k.Name == keyName && !k.IsReleased)?.Release(nowMs);
            }
            StateChanged?.Invoke();
        }

        public void OnGamepadButton(GamepadButton button, bool pressed, long nowMs)
        {
            if (!_config.Gamepad.Enabled || !_config.Gamepad.ShowInKeycapStream)
            {
                return;
            }

            string keyName = KeyMaps.ToGamepadKeyName(button);
            if (pressed)
            {
                OnKeyPress(keyName, nowMs, button);
            }
            else
            {
                OnKeyRelease(keyName, nowMs);
            }
        }

        public void OnMouseMove(double x, double y, long nowMs)
        {
            _mouseX = x;
            _mouseY = y;

            if (_config.General.ShowMouseEvents && _hasDragStart && !_dragging && _activeDragButton.HasValue)
            {
                double dist = Math.Sqrt(Math.Pow(x - _dragStartX, 2) + Math.Pow(y - _dragStartY, 2));
                if (dist > _config.General.DragThreshold)
                {
                    _dragging = true;
                    string btnName = _activeDragButton.Value.ToString();

                    if (_config.General.ShowKeycapStream && !ShouldIgnoreKey("Drag") && !_pressedKeysSet.Contains("Drag"))
                    {
                        var group = _groups.LastOrDefault();
                        int idx = group?.Keys.FindLastIndex(k => k.Name == btnName && !k.IsReleased) ?? -1;
                        if (idx >= 0 && (!group!.Keys.Any(k => k.Name == "Drag") || !_config.Keycap.ShowPressCount))
                        {
                            _pressedKeysSet.Add("Drag");
                            _pressedKeysOrder.Add("Drag");
                            group.Keys[idx] = new KeyEventItem("Drag", nowMs);
                            StateChanged?.Invoke();
                        }
                        else
                        {
                            OnKeyPress("Drag", nowMs);
                        }
                    }
                }
            }

            MouseMoved?.Invoke();
        }

        public void OnMouseButtonPress(MouseButtonKind button, long nowMs)
        {
            if (button == MouseButtonKind.Other) return;
            SetInputMode(ActiveInputMode.Keyboard);
            _pressedMouseButtons.Add(button);
            if (!_dragging)
            {
                _dragStartX = _mouseX;
                _dragStartY = _mouseY;
                _hasDragStart = true;
                _activeDragButton = button;
            }

            if (_config.General.ShowMouseEvents)
            {
                OnKeyPress(button.ToString(), nowMs);
            }
            else
            {
                StateChanged?.Invoke();
            }
        }

        public void OnMouseButtonRelease(MouseButtonKind button, long nowMs)
        {
            if (button == MouseButtonKind.Other) return;
            _pressedMouseButtons.Remove(button);

            if (_activeDragButton == button)
            {
                _dragging = false;
                _hasDragStart = false;
                _activeDragButton = null;
                OnKeyRelease("Drag", nowMs);
            }
            if (_pressedKeysSet.Contains(button.ToString()))
                OnKeyRelease(button.ToString(), nowMs);
            else
                StateChanged?.Invoke();
        }

        public void OnMouseWheel(int deltaY, long nowMs)
        {
            int dir = Math.Sign(deltaY);
            if (dir == 0) return;

            string keyName = dir > 0 ? "ScrollUp" : "ScrollDown";
            string prevKeyName = _wheelDirection > 0 ? "ScrollUp" : "ScrollDown";

            if (_wheelDirection != 0 && _wheelDirection != dir && _pressedKeysSet.Contains(prevKeyName))
            {
                OnKeyRelease(prevKeyName, nowMs);
            }

            _wheelDirection = dir;
            _lastScrollMs = nowMs;

            if (_config.General.ShowMouseEvents && !_pressedKeysSet.Contains(keyName))
            {
                OnKeyPress(keyName, nowMs);
            }
            else
            {
                StateChanged?.Invoke();
            }
        }

        public bool ReconcileMouseButtons(Func<MouseButtonKind, bool> isPhysicallyDown, long nowMs)
        {
            bool changed = false;
            if (_pressedMouseButtons.Count > 0)
            {
                List<MouseButtonKind>? stale = null;
                foreach (var btn in _pressedMouseButtons)
                {
                    if (!isPhysicallyDown(btn))
                    {
                        stale ??= new List<MouseButtonKind>(2);
                        stale.Add(btn);
                    }
                }
                if (stale != null)
                {
                    foreach (var btn in stale)
                    {
                        OnMouseButtonRelease(btn, nowMs);
                    }
                    changed = true;
                }
            }

            List<string>? orphanedMouseKeys = null;
            foreach (var k in _pressedKeysSet)
            {
                if (!KeyMaps.IsMouseKey(k) || k == "ScrollUp" || k == "ScrollDown") continue;
                bool orphaned = k == "Drag"
                    ? _pressedMouseButtons.Count == 0
                    : !Enum.TryParse<MouseButtonKind>(k, out var kind) || !_pressedMouseButtons.Contains(kind);
                if (orphaned)
                {
                    orphanedMouseKeys ??= new List<string>(2);
                    orphanedMouseKeys.Add(k);
                }
            }
            if (orphanedMouseKeys != null)
            {
                foreach (var k in orphanedMouseKeys)
                {
                    OnKeyRelease(k, nowMs);
                }
                changed = true;
            }

            return changed;
        }

        public List<string>? ReconcileKeyboardKeys(Func<string, bool> isPhysicallyDown, long nowMs)
        {
            List<string>? stale = null;
            foreach (var k in _pressedKeysSet)
            {
                if (KeyMaps.IsMouseKey(k) || KeyMaps.IsGamepadKey(k)) continue;
                if (!isPhysicallyDown(k))
                {
                    stale ??= new List<string>(4);
                    stale.Add(k);
                }
            }
            if (stale == null) return null;
            for (int i = 0; i < stale.Count; i++)
            {
                OnKeyRelease(stale[i], nowMs);
            }
            return stale;
        }

        public List<string>? ReleaseKeyboardKeys(long nowMs)
        {
            List<string>? keys = null;
            foreach (var k in _pressedKeysSet)
            {
                if (KeyMaps.IsMouseKey(k) || KeyMaps.IsGamepadKey(k)) continue;
                keys ??= new List<string>(4);
                keys.Add(k);
            }
            if (keys == null) return null;
            for (int i = 0; i < keys.Count; i++)
            {
                OnKeyRelease(keys[i], nowMs);
            }
            return keys;
        }

        public void ReleaseAllKeys(long nowMs)
        {
            var copy = _pressedKeysOrder.ToList();
            foreach (var k in copy)
            {
                OnKeyRelease(k, nowMs);
            }
            _pressedMouseButtons.Clear();
            _dragging = _hasDragStart = false;
            _activeDragButton = null;
            _wheelDirection = 0;
            StateChanged?.Invoke();
        }

        public bool Tick(long nowMs)
        {
            bool changed = false;

            // Expire scroll indicator after 300ms
            if (_wheelDirection != 0 && nowMs - _lastScrollMs > ScrollLingerMs)
            {
                _wheelDirection = 0;
                if (_pressedKeysSet.Contains("ScrollUp")) OnKeyRelease("ScrollUp", nowMs);
                if (_pressedKeysSet.Contains("ScrollDown")) OnKeyRelease("ScrollDown", nowMs);
                changed = true;
            }

            // Clear orphaned drag state when no mouse buttons remain pressed
            if (_pressedMouseButtons.Count == 0 && (_dragging || _hasDragStart || _activeDragButton.HasValue || _pressedKeysSet.Contains("Drag")))
            {
                _dragging = _hasDragStart = false;
                _activeDragButton = null;
                if (_pressedKeysSet.Contains("Drag")) OnKeyRelease("Drag", nowMs);
                changed = true;
            }

            int lingerMs = _config.General.LingerDurationMs;
            for (int i = _groups.Count - 1; i >= 0; i--)
            {
                var group = _groups[i];
                int before = group.Keys.Count;
                group.Keys.RemoveAll(item =>
                {
                    if (!group.ArchivedAtMs.HasValue && !item.IsReleased && _pressedKeysSet.Contains(item.Name))
                    {
                        return false;
                    }
                    long lastActivity = Math.Max(item.LastPressedAtMs, group.ArchivedAtMs ?? 0);
                    return nowMs - lastActivity >= lingerMs;
                });

                if (group.Keys.Count != before)
                {
                    changed = true;
                }
                if (group.Keys.Count == 0)
                {
                    _groups.RemoveAt(i);
                    changed = true;
                }
            }

            if (changed)
            {
                StateChanged?.Invoke();
            }
            return changed;
        }

        private bool ShouldIgnoreKey(string keyName)
        {
            return _config.General.Filter.ToLowerInvariant() switch
            {
                "modifiers" => !_pressedKeysOrder.Any(KeyMaps.IsModifier),
                "gaming" => !GamingAllowedKeys.Contains(keyName),
                "custom" => !_config.General.AllowedKeys.Contains(keyName),
                _ => false
            };
        }

        public void RefreshStreamFilter(AppConfig config)
        {
            _config = config;
            if (_mergeRepeats != config.Keycap.ShowPressCount)
            {
                _mergeRepeats = config.Keycap.ShowPressCount;
                // Start a fresh sequence while keeping any physically held chord prefix.
                foreach (var group in _groups)
                {
                    group.Keys.RemoveAll(k => group.ArchivedAtMs.HasValue || k.IsReleased);
                    foreach (var item in group.Keys) item.PressedCount = 1;
                }
            }
            string filter = _config.General.Filter.ToLowerInvariant();
            foreach (var group in _groups)
            {
                group.Keys.RemoveAll(item => item.GamepadButton.HasValue
                    ? !_config.Gamepad.Enabled || !_config.Gamepad.ShowInKeycapStream
                    : !_config.General.ShowKeycapStream ||
                      (!_config.General.ShowMouseEvents && KeyMaps.IsMouseKey(item.Name)) ||
                      (filter is "custom" or "gaming" && ShouldIgnoreKey(item.Name)));
            }
            _groups.RemoveAll(group => group.Keys.Count == 0);
            if (!_config.Gamepad.Enabled || !_config.Gamepad.ShowInKeycapStream)
            {
                _pressedKeysOrder.RemoveAll(KeyMaps.IsGamepadKey);
                _pressedKeysSet.RemoveWhere(KeyMaps.IsGamepadKey);
            }
        }

        private void AddKeyToStream(string keyName, long nowMs, GamepadButton? gamepadButton)
        {
            bool showHistory = _config.General.ShowEventHistory;
            int lastIdx = _groups.Count - 1;
            var existing = lastIdx >= 0 ? _groups[lastIdx].Keys.LastOrDefault(k => k.Name == keyName) : null;

            if (existing != null)
            {
                if (!_config.Keycap.ShowPressCount)
                {
                    _groups[lastIdx].Keys.Add(new KeyEventItem(keyName, nowMs, gamepadButton));
                }
                else if (showHistory && _groups[lastIdx].Keys.Count > 1)
                {
                    _groups[lastIdx].ArchivedAtMs = nowMs;
                    var cloneKeys = _groups[lastIdx].Keys
                        .Where(k => _pressedKeysSet.Contains(k.Name))
                        .Select(k => new KeyEventItem(k.Name, nowMs, k.GamepadButton))
                        .ToList();
                    _groups.Add(new KeyGroup { Id = _nextGroupId++, CreatedAtMs = nowMs, Keys = cloneKeys });
                }
                else
                {
                    existing.Press(nowMs);
                }
            }
            else
            {
                var item = new KeyEventItem(keyName, nowMs, gamepadButton);
                if (lastIdx < 0 || !_groups[lastIdx].Keys.Any(k => !k.IsReleased && _pressedKeysSet.Contains(k.Name)))
                {
                    if (showHistory)
                    {
                        if (lastIdx >= 0) _groups[lastIdx].ArchivedAtMs = nowMs;
                        _groups.Add(new KeyGroup { Id = _nextGroupId++, CreatedAtMs = nowMs, Keys = new List<KeyEventItem> { item } });
                    }
                    else
                    {
                        _groups.Clear();
                        _groups.Add(new KeyGroup { Id = _nextGroupId++, CreatedAtMs = nowMs, Keys = new List<KeyEventItem> { item } });
                    }
                }
                else
                {
                    if (showHistory && _groups[lastIdx].Keys.Any(k => k.IsReleased || !_pressedKeysSet.Contains(k.Name)))
                    {
                        _groups[lastIdx].ArchivedAtMs = nowMs;
                        var heldKeys = _groups[lastIdx].Keys.Where(k => !k.IsReleased && _pressedKeysSet.Contains(k.Name))
                            .Select(k => new KeyEventItem(k.Name, nowMs, k.GamepadButton)).ToList();
                        heldKeys.Add(item);
                        _groups.Add(new KeyGroup { Id = _nextGroupId++, CreatedAtMs = nowMs, Keys = heldKeys });
                    }
                    else
                    {
                        _groups[lastIdx].Keys.Add(item);
                    }
                }
            }

            if (showHistory && _groups.Count > _config.General.MaxHistory)
            {
                int removeCount = _groups.Count - _config.General.MaxHistory;
                _groups.RemoveRange(0, removeCount);
            }
        }
    }
}
