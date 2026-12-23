using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Keyviz.Native;

namespace Keyviz.Services
{
    public sealed class GameDetectorService : IDisposable
    {
        private static readonly HashSet<string> NonGameExclusions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "progman", "workerw", "shellexperiencehost", "searchhost",
            "startmenuexperiencehost", "applicationframehost", "lockapp", "keyviz", "dwm",
            "chrome", "msedge", "firefox", "brave", "opera", "vivaldi",
            "code", "devenv", "idea64", "rider64", "obs64",
            "vlc", "potplayermini64", "mpv",
            "powerpnt", "winword", "excel", "mstsc", "notepad",
            "windowsterminal", "wt", "powershell", "cmd"
        };

        private DispatcherTimer? _timer;
        private IntPtr _fgHookHandle;
        private Win32Native.WinEventDelegate? _fgDelegate;
        private bool _enabled;
        private string _whitelistCsv = string.Empty;
        private uint _cachedPid;
        private string _cachedProcessName = string.Empty;

        public bool IsInGame { get; private set; }
        public string ActiveGameProcess { get; private set; } = string.Empty;

        public event Action<bool, string>? InGameStateChanged;

        public static bool EvaluateIsInGame(
            string? foregroundProcessName,
            bool isD3dFullscreen,
            bool coversFullMonitor,
            string? customWhitelistCsv)
        {
            string proc = NormalizeProcessName(foregroundProcessName);
            if (string.IsNullOrEmpty(proc)) return false;

            if (!string.IsNullOrWhiteSpace(customWhitelistCsv))
            {
                var parts = customWhitelistCsv.Split(new[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string entry = NormalizeProcessName(parts[i]);
                    if (!string.IsNullOrEmpty(entry) && string.Equals(proc, entry, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            if (NonGameExclusions.Contains(proc))
            {
                return false;
            }

            return isD3dFullscreen || coversFullMonitor;
        }

        private static string NormalizeProcessName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            string s = name.Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 4);
            }
            return s.Trim();
        }

        public void Configure(bool enabled, string? whitelistCsv)
        {
            _enabled = enabled;
            _whitelistCsv = whitelistCsv ?? string.Empty;

            if (!enabled)
            {
                StopMonitoring();
                if (IsInGame)
                {
                    IsInGame = false;
                    ActiveGameProcess = string.Empty;
                    DiagLog.Write("GameDetector disabled; restoring desktop overlays");
                    InGameStateChanged?.Invoke(false, string.Empty);
                }
                return;
            }

            StartMonitoring();
            CheckNow();
        }

        private void StartMonitoring()
        {
            if (_fgHookHandle == IntPtr.Zero)
            {
                _fgDelegate = OnForegroundChanged;
                _fgHookHandle = Win32Native.SetWinEventHook(
                    Win32Native.EVENT_SYSTEM_FOREGROUND,
                    Win32Native.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _fgDelegate,
                    0,
                    0,
                    Win32Native.WINEVENT_OUTOFCONTEXT);
            }

            if (_timer == null)
            {
                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher != null)
                {
                    _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(1200), DispatcherPriority.Background, (_, _) => CheckNow(), dispatcher);
                    _timer.Start();
                }
            }
        }

        private void StopMonitoring()
        {
            if (_timer != null)
            {
                _timer.Stop();
                _timer = null;
            }
            if (_fgHookHandle != IntPtr.Zero)
            {
                Win32Native.UnhookWinEvent(_fgHookHandle);
                _fgHookHandle = IntPtr.Zero;
            }
            _fgDelegate = null;
        }

        private void OnForegroundChanged(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (!_enabled) return;
            CheckNow();
        }

        public void CheckNow()
        {
            if (!_enabled) return;

            bool nextInGame = false;
            string procName = string.Empty;

            try
            {
                IntPtr hwnd = Win32Native.GetForegroundWindow();
                if (hwnd != IntPtr.Zero)
                {
                    Win32Native.GetWindowThreadProcessId(hwnd, out uint pid);
                    procName = GetProcessNameCached(pid);

                    bool isD3d = false;
                    try
                    {
                        if (Win32Native.SHQueryUserNotificationState(out int state) == 0)
                        {
                            isD3d = state == Win32Native.QUNS_RUNNING_D3D_FULL_SCREEN;
                        }
                    }
                    catch { }

                    bool coversFull = false;
                    if (Win32Native.GetWindowRect(hwnd, out var rect))
                    {
                        int w = rect.Right - rect.Left;
                        int h = rect.Bottom - rect.Top;
                        if (w > 200 && h > 200)
                        {
                            var bounds = Forms.Screen.FromRectangle(new Drawing.Rectangle(rect.Left, rect.Top, w, h)).Bounds;
                            coversFull = w >= bounds.Width - 4 && h >= bounds.Height - 4;
                        }
                    }

                    nextInGame = EvaluateIsInGame(procName, isD3d, coversFull, _whitelistCsv);
                }
            }
            catch (Exception ex)
            {
                DiagLog.Write($"GameDetector.CheckNow warning: {ex.Message}");
            }

            if (nextInGame != IsInGame || (nextInGame && !string.Equals(procName, ActiveGameProcess, StringComparison.OrdinalIgnoreCase)))
            {
                bool stateChanged = nextInGame != IsInGame;
                IsInGame = nextInGame;
                ActiveGameProcess = nextInGame ? procName : string.Empty;
                if (stateChanged)
                {
                    DiagLog.Write(nextInGame
                        ? $"GameDetector: entered game ({ActiveGameProcess}); hiding desktop indicator/keycaps"
                        : "GameDetector: exited game; restoring desktop indicator/keycaps");
                    InGameStateChanged?.Invoke(IsInGame, ActiveGameProcess);
                }
            }
        }

        private string GetProcessNameCached(uint pid)
        {
            if (pid == 0) return string.Empty;
            if (pid == _cachedPid && !string.IsNullOrEmpty(_cachedProcessName))
            {
                return _cachedProcessName;
            }
            try
            {
                using var proc = Process.GetProcessById((int)pid);
                _cachedPid = pid;
                _cachedProcessName = proc.ProcessName ?? string.Empty;
                return _cachedProcessName;
            }
            catch
            {
                _cachedPid = pid;
                _cachedProcessName = string.Empty;
                return string.Empty;
            }
        }

        public void Dispose() => StopMonitoring();
    }
}
