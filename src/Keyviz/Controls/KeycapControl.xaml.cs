using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Keyviz.Helpers;
using Keyviz.Models;

namespace Keyviz.Controls
{
    public partial class KeycapControl : UserControl
    {
        private bool _hasBoundOnce;
        private bool _lastIsPressed;

        public bool HasVectorIcon => IconBox.Visibility == Visibility.Visible && IconBox.Child != null;

        public KeycapControl()
        {
            InitializeComponent();
        }

        private void ApplyPressOffset(double targetY, bool isPressed)
        {
            if (!_hasBoundOnce)
            {
                PressOffset.BeginAnimation(TranslateTransform.YProperty, null);
                PressOffset.Y = targetY;
                return;
            }

            if (isPressed != _lastIsPressed)
            {
                var anim = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(70))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                Timeline.SetDesiredFrameRate(anim, 60);
                PressOffset.BeginAnimation(TranslateTransform.YProperty, anim);
            }
            else if (Math.Abs(PressOffset.Y - targetY) > 0.25)
            {
                PressOffset.BeginAnimation(TranslateTransform.YProperty, null);
                PressOffset.Y = targetY;
            }
        }

        public void Bind(KeyEventItem item, AppConfig config, bool isPressed, GamepadLayoutKind activeGamepadLayout,
            Brush? rainbowRim = null)
        {
            var kc = config.Keycap;
            var style = config.Appearance.KeycapStyle?.ToLowerInvariant() ?? "lowprofile";
            bool hasLiquidGlass = kc.HasLiquidGlass;

            bool isGamepad = item.IsGamepad && item.GamepadButton.HasValue;
            Color primaryColor = UiHelpers.ParseColor(kc.Color, Colors.White);
            Color secondaryColor = UiHelpers.ParseColor(kc.SecondaryColor, Color.FromRgb(0xE2, 0xE2, 0xE2));
            Color textColor = UiHelpers.ParseColor(kc.TextColor, Color.FromRgb(0x11, 0x11, 0x11));
            Color borderColor = UiHelpers.ParseColor(kc.BorderColor, Color.FromRgb(0x1A, 0x1A, 0x1A));

            string label;
            string? symbol = null;

            if (isGamepad)
            {
                var layout = KeyMaps.ResolveGamepadLayout(config.Gamepad.Layout, activeGamepadLayout);
                var visual = KeyMaps.GetGamepadButtonVisual(item.GamepadButton!.Value, layout);
                label = kc.Variant == "text-short" ? visual.ShortLabel : visual.Label;
                if (config.Gamepad.UseFaceButtonColors && visual.IsFaceButton)
                {
                    primaryColor = UiHelpers.ParseColor(visual.ColorHex, primaryColor);
                    secondaryColor = UiHelpers.Darken(primaryColor, 0.25);
                    textColor = Colors.White;
                    borderColor = UiHelpers.Darken(primaryColor, 0.45);
                }
                else
                {
                    primaryColor = UiHelpers.ParseColor(config.Gamepad.AccentColor, Color.FromRgb(0x3A, 0x86, 0xFF));
                    secondaryColor = UiHelpers.Darken(primaryColor, 0.22);
                    textColor = Colors.White;
                    borderColor = UiHelpers.Darken(primaryColor, 0.40);
                }
            }
            else
            {
                var info = KeyMaps.GetDisplayInfo(item.Name);
                label = kc.Variant == "text-short" ? (info.ShortLabel ?? info.Label) : info.Label;
                label = UiHelpers.FormatCaps(label, kc.Caps);
                symbol = info.SecondarySymbol;

                if (item.IsModifier && kc.HighlightModifier)
                {
                    primaryColor = UiHelpers.ParseColor(kc.ModifierColor, Color.FromRgb(0x3A, 0x86, 0xFF));
                    secondaryColor = UiHelpers.ParseColor(kc.ModifierSecondaryColor, UiHelpers.Darken(primaryColor, 0.22));
                    textColor = UiHelpers.ParseColor(kc.ModifierTextColor, Colors.White);
                    borderColor = UiHelpers.ParseColor(kc.ModifierBorderColor, UiHelpers.Darken(primaryColor, 0.38));
                }

                if (kc.ShowIcon && KeycapIcons.HasIcon(item.Name) && (kc.Variant == "icon" || item.IsArrow))
                {
                    label = string.Empty;
                }
            }

            // Ensure legible foreground in Neon style when textColor would be too dark on obsidian core
            Color effectiveTextColor = textColor;
            if (style == "neon")
            {
                double txtLum = (0.299 * effectiveTextColor.R + 0.587 * effectiveTextColor.G + 0.114 * effectiveTextColor.B) / 255.0;
                if (txtLum < 0.35)
                {
                    effectiveTextColor = Color.FromRgb(
                        (byte)Math.Min(255, primaryColor.R + (255 - primaryColor.R) * 0.45),
                        (byte)Math.Min(255, primaryColor.G + (255 - primaryColor.G) * 0.45),
                        (byte)Math.Min(255, primaryColor.B + (255 - primaryColor.B) * 0.45));
                }
            }

            if (hasLiquidGlass && effectiveTextColor == Color.FromRgb(0x11, 0x11, 0x11))
                effectiveTextColor = Color.FromRgb(0xF4, 0xF9, 0xFF);

            double fontSize = kc.FontSize;
            var textBrush = UiHelpers.GetFrozenBrush(effectiveTextColor);

            LabelText.FontSize = fontSize;
            LabelText.Foreground = textBrush;
            LabelText.Text = label;
            LabelText.Visibility = string.IsNullOrEmpty(label) ? Visibility.Collapsed : Visibility.Visible;
            LabelGrid.Visibility = LabelText.Visibility;

            bool hasLabel = !string.IsNullOrEmpty(label);
            bool showVector = kc.ShowIcon && !isGamepad && KeycapIcons.HasIcon(item.Name);
            if (showVector)
            {
                double iconSize = hasLabel ? Math.Max(12, fontSize * 0.78) : Math.Max(14, fontSize * 1.02);
                IconBox.Child = KeycapIcons.CreateIcon(item.Name, textBrush);
                IconBox.Width = iconSize;
                IconBox.Height = iconSize;
                IconBox.Visibility = Visibility.Visible;
            }
            else
            {
                IconBox.Child = null;
                IconBox.Visibility = Visibility.Collapsed;
            }

            // Apply IconAlignment ("flex-start" | "center" | "flex-end")
            string iconAlign = kc.IconAlignment?.ToLowerInvariant() ?? "flex-end";
            double iconGap = Math.Max(4, fontSize * 0.22);
            LabelStack.Children.Clear();
            if (iconAlign == "center")
            {
                LabelStack.Orientation = Orientation.Vertical;
                IconBox.Margin = hasLabel ? new Thickness(0, 0, 0, 2) : new Thickness(0);
                LabelStack.Children.Add(IconBox);
                LabelStack.Children.Add(LabelGrid);
            }
            else if (iconAlign == "flex-start")
            {
                LabelStack.Orientation = Orientation.Horizontal;
                IconBox.Margin = hasLabel ? new Thickness(0, 0, iconGap, 0) : new Thickness(0);
                LabelStack.Children.Add(IconBox);
                LabelStack.Children.Add(LabelGrid);
            }
            else // flex-end
            {
                LabelStack.Orientation = Orientation.Horizontal;
                IconBox.Margin = hasLabel ? new Thickness(iconGap, 0, 0, 0) : new Thickness(0);
                LabelStack.Children.Add(LabelGrid);
                LabelStack.Children.Add(IconBox);
            }

            // Apply 9-grid TextAlignment
            var (textH, textV) = UiHelpers.ParseAlignment(kc.TextAlignment);
            LabelStack.HorizontalAlignment = textH;
            LabelStack.VerticalAlignment = textV;

            if (kc.ShowSymbol && !string.IsNullOrEmpty(symbol) && !isGamepad)
            {
                SymbolText.Text = symbol;
                SymbolText.FontSize = Math.Max(9, fontSize * 0.36);
                SymbolText.Foreground = textBrush;
                SymbolText.Visibility = Visibility.Visible;
            }
            else
            {
                SymbolText.Visibility = Visibility.Collapsed;
            }

            double radius = isGamepad && label.Length <= 2 ? Math.Max(kc.BorderRadius, fontSize * 0.75) : kc.BorderRadius;
            double padX = isGamepad && label.Length <= 2 ? fontSize * 0.45 : fontSize * 0.5;
            double padY = fontSize * 0.22;
            ContentGrid.Margin = new Thickness(padX, padY, padX, padY);
            ContentGrid.MinWidth = fontSize * 1.45;
            double faceHeight = fontSize * 1.35;
            if (hasLabel && kc.ShowIcon && iconAlign == "center" &&
                !string.Equals(kc.Variant, "icon", StringComparison.OrdinalIgnoreCase))
            {
                // Reserve the same height on plain letters as on keys with an icon above their label.
                LabelText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double iconHeight = Math.Ceiling(Math.Max(12, fontSize * 0.78));
                faceHeight = Math.Max(faceHeight, iconHeight + Math.Ceiling(LabelText.DesiredSize.Height) + 2);
            }
            ContentGrid.MinHeight = faceHeight;

            Brush faceBrush;
            if (kc.UseGradient)
            {
                var grad = new LinearGradientBrush(primaryColor, secondaryColor, new Point(0, 0), new Point(0, 1));
                grad.Freeze();
                faceBrush = grad;
            }
            else
            {
                faceBrush = UiHelpers.GetFrozenBrush(primaryColor);
            }

            OuterShell.CornerRadius = new CornerRadius(radius);
            InnerFace.CornerRadius = new CornerRadius(Math.Max(0, radius - 2));
            GlassGrainLayer.CornerRadius = InnerFace.CornerRadius;
            GlassSheen.CornerRadius = InnerFace.CornerRadius;
            RippleRing.CornerRadius = OuterShell.CornerRadius;

            // Reset optional glass overlays
            GlassGrainLayer.Visibility = Visibility.Collapsed;
            GlassSheen.Visibility = Visibility.Collapsed;

            switch (style)
            {
                case "minimal":
                    OuterShell.Background = Brushes.Transparent;
                    OuterShell.BorderThickness = new Thickness(0);
                    OuterShell.Padding = new Thickness(0);
                    OuterShell.Effect = null;
                    InnerFace.Background = Brushes.Transparent;
                    InnerFace.BorderThickness = new Thickness(0);
                    ApplyPressOffset(isPressed ? 1.5 : 0, isPressed);
                    break;

                case "laptop":
                    OuterShell.Background = faceBrush;
                    OuterShell.BorderBrush = new SolidColorBrush(borderColor);
                    OuterShell.BorderThickness = kc.BorderEnabled ? new Thickness(kc.BorderWidth) : new Thickness(0);
                    OuterShell.Padding = new Thickness(0);
                    OuterShell.Effect = null;
                    InnerFace.Background = Brushes.Transparent;
                    InnerFace.BorderThickness = new Thickness(0);
                    ApplyPressOffset(isPressed ? 2 : 0, isPressed);
                    break;

                case "pbt":
                    var bevelColor = UiHelpers.Darken(primaryColor, 0.22);
                    OuterShell.Background = new SolidColorBrush(bevelColor);
                    OuterShell.BorderBrush = new SolidColorBrush(borderColor);
                    OuterShell.BorderThickness = kc.BorderEnabled ? new Thickness(kc.BorderWidth) : new Thickness(0);
                    OuterShell.Padding = new Thickness(fontSize * 0.14, fontSize * 0.08, fontSize * 0.14, fontSize * 0.24);
                    OuterShell.Effect = null;
                    InnerFace.Background = faceBrush;
                    InnerFace.BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
                    InnerFace.BorderThickness = new Thickness(1);
                    ApplyPressOffset(isPressed ? 3 : 0, isPressed);
                    break;

                case "glass":
                {
                    double lum = (0.299 * primaryColor.R + 0.587 * primaryColor.G + 0.114 * primaryColor.B) / 255.0;
                    bool isLightGlass = lum > 0.58;
                    byte topAlpha = isPressed ? (byte)0xB2 : (isLightGlass ? (byte)0x92 : (byte)0x8E);
                    byte botAlpha = isPressed ? (byte)0x80 : (isLightGlass ? (byte)0x62 : (byte)0x5C);

                    var glassTop = Color.FromArgb(topAlpha, primaryColor.R, primaryColor.G, primaryColor.B);
                    var glassBot = Color.FromArgb(botAlpha, secondaryColor.R, secondaryColor.G, secondaryColor.B);
                    var glassBg = new LinearGradientBrush(glassTop, glassBot, new Point(0, 0), new Point(1, 1));
                    if (glassBg.CanFreeze) glassBg.Freeze();

                    var lipColor = UiHelpers.Darken(primaryColor, 0.35);
                    OuterShell.Background = new SolidColorBrush(Color.FromArgb(0x66, lipColor.R, lipColor.G, lipColor.B));
                    OuterShell.BorderBrush = isPressed
                        ? new SolidColorBrush(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF))
                        : GlassBrushes.CreateGlassRimBrush(isLightGlass);
                    OuterShell.BorderThickness = new Thickness(kc.BorderEnabled ? Math.Max(1.0, kc.BorderWidth * 0.65) : 1.0);
                    OuterShell.Padding = new Thickness(0, 0, 0, 2.0);
                    OuterShell.Effect = null;

                    InnerFace.Background = glassBg;
                    InnerFace.BorderBrush = new SolidColorBrush(Color.FromArgb(isPressed ? (byte)0x66 : (byte)0x38, 255, 255, 255));
                    InnerFace.BorderThickness = new Thickness(0.75);

                    GlassGrainLayer.Background = GlassBrushes.FrostedGrain;
                    GlassGrainLayer.Visibility = Visibility.Visible;
                    GlassSheen.Background = GlassBrushes.CreateTopSheenBrush(isLightGlass);
                    GlassSheen.Visibility = Visibility.Visible;
                    ApplyPressOffset(isPressed ? 2.0 : 0, isPressed);
                    break;
                }

                case "neon":
                {
                    var coreBg = new SolidColorBrush(Color.FromArgb(0xDF, 0x09, 0x0D, 0x1A));
                    if (coreBg.CanFreeze) coreBg.Freeze();
                    OuterShell.Background = coreBg;
                    OuterShell.BorderBrush = new SolidColorBrush(primaryColor);
                    OuterShell.BorderThickness = new Thickness(Math.Max(1.6, kc.BorderEnabled ? kc.BorderWidth : 1.6));
                    OuterShell.Padding = new Thickness(1.5);
                    OuterShell.Effect = null;

                    var neonWash = new LinearGradientBrush(
                        Color.FromArgb(isPressed ? (byte)0x38 : (byte)0x16, primaryColor.R, primaryColor.G, primaryColor.B),
                        Color.FromArgb(isPressed ? (byte)0x6E : (byte)0x46, primaryColor.R, primaryColor.G, primaryColor.B),
                        new Point(0, 0),
                        new Point(0, 1));
                    if (neonWash.CanFreeze) neonWash.Freeze();

                    InnerFace.Background = neonWash;
                    InnerFace.BorderBrush = new SolidColorBrush(Color.FromArgb(isPressed ? (byte)0xB8 : (byte)0x70, primaryColor.R, primaryColor.G, primaryColor.B));
                    InnerFace.BorderThickness = new Thickness(1);
                    ApplyPressOffset(isPressed ? 2.0 : 0, isPressed);
                    break;
                }

                case "capsule":
                {
                    double pillRadius = Math.Max(radius, fontSize * 0.85);
                    OuterShell.CornerRadius = new CornerRadius(pillRadius);
                    InnerFace.CornerRadius = new CornerRadius(Math.Max(2, pillRadius - 1.5));
                    GlassSheen.CornerRadius = InnerFace.CornerRadius;
                    RippleRing.CornerRadius = OuterShell.CornerRadius;

                    var capLip = UiHelpers.Darken(primaryColor, 0.24);
                    OuterShell.Background = new SolidColorBrush(capLip);
                    OuterShell.BorderBrush = GlassBrushes.CreateGlassRimBrush(isLight: false, 0.85);
                    OuterShell.BorderThickness = new Thickness(kc.BorderEnabled ? Math.Max(1.0, kc.BorderWidth * 0.6) : 1.0);
                    OuterShell.Padding = new Thickness(0, 0, 0, 2.5);
                    OuterShell.Effect = null;

                    InnerFace.Background = faceBrush;
                    InnerFace.BorderThickness = new Thickness(0);

                    double lum = (0.299 * primaryColor.R + 0.587 * primaryColor.G + 0.114 * primaryColor.B) / 255.0;
                    GlassSheen.Background = GlassBrushes.CreateTopSheenBrush(lum > 0.58);
                    GlassSheen.Visibility = Visibility.Visible;
                    ApplyPressOffset(isPressed ? 2.0 : 0, isPressed);
                    break;
                }

                default: // lowprofile
                    OuterShell.Background = new SolidColorBrush(UiHelpers.Darken(primaryColor, 0.28));
                    OuterShell.BorderBrush = new SolidColorBrush(borderColor);
                    OuterShell.BorderThickness = kc.BorderEnabled ? new Thickness(kc.BorderWidth) : new Thickness(0);
                    OuterShell.Padding = new Thickness(0, 0, 0, Math.Max(3, fontSize * 0.14));
                    OuterShell.Effect = null;
                    InnerFace.Background = faceBrush;
                    InnerFace.BorderThickness = new Thickness(0);
                    ApplyPressOffset(isPressed ? 2.5 : 0, isPressed);
                    break;
            }

            if (hasLiquidGlass)
            {
                OuterShell.Background = KeycapLighting.LiquidBody;
                OuterShell.BorderBrush = KeycapLighting.LiquidRim;
                OuterShell.BorderThickness = new Thickness(kc.BorderEnabled ? kc.BorderWidth : 0);
                OuterShell.Padding = new Thickness(1.25);
                InnerFace.Background = KeycapLighting.LiquidCaustic;
                InnerFace.BorderBrush = KeycapLighting.LiquidDispersion;
                InnerFace.BorderThickness = new Thickness(kc.BorderEnabled ? 0.85 : 0);
            }
            else if (kc.TransparentFill)
            {
                OuterShell.Background = Brushes.Transparent;
                InnerFace.Background = Brushes.Transparent;
            }

            if (rainbowRim != null)
            {
                // Reuse the shell contour and keep the face inset without a second stroke.
                OuterShell.BorderBrush = rainbowRim;
                if (OuterShell.BorderThickness.Left == 0)
                    OuterShell.BorderThickness = new Thickness(1.6);
                InnerFace.BorderBrush = Brushes.Transparent;
            }

            GlassGrainLayer.CornerRadius = InnerFace.CornerRadius;
            GlassSheen.CornerRadius = InnerFace.CornerRadius;
            ShimmerSurface.CornerRadius = InnerFace.CornerRadius;
            ImpactFlash.CornerRadius = InnerFace.CornerRadius;
            WaveGlow.CornerRadius = RippleRing.CornerRadius;
            RippleEcho.CornerRadius = RippleRing.CornerRadius;

            ContentGrid.Effect = null;
            if (kc.TransparentFill && hasLabel)
            {
                double luminance = 0.299 * effectiveTextColor.R + 0.587 * effectiveTextColor.G + 0.114 * effectiveTextColor.B;
                LabelShadow.Text = label;
                LabelShadow.FontSize = fontSize;
                LabelShadow.Foreground = UiHelpers.GetFrozenBrush(luminance >= 128 ? Colors.Black : Colors.White);
                LabelShadow.Visibility = Visibility.Visible;
            }
            else
            {
                LabelShadow.Visibility = Visibility.Collapsed;
            }

            if (kc.TransparentFill)
            {
                GlassGrainLayer.Visibility = Visibility.Collapsed;
                GlassSheen.Visibility = Visibility.Collapsed;
            }

            if (kc.ShowPressCount && item.PressedCount > 1)
            {
                CountText.Text = $"×{item.PressedCount}";
                CountBadge.Visibility = Visibility.Visible;
            }
            else
            {
                CountBadge.Visibility = Visibility.Collapsed;
            }

            _hasBoundOnce = true;
            _lastIsPressed = isPressed;
        }

        internal void PlayEffect(string effectKind, Color accentColor, int durationMs)
        {
            string effects = EffectPicker.Normalize(effectKind);
            foreach (var effect in effects.Split(','))
            {
                switch (effect)
                {
                    case "shimmer": PlayShimmer(durationMs); break;
                    case "ripple": PlayRipple(accentColor, durationMs); break;
                    case "double-ripple": PlayDoubleRipple(accentColor, durationMs); break;
                    case "pulse": PlayPressPulse(durationMs); break;
                    case "impact": PlayImpactFlash(accentColor, durationMs); break;
                    case "sparks": PlaySparks(accentColor, durationMs, !effects.Contains("impact")); break;
                }
            }
            PressLights.Play(OuterShell, effects, accentColor, durationMs);
        }

        public void PlayShimmer(int durationMs)
        {
            var duration = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 225, 355, 780));
            ShimmerTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-0.95, 0.95, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            });
            ShimmerSurface.BeginAnimation(OpacityProperty, Envelope(duration,
                (0.00, 0), (0.18, 0.78), (0.39, 1), (0.76, 0.86), (1.00, 0)));
        }

        public void PlayRipple(Color accentColor, int durationMs)
        {
            var duration = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 250, 410, 750));
            PlayWave(accentColor, duration);
        }

        private void PlayDoubleRipple(Color accentColor, int durationMs)
        {
            var duration = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 430, 590, 1000));
            PlayWave(accentColor, duration);
            var inner = KeycapLighting.Toward(accentColor, Colors.White, 0.58);
            RippleEcho.BorderBrush = KeycapLighting.EffectRim(inner);
            AnimateExpansion(RippleEcho, RippleEchoScale, 0.88, 1.34,
                TimeSpan.FromMilliseconds(duration.TotalMilliseconds * 0.72), delayMs: 68);
        }

        private void PlayWave(Color accentColor, TimeSpan duration)
        {
            RippleRing.BorderThickness = new Thickness(2);
            RippleRing.BorderBrush = KeycapLighting.EffectRim(accentColor);
            WaveGlow.BorderBrush = KeycapLighting.EffectRim(accentColor, soft: true);
            AnimateExpansion(WaveGlow, WaveGlowScale, 1.01, 1.59, duration);
            AnimateExpansion(RippleRing, RippleScale, 0.96, 1.55, duration);
        }

        private void PlayImpactFlash(Color accentColor, int durationMs)
        {
            var duration = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 260, 420, 790));
            var light = KeycapLighting.Toward(accentColor, Colors.White, 0.77);
            var flash = new RadialGradientBrush
            {
                Center = new Point(0.48, 0.52),
                GradientOrigin = new Point(0.44, 0.51),
                RadiusX = 0.74,
                RadiusY = 0.74
            };
            flash.GradientStops.Add(new GradientStop(KeycapLighting.Alpha(light, 235), 0));
            flash.GradientStops.Add(new GradientStop(KeycapLighting.Alpha(accentColor, 160), 0.42));
            flash.GradientStops.Add(new GradientStop(KeycapLighting.Alpha(accentColor, 0), 1));
            ImpactFlash.Background = flash;
            ImpactFlash.BeginAnimation(OpacityProperty, Envelope(duration,
                (0.00, 0), (0.09, 1), (0.25, 0.63), (0.54, 0.19), (1.00, 0)));
            PlayWave(accentColor, duration);
            PlayPressPulse(durationMs);
        }

        private void PlaySparks(Color accentColor, int durationMs, bool flash)
        {
            var duration = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 330, 475, 865));
            SparkRays.Play(accentColor, duration);
            if (flash) PlaySparkCore(accentColor, duration);
        }

        private void PlaySparkCore(Color accentColor, TimeSpan duration)
        {
            var core = KeycapLighting.Toward(accentColor, Colors.White, 0.50);
            ImpactFlash.Background = new RadialGradientBrush(KeycapLighting.Alpha(core, 155), KeycapLighting.Alpha(core, 0));
            ImpactFlash.BeginAnimation(OpacityProperty, Envelope(duration,
                (0.00, 0), (0.10, 0.70), (0.37, 0.19), (0.72, 0), (1.00, 0)));
        }

        private void AnimateExpansion(UIElement visual, ScaleTransform scale, double start, double end,
            TimeSpan duration, int delayMs = 0)
        {
            var delay = TimeSpan.FromMilliseconds(delayMs);
            var opacity = Envelope(duration, (0.00, 0), (0.08, 1), (0.40, 0.77), (0.76, 0.34), (1.00, 0));
            opacity.BeginTime = delay;
            visual.BeginAnimation(OpacityProperty, opacity);

            // Bound the outward travel so wide keycaps still fit in the popup's transparent margin.
            double endX = Math.Min(end, 1 + 41 / Math.Max(ActualWidth, 1));
            double endY = Math.Min(end, 1 + 41 / Math.Max(ActualHeight, 1));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(start, endX, duration)
            {
                BeginTime = delay,
                EasingFunction = ease
            });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(start, endY, duration)
            {
                BeginTime = delay,
                EasingFunction = ease
            });
        }

        private static DoubleAnimationUsingKeyFrames Envelope(TimeSpan duration, params (double At, double Value)[] points)
        {
            var animation = new DoubleAnimationUsingKeyFrames { Duration = duration, FillBehavior = FillBehavior.Stop };
            foreach (var (at, value) in points)
                animation.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromPercent(at)));
            Timeline.SetDesiredFrameRate(animation, 60);
            return animation;
        }

        public void PlayPressPulse(int durationMs)
        {
            var dur = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 100, 230, 480));
            PulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, Envelope(dur,
                (0.00, 1), (0.14, 1.09), (0.43, 1.025), (0.68, 0.99), (1.00, 1)));
            PulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, Envelope(dur,
                (0.00, 1), (0.14, 0.90), (0.43, 1.12), (0.68, 0.99), (1.00, 1)));
            var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 };

            if (CountBadge.Visibility == Visibility.Visible)
            {
                BadgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.32, 1.0, dur) { EasingFunction = ease });
                BadgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.32, 1.0, dur) { EasingFunction = ease });
            }
        }
    }
}
