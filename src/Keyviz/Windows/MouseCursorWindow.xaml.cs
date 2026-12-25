using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Keyviz.Models;
using Keyviz.Native;
using Keyviz.Services;

namespace Keyviz.Windows
{
    public partial class MouseCursorWindow : Window
    {
        private readonly OverlayTopmostKeeper _topmostKeeper;
        private readonly DispatcherTimer _hideTimer;
        private AppConfig _config = new AppConfig();
        private IntPtr _hwnd;
        private bool _isShown;
        private int _boxDip = 240;

        public bool IsPopupVisible => _isShown;
        public event Action<bool>? PopupVisibilityChanged;

        public MouseCursorWindow(OverlayTopmostKeeper topmostKeeper)
        {
            InitializeComponent();
            _topmostKeeper = topmostKeeper;
            _hideTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(240)
            };
            _hideTimer.Tick += (_, _) =>
            {
                _hideTimer.Stop();
                HideNative();
            };

            SourceInitialized += OnSourceInitialized;
            Closed += (_, _) =>
            {
                _hideTimer.Stop();
                _topmostKeeper.RemoveWindow(_hwnd);
            };
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            long exStyle = Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE);
            exStyle |= Win32Native.WS_EX_LAYERED | Win32Native.WS_EX_TRANSPARENT | Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_NOACTIVATE;
            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, exStyle);
            // NEVER set WDA_EXCLUDEFROMCAPTURE so Sunshine captures us cleanly
            _topmostKeeper.AddWindow(_hwnd);
            ApplyConfig(_config);
        }

        public void ApplyConfig(AppConfig cfg)
        {
            _config = cfg;
            var ms = cfg.Mouse;
            bool enabled = ms.ShowClicks || ms.KeepHighlight || ms.ShowIndicator || ms.KeepIndicator;
            if (!enabled)
            {
                _hideTimer.Stop();
                MouseOverlay.ApplyConfig(cfg);
                HideNative();
                return;
            }

            int box = Math.Max(
                ms.ClickSize + 24,
                (ms.IndicatorSize + Math.Max(Math.Abs(ms.IndicatorOffsetX), Math.Abs(ms.IndicatorOffsetY))) * 2 + 24);
            _boxDip = Math.Clamp(box, 120, 460);

            Width = _boxDip;
            Height = _boxDip;
            MouseOverlay.ApplyConfig(cfg);
            MouseOverlay.UpdatePosition(_boxDip * 0.5, _boxDip * 0.5);

            if (ms.KeepHighlight || ms.KeepIndicator)
            {
                if (Win32Native.GetCursorPos(out var pt))
                {
                    UpdateCursorPosition(pt.x, pt.y);
                }
                ShowNative();
            }
            else
            {
                HideNative();
            }
        }

        public void UpdateCursorPosition(int screenPxX, int screenPxY)
        {
            if (_hwnd == IntPtr.Zero || !_isShown) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            int physW = (int)Math.Round(_boxDip * sx);
            int physH = (int)Math.Round(_boxDip * sy);

            Win32Native.SetWindowPos(
                _hwnd,
                Win32Native.HWND_TOPMOST,
                screenPxX - physW / 2,
                screenPxY - physH / 2,
                0, 0,
                Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
        }

        public void UpdateButtons(bool left, bool right, bool middle, bool back, bool forward, int wheelDir, bool listening)
        {
            var ms = _config.Mouse;
            bool enabled = listening && (ms.ShowClicks || ms.KeepHighlight || ms.ShowIndicator || ms.KeepIndicator);
            if (!enabled)
            {
                _hideTimer.Stop();
                HideNative();
                return;
            }

            bool anyPressed = left || right || middle || back || forward;
            bool stayVisible = anyPressed || wheelDir != 0 || ms.KeepHighlight || ms.KeepIndicator;

            if (stayVisible)
            {
                _hideTimer.Stop();
                ShowNative();
                if (Win32Native.GetCursorPos(out var pt))
                {
                    UpdateCursorPosition(pt.x, pt.y);
                }
                MouseOverlay.UpdateButtons(left, right, middle, back, forward, wheelDir);
            }
            else if (_isShown)
            {
                MouseOverlay.UpdateButtons(false, false, false, false, false, 0);
                _hideTimer.Stop();
                _hideTimer.Start();
            }
        }

        private void ShowNative()
        {
            if (_hwnd == IntPtr.Zero || _isShown) return;
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
            _isShown = true;
            _topmostKeeper.NotifyVisibilityChanged();
            PopupVisibilityChanged?.Invoke(true);
        }

        public void HideNative()
        {
            if (_hwnd == IntPtr.Zero) return;
            bool wasShown = _isShown;
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
            _isShown = false;
            if (wasShown)
            {
                _topmostKeeper.NotifyVisibilityChanged();
                PopupVisibilityChanged?.Invoke(false);
            }
        }
    }
}
