using System;
using System.Collections.Generic;
using System.Windows.Threading;
using Keyviz.Native;

namespace Keyviz.Services
{
    public sealed class OverlayTopmostKeeper : IDisposable
    {
        private readonly List<IntPtr> _windows = new List<IntPtr>();
        private IntPtr _fgHookHandle;
        private IntPtr _moveSizeHookHandle;
        private IntPtr _minimizeHookHandle;
        private DispatcherTimer? _reinforceTimer;
        // Keep delegate rooted for the entire lifetime of the WinEventHooks
        private Win32Native.WinEventDelegate? _winEventDelegate;

        public event Action<IntPtr>? ForegroundWindowChanged;

        public void Start(IntPtr overlayHwnd)
        {
            AddWindow(overlayHwnd);
            EnsureHooksInstalled();
            RaiseOverlay();
            NotifyVisibilityChanged();
        }

        public void AddWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            if (!_windows.Contains(hwnd))
            {
                _windows.Add(hwnd);
            }
            EnsureHooksInstalled();
            RaiseWindow(hwnd);
            NotifyVisibilityChanged();
        }

        public void RemoveWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            _windows.Remove(hwnd);
            NotifyVisibilityChanged();
        }

        private void EnsureHooksInstalled()
        {
            _winEventDelegate ??= OnWindowEvent;
            if (_fgHookHandle == IntPtr.Zero)
            {
                _fgHookHandle = Win32Native.SetWinEventHook(
                    Win32Native.EVENT_SYSTEM_FOREGROUND,
                    Win32Native.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    Win32Native.WINEVENT_OUTOFCONTEXT);
            }
            if (_moveSizeHookHandle == IntPtr.Zero)
            {
                _moveSizeHookHandle = Win32Native.SetWinEventHook(
                    Win32Native.EVENT_SYSTEM_MOVESIZEEND,
                    Win32Native.EVENT_SYSTEM_MOVESIZEEND,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    Win32Native.WINEVENT_OUTOFCONTEXT);
            }
            if (_minimizeHookHandle == IntPtr.Zero)
            {
                _minimizeHookHandle = Win32Native.SetWinEventHook(
                    Win32Native.EVENT_SYSTEM_MINIMIZEEND,
                    Win32Native.EVENT_SYSTEM_MINIMIZEEND,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    Win32Native.WINEVENT_OUTOFCONTEXT);
            }
        }

        public void NotifyVisibilityChanged()
        {
            bool anyVisible = false;
            for (int i = 0; i < _windows.Count; i++)
            {
                var hwnd = _windows[i];
                if (hwnd != IntPtr.Zero && Win32Native.IsWindowVisible(hwnd))
                {
                    anyVisible = true;
                    break;
                }
            }

            if (anyVisible)
            {
                EnsureTimerStarted();
            }
            else if (_reinforceTimer != null)
            {
                _reinforceTimer.Stop();
                _reinforceTimer = null;
            }
        }

        private void EnsureTimerStarted()
        {
            if (_reinforceTimer != null) return;
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null) return;
            _reinforceTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(1500), DispatcherPriority.Background, (_, _) => RaiseVisibleWindows(), dispatcher);
            _reinforceTimer.Start();
        }

        public void RaiseOverlay()
        {
            for (int i = 0; i < _windows.Count; i++)
            {
                RaiseWindow(_windows[i]);
            }
        }

        private void RaiseVisibleWindows()
        {
            int visibleCount = 0;
            for (int i = 0; i < _windows.Count; i++)
            {
                var hwnd = _windows[i];
                if (hwnd != IntPtr.Zero && Win32Native.IsWindowVisible(hwnd))
                {
                    visibleCount++;
                    RaiseWindow(hwnd);
                }
            }
            if (visibleCount == 0 && _reinforceTimer != null)
            {
                _reinforceTimer.Stop();
                _reinforceTimer = null;
            }
        }

        private static void RaiseWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            Win32Native.SetWindowPos(
                hwnd,
                Win32Native.HWND_TOPMOST,
                0, 0, 0, 0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
        }

        private void OnWindowEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (eventType == Win32Native.EVENT_SYSTEM_FOREGROUND)
            {
                ForegroundWindowChanged?.Invoke(hwnd);
            }
            if (_windows.Count == 0 || _windows.Contains(hwnd)) return;
            RaiseVisibleWindows();
        }

        public void Stop()
        {
            if (_reinforceTimer != null)
            {
                _reinforceTimer.Stop();
                _reinforceTimer = null;
            }
            if (_fgHookHandle != IntPtr.Zero)
            {
                Win32Native.UnhookWinEvent(_fgHookHandle);
                _fgHookHandle = IntPtr.Zero;
            }
            if (_moveSizeHookHandle != IntPtr.Zero)
            {
                Win32Native.UnhookWinEvent(_moveSizeHookHandle);
                _moveSizeHookHandle = IntPtr.Zero;
            }
            if (_minimizeHookHandle != IntPtr.Zero)
            {
                Win32Native.UnhookWinEvent(_minimizeHookHandle);
                _minimizeHookHandle = IntPtr.Zero;
            }
            _winEventDelegate = null;
            _windows.Clear();
        }

        public void Dispose() => Stop();
    }
}
