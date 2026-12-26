using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Keyviz.Models;

namespace Keyviz.Helpers
{
    public static class GlassBrushes
    {
        private static DrawingBrush? _frostedGrain;
        private static LinearGradientBrush? _darkRim;
        private static LinearGradientBrush? _lightRim;
        private static LinearGradientBrush? _darkSheen;
        private static LinearGradientBrush? _lightSheen;
        private static LinearGradientBrush? _frostedDarkBg;
        private static LinearGradientBrush? _frostedLightBg;
        private static LinearGradientBrush? _neonDarkBg;
        private static LinearGradientBrush? _auroraBg;

        public static DrawingBrush FrostedGrain => _frostedGrain ??= BuildFrostedGrain();

        public static bool IsGlassBackgroundStyle(string? style) =>
            style?.ToLowerInvariant() is "frosted-dark" or "frosted-light" or "neon-border" or "aurora";

        public static bool IsLightBackgroundStyle(string? style) =>
            string.Equals(style, "frosted-light", StringComparison.OrdinalIgnoreCase);

        public static LinearGradientBrush CreateGlassRimBrush(bool isLight, double opacityScale = 1.0)
        {
            if (Math.Abs(opacityScale - 1.0) < 0.001)
            {
                return isLight
                    ? (_lightRim ??= BuildRimBrush(isLight: true, 1.0))
                    : (_darkRim ??= BuildRimBrush(isLight: false, 1.0));
            }
            return BuildRimBrush(isLight, Math.Clamp(opacityScale, 0.1, 1.0));
        }

        public static LinearGradientBrush CreateTopSheenBrush(bool isLight)
        {
            return isLight
                ? (_lightSheen ??= BuildTopSheenBrush(isLight: true))
                : (_darkSheen ??= BuildTopSheenBrush(isLight: false));
        }

        public static LinearGradientBrush CreateNeonFrameBorderBrush(Color accent)
        {
            var cyan = Color.FromArgb(0xEC, 0x38, 0xBD, 0xF8);
            var mid = Color.FromArgb(0xF0, accent.R, accent.G, accent.B);
            var violet = Color.FromArgb(0xEC, 0xA8, 0x55, 0xF7);
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            brush.GradientStops.Add(new GradientStop(cyan, 0.0));
            brush.GradientStops.Add(new GradientStop(mid, 0.5));
            brush.GradientStops.Add(new GradientStop(violet, 1.0));
            brush.Freeze();
            return brush;
        }

        public static LinearGradientBrush CreateAnimatedRainbowRimBrush(bool animate = true)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x38, 0xBD, 0xF8), 0.00));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x81, 0x8C, 0xF8), 0.33));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xF4, 0x72, 0xB6), 0.66));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x34, 0xD3, 0x99), 1.00));

            if (animate)
            {
                var dur = TimeSpan.FromSeconds(2.8);
                int fps = RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly ? 24 : 30;
                var startAnim = new PointAnimation
                {
                    From = new Point(0, 0),
                    To = new Point(1, 0.2),
                    Duration = dur,
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever
                };
                var endAnim = new PointAnimation
                {
                    From = new Point(1, 1),
                    To = new Point(0, 0.8),
                    Duration = dur,
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever
                };
                Timeline.SetDesiredFrameRate(startAnim, fps);
                Timeline.SetDesiredFrameRate(endAnim, fps);
                brush.BeginAnimation(LinearGradientBrush.StartPointProperty, startAnim);
                brush.BeginAnimation(LinearGradientBrush.EndPointProperty, endAnim);
            }
            return brush;
        }

        public static void StopRainbowRimAnimation(Brush? brush)
        {
            if (brush is LinearGradientBrush { IsFrozen: false } lgb)
            {
                lgb.BeginAnimation(LinearGradientBrush.StartPointProperty, null);
                lgb.BeginAnimation(LinearGradientBrush.EndPointProperty, null);
            }
        }

        public static LinearGradientBrush CreateGlassTileBackground(bool isLight)
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            if (isLight)
            {
                b.GradientStops.Add(new GradientStop(Color.FromArgb(0x9C, 0xF8, 0xFA, 0xFC), 0.0));
                b.GradientStops.Add(new GradientStop(Color.FromArgb(0x6E, 0xE2, 0xE8, 0xF0), 1.0));
            }
            else
            {
                b.GradientStops.Add(new GradientStop(Color.FromArgb(0x82, 0x24, 0x2E, 0x42), 0.0));
                b.GradientStops.Add(new GradientStop(Color.FromArgb(0x58, 0x18, 0x20, 0x30), 1.0));
            }
            b.Freeze();
            return b;
        }

        public static LinearGradientBrush CreateGlassPanelBackground(bool isLight)
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            if (isLight)
            {
                b.GradientStops.Add(new GradientStop(Color.FromArgb(0xC8, 0xF8, 0xFA, 0xFC), 0.0));
                b.GradientStops.Add(new GradientStop(Color.FromArgb(0xA0, 0xE2, 0xE8, 0xF0), 1.0));
            }
            else
            {
                b.GradientStops.Add(new GradientStop(Color.FromArgb(0xB2, 0x11, 0x18, 0x27), 0.0));
                b.GradientStops.Add(new GradientStop(Color.FromArgb(0x8C, 0x0B, 0x11, 0x20), 1.0));
            }
            b.Freeze();
            return b;
        }

        public static void ApplyGroupBackground(Border groupBorder, KeycapSettings kc, Color accentColor, bool setPadding = true)
        {
            if (!kc.BackgroundEnabled || kc.TransparentFill)
            {
                groupBorder.Background = Brushes.Transparent;
                groupBorder.BorderBrush = Brushes.Transparent;
                groupBorder.BorderThickness = new Thickness(0);
                if (setPadding) groupBorder.Padding = new Thickness(0);
                return;
            }

            groupBorder.CornerRadius = new CornerRadius(Math.Max(6, kc.BorderRadius + 4));
            if (setPadding) groupBorder.Padding = new Thickness(10, 7, 10, 7);

            string style = kc.BackgroundStyle?.ToLowerInvariant() ?? "solid";
            switch (style)
            {
                case "frosted-dark":
                    groupBorder.Background = _frostedDarkBg ??= BuildGradient(
                        Color.FromArgb(0xBC, 0x14, 0x1A, 0x26),
                        Color.FromArgb(0x9A, 0x0C, 0x10, 0x1A));
                    groupBorder.BorderBrush = CreateGlassRimBrush(isLight: false);
                    groupBorder.BorderThickness = new Thickness(1.25);
                    break;

                case "frosted-light":
                    groupBorder.Background = _frostedLightBg ??= BuildGradient(
                        Color.FromArgb(0xC8, 0xF8, 0xFA, 0xFC),
                        Color.FromArgb(0xA0, 0xE2, 0xE8, 0xF0));
                    groupBorder.BorderBrush = CreateGlassRimBrush(isLight: true);
                    groupBorder.BorderThickness = new Thickness(1.25);
                    break;

                case "neon-border":
                    groupBorder.Background = _neonDarkBg ??= BuildGradient(
                        Color.FromArgb(0xC8, 0x0B, 0x10, 0x20),
                        Color.FromArgb(0xB0, 0x11, 0x18, 0x27));
                    groupBorder.BorderBrush = CreateNeonFrameBorderBrush(accentColor);
                    groupBorder.BorderThickness = new Thickness(1.6);
                    break;

                case "aurora":
                    groupBorder.Background = _auroraBg ??= BuildAuroraGradient();
                    groupBorder.BorderBrush = CreateGlassRimBrush(isLight: false);
                    groupBorder.BorderThickness = new Thickness(1.25);
                    break;

                default: // "solid"
                    groupBorder.Background = UiHelpers.ParseBrush(kc.BackgroundColor, Color.FromArgb(0xCC, 0x18, 0x18, 0x1B));
                    groupBorder.BorderBrush = Brushes.Transparent;
                    groupBorder.BorderThickness = new Thickness(0);
                    break;
            }
        }

        internal static Color KeycapAccent(KeycapSettings settings) =>
            UiHelpers.ParseColor(settings.HighlightModifier ? settings.ModifierColor : null, Color.FromRgb(0x3A, 0x86, 0xFF));

        public static Border BuildGroupContainer(
            UIElement content,
            KeycapSettings kc,
            Color accentColor,
            Thickness contentPadding)
        {
            var layers = new Grid();
            var backdrop = new Border { IsHitTestVisible = false };
            ApplyGroupBackground(backdrop, kc, accentColor, setPadding: false);

            if (kc.BackgroundEnabled && !kc.TransparentFill && IsGlassBackgroundStyle(kc.BackgroundStyle))
            {
                double outerRadius = backdrop.CornerRadius.TopLeft;
                double inset = Math.Max(1.0, backdrop.BorderThickness.Left);
                var innerRadius = new CornerRadius(Math.Max(0, outerRadius - inset));
                var glassLayers = new Grid();
                glassLayers.Children.Add(new Border { Background = FrostedGrain, CornerRadius = innerRadius });
                glassLayers.Children.Add(new Border
                {
                    Background = CreateTopSheenBrush(IsLightBackgroundStyle(kc.BackgroundStyle)),
                    CornerRadius = innerRadius
                });
                backdrop.Child = glassLayers;
            }

            Panel.SetZIndex(backdrop, 0);
            layers.Children.Add(backdrop);
            var contentWrap = new Border
            {
                Padding = kc.BackgroundEnabled ? contentPadding : new Thickness(0),
                Margin = backdrop.BorderThickness,
                Child = content
            };
            Panel.SetZIndex(contentWrap, 2);
            layers.Children.Add(contentWrap);
            return new Border { Child = layers };
        }

        private static DrawingBrush BuildFrostedGrain()
        {
            var group = new DrawingGroup();

            // Fixed pseudo-random subtle 1px micro-grain dots inside 24x24 tile (alpha 5-9)
            byte[] lightPts =
            {
                1, 2, 7,  5, 0, 6,  9, 4, 8,  14, 1, 5,  19, 3, 7,  22, 6, 6,
                3, 8, 8,  7, 11, 5,  11, 9, 9,  16, 10, 6,  21, 12, 8,  2, 15, 6,
                6, 17, 7,  10, 14, 6,  15, 16, 8,  20, 18, 5,  4, 21, 8,  13, 22, 6,
                18, 20, 7,  23, 23, 6,  0, 13, 5,  8, 20, 5,  17, 6, 8,  12, 15, 5
            };
            byte[] darkPts =
            {
                2, 5, 6,  8, 1, 7,  13, 6, 5,  18, 2, 7,  23, 9, 6,  4, 12, 7,
                9, 15, 5,  15, 13, 7,  20, 7, 6,  1, 19, 7,  7, 22, 5,  11, 20, 7,
                16, 18, 6,  22, 15, 7,  5, 14, 5,  19, 11, 5
            };

            for (int i = 0; i < lightPts.Length; i += 3)
            {
                var brush = new SolidColorBrush(Color.FromArgb(lightPts[i + 2], 255, 255, 255));
                brush.Freeze();
                group.Children.Add(new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(lightPts[i], lightPts[i + 1], 1, 1))));
            }
            for (int i = 0; i < darkPts.Length; i += 3)
            {
                var brush = new SolidColorBrush(Color.FromArgb(darkPts[i + 2], 0, 0, 0));
                brush.Freeze();
                group.Children.Add(new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(darkPts[i], darkPts[i + 1], 1, 1))));
            }
            group.Freeze();

            var drawingBrush = new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 24, 24),
                ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, 24, 24),
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.None
            };
            drawingBrush.Freeze();
            return drawingBrush;
        }

        private static LinearGradientBrush BuildRimBrush(bool isLight, double opacityScale)
        {
            byte A(byte v) => (byte)Math.Clamp(Math.Round(v * opacityScale), 0, 255);
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            if (isLight)
            {
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0xDD), 0xFF, 0xFF, 0xFF), 0.0));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0x60), 0x94, 0xA3, 0xB8), 0.5));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0x35), 0x64, 0x74, 0x8B), 1.0));
            }
            else
            {
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0xAA), 0xFF, 0xFF, 0xFF), 0.0));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0x38), 0xFF, 0xFF, 0xFF), 0.5));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0x18), 0xFF, 0xFF, 0xFF), 1.0));
            }
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush BuildTopSheenBrush(bool isLight)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            if (isLight)
            {
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF), 0.0));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF), 0.36));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.75));
            }
            else
            {
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF), 0.0));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF), 0.36));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.75));
            }
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush BuildGradient(Color c0, Color c1)
        {
            var b = new LinearGradientBrush(c0, c1, new Point(0, 0), new Point(1, 1));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush BuildAuroraGradient()
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0xBC, 0x0E, 0x24, 0x38), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0xB4, 0x1B, 0x16, 0x38), 0.5));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0xBC, 0x11, 0x24, 0x2B), 1.0));
            b.Freeze();
            return b;
        }
    }
}
