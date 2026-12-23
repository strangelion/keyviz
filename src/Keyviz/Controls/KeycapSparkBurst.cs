using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Keyviz.Helpers;

namespace Keyviz.Controls
{
    public sealed class KeycapSparkBurst : FrameworkElement
    {
        private sealed record Spark(double Angle, double Distance, double Delay, double Tail, bool Warm);

        private static readonly Spark[] Sparks =
        {
            new(16, 19, 0.00, 8, false), new(31, 13, 0.13, 4, true),
            new(47, 25, 0.00, 10, false), new(69, 15, 0.07, 5, true),
            new(106, 19, 0.05, 8, false), new(129, 25, 0.03, 9, true),
            new(145, 14, 0.14, 6, false), new(170, 14, 0.09, 5, true),
            new(195, 19, 0.04, 8, false), new(222, 25, 0.00, 10, true),
            new(239, 16, 0.12, 5, false), new(263, 20, 0.05, 7, true),
            new(288, 17, 0.08, 6, false), new(310, 25, 0.01, 10, true),
            new(330, 18, 0.09, 6, false), new(348, 12, 0.15, 4, true)
        };

        private static readonly Pen SparkCore = CreatePen(Colors.White, 0.9);
        private Pen _coolPen = CreatePen(Colors.DeepSkyBlue, 2.1);
        private Pen _warmPen = CreatePen(Colors.Orchid, 2.1);

        private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
            "Progress", typeof(double), typeof(KeycapSparkBurst),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        internal void Play(Color accent, TimeSpan duration)
        {
            _coolPen = CreatePen(KeycapLighting.Toward(accent, Colors.Aqua, 0.56), 2.1);
            _warmPen = CreatePen(KeycapLighting.Toward(accent, Colors.LightPink, 0.67), 2.1);
            var travel = new DoubleAnimation(0, 1, duration) { FillBehavior = FillBehavior.Stop };
            Timeline.SetDesiredFrameRate(travel, 60);
            BeginAnimation(ProgressProperty, travel);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double progress = (double)GetValue(ProgressProperty);
            if (progress <= 0 || progress >= 1 || ActualWidth <= 0 || ActualHeight <= 0) return;

            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            foreach (var spark in Sparks)
            {
                double t = (progress - spark.Delay) / (1 - spark.Delay);
                if (t <= 0 || t >= 1) continue;

                double radians = spark.Angle * Math.PI / 180;
                var direction = new Vector(Math.Cos(radians), Math.Sin(radians));
                double edge = Math.Min(
                    Math.Max(0, center.X - 2) / Math.Max(0.001, Math.Abs(direction.X)),
                    Math.Max(0, center.Y - 2) / Math.Max(0.001, Math.Abs(direction.Y)));
                double outward = 1 - Math.Pow(1 - t, 3);
                var head = center + direction * (edge + 2 + spark.Distance * outward) + new Vector(0, 4 * t * t);
                var tail = head - direction * (spark.Tail * (1 - 0.55 * t));

                double opacity = Math.Min(1, 13 * t) * Math.Pow(1 - t, 1.35);
                dc.PushOpacity(opacity);
                dc.DrawLine(spark.Warm ? _warmPen : _coolPen, tail, head);
                dc.DrawLine(SparkCore, head - direction * (1.4 + 2.0 * (1 - t)), head);
                if (spark.Tail >= 8)
                    dc.DrawEllipse(Brushes.White, null, head, 1.2, 1.2);
                dc.Pop();
            }
        }

        private static Pen CreatePen(Color color, double thickness)
        {
            var pen = new Pen(new SolidColorBrush(color), thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();
            return pen;
        }
    }
}
