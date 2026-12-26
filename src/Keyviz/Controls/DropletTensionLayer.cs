using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Keyviz.Helpers;

namespace Keyviz.Controls
{
    /// <summary>
    /// Physics-driven micro-interaction renderer for keycap surface-tension droplets,
    /// caustic liquid splashes, and cyber glitch slices.
    /// Zero idle CPU: only subscribes to CompositionTarget.Rendering while an effect is active.
    /// </summary>
    public sealed class DropletTensionLayer : FrameworkElement
    {
        private bool _dropletActive;
        private long _dropletStartMs;
        private int _dropletDurMs = 680;
        private Color _dropletAccent = Color.FromRgb(0x38, 0xBD, 0xF8);
        private double _dropletRadius = 10;

        private bool _splashActive;
        private long _splashStartMs;
        private int _splashDurMs = 640;
        private Color _splashAccent = Color.FromRgb(0x38, 0xBD, 0xF8);
        private double _splashRadius = 10;

        private bool _glitchActive;
        private long _glitchStartMs;
        private int _glitchDurMs = 260;

        private bool _ticking;
        private long _lastRenderMs;

        // Satellite droplet seeds (angle in radians, radial travel, droplet radius, detach phase)
        private static readonly (double Angle, double Travel, double Size, double Phase)[] DropletSeeds =
        {
            (-2.55, 22.0, 4.4, 0.00),
            (-0.62, 24.0, 5.0, 0.06),
            (0.45, 19.0, 3.8, 0.12),
            (2.42, 21.0, 4.2, 0.09),
            (-1.55, 17.0, 3.3, 0.15),
            (1.62, 16.5, 3.2, 0.18)
        };

        private static readonly (double Angle, double Dist, double Size)[] SplashSpray =
        {
            (-2.85, 26, 2.2), (-2.15, 29, 2.7), (-1.40, 24, 2.0), (-0.70, 30, 2.8),
            (-0.10, 25, 2.1), (0.65, 28, 2.6), (1.50, 23, 2.0), (2.35, 27, 2.5)
        };

        public bool IsAnimating => _dropletActive || _splashActive || _glitchActive;

        public DropletTensionLayer()
        {
            IsHitTestVisible = false;
            Unloaded += (_, _) => StopAll();
        }

        public void PlayDroplet(Color accent, double cornerRadius, int durationMs)
        {
            _dropletAccent = accent;
            _dropletRadius = Math.Max(4, cornerRadius);
            _dropletDurMs = Math.Clamp(durationMs + 460, 560, 1050);
            _dropletStartMs = Environment.TickCount64;
            _dropletActive = true;
            EnsureTicking();
            InvalidateVisual();
        }

        public void PlayLiquidSplash(Color accent, double cornerRadius, int durationMs)
        {
            _splashAccent = accent;
            _splashRadius = Math.Max(4, cornerRadius);
            _splashDurMs = Math.Clamp(durationMs + 420, 520, 980);
            _splashStartMs = Environment.TickCount64;
            _splashActive = true;
            EnsureTicking();
            InvalidateVisual();
        }

        public void PlayGlitch(int durationMs)
        {
            _glitchDurMs = Math.Clamp(durationMs + 50, 180, 420);
            _glitchStartMs = Environment.TickCount64;
            _glitchActive = true;
            EnsureTicking();
            InvalidateVisual();
        }

        public void StopAll()
        {
            _dropletActive = false;
            _splashActive = false;
            _glitchActive = false;
            if (_ticking)
            {
                CompositionTarget.Rendering -= OnFrame;
                _ticking = false;
            }
            InvalidateVisual();
        }

        private void EnsureTicking()
        {
            if (_ticking) return;
            CompositionTarget.Rendering += OnFrame;
            _ticking = true;
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            long now = Environment.TickCount64;
            if (_dropletActive && now - _dropletStartMs >= _dropletDurMs) _dropletActive = false;
            if (_splashActive && now - _splashStartMs >= _splashDurMs) _splashActive = false;
            if (_glitchActive && now - _glitchStartMs >= _glitchDurMs) _glitchActive = false;

            if (!IsAnimating)
            {
                StopAll();
                return;
            }

            if (RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly && now - _lastRenderMs < 24)
            {
                return;
            }
            _lastRenderMs = now;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!IsAnimating || ActualWidth < 4 || ActualHeight < 4) return;
            long now = Environment.TickCount64;

            if (_dropletActive)
            {
                double t = Math.Clamp((now - _dropletStartMs) / (double)_dropletDurMs, 0.0, 1.0);
                DrawDropletTension(dc, t);
            }
            if (_splashActive)
            {
                double t = Math.Clamp((now - _splashStartMs) / (double)_splashDurMs, 0.0, 1.0);
                DrawLiquidSplash(dc, t);
            }
            if (_glitchActive)
            {
                double t = Math.Clamp((now - _glitchStartMs) / (double)_glitchDurMs, 0.0, 1.0);
                DrawGlitch(dc, t);
            }
        }

        private void DrawDropletTension(DrawingContext dc, double t)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            double cx = w * 0.5;
            double cy = h * 0.5;
            double rx = w * 0.5;
            double ry = h * 0.5;

            // Damped capillary surface-tension wave around the perimeter
            double decay = Math.Exp(-3.1 * t);
            double fade = t < 0.08 ? t / 0.08 : (1.0 - Math.Pow(t, 1.8));
            if (fade <= 0.01) return;

            var waterLight = KeycapLighting.Toward(_dropletAccent, Colors.White, 0.62);
            var waterCyan = KeycapLighting.Toward(_dropletAccent, Color.FromRgb(0x7D, 0xE8, 0xFF), 0.55);

            // 1. Undulating surface-tension liquid membrane around the keycap contour
            const int samples = 44;
            var pts = new Point[samples];
            double amp = 5.5 * decay * Math.Sin(Math.PI * Math.Min(1.0, t * 1.15));
            for (int i = 0; i < samples; i++)
            {
                double ang = i * (2.0 * Math.PI / samples);
                Point basePt = RoundedRectEdgePoint(cx, cy, rx, ry, _dropletRadius, ang);
                Vector outward = basePt - new Point(cx, cy);
                if (outward.Length > 0.001) outward.Normalize();

                double harmonic =
                    Math.Sin(3.0 * ang + t * 13.0) * 0.55 +
                    Math.Cos(5.0 * ang - t * 18.0) * 0.30 +
                    Math.Sin(2.0 * ang + t * 9.0) * 0.40;
                double offset = 2.0 + Math.Max(-1.2, harmonic * amp);
                pts[i] = basePt + outward * offset;
            }

            var membrane = BuildSmoothClosedCurve(pts);
            var rimBrush = new LinearGradientBrush(
                KeycapLighting.Alpha(Colors.White, (byte)(215 * fade)),
                KeycapLighting.Alpha(waterCyan, (byte)(150 * fade)),
                new Point(0, 0), new Point(1, 1));
            var rimPen = new Pen(rimBrush, 2.0) { LineJoin = PenLineJoin.Round };
            var fillBrush = new SolidColorBrush(KeycapLighting.Alpha(waterCyan, (byte)(36 * fade)));
            dc.DrawGeometry(fillBrush, rimPen, membrane);

            // 2. Satellite liquid micro-droplets with capillary meniscus necks that pinch off
            foreach (var (ang, travel, baseSize, phase) in DropletSeeds)
            {
                double lt = Math.Clamp((t - phase) / (1.0 - phase), 0.0, 1.0);
                if (lt <= 0.01 || lt >= 0.99) continue;

                // Outward surge then slight surface-tension pullback
                double distFrac = Math.Sin(Math.PI * Math.Pow(lt, 0.72));
                double dist = distFrac * travel;
                double dropR = baseSize * Math.Sin(Math.PI * Math.Pow(lt, 0.62));
                if (dropR < 0.7) continue;

                Point anchor = RoundedRectEdgePoint(cx, cy, rx, ry, _dropletRadius, ang);
                Vector dir = new Vector(Math.Cos(ang), Math.Sin(ang));
                Vector perp = new Vector(-dir.Y, dir.X);
                Point center = anchor + dir * (dist + dropR * 0.65);

                double dropAlpha = Math.Clamp(Math.Sin(Math.PI * lt) * 1.15, 0, 1);

                // Draw concave capillary meniscus bridge while droplet is within pinch-off distance
                double pinchThreshold = baseSize * 2.75;
                if (dist < pinchThreshold)
                {
                    double neckStrength = 1.0 - (dist / pinchThreshold);
                    double baseHalf = dropR * (0.95 + 0.55 * neckStrength);
                    double waistHalf = dropR * 0.28 * neckStrength;
                    Point mid = anchor + dir * (dist * 0.48);

                    var neck = new StreamGeometry();
                    using (var g = neck.Open())
                    {
                        g.BeginFigure(anchor + perp * baseHalf, true, true);
                        g.QuadraticBezierTo(mid + perp * waistHalf, center + perp * (dropR * 0.75), true, false);
                        g.LineTo(center - perp * (dropR * 0.75), true, false);
                        g.QuadraticBezierTo(mid - perp * waistHalf, anchor - perp * baseHalf, true, false);
                    }
                    neck.Freeze();
                    dc.DrawGeometry(
                        new SolidColorBrush(KeycapLighting.Alpha(waterCyan, (byte)(125 * dropAlpha * neckStrength))),
                        new Pen(new SolidColorBrush(KeycapLighting.Alpha(Colors.White, (byte)(150 * dropAlpha * neckStrength))), 0.9),
                        neck);
                }

                // Translucent glossy water droplet with crescent specular highlight
                var dropGrad = new RadialGradientBrush
                {
                    Center = new Point(0.45, 0.48),
                    GradientOrigin = new Point(0.32, 0.28),
                    RadiusX = 0.65,
                    RadiusY = 0.65
                };
                dropGrad.GradientStops.Add(new GradientStop(KeycapLighting.Alpha(Colors.White, (byte)(220 * dropAlpha)), 0.0));
                dropGrad.GradientStops.Add(new GradientStop(KeycapLighting.Alpha(waterLight, (byte)(155 * dropAlpha)), 0.45));
                dropGrad.GradientStops.Add(new GradientStop(KeycapLighting.Alpha(waterCyan, (byte)(80 * dropAlpha)), 1.0));

                // Elongate droplet slightly along velocity vector for realistic liquid motion
                double stretch = 1.0 + 0.24 * Math.Max(0, 1.0 - lt * 1.8);
                dc.PushTransform(new RotateTransform(ang * 180.0 / Math.PI, center.X, center.Y));
                dc.DrawEllipse(
                    dropGrad,
                    new Pen(new SolidColorBrush(KeycapLighting.Alpha(Colors.White, (byte)(190 * dropAlpha))), 0.9),
                    center, dropR * stretch, dropR / Math.Sqrt(stretch));
                // Crisp specular dot
                dc.DrawEllipse(
                    new SolidColorBrush(KeycapLighting.Alpha(Colors.White, (byte)(240 * dropAlpha))),
                    null,
                    new Point(center.X - dropR * 0.28, center.Y - dropR * 0.28),
                    dropR * 0.28, dropR * 0.20);
                dc.Pop();
            }
        }

        private void DrawLiquidSplash(DrawingContext dc, double t)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            double cx = w * 0.5;
            double cy = h * 0.5;
            double ease = 1.0 - Math.Pow(1.0 - t, 2.6);
            double alpha = (1.0 - t) * (1.0 - t * 0.45);
            if (alpha <= 0.01) return;

            var cyan = KeycapLighting.Toward(_splashAccent, Color.FromRgb(0x67, 0xE8, 0xF9), 0.55);
            var white = Colors.White;

            // Two concentric refractive caustic rings
            for (int ring = 0; ring < 2; ring++)
            {
                double rt = Math.Clamp(t * 1.15 - ring * 0.16, 0.0, 1.0);
                if (rt <= 0.01 || rt >= 0.99) continue;
                double rease = 1.0 - Math.Pow(1.0 - rt, 2.8);
                double ralpha = (1.0 - rt) * (ring == 0 ? 0.95 : 0.7);
                double expand = 3.0 + rease * (ring == 0 ? 22.0 : 14.0);
                var rect = new Rect(-expand, -expand, w + expand * 2, h + expand * 2);
                double r = Math.Min(Math.Min(rect.Width, rect.Height) * 0.5, _splashRadius + expand * 0.65);

                var penBrush = new LinearGradientBrush(
                    KeycapLighting.Alpha(white, (byte)(230 * ralpha)),
                    KeycapLighting.Alpha(cyan, (byte)(170 * ralpha)),
                    new Point(0, 0), new Point(1, 1));
                dc.DrawRoundedRectangle(null, new Pen(penBrush, ring == 0 ? 2.2 : 1.3), rect, r, r);
            }

            // Glistening micro-spray dots
            foreach (var (ang, dist, size) in SplashSpray)
            {
                Point edge = RoundedRectEdgePoint(cx, cy, w * 0.5, h * 0.5, _splashRadius, ang);
                Vector dir = new Vector(Math.Cos(ang), Math.Sin(ang));
                Point pos = edge + dir * (2.0 + ease * dist);
                pos.Y += t * t * 6.5; // slight gravity droop
                double r = size * (1.0 - t * 0.65);
                if (r < 0.5) continue;
                dc.DrawEllipse(
                    new SolidColorBrush(KeycapLighting.Alpha(white, (byte)(220 * alpha))),
                    new Pen(new SolidColorBrush(KeycapLighting.Alpha(cyan, (byte)(160 * alpha))), 0.7),
                    pos, r, r);
            }
        }

        private void DrawGlitch(DrawingContext dc, double t)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            double fade = 1.0 - t;
            if (fade <= 0.02) return;

            // Discrete crisp frame steps for authentic digital glitch
            int frame = (int)(t * 8);
            double jitterX = (frame % 2 == 0 ? 1 : -1) * (3.5 + (frame % 3) * 1.4) * fade;
            double jitterY = ((frame % 3) - 1) * 1.2 * fade;

            var cyanPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(200 * fade), 0x22, 0xD3, 0xEE)), 1.6);
            var pinkPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(190 * fade), 0xF4, 0x3F, 0x5E)), 1.6);

            dc.DrawRoundedRectangle(null, cyanPen, new Rect(jitterX, jitterY, w, h), 8, 8);
            dc.DrawRoundedRectangle(null, pinkPen, new Rect(-jitterX, -jitterY, w, h), 8, 8);

            // 2 horizontal scan-slice flashes
            double y1 = ((frame * 0.31) % 0.72 + 0.12) * h;
            double y2 = ((frame * 0.57 + 0.4) % 0.72 + 0.12) * h;
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(110 * fade), 0x22, 0xD3, 0xEE)), null,
                new Rect(jitterX * 1.4, y1, w * 0.85, 2.2));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(95 * fade), 0xF4, 0x3F, 0x5E)), null,
                new Rect(w * 0.15 - jitterX * 1.4, y2, w * 0.85, 1.8));
        }

        private static Point RoundedRectEdgePoint(double cx, double cy, double rx, double ry, double cornerR, double angle)
        {
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            // Ray intersection with rounded box approximation (smooth superellipse-blended)
            double absC = Math.Abs(cos);
            double absS = Math.Abs(sin);
            double tx = absC > 1e-5 ? rx / absC : 1e6;
            double ty = absS > 1e-5 ? ry / absS : 1e6;
            double dist = Math.Min(tx, ty);
            double px = cos * dist;
            double py = sin * dist;

            double r = Math.Min(cornerR, Math.Min(rx, ry));
            double ix = rx - r;
            double iy = ry - r;
            if (Math.Abs(px) > ix && Math.Abs(py) > iy)
            {
                double sx = px >= 0 ? ix : -ix;
                double sy = py >= 0 ? iy : -iy;
                double dx = px - sx;
                double dy = py - sy;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len > 1e-5)
                {
                    px = sx + (dx / len) * r;
                    py = sy + (dy / len) * r;
                }
            }
            return new Point(cx + px, cy + py);
        }

        private static StreamGeometry BuildSmoothClosedCurve(Point[] pts)
        {
            var geo = new StreamGeometry();
            int n = pts.Length;
            using (var ctx = geo.Open())
            {
                Point firstMid = Mid(pts[n - 1], pts[0]);
                ctx.BeginFigure(firstMid, true, true);
                for (int i = 0; i < n; i++)
                {
                    Point nextMid = Mid(pts[i], pts[(i + 1) % n]);
                    ctx.QuadraticBezierTo(pts[i], nextMid, true, false);
                }
            }
            geo.Freeze();
            return geo;
        }

        private static Point Mid(Point a, Point b) => new((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);
    }
}
