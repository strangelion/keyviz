using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Keyviz.Controls
{
    public static class KeycapIcons
    {
        private sealed record IconDef(string[]? StrokePaths, string[]? FillPaths = null, double StrokeWidth = 2.0);

        private const string MouseShell =
            "M 12,3 C 16,3 18.5,5.5 18.5,9.5 V 14.5 C 18.5,18.5 16,21 12,21 C 8,21 5.5,18.5 5.5,14.5 V 9.5 C 5.5,5.5 8,3 12,3 Z";
        private const string MouseHSeam = "M 5.5,10.5 H 18.5";
        private const string MouseVSeam = "M 12,3 V 10.5";

        private static readonly Dictionary<string, IconDef> Icons = new Dictionary<string, IconDef>(StringComparer.Ordinal)
        {
            // Modifiers
            ["ShiftLeft"] = new(new[] { "M 12,4 L 4.5,12.5 H 9 V 20 H 15 V 12.5 H 19.5 Z" }),
            ["ShiftRight"] = new(new[] { "M 12,4 L 4.5,12.5 H 9 V 20 H 15 V 12.5 H 19.5 Z" }),
            ["ControlLeft"] = new(new[] { "M 5,15.5 L 12,8.5 L 19,15.5" }, StrokeWidth: 2.2),
            ["ControlRight"] = new(new[] { "M 5,15.5 L 12,8.5 L 19,15.5" }, StrokeWidth: 2.2),
            ["Alt"] = new(new[] { "M 3.5,7 H 8.5 L 15.5,17 H 20.5", "M 14.5,7 H 20.5" }),
            ["AltGr"] = new(new[] { "M 3.5,7 H 8.5 L 15.5,17 H 20.5", "M 14.5,7 H 20.5" }),
            ["MetaLeft"] = new(null, new[]
            {
                "M 4,5.2 C 4,4.5 4.5,4 5.2,4 H 10.5 V 10.5 H 4 Z",
                "M 13.5,4 H 18.8 C 19.5,4 20,4.5 20,5.2 V 10.5 H 13.5 Z",
                "M 4,13.5 H 10.5 V 20 H 5.2 C 4.5,20 4,19.5 4,18.8 Z",
                "M 13.5,13.5 H 20 V 18.8 C 20,19.5 19.5,20 18.8,20 H 13.5 Z"
            }),
            ["MetaRight"] = new(null, new[]
            {
                "M 4,5.2 C 4,4.5 4.5,4 5.2,4 H 10.5 V 10.5 H 4 Z",
                "M 13.5,4 H 18.8 C 19.5,4 20,4.5 20,5.2 V 10.5 H 13.5 Z",
                "M 4,13.5 H 10.5 V 20 H 5.2 C 4.5,20 4,19.5 4,18.8 Z",
                "M 13.5,13.5 H 20 V 18.8 C 20,19.5 19.5,20 18.8,20 H 13.5 Z"
            }),
            ["CapsLock"] = new(new[] { "M 12,3.5 L 5,11 H 9 V 15.5 H 15 V 11 H 19 Z", "M 8,19.5 H 16" }),

            // Editing & Navigation
            ["Return"] = new(new[] { "M 19,6 V 12.5 C 19,14.2 17.7,15.5 16,15.5 H 5.5", "M 9.5,11.5 L 5.5,15.5 L 9.5,19.5" }),
            ["KpReturn"] = new(new[] { "M 19,6 V 12.5 C 19,14.2 17.7,15.5 16,15.5 H 5.5", "M 9.5,11.5 L 5.5,15.5 L 9.5,19.5" }),
            ["Tab"] = new(new[] { "M 4,12 H 15.5", "M 11.5,8 L 15.5,12 L 11.5,16", "M 19.5,6.5 V 17.5" }),
            ["Backspace"] = new(new[]
            {
                "M 9,6 H 19 C 20.1,6 21,6.9 21,8 V 16 C 21,17.1 20.1,18 19,18 H 9 L 3.5,12 Z",
                "M 12.5,9.5 L 17.5,14.5",
                "M 17.5,9.5 L 12.5,14.5"
            }),
            ["Delete"] = new(new[]
            {
                "M 15,6 H 5 C 3.9,6 3,6.9 3,8 V 16 C 3,17.1 3.9,18 5,18 H 15 L 20.5,12 Z",
                "M 6.5,9.5 L 11.5,14.5",
                "M 11.5,9.5 L 6.5,14.5"
            }),
            ["Escape"] = new(new[]
            {
                "M 14.5,5 H 18 C 19.1,5 20,5.9 20,7 V 17 C 20,18.1 19.1,19 18,19 H 7 C 5.9,19 5,18.1 5,17 V 14",
                "M 4.5,4.5 L 12.5,12.5",
                "M 4.5,10 V 4.5 H 10"
            }),
            ["Space"] = new(new[] { "M 4,11 V 14.5 C 4,15.6 4.9,16.5 6,16.5 H 18 C 19.1,16.5 20,15.6 20,14.5 V 11" }),
            ["Apps"] = new(new[] { "M 4.5,7 H 19.5", "M 4.5,12 H 19.5", "M 4.5,17 H 19.5" }),
            ["PrintScreen"] = new(new[]
            {
                "M 4,8.5 V 6 C 4,4.9 4.9,4 6,4 H 8.5",
                "M 15.5,4 H 18 C 19.1,4 20,4.9 20,6 V 8.5",
                "M 20,15.5 V 18 C 20,19.1 19.1,20 18,20 H 15.5",
                "M 8.5,20 H 6 C 4.9,20 4,19.1 4,18 V 15.5",
                "M 12,9 A 3,3 0 1 0 12,15 A 3,3 0 1 0 12,9 Z"
            }),

            // Arrows & paging
            ["UpArrow"] = new(new[] { "M 12,19 V 5", "M 6.5,10.5 L 12,5 L 17.5,10.5" }),
            ["DownArrow"] = new(new[] { "M 12,5 V 19", "M 6.5,13.5 L 12,19 L 17.5,13.5" }),
            ["LeftArrow"] = new(new[] { "M 19,12 H 5", "M 10.5,6.5 L 5,12 L 10.5,17.5" }),
            ["RightArrow"] = new(new[] { "M 5,12 H 19", "M 13.5,6.5 L 19,12 L 13.5,17.5" }),
            ["Home"] = new(new[] { "M 18,18 L 6,6", "M 6,13 V 6 H 13" }),
            ["End"] = new(new[] { "M 6,6 L 18,18", "M 18,11 V 18 H 11" }),
            ["PageUp"] = new(new[] { "M 6.5,11.5 L 12,6 L 17.5,11.5", "M 6.5,18 L 12,12.5 L 17.5,18" }),
            ["PageDown"] = new(new[] { "M 6.5,6 L 12,11.5 L 17.5,6", "M 6.5,12.5 L 12,18 L 17.5,12.5" }),

            // Mouse actions (all share the exact same crisp 24×24 monochrome shell)
            ["Left"] = new(
                new[] { MouseShell, MouseHSeam, MouseVSeam },
                new[] { "M 11.5,3.5 C 8.2,3.7 6,6 6,9.5 V 10 H 11.5 Z" },
                1.8),
            ["Right"] = new(
                new[] { MouseShell, MouseHSeam, MouseVSeam },
                new[] { "M 12.5,3.5 C 15.8,3.7 18,6 18,9.5 V 10 H 12.5 Z" },
                1.8),
            ["Middle"] = new(
                new[] { MouseShell, MouseHSeam },
                new[] { "M 10.4,5.2 C 10.4,4.3 11.1,3.6 12,3.6 C 12.9,3.6 13.6,4.3 13.6,5.2 V 8.8 C 13.6,9.7 12.9,10.4 12,10.4 C 11.1,10.4 10.4,9.7 10.4,8.8 Z" },
                1.8),
            ["Back"] = new(
                new[] { MouseShell, MouseHSeam, MouseVSeam },
                new[] { "M 3.2,13.4 H 5.2 V 17.6 H 3.2 C 2.7,17.6 2.3,17.2 2.3,16.7 V 14.3 C 2.3,13.8 2.7,13.4 3.2,13.4 Z" },
                1.8),
            ["Forward"] = new(
                new[] { MouseShell, MouseHSeam, MouseVSeam },
                new[] { "M 3.2,9.2 H 5.2 V 13.4 H 3.2 C 2.7,13.4 2.3,13 2.3,12.5 V 10.1 C 2.3,9.6 2.7,9.2 3.2,9.2 Z" },
                1.8),
            ["ScrollUp"] = new(
                new[] { MouseShell, "M 12,17.5 V 9.5", "M 9.2,12.3 L 12,9.5 L 14.8,12.3" },
                StrokeWidth: 1.8),
            ["ScrollDown"] = new(
                new[] { MouseShell, "M 12,6.5 V 14.5", "M 9.2,11.7 L 12,14.5 L 14.8,11.7" },
                StrokeWidth: 1.8),
            ["Drag"] = new(new[]
            {
                "M 12,4 V 20", "M 4,12 H 20",
                "M 9.2,6.8 L 12,4 L 14.8,6.8",
                "M 9.2,17.2 L 12,20 L 14.8,17.2",
                "M 6.8,9.2 L 4,12 L 6.8,14.8",
                "M 17.2,9.2 L 20,12 L 17.2,14.8"
            }, StrokeWidth: 1.8),

            // Media keys
            ["VolumeUp"] = new(new[]
            {
                "M 4,9.5 H 7.5 L 12,5.5 V 18.5 L 7.5,14.5 H 4 Z",
                "M 15.5,9 C 16.9,10.6 16.9,13.4 15.5,15",
                "M 18.3,6.5 C 21,9.5 21,14.5 18.3,17.5"
            }, StrokeWidth: 1.9),
            ["VolumeDown"] = new(new[]
            {
                "M 4,9.5 H 7.5 L 12,5.5 V 18.5 L 7.5,14.5 H 4 Z",
                "M 15.5,9 C 16.9,10.6 16.9,13.4 15.5,15"
            }, StrokeWidth: 1.9),
            ["VolumeMute"] = new(new[]
            {
                "M 4,9.5 H 7.5 L 12,5.5 V 18.5 L 7.5,14.5 H 4 Z",
                "M 15.5,9.5 L 20.5,14.5",
                "M 20.5,9.5 L 15.5,14.5"
            }, StrokeWidth: 1.9),
            ["MediaPlayPause"] = new(
                new[] { "M 16,6.5 V 17.5", "M 19.5,6.5 V 17.5" },
                new[] { "M 4.5,6.5 L 12.8,12 L 4.5,17.5 Z" },
                2.0),
            ["MediaNext"] = new(
                new[] { "M 18,6.5 V 17.5" },
                new[] { "M 5.5,6.5 L 14.5,12 L 5.5,17.5 Z" },
                2.0),
            ["MediaPrev"] = new(
                new[] { "M 6,6.5 V 17.5" },
                new[] { "M 18.5,6.5 L 9.5,12 L 18.5,17.5 Z" },
                2.0)
        };

        private static readonly Dictionary<string, Geometry> GeometryCache = new Dictionary<string, Geometry>(StringComparer.Ordinal);
        private static readonly object CacheLock = new object();

        public static bool HasIcon(string keyName) =>
            !string.IsNullOrEmpty(keyName) && Icons.ContainsKey(keyName);

        public static FrameworkElement? CreateIcon(string keyName, Brush foreground)
        {
            if (string.IsNullOrEmpty(keyName) || !Icons.TryGetValue(keyName, out var def))
            {
                return null;
            }

            var canvas = new Canvas
            {
                Width = 24,
                Height = 24,
                IsHitTestVisible = false
            };

            if (def.FillPaths != null)
            {
                for (int i = 0; i < def.FillPaths.Length; i++)
                {
                    canvas.Children.Add(new System.Windows.Shapes.Path
                    {
                        Data = GetGeometry(def.FillPaths[i]),
                        Fill = foreground
                    });
                }
            }

            if (def.StrokePaths != null)
            {
                for (int i = 0; i < def.StrokePaths.Length; i++)
                {
                    canvas.Children.Add(new System.Windows.Shapes.Path
                    {
                        Data = GetGeometry(def.StrokePaths[i]),
                        Stroke = foreground,
                        StrokeThickness = def.StrokeWidth,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeLineJoin = PenLineJoin.Round,
                        Fill = Brushes.Transparent
                    });
                }
            }

            return canvas;
        }

        public static string? TryGetSvgMarkup(string keyName)
        {
            if (string.IsNullOrEmpty(keyName) || !Icons.TryGetValue(keyName, out var def))
            {
                return null;
            }

            var sb = new StringBuilder(192);
            sb.Append("<svg viewBox=\"0 0 24 24\" fill=\"none\" xmlns=\"http://www.w3.org/2000/svg\">");
            if (def.FillPaths != null)
            {
                for (int i = 0; i < def.FillPaths.Length; i++)
                {
                    sb.Append("<path d=\"").Append(def.FillPaths[i]).Append("\" fill=\"currentColor\"/>");
                }
            }
            if (def.StrokePaths != null)
            {
                for (int i = 0; i < def.StrokePaths.Length; i++)
                {
                    sb.Append("<path d=\"").Append(def.StrokePaths[i])
                      .Append("\" stroke=\"currentColor\" stroke-width=\"")
                      .Append(def.StrokeWidth.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))
                      .Append("\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>");
                }
            }
            sb.Append("</svg>");
            return sb.ToString();
        }

        private static Geometry GetGeometry(string pathData)
        {
            lock (CacheLock)
            {
                if (GeometryCache.TryGetValue(pathData, out var cached))
                {
                    return cached;
                }
                var geom = Geometry.Parse(pathData);
                if (geom.CanFreeze) geom.Freeze();
                GeometryCache[pathData] = geom;
                return geom;
            }
        }
    }
}
