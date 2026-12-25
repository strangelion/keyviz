using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Keyviz.Helpers;
using Keyviz.Native;
using Keyviz.Services;

namespace Keyviz.Windows
{
    public partial class HudPanelWindow : Window
    {
        private readonly OverlayTopmostKeeper _topmostKeeper;
        private IntPtr _hwnd;
        private bool _isShown;
        private bool _editMode;
        private bool _suppressNextReposition;
        private double _currentEditHeaderDip;
        private DisplayInfo _currentDisplay = DisplayService.GetPrimaryDisplay();

        public bool IsNativeVisible => _isShown;

        public event Action<double, double>? CustomPositionSaved;
        public event Action? ExitEditModeRequested;

        public HudPanelWindow(OverlayTopmostKeeper topmostKeeper, FrameworkElement panelContent, string title)
        {
            InitializeComponent();
            _topmostKeeper = topmostKeeper;
            Title = title;
            PanelHost.Content = panelContent;

            SourceInitialized += OnSourceInitialized;
            Closed += (_, _) => _topmostKeeper.RemoveWindow(_hwnd);
            PreviewKeyDown += (_, e) =>
            {
                if (_editMode && e.Key == Key.Escape)
                {
                    ExitEditModeRequested?.Invoke();
                }
            };
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyExStyles(clickThrough: !_editMode);
            // NEVER set WDA_EXCLUDEFROMCAPTURE so Sunshine captures us cleanly
            _topmostKeeper.AddWindow(_hwnd);
            HideNative();
        }

        public void SetEditMode(bool enabled)
        {
            _editMode = enabled;
            Focusable = enabled;
            _suppressNextReposition = false;
            ApplyExStyles(clickThrough: !enabled);
        }

        private void ApplyExStyles(bool clickThrough)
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

        public void UpdateBoundsAndPosition(
            DisplayInfo display,
            string alignment,
            int marginX,
            int marginY,
            bool useCustom,
            double customX,
            double customY,
            double editHeaderDip,
            bool visible)
        {
            _currentDisplay = display;
            _currentEditHeaderDip = editHeaderDip;

            if (!visible)
            {
                HideNative();
                return;
            }

            // Measure explicitly even while SW_HIDE so the window never collapses to 0x0
            PanelHost.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double dipW = Math.Max(32, Math.Ceiling(PanelHost.DesiredSize.Width));
            double dipH = Math.Max(32, Math.Ceiling(PanelHost.DesiredSize.Height));
            if (Math.Abs(Width - dipW) > 0.5) Width = dipW;
            if (Math.Abs(Height - dipH) > 0.5) Height = dipH;

            if (_hwnd == IntPtr.Zero) return;

            ShowNative();

            if (_suppressNextReposition)
            {
                _suppressNextReposition = false;
                return;
            }

            var dpi = VisualTreeHelper.GetDpi(this);
            double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            int winW = Math.Max(1, (int)Math.Ceiling(dipW * sx));
            int winH = Math.Max(1, (int)Math.Ceiling(dipH * sy));

            var area = display.WorkingArea;
            int x, y;
            if (useCustom)
            {
                x = area.Left + (int)Math.Round(customX * sx);
                y = area.Top + (int)Math.Round((customY - editHeaderDip) * sy);
            }
            else
            {
                var (h, v) = UiHelpers.ParseAlignment(alignment);
                int padX = (int)Math.Round(marginX * sx);
                int padY = (int)Math.Round(marginY * sy);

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
                    double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                    double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
                    var area = _currentDisplay.WorkingArea;
                    double maxX = Math.Max(0, (area.Width - (rect.Right - rect.Left)) / sx);
                    double maxY = Math.Max(0, (area.Height - (rect.Bottom - rect.Top)) / sy + _currentEditHeaderDip);
                    double relX = Math.Clamp(Math.Round((rect.Left - area.Left) / sx), 0, maxX);
                    double relY = Math.Clamp(Math.Round((rect.Top - area.Top) / sy + _currentEditHeaderDip), 0, maxY);
                    _suppressNextReposition = true;
                    CustomPositionSaved?.Invoke(relX, relY);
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

        private void ShowNative()
        {
            if (_hwnd == IntPtr.Zero || _isShown) return;
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
            _isShown = true;
            _topmostKeeper.NotifyVisibilityChanged();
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
            }
        }
    }
}
