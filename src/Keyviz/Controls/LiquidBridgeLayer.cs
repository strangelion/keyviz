using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Keyviz.Helpers;
using Keyviz.Models;

namespace Keyviz.Controls
{
    /// <summary>
    /// Renders physical water-droplet / metaball surface-tension liquid bridges connecting
    /// adjacent KeycapControls inside a keycap group.
    /// Zero idle CPU: animates damped capillary merge/wobble via CompositionTarget.Rendering
    /// only during the ~650ms active window, then unsubscribes while leaving the settled
    /// concave liquid bridge rendered statically.
    /// </summary>
    public sealed class LiquidBridgeLayer : FrameworkElement
    {
        private StackPanel? _keysPanel;
        private AppConfig? _config;
        private bool _enabled;
        private bool _ticking;
        private long _animStartMs;
        private int _animDurationMs = 680;
        private long _lastRenderMs;
        private bool _isMergeAnim;
        private int _lastConnectedPairs;

        public int ConnectedPairCount => _lastConnectedPairs;
        public bool IsAnimating => _ticking;
        public bool IsBridgeEnabled => _enabled;

        public LiquidBridgeLayer()
        {
            IsHitTestVisible = false;
            Unloaded += (_, _) => StopAnimation();
        }

        public void Attach(StackPanel keysPanel)
        {
            if (ReferenceEquals(_keysPanel, keysPanel)) return;
            if (_keysPanel != null)
            {
                _keysPanel.LayoutUpdated -= OnPanelLayoutUpdated;
            }
            _keysPanel = keysPanel;
            _keysPanel.LayoutUpdated += OnPanelLayoutUpdated;
        }

        public void Configure(AppConfig config, bool enabled)
        {
            _config = config;
            bool changed = _enabled != enabled;
            _enabled = enabled;
            Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            if (!enabled)
            {
                StopAnimation();
                _lastConnectedPairs = 0;
            }
            else if (changed)
            {
                InvalidateVisual();
            }
        }

        public void TriggerSurfaceTension(int durationMs, bool isNewJoin)
        {
            if (!_enabled) return;
            _animDurationMs = Math.Clamp(durationMs + 440, 520, 1000);
            _animStartMs = Environment.TickCount64;
            _isMergeAnim = isNewJoin;
            if (!_ticking)
            {
                CompositionTarget.Rendering += OnFrame;
                _ticking = true;
            }
            InvalidateVisual();
        }

        public void StopAnimation()
        {
            if (_ticking)
            {
                CompositionTarget.Rendering -= OnFrame;
                _ticking = false;
            }
        }

        public void Detach()
        {
            StopAnimation();
            if (_keysPanel != null)
            {
                _keysPanel.LayoutUpdated -= OnPanelLayoutUpdated;
                _keysPanel = null;
            }
            _config = null;
            _enabled = false;
            _lastConnectedPairs = 0;
        }

        private void OnPanelLayoutUpdated(object? sender, EventArgs e)
        {
            if (_enabled && !_ticking)
            {
                InvalidateVisual();
            }
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            long now = Environment.TickCount64;
            if (!_enabled || now - _animStartMs >= _animDurationMs)
            {
                StopAnimation();
                if (_enabled) InvalidateVisual(); // Draw final settled equilibrium bridge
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
            _lastConnectedPairs = 0;
            if (!_enabled || _keysPanel == null || _config == null) return;

            var visibleKeys = new List<KeycapControl>(_keysPanel.Children.Count);
            foreach (UIElement child in _keysPanel.Children)
            {
                if (child is KeycapControl kc && kc.Visibility == Visibility.Visible && kc.ActualWidth > 4 && kc.ActualHeight > 4)
                {
                    visibleKeys.Add(kc);
                }
            }
            if (visibleKeys.Count < 2) return;

            double t = 1.0;
            if (_ticking)
            {
                long elapsed = Math.Max(0, Environment.TickCount64 - _animStartMs);
                t = Math.Clamp(elapsed / (double)Math.Max(1, _animDurationMs), 0.0, 1.0);
            }

            bool isLiquidGlass = _config.Keycap.HasLiquidGlass || _config.Keycap.TransparentFill;
            Color accent = GlassBrushes.KeycapAccent(_config.Keycap);

            for (int i = 0; i < visibleKeys.Count - 1; i++)
            {
                var left = visibleKeys[i];
                var right = visibleKeys[i + 1];
                if (!TryGetShellBounds(left, out Rect r1) || !TryGetShellBounds(right, out Rect r2)) continue;

                double gap = r2.Left - r1.Right;
                double minH = Math.Min(r1.Height, r2.Height);
                double maxBridgeGap = Math.Clamp(minH * 0.90, 22.0, 48.0);
                if (gap > maxBridgeGap || gap < -12.0 || minH < 10.0) continue;

                bool isNewestPair = _isMergeAnim && i == visibleKeys.Count - 2;
                DrawMetaballBridge(dc, left, right, r1, r2, gap, maxBridgeGap, t, isNewestPair, isLiquidGlass, accent);
                _lastConnectedPairs++;
            }
        }

        private bool TryGetShellBounds(KeycapControl keycap, out Rect bounds)
        {
            bounds = Rect.Empty;
            if (keycap.ShellElement is not FrameworkElement shell || shell.ActualWidth < 4 || shell.ActualHeight < 4)
            {
                return false;
            }
            try
            {
                Point tl = shell.TranslatePoint(new Point(0, 0), this);
                Point br = shell.TranslatePoint(new Point(shell.ActualWidth, shell.ActualHeight), this);
                double x = Math.Min(tl.X, br.X);
                double y = Math.Min(tl.Y, br.Y);
                double w = Math.Abs(br.X - tl.X);
                double h = Math.Abs(br.Y - tl.Y);
                if (!double.IsFinite(x) || !double.IsFinite(y) || w < 4 || h < 4) return false;
                bounds = new Rect(x, y, w, h);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void DrawMetaballBridge(
            DrawingContext dc,
            KeycapControl left,
            KeycapControl right,
            Rect r1,
            Rect r2,
            double gap,
            double maxBridgeGap,
            double t,
            bool isNewestPair,
            bool isLiquidGlass,
            Color accent)
        {
            double stretch = Math.Clamp(Math.Max(0, gap) / maxBridgeGap, 0.0, 1.0);
            double fadeByGap = stretch > 0.72 ? Math.Clamp((1.0 - stretch) / 0.28, 0.0, 1.0) : 1.0;
            if (fadeByGap <= 0.02) return;

            double minH = Math.Min(r1.Height, r2.Height);
            double overlapL = Math.Clamp(Math.Max(6.0, left.SurfaceCornerRadius * 0.78), 5.0, Math.Min(r1.Width * 0.30, 14.0));
            double overlapR = Math.Clamp(Math.Max(6.0, right.SurfaceCornerRadius * 0.78), 5.0, Math.Min(r2.Width * 0.30, 14.0));

            double b1 = Math.Clamp(left.SurfaceBorderWidth * 0.45, 0.4, 2.0);
            double b2 = Math.Clamp(right.SurfaceBorderWidth * 0.45, 0.4, 2.0);

            double xL = r1.Right - overlapL;
            double xR = r2.Left + overlapR;
            double midX = (r1.Right + r2.Left) * 0.5;
            double midY = (r1.Top + r1.Bottom + r2.Top + r2.Bottom) * 0.25;

            // Surface-tension waist profile:
            // Closer keycaps -> thicker plump bridge; wider gap -> thinner concave capillary neck.
            double baseWaistRatio = Math.Clamp(0.40 - stretch * 0.24, 0.14, 0.42);
            double mergeFactor = 1.0;
            double wobble = 0.0;
            if (t < 0.999)
            {
                if (isNewestPair && t < 0.26)
                {
                    // Rapid capillary snap-bridge surge as the two droplets touch and fuse
                    double k = t / 0.26;
                    mergeFactor = 0.25 + 0.75 * (1.0 - Math.Pow(1.0 - k, 3.0));
                }
                // Damped surface-tension harmonic oscillation
                wobble = Math.Exp(-3.4 * t) * Math.Sin(15.0 * t) * (isNewestPair ? 0.13 : 0.08);
            }

            double waistHalf = Math.Clamp(minH * (baseWaistRatio * mergeFactor + wobble), 3.0, minH * 0.46);
            double topWaistY = midY - waistHalf;
            double botWaistY = midY + waistHalf;

            Point pLT = new(xL, r1.Top + b1);
            Point pRT = new(xR, r2.Top + b2);
            Point pLB = new(xL, r1.Bottom - b1);
            Point pRB = new(xR, r2.Bottom - b2);
            Point pMidTop = new(midX, topWaistY);
            Point pMidBot = new(midX, botWaistY);

            double spanL = Math.Max(2.0, midX - xL);
            double spanR = Math.Max(2.0, xR - midX);
            double handleL = spanL * 0.58;
            double handleR = spanR * 0.58;

            // Build C1-continuous concave catenoid/metaball bridge silhouette
            var bodyGeo = new StreamGeometry();
            using (var g = bodyGeo.Open())
            {
                g.BeginFigure(pLT, isFilled: true, isClosed: true);
                g.BezierTo(new Point(xL + handleL, pLT.Y), new Point(midX - handleL * 0.65, pMidTop.Y), pMidTop, true, false);
                g.BezierTo(new Point(midX + handleR * 0.65, pMidTop.Y), new Point(xR - handleR, pRT.Y), pRT, true, false);
                g.LineTo(pRB, true, false);
                g.BezierTo(new Point(xR - handleR, pRB.Y), new Point(midX + handleR * 0.65, pMidBot.Y), pMidBot, true, false);
                g.BezierTo(new Point(midX - handleL * 0.65, pMidBot.Y), new Point(xL + handleL, pLB.Y), pLB, true, false);
            }
            bodyGeo.Freeze();

            // Separate open top & bottom meniscus rim arcs for specular & caustic lighting
            var topArc = new StreamGeometry();
            using (var g = topArc.Open())
            {
                g.BeginFigure(pLT, isFilled: false, isClosed: false);
                g.BezierTo(new Point(xL + handleL, pLT.Y), new Point(midX - handleL * 0.65, pMidTop.Y), pMidTop, true, false);
                g.BezierTo(new Point(midX + handleR * 0.65, pMidTop.Y), new Point(xR - handleR, pRT.Y), pRT, true, false);
            }
            topArc.Freeze();

            var botArc = new StreamGeometry();
            using (var g = botArc.Open())
            {
                g.BeginFigure(pLB, isFilled: false, isClosed: false);
                g.BezierTo(new Point(xL + handleL, pLB.Y), new Point(midX - handleL * 0.65, pMidBot.Y), pMidBot, true, false);
                g.BezierTo(new Point(midX + handleR * 0.65, pMidBot.Y), new Point(xR - handleR, pRB.Y), pRB, true, false);
            }
            botArc.Freeze();

            if (fadeByGap < 0.999) dc.PushOpacity(fadeByGap);

            if (isLiquidGlass)
            {
                var waterCyan = KeycapLighting.Toward(accent, Color.FromRgb(0x7D, 0xE8, 0xFF), 0.55);
                var fill = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0.0),
                    EndPoint = new Point(0.5, 1.0)
                };
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x78, 0xE6, 0xF7, 0xFF), 0.00));
                fill.GradientStops.Add(new GradientStop(KeycapLighting.Alpha(waterCyan, 0x42), 0.48));
                fill.GradientStops.Add(new GradientStop(KeycapLighting.Alpha(waterCyan, 0x66), 1.00));
                fill.Freeze();

                dc.DrawGeometry(fill, null, bodyGeo);

                // Glossy upper specular meniscus + luminous lower caustic refraction curve
                var topRim = new Pen(new SolidColorBrush(Color.FromArgb(0xDC, 0xF4, 0xFC, 0xFF)), 1.75)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                var botRim = new Pen(new SolidColorBrush(KeycapLighting.Alpha(waterCyan, 0xB8)), 1.45)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                dc.DrawGeometry(null, topRim, topArc);
                dc.DrawGeometry(null, botRim, botArc);

                // Tiny inner specular highlight bead at the liquid waist
                double glintW = Math.Max(3.0, Math.Abs(gap) * 0.45 + 3.0);
                double glintH = Math.Max(1.6, waistHalf * 0.24);
                dc.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)),
                    null,
                    new Point(midX, topWaistY + glintH + 2.2),
                    glintW,
                    glintH);
            }
            else
            {
                // Seamless liquid color blend between left and right keycaps (e.g. blue Ctrl flowing into white K!)
                Color cL = left.SurfacePrimaryColor;
                Color cR = right.SurfacePrimaryColor;
                Color bL = left.SurfaceBorderColor;
                Color bR = right.SurfaceBorderColor;

                var bodyFill = new LinearGradientBrush(cL, cR, new Point(0, 0.5), new Point(1, 0.5));
                bodyFill.Freeze();
                dc.DrawGeometry(bodyFill, null, bodyGeo);

                // Subtle vertical liquid depth sheen across the neck
                var sheen = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0.0),
                    EndPoint = new Point(0.5, 1.0)
                };
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x52, 0xFF, 0xFF, 0xFF), 0.0));
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.45));
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x36, 0x00, 0x00, 0x00), 1.0));
                sheen.Freeze();
                dc.DrawGeometry(sheen, null, bodyGeo);

                // Matching curved border saddles along top & bottom meniscus
                double borderW = Math.Clamp((left.SurfaceBorderWidth + right.SurfaceBorderWidth) * 0.5, 0.0, 3.5);
                if (borderW > 0.25)
                {
                    var rimBrush = new LinearGradientBrush(bL, bR, new Point(0, 0.5), new Point(1, 0.5));
                    rimBrush.Freeze();
                    var rimPen = new Pen(rimBrush, borderW)
                    {
                        StartLineCap = PenLineCap.Round,
                        EndLineCap = PenLineCap.Round
                    };
                    dc.DrawGeometry(null, rimPen, topArc);
                    dc.DrawGeometry(null, rimPen, botArc);
                }

                // Crisp glossy top meniscus highlight line
                var specPen = new Pen(new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), 1.15);
                dc.PushTransform(new TranslateTransform(0, 1.2));
                dc.DrawGeometry(null, specPen, topArc);
                dc.Pop();
            }

            if (fadeByGap < 0.999) dc.Pop();
        }
    }
}
