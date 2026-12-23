using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Keyviz.Helpers;
using Keyviz.Models;

namespace Keyviz.Controls
{
    public partial class MouseOverlayControl : UserControl
    {
        private AppConfig _config = new AppConfig();
        private bool _wasPressed;

        public MouseOverlayControl()
        {
            InitializeComponent();
        }

        public void ApplyConfig(AppConfig config)
        {
            _config = config;
            var ms = config.Mouse;
            bool visible = ms.ShowClicks || ms.KeepHighlight || ms.ShowIndicator || ms.KeepIndicator;
            Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

            CursorAnchor.Width = ms.ClickSize;
            CursorAnchor.Height = ms.ClickSize;
            ClickRing.Stroke = UiHelpers.ParseBrush(ms.ClickColor, Color.FromRgb(0x00, 0x9D, 0xFF));
            ClickRing.StrokeThickness = Math.Max(2, ms.ClickSize / 22.0);
            ClickRing.Visibility = ms.ShowClicks || ms.KeepHighlight ? Visibility.Visible : Visibility.Collapsed;
            ClickRing.Opacity = ms.KeepHighlight ? 0.85 : 0;

            IndicatorBadge.Width = ms.IndicatorSize;
            IndicatorBadge.Height = ms.IndicatorSize;
            IndicatorBadge.Visibility = ms.ShowIndicator || ms.KeepIndicator ? Visibility.Visible : Visibility.Collapsed;
            IndicatorBadge.Opacity = ms.KeepIndicator ? 0.9 : 0;
            IndicatorOffset.X = ms.IndicatorOffsetX;
            IndicatorOffset.Y = ms.IndicatorOffsetY;

            var accent = UiHelpers.ParseBrush(ms.ClickColor, Color.FromRgb(0x3A, 0x86, 0xFF));
            LeftBtnHighlight.Fill = accent;
            RightBtnHighlight.Fill = accent;
            BackBtnHighlight.Background = accent;
            ForwardBtnHighlight.Background = accent;
            ScrollUpArrow.Stroke = accent;
            ScrollDownArrow.Stroke = accent;
        }

        public void UpdatePosition(double overlayDipX, double overlayDipY)
        {
            if (Visibility != Visibility.Visible) return;
            CursorTransform.X = overlayDipX - CursorAnchor.Width * 0.5;
            CursorTransform.Y = overlayDipY - CursorAnchor.Height * 0.5;
        }

        public void UpdateButtons(bool left, bool right, bool middle, bool back, bool forward, int wheelDir)
        {
            if (Visibility != Visibility.Visible) return;
            var ms = _config.Mouse;
            bool anyPressed = left || right || middle || back || forward;

            if (ms.ShowClicks)
            {
                if (anyPressed && !_wasPressed)
                {
                    AnimateDouble(ClickRing, UIElement.OpacityProperty, 1.0, 90);
                    AnimateDouble(RingScale, ScaleTransform.ScaleXProperty, 0.55, 110);
                    AnimateDouble(RingScale, ScaleTransform.ScaleYProperty, 0.55, 110);
                }
                else if (!anyPressed && _wasPressed)
                {
                    AnimateDouble(ClickRing, UIElement.OpacityProperty, ms.KeepHighlight ? 0.85 : 0.0, 180);
                    AnimateDouble(RingScale, ScaleTransform.ScaleXProperty, 1.0, 180);
                    AnimateDouble(RingScale, ScaleTransform.ScaleYProperty, 1.0, 180);
                }
            }
            _wasPressed = anyPressed;

            if (ms.ShowIndicator || ms.KeepIndicator)
            {
                bool showInd = ms.KeepIndicator || anyPressed || wheelDir != 0;
                IndicatorBadge.Opacity = showInd ? 0.95 : 0;
                LeftBtnHighlight.Opacity = left ? 1.0 : 0.0;
                RightBtnHighlight.Opacity = right ? 1.0 : 0.0;
                BackBtnHighlight.Opacity = back ? 1.0 : 0.0;
                ForwardBtnHighlight.Opacity = forward ? 1.0 : 0.0;
                WheelHighlight.Fill = middle
                    ? UiHelpers.ParseBrush(ms.ClickColor, Color.FromRgb(0x3A, 0x86, 0xFF))
                    : new SolidColorBrush(Color.FromArgb(180, 255, 255, 255));
                ScrollUpArrow.Opacity = wheelDir > 0 ? 1.0 : 0.0;
                ScrollDownArrow.Opacity = wheelDir < 0 ? 1.0 : 0.0;
            }
        }

        private static void AnimateDouble(IAnimatable target, DependencyProperty property, double to, int durationMs)
        {
            var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            target.BeginAnimation(property, anim);
        }
    }
}
