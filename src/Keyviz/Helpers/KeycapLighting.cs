using System;
using System.Windows;
using System.Windows.Media;

namespace Keyviz.Helpers
{
    internal static class KeycapLighting
    {
        internal static LinearGradientBrush LiquidBody { get; } = Gradient(new Point(0, 0), new Point(0.3, 1),
            (0.00, 0x4DE1F5FF), (0.26, 0x1D8AA9C6), (0.54, 0x09344D6D), (0.76, 0x15334E71), (1.00, 0x433687A8));

        internal static LinearGradientBrush LiquidRim { get; } = Gradient(new Point(0.1, 0), new Point(0.92, 1),
            (0.00, 0xFFF7FDFF), (0.16, 0xC9C8E8FF), (0.35, 0x776C9CB9), (0.57, 0x60344C68),
            (0.76, 0x9C7998D3), (0.93, 0xF2C5FFF7), (1.00, 0xEFF5FBFF));

        internal static LinearGradientBrush LiquidDispersion { get; } = Gradient(new Point(0.07, 0.06), new Point(0.96, 0.9),
            (0.00, 0x997CEEFF), (0.26, 0x7354AFE4), (0.5, 0x20507BBD), (0.79, 0x8BA893E2), (1.00, 0xBBC7B1F4));

        internal static RadialGradientBrush LiquidCaustic { get; } = CreateCaustic();

        internal static Color Toward(Color color, Color target, double weight) => Color.FromRgb(
            (byte)Math.Round(color.R + (target.R - color.R) * weight),
            (byte)Math.Round(color.G + (target.G - color.G) * weight),
            (byte)Math.Round(color.B + (target.B - color.B) * weight));

        internal static Color Alpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

        internal static LinearGradientBrush EffectRim(Color accent, bool soft = false)
        {
            var cool = Toward(accent, Colors.Aqua, 0.35);
            var warm = Toward(accent, Colors.Orchid, 0.55);
            var brush = new LinearGradientBrush { StartPoint = new Point(0.04, 0.08), EndPoint = new Point(0.94, 0.95) };
            brush.GradientStops.Add(new GradientStop(Alpha(Toward(accent, Colors.White, 0.82), soft ? (byte)90 : (byte)255), 0));
            brush.GradientStops.Add(new GradientStop(Alpha(cool, soft ? (byte)74 : (byte)240), 0.25));
            brush.GradientStops.Add(new GradientStop(Alpha(accent, soft ? (byte)33 : (byte)112), 0.58));
            brush.GradientStops.Add(new GradientStop(Alpha(warm, soft ? (byte)90 : (byte)235), 0.83));
            brush.GradientStops.Add(new GradientStop(Alpha(Toward(warm, Colors.White, 0.62), soft ? (byte)80 : (byte)250), 1));
            brush.Freeze();
            return brush;
        }

        private static RadialGradientBrush CreateCaustic()
        {
            var brush = new RadialGradientBrush
            {
                Center = new Point(0.70, 0.98),
                GradientOrigin = new Point(0.81, 0.97),
                RadiusX = 0.72,
                RadiusY = 0.47
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x61, 0xC2, 0xFA, 0xFF), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x2B, 0x7A, 0xCC, 0xFF), 0.34));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x7A, 0xCC, 0xFF), 1));
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush Gradient(Point start, Point end, params (double Offset, uint Argb)[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
            foreach (var (offset, argb) in stops)
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(
                    (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb), offset));
            brush.Freeze();
            return brush;
        }
    }
}
