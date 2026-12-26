using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Keyviz.Helpers;

namespace Keyviz.Controls
{
    public partial class ColorWheelPicker : UserControl
    {
        private const int WheelSize = 176;

        private static readonly string[] DefaultPalette =
        {
            "#FFFFFF", "#111111", "#3A86FF", "#22D3EE", "#22C55E", "#FACC15",
            "#F97316", "#EF4444", "#EC4899", "#A855F7", "#64748B", "#0F172A"
        };

        private double _hue = 217;
        private double _sat = 0.77;
        private double _val = 1.0;
        private byte _alpha = 255;
        private bool _allowAlpha;
        private Color _originalColor = Color.FromRgb(0x3A, 0x86, 0xFF);
        private bool _draggingWheel;
        private bool _draggingValue;
        private bool _draggingAlpha;
        private bool _wheelRendered;
        private bool _suppressEvent;

        public event Action<Color, string>? ColorChanged;
        public event Action? CloseRequested;

        public ColorWheelPicker()
        {
            InitializeComponent();
            AlphaCheckerBg.Background = BuildCheckerBrush();
            BuildQuickSwatches();
            Loaded += (_, _) => EnsureWheelRendered();
            ValueBarTrack.SizeChanged += (_, _) => { if (_wheelRendered) UpdateVisuals(); };
            AlphaBarTrack.SizeChanged += (_, _) => { if (_wheelRendered) UpdateVisuals(); };
            WheelHost.LostMouseCapture += (_, _) => _draggingWheel = false;
            ValueBarTrack.LostMouseCapture += (_, _) => _draggingValue = false;
        }

        public void SetColor(Color color, bool allowAlpha)
        {
            _allowAlpha = allowAlpha;
            _originalColor = allowAlpha ? color : Color.FromRgb(color.R, color.G, color.B);
            AlphaRow.Visibility = allowAlpha ? Visibility.Visible : Visibility.Collapsed;
            OriginalColorSwatch.Background = UiHelpers.GetFrozenBrush(_originalColor);

            EnsureWheelRendered();
            ApplyColorInternal(_originalColor, emit: false);
        }

        private void EnsureWheelRendered()
        {
            if (_wheelRendered) return;
            _wheelRendered = true;
            WheelImage.Source = RenderHueSatWheelBitmap(WheelSize);
            UpdateVisuals();
        }

        private void BuildQuickSwatches()
        {
            QuickSwatchesGrid.Children.Clear();
            foreach (var hex in DefaultPalette)
            {
                if (!ColorMath.TryParseHex(hex, out var c)) continue;
                var border = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Margin = new Thickness(3),
                    Background = UiHelpers.GetFrozenBrush(c),
                    BorderBrush = UiHelpers.GetFrozenBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = hex
                };
                border.MouseLeftButtonDown += (_, e) =>
                {
                    var picked = _allowAlpha ? Color.FromArgb(_alpha, c.R, c.G, c.B) : c;
                    ApplyColorInternal(picked, emit: true);
                    e.Handled = true;
                };
                QuickSwatchesGrid.Children.Add(border);
            }
        }

        private void ApplyColorInternal(Color c, bool emit)
        {
            var (h, s, v) = ColorMath.RgbToHsv(c);
            if (s > 0.001) _hue = h;
            _sat = s;
            _val = v;
            _alpha = _allowAlpha ? c.A : (byte)255;
            UpdateVisuals();
            if (emit && !_suppressEvent)
            {
                EmitCurrentColor();
            }
        }

        private void EmitCurrentColor()
        {
            var col = ColorMath.HsvToRgb(_hue, _sat, _val, _allowAlpha ? _alpha : (byte)255);
            string hex = ColorMath.FormatHex(col, _allowAlpha && _alpha < 255);
            ColorChanged?.Invoke(col, hex);
        }

        private void UpdateVisuals()
        {
            var current = ColorMath.HsvToRgb(_hue, _sat, _val, _allowAlpha ? _alpha : (byte)255);
            var fullVal = ColorMath.HsvToRgb(_hue, _sat, 1.0, 255);
            var opaqueCur = Color.FromRgb(current.R, current.G, current.B);

            CurrentColorSwatch.Background = UiHelpers.GetFrozenBrush(current);
            RgbReadoutText.Text = _allowAlpha
                ? $"RGBA({current.R}, {current.G}, {current.B}, {current.A})"
                : $"RGB({current.R}, {current.G}, {current.B})";

            _suppressEvent = true;
            HexInputBox.Text = ColorMath.FormatHex(current, _allowAlpha && _alpha < 255);
            _suppressEvent = false;

            // Wheel thumb position
            double radius = WheelSize * 0.5 - 2.0;
            double rad = _hue * Math.PI / 180.0;
            double cx = WheelSize * 0.5 + Math.Cos(rad) * _sat * radius;
            double cy = WheelSize * 0.5 + Math.Sin(rad) * _sat * radius;
            Canvas.SetLeft(WheelThumbOuter, cx - 7.5);
            Canvas.SetTop(WheelThumbOuter, cy - 7.5);
            Canvas.SetLeft(WheelThumbInner, cx - 5.5);
            Canvas.SetTop(WheelThumbInner, cy - 5.5);

            // Value bar gradient & thumb
            var valGrad = new LinearGradientBrush(Colors.Black, fullVal, new Point(0, 0.5), new Point(1, 0.5));
            valGrad.Freeze();
            ValueBarTrack.Background = valGrad;
            double vw = Math.Max(10, ValueBarTrack.ActualWidth > 0 ? ValueBarTrack.ActualWidth - 2 : 148);
            Canvas.SetLeft(ValueThumb, Math.Clamp(_val, 0, 1) * (vw - 14));
            ValuePctText.Text = $"{Math.Round(_val * 100)}%";

            // Alpha bar gradient & thumb
            if (_allowAlpha)
            {
                var alphaGrad = new LinearGradientBrush(
                    Color.FromArgb(0, opaqueCur.R, opaqueCur.G, opaqueCur.B),
                    opaqueCur,
                    new Point(0, 0.5), new Point(1, 0.5));
                alphaGrad.Freeze();
                AlphaBarTrack.Background = alphaGrad;
                double aw = Math.Max(10, AlphaBarTrack.ActualWidth > 0 ? AlphaBarTrack.ActualWidth - 2 : 148);
                Canvas.SetLeft(AlphaThumb, (_alpha / 255.0) * (aw - 14));
                AlphaPctText.Text = $"{Math.Round(_alpha / 255.0 * 100)}%";
            }
        }

        private void Wheel_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _draggingWheel = true;
            WheelHost.CaptureMouse();
            UpdateFromWheelPoint(e.GetPosition(WheelHost));
            e.Handled = true;
        }

        private void Wheel_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_draggingWheel) return;
            UpdateFromWheelPoint(e.GetPosition(WheelHost));
        }

        private void Wheel_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_draggingWheel) return;
            _draggingWheel = false;
            if (WheelHost.IsMouseCaptured) WheelHost.ReleaseMouseCapture();
        }

        private void UpdateFromWheelPoint(Point pt)
        {
            double half = WheelSize * 0.5;
            double dx = pt.X - half;
            double dy = pt.Y - half;
            double radius = half - 2.0;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            _sat = Math.Clamp(dist / radius, 0.0, 1.0);
            double ang = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            if (ang < 0) ang += 360.0;
            _hue = ang;
            if (_val < 0.08) _val = 1.0; // auto-lift from pure black when user picks a hue
            UpdateVisuals();
            EmitCurrentColor();
        }

        private void ValueBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _draggingValue = true;
            ValueBarTrack.CaptureMouse();
            UpdateValueFromPoint(e.GetPosition(ValueBarTrack));
            e.Handled = true;
        }

        private void ValueBar_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_draggingValue) return;
            UpdateValueFromPoint(e.GetPosition(ValueBarTrack));
        }

        private void ValueBar_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_draggingValue) return;
            _draggingValue = false;
            if (ValueBarTrack.IsMouseCaptured) ValueBarTrack.ReleaseMouseCapture();
        }

        private void UpdateValueFromPoint(Point pt)
        {
            double w = Math.Max(1.0, ValueBarTrack.ActualWidth);
            _val = Math.Clamp(pt.X / w, 0.0, 1.0);
            UpdateVisuals();
            EmitCurrentColor();
        }

        private void AlphaBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!_allowAlpha || sender is not FrameworkElement el) return;
            _draggingAlpha = true;
            el.CaptureMouse();
            UpdateAlphaFromPoint(e.GetPosition(el), el.ActualWidth);
            e.Handled = true;
        }

        private void AlphaBar_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_draggingAlpha || sender is not FrameworkElement el) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _draggingAlpha = false;
                if (el.IsMouseCaptured) el.ReleaseMouseCapture();
                return;
            }
            UpdateAlphaFromPoint(e.GetPosition(el), el.ActualWidth);
        }

        private void AlphaBar_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_draggingAlpha) return;
            _draggingAlpha = false;
            if (sender is UIElement el && el.IsMouseCaptured) el.ReleaseMouseCapture();
        }

        private void UpdateAlphaFromPoint(Point pt, double width)
        {
            double frac = Math.Clamp(pt.X / Math.Max(1.0, width), 0.0, 1.0);
            _alpha = (byte)Math.Round(frac * 255.0);
            UpdateVisuals();
            EmitCurrentColor();
        }

        private void OriginalSwatch_Click(object sender, MouseButtonEventArgs e)
        {
            ApplyColorInternal(_originalColor, emit: true);
            e.Handled = true;
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e)
        {
            CloseRequested?.Invoke();
        }

        private void HexInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitHexInput();
                e.Handled = true;
            }
        }

        private void HexInput_LostFocus(object sender, RoutedEventArgs e) => CommitHexInput();

        private void CommitHexInput()
        {
            if (_suppressEvent) return;
            if (ColorMath.TryParseHex(HexInputBox.Text, out var parsed))
            {
                if (!_allowAlpha) parsed = Color.FromRgb(parsed.R, parsed.G, parsed.B);
                ApplyColorInternal(parsed, emit: true);
            }
            else
            {
                UpdateVisuals();
            }
        }

        private static BitmapSource RenderHueSatWheelBitmap(int size)
        {
            byte[] pixels = new byte[size * size * 4];
            double half = size * 0.5;
            double radius = half - 2.0;

            for (int y = 0; y < size; y++)
            {
                double dy = (y + 0.5) - half;
                int row = y * size * 4;
                for (int x = 0; x < size; x++)
                {
                    double dx = (x + 0.5) - half;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist > radius + 1.0) continue;

                    double edgeAlpha = dist <= radius - 0.5 ? 1.0 : Math.Clamp(radius + 0.5 - dist, 0.0, 1.0);
                    double sat = Math.Clamp(dist / radius, 0.0, 1.0);
                    double hue = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                    if (hue < 0) hue += 360.0;

                    var c = ColorMath.HsvToRgb(hue, sat, 1.0, 255);
                    int idx = row + x * 4;
                    pixels[idx + 0] = (byte)Math.Round(c.B * edgeAlpha);
                    pixels[idx + 1] = (byte)Math.Round(c.G * edgeAlpha);
                    pixels[idx + 2] = (byte)Math.Round(c.R * edgeAlpha);
                    pixels[idx + 3] = (byte)Math.Round(255.0 * edgeAlpha);
                }
            }

            var wb = new WriteableBitmap(size, size, 96, 96, PixelFormats.Pbgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
            wb.Freeze();
            return wb;
        }

        private static DrawingBrush BuildCheckerBrush()
        {
            var g = new DrawingGroup();
            var light = UiHelpers.GetFrozenBrush(Color.FromRgb(0x3B, 0x42, 0x56));
            var dark = UiHelpers.GetFrozenBrush(Color.FromRgb(0x1E, 0x24, 0x33));
            g.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(new Rect(0, 0, 12, 12))));
            g.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(0, 0, 6, 6))));
            g.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(6, 6, 6, 6))));
            g.Freeze();
            var b = new DrawingBrush(g)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 12, 12),
                ViewportUnits = BrushMappingMode.Absolute
            };
            b.Freeze();
            return b;
        }
    }
}
