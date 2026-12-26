using System;
using System.Globalization;
using System.Windows.Media;

namespace Keyviz.Helpers
{
    public static class ColorMath
    {
        public static (double H, double S, double V) RgbToHsv(Color c)
        {
            double r = c.R / 255.0;
            double g = c.G / 255.0;
            double b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            double h = 0.0;
            if (delta > 1e-6)
            {
                if (Math.Abs(max - r) < 1e-6)
                    h = 60.0 * (((g - b) / delta) % 6.0);
                else if (Math.Abs(max - g) < 1e-6)
                    h = 60.0 * (((b - r) / delta) + 2.0);
                else
                    h = 60.0 * (((r - g) / delta) + 4.0);
            }
            if (h < 0) h += 360.0;

            double s = max <= 1e-6 ? 0.0 : delta / max;
            return (h, s, max);
        }

        public static Color HsvToRgb(double h, double s, double v, byte a = 255)
        {
            h = ((h % 360.0) + 360.0) % 360.0;
            s = Math.Clamp(s, 0.0, 1.0);
            v = Math.Clamp(v, 0.0, 1.0);

            double c = v * s;
            double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
            double m = v - c;

            double r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }

            return Color.FromArgb(
                a,
                (byte)Math.Clamp(Math.Round((r + m) * 255.0), 0, 255),
                (byte)Math.Clamp(Math.Round((g + m) * 255.0), 0, 255),
                (byte)Math.Clamp(Math.Round((b + m) * 255.0), 0, 255));
        }

        public static string FormatHex(Color c, bool includeAlpha) =>
            includeAlpha
                ? $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}"
                : $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        public static bool TryParseHex(string? hex, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            string s = hex.Trim();
            if (s.StartsWith('#')) s = s[1..];
            if (s.Length == 6 &&
                byte.TryParse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
                byte.TryParse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
                byte.TryParse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
            {
                color = Color.FromArgb(255, r, g, b);
                return true;
            }
            if (s.Length == 8 &&
                byte.TryParse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte a) &&
                byte.TryParse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r8) &&
                byte.TryParse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g8) &&
                byte.TryParse(s[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b8))
            {
                color = Color.FromArgb(a, r8, g8, b8);
                return true;
            }
            return false;
        }
    }
}
