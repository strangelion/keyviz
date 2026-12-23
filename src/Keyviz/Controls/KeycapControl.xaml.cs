using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Keyviz.Helpers;
using Keyviz.Models;

namespace Keyviz.Controls
{
    public partial class KeycapControl : UserControl
    {
        private bool _hasBoundOnce;
        private bool _lastIsPressed;
        private static readonly DropShadowEffect LightTextHalo = CreateTextHalo(Colors.Black);
        private static readonly DropShadowEffect DarkTextHalo = CreateTextHalo(Colors.White);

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

        public void Bind(KeyEventItem item, AppConfig config, bool isPressed, GamepadLayoutKind activeGamepadLayout)
        {
            var kc = config.Keycap;
            var style = config.Appearance.KeycapStyle?.ToLowerInvariant() ?? "lowprofile";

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

            double fontSize = kc.FontSize;
            var textBrush = new SolidColorBrush(effectiveTextColor);
            if (textBrush.CanFreeze) textBrush.Freeze();

            LabelText.FontSize = fontSize;
            LabelText.Foreground = textBrush;
            LabelText.Text = label;
            LabelText.Visibility = string.IsNullOrEmpty(label) ? Visibility.Collapsed : Visibility.Visible;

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
                LabelStack.Children.Add(LabelText);
            }
            else if (iconAlign == "flex-start")
            {
                LabelStack.Orientation = Orientation.Horizontal;
                IconBox.Margin = hasLabel ? new Thickness(0, 0, iconGap, 0) : new Thickness(0);
                LabelStack.Children.Add(IconBox);
                LabelStack.Children.Add(LabelText);
            }
            else // flex-end
            {
                LabelStack.Orientation = Orientation.Horizontal;
                IconBox.Margin = hasLabel ? new Thickness(iconGap, 0, 0, 0) : new Thickness(0);
                LabelStack.Children.Add(LabelText);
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
            ContentGrid.MinHeight = fontSize * 1.35;

            Brush faceBrush = kc.UseGradient
                ? new LinearGradientBrush(primaryColor, secondaryColor, new Point(0, 0), new Point(0, 1))
                : new SolidColorBrush(primaryColor);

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

            GlassGrainLayer.CornerRadius = InnerFace.CornerRadius;
            GlassSheen.CornerRadius = InnerFace.CornerRadius;
            ShimmerSurface.CornerRadius = InnerFace.CornerRadius;
            ImpactFlash.CornerRadius = InnerFace.CornerRadius;
            RippleEcho.CornerRadius = RippleRing.CornerRadius;

            if (kc.TransparentFill)
            {
                OuterShell.Background = Brushes.Transparent;
                InnerFace.Background = Brushes.Transparent;
                GlassGrainLayer.Visibility = Visibility.Collapsed;
                GlassSheen.Visibility = Visibility.Collapsed;
                double luminance = 0.299 * effectiveTextColor.R + 0.587 * effectiveTextColor.G + 0.114 * effectiveTextColor.B;
                ContentGrid.Effect = luminance >= 128 ? LightTextHalo : DarkTextHalo;
            }
            else
            {
                ContentGrid.Effect = null;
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

        private static DropShadowEffect CreateTextHalo(Color color)
        {
            var halo = new DropShadowEffect { Color = color, BlurRadius = 5, ShadowDepth = 0, Opacity = 1 };
            halo.Freeze();
            return halo;
        }

        internal void PlayEffect(string effectKind, Color accentColor, int durationMs)
        {
            switch (effectKind)
            {
                case "shimmer":
                    PlayShimmer(durationMs);
                    break;
                case "ripple":
                    PlayRipple(accentColor, durationMs);
                    break;
                case "double-ripple":
                    PlayDoubleRipple(accentColor, durationMs);
                    break;
                case "pulse":
                    PlayPressPulse(durationMs);
                    break;
                case "impact":
                    PlayImpactFlash(accentColor, durationMs);
                    break;
                case "sparks":
                    PlaySparks(accentColor, durationMs);
                    break;
            }
        }

        public void PlayShimmer(int durationMs)
        {
            var dur = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 160, 260, 620));
            ShimmerTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-1.0, 1.0, dur)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            });

            var opAnim = new DoubleAnimationUsingKeyFrames { Duration = dur, FillBehavior = FillBehavior.Stop };
            opAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromPercent(0.0)));
            opAnim.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0.24)));
            opAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromPercent(0.72)));
            opAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromPercent(1.0)));
            ShimmerSurface.BeginAnimation(OpacityProperty, opAnim);
        }

        public void PlayRipple(Color accentColor, int durationMs)
        {
            var dur = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 160, 320, 640));
            RippleRing.BorderThickness = new Thickness(2.5);
            RippleRing.BorderBrush = new SolidColorBrush(Color.FromRgb(accentColor.R, accentColor.G, accentColor.B));
            AnimateExpansion(RippleRing, RippleScale, 0.98, 1.36, dur);
        }

        private void PlayDoubleRipple(Color accentColor, int durationMs)
        {
            var duration = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 350, 480, 950));
            RippleRing.BorderThickness = new Thickness(3);
            RippleRing.BorderBrush = new SolidColorBrush(Color.FromRgb(accentColor.R, accentColor.G, accentColor.B));
            RippleEcho.BorderBrush = Brushes.White;
            AnimateExpansion(RippleRing, RippleScale, 0.92, 1.55, duration);
            AnimateExpansion(RippleEcho, RippleEchoScale, 0.78, 1.26, TimeSpan.FromMilliseconds(duration.TotalMilliseconds * 0.75));
        }

        private void PlayImpactFlash(Color accentColor, int durationMs)
        {
            var duration = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 200, 340, 740));
            ImpactFlash.Background = new RadialGradientBrush(Colors.White, Color.FromArgb(55, accentColor.R, accentColor.G, accentColor.B));
            ImpactFlash.BeginAnimation(OpacityProperty, new DoubleAnimation(0.95, 0, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
                FillBehavior = FillBehavior.Stop
            });
            PlayPressPulse(durationMs);
        }

        private void PlaySparks(Color accentColor, int durationMs)
        {
            var duration = TimeSpan.FromMilliseconds(Math.Clamp(durationMs + 240, 380, 780));
            SparkRays.Stroke = new LinearGradientBrush(Colors.White, Color.FromRgb(accentColor.R, accentColor.G, accentColor.B), new Point(0, 0), new Point(1, 1));
            AnimateExpansion(SparkRays, SparkScale, 1.06, 1.34, duration);
        }

        private void AnimateExpansion(UIElement visual, ScaleTransform scale, double start, double end, TimeSpan duration)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            visual.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, 0.0, duration)
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
                FillBehavior = FillBehavior.Stop
            });

            // Bound the outward travel so wide keycaps still fit in the popup's transparent margin.
            double endX = Math.Min(end, 1 + 40 / Math.Max(ActualWidth, 1));
            double endY = Math.Min(end, 1 + 40 / Math.Max(ActualHeight, 1));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(start, endX, duration) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(start, endY, duration) { EasingFunction = ease });
        }

        public void PlayPressPulse(int durationMs)
        {
            var dur = TimeSpan.FromMilliseconds(Math.Clamp(durationMs, 120, 240));
            var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 };
            PulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.12, 1.0, dur) { EasingFunction = ease });
            PulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.12, 1.0, dur) { EasingFunction = ease });

            if (CountBadge.Visibility == Visibility.Visible)
            {
                BadgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.32, 1.0, dur) { EasingFunction = ease });
                BadgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.32, 1.0, dur) { EasingFunction = ease });
            }
        }
    }
}
