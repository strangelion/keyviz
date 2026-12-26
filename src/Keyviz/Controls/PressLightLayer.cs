using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Shapes;
using Keyviz.Helpers;

namespace Keyviz.Controls
{
    // A single transparent layer per HUD. No changes to key size, transforms or label opacity.
    public sealed class PressLightLayer : FrameworkElement
    {
        private readonly Dictionary<FrameworkElement, long> _bursts = new();
        private readonly HashSet<FrameworkElement> _held = new();
        private readonly Dictionary<FrameworkElement, Outline> _outlines = new();
        private string _effects = "none";
        private Color _accent;
        private bool _orbit, _aurora, _stars, _ripple, _rainbow, _prismGlow, _neonScan, _ticking;
        private int _duration = 660;
        private long _lastRenderMs;
        private Pen? _rim;
        private Pen _wave = new(Brushes.White, 1.5);
        private RadialGradientBrush _glow = new();
        private Brush _light = Brushes.Transparent;
        private static readonly Brush Cyan = Brushes.Aqua;
        private static readonly Brush Pink = Brushes.HotPink;

        public PressLightLayer()
        {
            Unloaded += (_, _) => Clear();
        }

        public void Clear()
        {
            _held.Clear();
            _outlines.Clear();
            _bursts.Clear();
            GlassBrushes.StopRainbowRimAnimation(_rim?.Brush);
            _rim = null;
            Stop();
            InvalidateVisual();
        }

        public void Configure(string? effects, Color accent, bool stream = false)
        {
            effects ??= "none";
            if (_effects == effects && _accent == accent) return;
            Clear();
            _effects = effects;
            _accent = accent;
            var ids = new HashSet<string>(effects.Split(','));
            _orbit = ids.Contains("orbit");
            _aurora = ids.Contains("aurora");
            _stars = ids.Contains("stars");
            _prismGlow = ids.Contains("prism-glow");
            _neonScan = ids.Contains("neon-scan");
            _ripple = !stream && ids.Contains("ripple");
            _rainbow = !stream && ids.Contains("rainbow-rim");
            _light = new SolidColorBrush(accent);
            _wave = new Pen(_light, 1.7);
            _glow = new RadialGradientBrush
            {
                GradientStops = new GradientStopCollection
                {
                    new(KeycapLighting.Alpha(accent, 0), 0),
                    new(KeycapLighting.Alpha(accent, 80), .45),
                    new(Color.FromArgb(205, 75, 254, 255), .72),
                    new(Color.FromArgb(175, 208, 90, 255), .88),
                    new(KeycapLighting.Alpha(accent, 0), 1)
                }
            };
            _glow.Freeze();
        }

        public void Play(FrameworkElement target, string effects, Color accent, int durationMs)
        {
            Configure(effects, accent, stream: true);
            _duration = Math.Clamp(durationMs + 460, 580, 1000);
            Start(target);
        }

        public void Update(FrameworkElement target, bool pressed)
        {
            if (_effects == "none") return;
            if (pressed)
            {
                if (!_held.Add(target))
                {
                    if (_rainbow && target is Ellipse) InvalidateVisual();
                    return;
                }
                if (_rainbow) _rim ??= new Pen(GlassBrushes.CreateAnimatedRainbowRimBrush(), 3.8);
                Start(target);
            }
            else if (!_held.Remove(target)) return;
            if (_held.Count == 0)
            {
                GlassBrushes.StopRainbowRimAnimation(_rim?.Brush);
                _rim = null;
            }
            InvalidateVisual();
        }

        private void Start(FrameworkElement target)
        {
            if (!_orbit && !_aurora && !_stars && !_ripple && !_prismGlow && !_neonScan) return;
            _bursts[target] = Environment.TickCount64;
            if (_ticking) return;
            CompositionTarget.Rendering += OnFrame;
            _ticking = true;
        }

        private void OnFrame(object? sender, EventArgs args)
        {
            long now = Environment.TickCount64;
            foreach (var (target, start) in _bursts)
                if (now - start >= _duration) _bursts.Remove(target);
            if (_bursts.Count == 0)
            {
                InvalidateVisual();
                Stop();
                return;
            }
            if (RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly && now - _lastRenderMs < 30)
            {
                return;
            }
            _lastRenderMs = now;
            InvalidateVisual();
        }

        private void Stop()
        {
            if (!_ticking) return;
            CompositionTarget.Rendering -= OnFrame;
            _ticking = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            long now = Environment.TickCount64;
            if (_rim != null)
                foreach (var target in _held) Draw(dc, target, 1);
            foreach (var (target, start) in _bursts)
                Draw(dc, target, Math.Clamp((now - start) / (double)_duration, 0, 1));
        }

        // Sample each real perimeter once, including curved mouse sectors and asymmetric D-pad corners.
        private sealed class Outline
        {
            public readonly Size Size;
            public readonly CornerRadius Corners;
            public readonly Geometry Shape;
            private Point[]? _points;

            public Outline(FrameworkElement target, CornerRadius corners)
            {
                Size = target.RenderSize;
                Corners = corners;
                Shape = target switch
                {
                    Path path => path.RenderedGeometry,
                    Ellipse => new EllipseGeometry(new Rect(Size)),
                    _ => RoundedBox(Size, corners)
                };
            }

            public Point At(double fraction)
            {
                if (_points == null)
                {
                    _points = new Point[96];
                    var pathGeometry = Shape.GetFlattenedPathGeometry();
                    for (int j = 0; j < _points.Length; j++)
                        pathGeometry.GetPointAtFractionLength(j / (double)_points.Length, out _points[j], out _);
                }
                double index = (fraction - Math.Floor(fraction)) * _points.Length;
                int i = (int)index;
                Point start = _points[i % _points.Length];
                return start + (_points[(i + 1) % _points.Length] - start) * (index - i);
            }

            public Point InsetAt(double fraction, double inset)
            {
                var point = At(fraction);
                Vector tangent = At(fraction + .008) - At(fraction - .008);
                if (tangent.Length < .001) return point;
                tangent.Normalize();
                var offset = new Vector(-tangent.Y, tangent.X) * inset;
                return Shape.FillContains(point + offset) ? point + offset : point - offset;
            }

            private static Geometry RoundedBox(Size size, CornerRadius corners)
            {
                double w = size.Width, h = size.Height, limit = Math.Min(w, h) / 2;
                double tl = Math.Min(limit, corners.TopLeft), tr = Math.Min(limit, corners.TopRight);
                double bl = Math.Min(limit, corners.BottomLeft), br = Math.Min(limit, corners.BottomRight);
                if (tl == tr && tr == bl && bl == br)
                    return new RectangleGeometry(new Rect(size), tl, tl);

                var shape = new StreamGeometry();
                using (var c = shape.Open())
                {
                    c.BeginFigure(new Point(tl, 0), true, true);
                    c.LineTo(new Point(w-tr, 0), true, false);
                    c.QuadraticBezierTo(new Point(w, 0), new Point(w, tr), true, false);
                    c.LineTo(new Point(w, h-br), true, false);
                    c.QuadraticBezierTo(new Point(w, h), new Point(w-br, h), true, false);
                    c.LineTo(new Point(bl, h), true, false);
                    c.QuadraticBezierTo(new Point(0, h), new Point(0, h-bl), true, false);
                    c.LineTo(new Point(0, tl), true, false);
                    c.QuadraticBezierTo(new Point(0, 0), new Point(tl, 0), true, false);
                }
                shape.Freeze();
                return shape;
            }
        }

        private void Draw(DrawingContext dc, FrameworkElement target, double t)
        {
            if (!target.IsVisible || target.ActualWidth < 1 || target.ActualHeight < 1) return;
            CornerRadius corners = target is Border border ? border.CornerRadius : default;
            if (!_outlines.TryGetValue(target, out var outline) ||
                outline.Size != target.RenderSize || outline.Corners != corners)
                _outlines[target] = outline = new Outline(target, corners);

            var origin = target.TranslatePoint(new Point(), this);
            // The mouse lives inside a second Viewbox, so translation alone would overshoot its buttons.
            Vector dx = target.TranslatePoint(new Point(1, 0), this) - origin;
            Vector dy = target.TranslatePoint(new Point(0, 1), this) - origin;
            dc.PushTransform(new MatrixTransform(dx.X, dx.Y, dy.X, dy.Y, origin.X, origin.Y));
            if (t >= 1)
            {
                if (_rim != null && _held.Contains(target))
                {
                    dc.PushClip(outline.Shape);
                    dc.DrawGeometry(null, _rim, outline.Shape);
                    dc.Pop();
                }
            }
            else
            {
                // The analog triggers sit just above the bumpers, with no clearance for an outer wave.
                bool compact = target is Path || target.ActualHeight <= 16 ||
                               (target.ActualHeight <= 22 && target.ActualWidth > 2 * target.ActualHeight);
                if (compact) dc.PushClip(outline.Shape);
                DrawBurst(dc, outline, t, compact);
                if (compact) dc.Pop();
            }
            dc.Pop();
        }

        private void DrawBurst(DrawingContext dc, Outline outline, double t, bool compact)
        {
            var bounds = outline.Shape.Bounds;
            if (bounds.IsEmpty) return;
            double a = bounds.Width / 2, b = bounds.Height / 2;
            var center = new Point(bounds.Left + a, bounds.Top + b);
            double r = Math.Min(a, b);
            double ease = 1 - Math.Pow(1 - t, 3);
            double strength = 1 - t * t;
            if (_aurora && compact)
            {
                // Sweep light along narrow, curved surfaces instead of projecting an oval across them.
                var band = new LinearGradientBrush
                {
                    StartPoint = new Point(1.8 * t - .8, .4),
                    EndPoint = new Point(1.8 * t, .6),
                    GradientStops = _glow.GradientStops
                };
                dc.PushOpacity(.75 * strength);
                dc.DrawGeometry(band, null, outline.Shape);
                dc.Pop();
            }
            else if (_aurora)
            {
                dc.PushClip(outline.Shape);
                dc.PushOpacity(strength * (_orbit ? .72 : .95));
                double scale = .58 + .83 * ease;
                dc.DrawEllipse(_glow, null, center, a * scale, b * scale);
                dc.Pop();
                dc.Pop();
            }
            if (_ripple && compact)
            {
                dc.PushOpacity(.6 * (1 - t));
                dc.DrawGeometry(null, new Pen(Cyan, 1 + 10 * ease), outline.Shape);
                dc.Pop();
            }
            else if (_ripple)
            {
                dc.PushOpacity(1 - t);
                const double growth = 4.8;
                dc.PushTransform(new ScaleTransform(1 + growth * ease / a, 1 + growth * ease / b, center.X, center.Y));
                dc.DrawGeometry(null, _wave, outline.Shape);
                dc.Pop();
                dc.Pop();
            }
            if (_orbit)
            {
                for (int side = 0; side < 2; side++)
                {
                    for (int i = 9; i >= 0; i--)
                    {
                        double position = side * .5 + 1.25 * t - i * .018;
                        var p = compact ? outline.InsetAt(position, 1.45) : outline.At(position);
                        double size = Math.Clamp(r * .19, 1.55, 3.4) * (1 - i / 12d);
                        dc.PushOpacity(strength * (1 - i / 10d));
                        dc.DrawEllipse(i == 0 ? Brushes.White : side == 0 ? Cyan : Pink, null, p, size, size);
                        dc.Pop();
                    }
                }
            }
            if (_stars)
            {
                dc.PushOpacity(strength);
                int count = compact ? 3 : _orbit ? 4 : 7;
                for (int i = 0; i < count; i++)
                {
                    double position = (i + .22) / count;
                    Point p = compact ? outline.InsetAt(position, 1 + 3 * ease) : outline.At(position);
                    if (!compact)
                    {
                        Vector direction = p - center;
                        if (direction.Length > 0) direction.Normalize();
                        p += direction * (7 * ease - 1);
                        p.Y -= t * 5;
                    }
                    double size = (2.3 + i % 3) * Math.Sin(Math.PI * Math.Sqrt(t)) * (compact ? .75 : 1);
                    Brush color = i % 3 == 0 ? Brushes.White : i % 3 == 1 ? _light : Cyan;
                    dc.DrawEllipse(color, null, p, size, size * .26);
                    dc.DrawEllipse(color, null, p, size * .26, size * 1.24);
                }
                dc.Pop();
            }
            if (_prismGlow)
            {
                double spread = (1.0 - Math.Pow(1.0 - t, 2.5)) * (compact ? 2.4 : 6.0);
                double fade = Math.Sin(Math.PI * Math.Pow(t, 0.72));
                if (fade > 0.02)
                {
                    var cyanPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(195 * fade), 0x22, 0xD3, 0xEE)), 1.6);
                    var magentaPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(185 * fade), 0xEC, 0x48, 0x99)), 1.6);
                    var goldPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(165 * fade), 0xFB, 0xBF, 0x24)), 1.3);

                    dc.PushTransform(new TranslateTransform(-spread * 0.65, -spread * 0.45));
                    dc.DrawGeometry(null, cyanPen, outline.Shape);
                    dc.Pop();

                    dc.PushTransform(new TranslateTransform(spread * 0.65, spread * 0.45));
                    dc.DrawGeometry(null, magentaPen, outline.Shape);
                    dc.Pop();

                    dc.PushTransform(new TranslateTransform(0, -spread * 0.35));
                    dc.DrawGeometry(null, goldPen, outline.Shape);
                    dc.Pop();
                }
            }
            if (_neonScan)
            {
                double fade = t < 0.15 ? t / 0.15 : (1.0 - t) / 0.85;
                if (fade > 0.02)
                {
                    dc.PushClip(outline.Shape);
                    double scanY = bounds.Top - 4 + (bounds.Height + 8) * ease;
                    var trailRect = new Rect(bounds.Left, scanY - 10, bounds.Width, 12);
                    var trailBrush = new LinearGradientBrush(
                        KeycapLighting.Alpha(_accent, 0),
                        KeycapLighting.Alpha(KeycapLighting.Toward(_accent, Colors.Cyan, 0.5), (byte)(155 * fade)),
                        new Point(0, 0), new Point(0, 1));
                    dc.DrawRectangle(trailBrush, null, trailRect);
                    var beamPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(240 * fade), 0xE0, 0xFC, 0xFF)), 1.8);
                    dc.DrawLine(beamPen, new Point(bounds.Left, scanY), new Point(bounds.Right, scanY));
                    dc.Pop();
                }
            }
        }
    }
}
