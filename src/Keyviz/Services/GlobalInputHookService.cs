using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Keyviz.Models;
using Keyviz.Native;

namespace Keyviz.Services
{
    public sealed class GlobalInputHookService : IDisposable
    {
        private IntPtr _keyboardHook;
        private IntPtr _mouseHook;

        // Keep delegates rooted to prevent GC collection while Win32 hooks are active
        private Win32Native.LowLevelHookProc? _keyboardProc;
        private Win32Native.LowLevelHookProc? _mouseProc;

        private readonly HashSet<string> _physicalPressedKeys = new HashSet<string>(StringComparer.Ordinal);
        private long _lastKeyboardActivityMs;
        private bool _listening = true;
        private bool _toggleShortcutActive;
        private bool _editShortcutActive;
        private bool _settingsShortcutActive;

        public IReadOnlyList<string> ToggleShortcut { get; set; } = new[] { "ShiftLeft", "F10" };
        public IReadOnlyList<string> EditPositionShortcut { get; set; } = new[] { "ShiftLeft", "F9" };
        public IReadOnlyList<string> OpenSettingsShortcut { get; set; } = new[] { "ShiftLeft", "F8" };

        public bool IsListening
        {
            get => _listening;
            set => _listening = value;
        }

        public bool TrackMouseMove { get; set; } = false;
        public bool IsKeyboardHookActive => _keyboardHook != IntPtr.Zero;
        public bool IsMouseHookActive => _mouseHook != IntPtr.Zero;
        public long LastKeyboardActivityMs => _lastKeyboardActivityMs;
        public bool HasPressedKeys => _physicalPressedKeys.Count > 0;

        public event Action<KeyInputEvent>? KeyEvent;
        public event Action<MouseButtonInputEvent>? MouseButtonEvent;
        public event Action<MouseMoveInputEvent>? MouseMoveEvent;
        public event Action<MouseWheelInputEvent>? MouseWheelEvent;
        public event Action? ToggleShortcutPressed;
        public event Action? EditPositionShortcutPressed;
        public event Action? OpenSettingsShortcutPressed;

        public void Start()
        {
            if (_keyboardHook != IntPtr.Zero || _mouseHook != IntPtr.Zero) return;

            _keyboardProc = KeyboardHookCallback;
            _mouseProc = MouseHookCallback;

            var hMod = Win32Native.GetModuleHandle(null);
            _keyboardHook = Win32Native.SetWindowsHookEx(Win32Native.WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
            int kbErr = _keyboardHook == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
            if (_keyboardHook == IntPtr.Zero)
            {
                _keyboardHook = Win32Native.SetWindowsHookEx(Win32Native.WH_KEYBOARD_LL, _keyboardProc, IntPtr.Zero, 0);
                kbErr = _keyboardHook == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
            }

            _mouseHook = Win32Native.SetWindowsHookEx(Win32Native.WH_MOUSE_LL, _mouseProc, hMod, 0);
            int msErr = _mouseHook == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
            if (_mouseHook == IntPtr.Zero)
            {
                _mouseHook = Win32Native.SetWindowsHookEx(Win32Native.WH_MOUSE_LL, _mouseProc, IntPtr.Zero, 0);
                msErr = _mouseHook == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
            }

            DiagLog.Write($"Hooks installed: Keyboard={_keyboardHook != IntPtr.Zero} (err={kbErr}) Mouse={_mouseHook != IntPtr.Zero} (err={msErr})");
        }

        public void Stop()
        {
            if (_keyboardHook != IntPtr.Zero)
            {
                Win32Native.UnhookWindowsHookEx(_keyboardHook);
                _keyboardHook = IntPtr.Zero;
            }
            if (_mouseHook != IntPtr.Zero)
            {
                Win32Native.UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
            _keyboardProc = null;
            _mouseProc = null;
            _physicalPressedKeys.Clear();
            _toggleShortcutActive = false;
            _editShortcutActive = false;
            _settingsShortcutActive = false;
            _lastKeyboardActivityMs = 0;
        }

        private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    bool isDown = msg == Win32Native.WM_KEYDOWN || msg == Win32Native.WM_SYSKEYDOWN;
                    bool isUp = msg == Win32Native.WM_KEYUP || msg == Win32Native.WM_SYSKEYUP;

                    if (isDown || isUp)
                    {
                        var kb = Marshal.PtrToStructure<Win32Native.KBDLLHOOKSTRUCT>(lParam);
                        bool isExtended = (kb.flags & Win32Native.LLKHF_EXTENDED) != 0;
                        var keyName = KeyMaps.VirtualKeyToName(kb.vkCode, isExtended);

                        if (keyName != null)
                        {
                            _lastKeyboardActivityMs = Environment.TickCount64;
                            if (isDown)
                            {
                                // Suppress OS key repeat
                                if (_physicalPressedKeys.Add(keyName))
                                {
                                    bool triggeredToggle = CheckShortcut(ToggleShortcut, ref _toggleShortcutActive);
                                    bool triggeredEdit = CheckShortcut(EditPositionShortcut, ref _editShortcutActive);
                                    bool triggeredSettings = CheckShortcut(OpenSettingsShortcut, ref _settingsShortcutActive);

                                    if (triggeredToggle)
                                    {
                                        ToggleShortcutPressed?.Invoke();
                                    }
                                    else if (triggeredEdit)
                                    {
                                        EditPositionShortcutPressed?.Invoke();
                                    }
                                    else if (triggeredSettings)
                                    {
                                        OpenSettingsShortcutPressed?.Invoke();
                                    }
                                    else if (_listening)
                                    {
                                        KeyEvent?.Invoke(new KeyInputEvent { Pressed = true, Name = keyName });
                                    }
                                }
                            }
                            else
                            {
                                _physicalPressedKeys.Remove(keyName);
                                RefreshShortcutStates();

                                if (_listening)
                                {
                                    KeyEvent?.Invoke(new KeyInputEvent { Pressed = false, Name = keyName });
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Never allow exceptions to escape a Win32 hook callback
                }
            }

            return Win32Native.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _listening)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    if (msg == Win32Native.WM_MOUSEMOVE && !TrackMouseMove)
                    {
                        return Win32Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                    }

                    var ms = Marshal.PtrToStructure<Win32Native.MSLLHOOKSTRUCT>(lParam);

                    switch (msg)
                    {
                        case Win32Native.WM_MOUSEMOVE:
                            MouseMoveEvent?.Invoke(new MouseMoveInputEvent { X = ms.pt.x, Y = ms.pt.y });
                            break;
                        case Win32Native.WM_LBUTTONDOWN:
                            MouseButtonEvent?.Invoke(new MouseButtonInputEvent { Pressed = true, Button = MouseButtonKind.Left });
                            break;
                        case Win32Native.WM_LBUTTONUP:
                            MouseButtonEvent?.Invoke(new MouseButtonInputEvent { Pressed = false, Button = MouseButtonKind.Left });
                            break;
                        case Win32Native.WM_RBUTTONDOWN:
                            MouseButtonEvent?.Invoke(new MouseButtonInputEvent { Pressed = true, Button = MouseButtonKind.Right });
                            break;
                        case Win32Native.WM_RBUTTONUP:
                            MouseButtonEvent?.Invoke(new MouseButtonInputEvent { Pressed = false, Button = MouseButtonKind.Right });
                            break;
                        case Win32Native.WM_MBUTTONDOWN:
                            MouseButtonEvent?.Invoke(new MouseButtonInputEvent { Pressed = true, Button = MouseButtonKind.Middle });
                            break;
                        case Win32Native.WM_MBUTTONUP:
                            MouseButtonEvent?.Invoke(new MouseButtonInputEvent { Pressed = false, Button = MouseButtonKind.Middle });
                            break;
                        case Win32Native.WM_XBUTTONDOWN:
                        {
                            ushort xbtn = (ushort)((ms.mouseData >> 16) & 0xFFFF);
                            var kind = xbtn == 1 ? MouseButtonKind.Back : xbtn == 2 ? MouseButtonKind.Forward : MouseButtonKind.Other;
                            MouseButtonEvent?.Invoke(new MouseButtonInputEvent { Pressed = true, Button = kind });
                            break;
                        }
                        case Win32Native.WM_XBUTTONUP:
                        {
                            ushort xbtn = (ushort)((ms.mouseData >> 16) & 0xFFFF);
                            var kind = xbtn == 1 ? MouseButtonKind.Back : xbtn == 2 ? MouseButtonKind.Forward : MouseButtonKind.Other;
                            MouseButtonEvent?.Invoke(new MouseButtonInputEvent { Pressed = false, Button = kind });
                            break;
                        }
                        case Win32Native.WM_MOUSEWHEEL:
                        {
                            short delta = (short)((ms.mouseData >> 16) & 0xFFFF);
                            MouseWheelEvent?.Invoke(new MouseWheelInputEvent { DeltaX = 0, DeltaY = delta });
                            break;
                        }
                        case Win32Native.WM_MOUSEHWHEEL:
                        {
                            short delta = (short)((ms.mouseData >> 16) & 0xFFFF);
                            MouseWheelEvent?.Invoke(new MouseWheelInputEvent { DeltaX = delta, DeltaY = 0 });
                            break;
                        }
                    }
                }
                catch
                {
                    // Never allow exceptions to escape a Win32 hook callback
                }
            }

            return Win32Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private bool CheckShortcut(IReadOnlyList<string> shortcut, ref bool wasActive)
        {
            if (shortcut == null || shortcut.Count == 0) return false;
            bool held = IsShortcutHeld(shortcut);
            if (held && !wasActive && _physicalPressedKeys.Count == shortcut.Count)
            {
                wasActive = true;
                return true;
            }
            if (!held)
            {
                wasActive = false;
            }
            return false;
        }

        private void RefreshShortcutStates()
        {
            _toggleShortcutActive = IsShortcutHeld(ToggleShortcut);
            _editShortcutActive = IsShortcutHeld(EditPositionShortcut);
            _settingsShortcutActive = IsShortcutHeld(OpenSettingsShortcut);
        }

        public bool ReconcilePressedKeys(Func<string, bool> isPhysicallyDown)
        {
            if (_physicalPressedKeys.Count == 0) return false;
            List<string>? stale = null;
            foreach (var key in _physicalPressedKeys)
            {
                if (!isPhysicallyDown(key))
                {
                    stale ??= new List<string>(4);
                    stale.Add(key);
                }
            }
            if (stale == null) return false;
            for (int i = 0; i < stale.Count; i++)
            {
                _physicalPressedKeys.Remove(stale[i]);
            }
            RefreshShortcutStates();
            return true;
        }

        public void ReleaseKeys(IEnumerable<string> keyNames)
        {
            bool removed = false;
            foreach (var key in keyNames)
            {
                if (_physicalPressedKeys.Remove(key))
                {
                    removed = true;
                }
            }
            if (removed)
            {
                RefreshShortcutStates();
            }
        }

        public void ClearPressedKeys()
        {
            _physicalPressedKeys.Clear();
            _toggleShortcutActive = false;
            _editShortcutActive = false;
            _settingsShortcutActive = false;
        }

        private bool IsShortcutHeld(IReadOnlyList<string> shortcut)
        {
            if (shortcut == null || shortcut.Count == 0) return false;
            for (int i = 0; i < shortcut.Count; i++)
            {
                var target = shortcut[i];
                if (target == "ShiftLeft" || target == "ShiftRight")
                {
                    if (!_physicalPressedKeys.Contains("ShiftLeft") && !_physicalPressedKeys.Contains("ShiftRight"))
                        return false;
                }
                else if (target == "ControlLeft" || target == "ControlRight")
                {
                    if (!_physicalPressedKeys.Contains("ControlLeft") && !_physicalPressedKeys.Contains("ControlRight"))
                        return false;
                }
                else if (target == "Alt" || target == "AltGr")
                {
                    if (!_physicalPressedKeys.Contains("Alt") && !_physicalPressedKeys.Contains("AltGr"))
                        return false;
                }
                else if (!_physicalPressedKeys.Contains(target))
                {
                    return false;
                }
            }
            return true;
        }

        public void Dispose() => Stop();
    }
}
