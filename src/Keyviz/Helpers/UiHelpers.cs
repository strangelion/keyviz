using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Keyviz.Helpers
{
    public static class UiHelpers
    {
        private static readonly object BrushCacheLock = new object();
        private static readonly Dictionary<Color, SolidColorBrush> BrushCache = new Dictionary<Color, SolidColorBrush>(64);

        public static SolidColorBrush GetFrozenBrush(Color color)
        {
            lock (BrushCacheLock)
            {
                if (BrushCache.TryGetValue(color, out var cached)) return cached;
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                if (BrushCache.Count < 256)
                {
                    BrushCache[color] = brush;
                }
                return brush;
            }
        }

        public static Color ParseColor(string? hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            try
            {
                var s = hex.Trim();
                if (!s.StartsWith('#')) s = "#" + s;
                // Convert CSS #RRGGBBAA -> WPF #AARRGGBB if 9 chars and user pasted web hex?
                // Keep WPF standard #AARRGGBB / #RRGGBB
                var obj = ColorConverter.ConvertFromString(s);
                if (obj is Color c) return c;
            }
            catch { }
            return fallback;
        }

        public static SolidColorBrush ParseBrush(string? hex, Color fallback) =>
            GetFrozenBrush(ParseColor(hex, fallback));

        public static Color Darken(Color c, double factor = 0.25)
        {
            return Color.FromArgb(
                c.A,
                (byte)Math.Clamp(c.R * (1 - factor), 0, 255),
                (byte)Math.Clamp(c.G * (1 - factor), 0, 255),
                (byte)Math.Clamp(c.B * (1 - factor), 0, 255));
        }

        public static (HorizontalAlignment H, VerticalAlignment V) ParseAlignment(string? alignment)
        {
            return (alignment?.ToLowerInvariant()) switch
            {
                "top-left" => (HorizontalAlignment.Left, VerticalAlignment.Top),
                "top-center" => (HorizontalAlignment.Center, VerticalAlignment.Top),
                "top-right" => (HorizontalAlignment.Right, VerticalAlignment.Top),
                "center-left" => (HorizontalAlignment.Left, VerticalAlignment.Center),
                "center" => (HorizontalAlignment.Center, VerticalAlignment.Center),
                "center-right" => (HorizontalAlignment.Right, VerticalAlignment.Center),
                "bottom-left" => (HorizontalAlignment.Left, VerticalAlignment.Bottom),
                "bottom-center" => (HorizontalAlignment.Center, VerticalAlignment.Bottom),
                "bottom-right" => (HorizontalAlignment.Right, VerticalAlignment.Bottom),
                _ => (HorizontalAlignment.Right, VerticalAlignment.Bottom)
            };
        }

        public static Thickness BuildMarginForAlignment(string? alignment, double marginX, double marginY)
        {
            var (h, v) = ParseAlignment(alignment);
            double left = h == HorizontalAlignment.Left ? marginX : 0;
            double right = h == HorizontalAlignment.Right ? marginX : 0;
            double top = v == VerticalAlignment.Top ? marginY : 0;
            double bottom = v == VerticalAlignment.Bottom ? marginY : 0;
            return new Thickness(left, top, right, bottom);
        }

        public static string FormatCaps(string text, string? caps)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return caps?.ToLowerInvariant() switch
            {
                "uppercase" => text.ToUpperInvariant(),
                "lowercase" => text.ToLowerInvariant(),
                _ => char.ToUpperInvariant(text[0]) + (text.Length > 1 ? text[1..] : string.Empty)
            };
        }
    }
}
