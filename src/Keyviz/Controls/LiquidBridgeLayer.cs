using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Keyviz.Helpers;
using Keyviz.Models;

namespace Keyviz.Controls
{
    /// <summary>
    /// Renders ONE continuous smooth-union (polynomial smin metaball SDF) liquid surface
    /// fusing all keycaps inside a group seamlessly — zero internal vertical borders,
    /// zero floating bubbles, continuous optical refraction across concave liquid necks.
    /// Zero idle CPU once the ~550ms surface-tension settle finishes (unless animated rainbow-rim is active).
    /// </summary>
    public sealed class LiquidBridgeLayer : FrameworkElement
    {
        private StackPanel? _keysPanel;
        private AppConfig? _config;
        private BackdropSnapshot? _backdrop;
        private int _backdropOriginX;
        private int _backdropOriginY;
        private double _dpiX = 1.0;
        private double _dpiY = 1.0;

        private bool _enabled;
        private bool _rainbowRim;
        private bool _animateRainbow;
        private bool _mergeAnimating;
        private bool _ticking;
        private long _animStartMs;
        private int _animDurationMs = 560;
        private long _rainbowStartMs;
        private long _lastRenderMs;
        private bool _isMergeAnim;
        private int _lastConnectedPairs;

        private BitmapSource? _cachedBitmap;
        private string _cachedSignature = string.Empty;
        private Rect _cachedDrawRect;

        public int ConnectedPairCount => _lastConnectedPairs;
        public bool IsAnimating => _ticking;
        public bool IsBridgeEnabled => _enabled;
        public bool HasRenderedSurface => _cachedBitmap != null;

        public LiquidBridgeLayer()
        {
            IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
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

        public void Configure(AppConfig config, bool enabled, bool animateRainbow = true)
        {
            _config = config;
            _enabled = enabled;
            string effects = EffectPicker.Normalize(config.Appearance.KeycapEffect);
            _rainbowRim = effects.Split(',').Contains("rainbow-rim");
            _animateRainbow = animateRainbow && _rainbowRim;
            Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;

            _cachedSignature = string.Empty;
            if (!enabled)
            {
                StopAnimation();
                _cachedBitmap = null;
                _lastConnectedPairs = 0;
                return;
            }

            if (_animateRainbow)
            {
                _rainbowStartMs = Environment.TickCount64;
                EnsureTicking();
            }
            else if (!_mergeAnimating)
            {
                StopAnimation();
            }
            InvalidateVisual();
        }

        public void SetBackdrop(BackdropSnapshot? backdrop, int originX, int originY, double dpiX, double dpiY)
        {
            _backdrop = backdrop;
            _backdropOriginX = originX;
            _backdropOriginY = originY;
            _dpiX = double.IsFinite(dpiX) && dpiX > 0 ? dpiX : 1.0;
            _dpiY = double.IsFinite(dpiY) && dpiY > 0 ? dpiY : 1.0;
            _cachedSignature = string.Empty;
            if (_enabled) InvalidateVisual();
        }

        public void TriggerSurfaceTension(int durationMs, bool isNewJoin)
        {
            if (!_enabled) return;
            _animDurationMs = Math.Clamp(durationMs + 340, 420, 860);
            _animStartMs = Environment.TickCount64;
            _isMergeAnim = isNewJoin;
            _mergeAnimating = true;
            _cachedSignature = string.Empty;
            EnsureTicking();
            InvalidateVisual();
        }

        private void EnsureTicking()
        {
            if (_ticking) return;
            CompositionTarget.Rendering += OnFrame;
            _ticking = true;
        }

        public void StopAnimation()
        {
            _mergeAnimating = false;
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
            _backdrop = null;
            _cachedBitmap = null;
            _cachedSignature = string.Empty;
            _enabled = false;
            _rainbowRim = false;
            _animateRainbow = false;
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
            if (!_enabled)
            {
                StopAnimation();
                return;
            }

            if (_mergeAnimating && now - _animStartMs >= _animDurationMs)
            {
                _mergeAnimating = false;
                _cachedSignature = string.Empty;
                if (!_animateRainbow)
                {
                    StopAnimation();
                    InvalidateVisual(); // Render final settled equilibrium metaball once
                    return;
                }
            }

            int frameIntervalMs = _mergeAnimating
                ? (RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly ? 33 : 24)
                : (RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly ? 55 : 42);
            if (now - _lastRenderMs < frameIntervalMs)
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

            var rects = new List<(KeycapControl Ctrl, Rect Bounds)>(_keysPanel.Children.Count);
            foreach (UIElement child in _keysPanel.Children)
            {
                if (child is KeycapControl kc && kc.Visibility == Visibility.Visible && TryGetShellBounds(kc, out Rect r))
                {
                    rects.Add((kc, r));
                }
            }
            if (rects.Count == 0) return;

            // Compute smooth-union metaball blending radius k (in DIPs) calibrated for a golden ~63% concave liquid waist
            double minH = rects.Min(x => x.Bounds.Height);
            double typicalGap = 11.0;
            for (int i = 0; i < rects.Count - 1; i++)
            {
                double g = rects[i + 1].Bounds.Left - rects[i].Bounds.Right;
                if (g > 0 && g < 36) { typicalGap = g; break; }
            }
            double baseK = Math.Clamp(2.0 * typicalGap + minH * 0.22, 18.0, 56.0);
            double smoothK = baseK;
            if (_mergeAnimating)
            {
                double t = Math.Clamp((Environment.TickCount64 - _animStartMs) / (double)Math.Max(1, _animDurationMs), 0.0, 1.0);
                if (_isMergeAnim)
                {
                    // Start as a delicate connected capillary neck (0.82*baseK > 2*gap), swell and settle cleanly
                    double approach = 1.0 - Math.Pow(1.0 - Math.Min(1.0, t * 2.4), 3.0);
                    double ripple = Math.Exp(-3.6 * t) * Math.Sin(13.0 * t) * 6.5;
                    smoothK = Math.Clamp(baseK * (0.82 + 0.18 * approach) + ripple, 2.1 * typicalGap, 56.0);
                }
                else
                {
                    double ripple = Math.Exp(-3.8 * t) * Math.Sin(13.0 * t) * 5.0;
                    smoothK = Math.Clamp(baseK + ripple, 2.1 * typicalGap, 56.0);
                }
            }

            // Count connected adjacent pairs (gap <= smoothK * 0.55 means smin fuses cleanly)
            for (int i = 0; i < rects.Count - 1; i++)
            {
                double gap = rects[i + 1].Bounds.Left - rects[i].Bounds.Right;
                if (gap >= -12.0 && gap <= smoothK * 0.55)
                {
                    _lastConnectedPairs++;
                }
            }

            // Compute tight union bounding box in DIPs with small margin for anti-aliased rim
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            foreach (var (_, b) in rects)
            {
                if (b.Left < minX) minX = b.Left;
                if (b.Top < minY) minY = b.Top;
                if (b.Right > maxX) maxX = b.Right;
                if (b.Bottom > maxY) maxY = b.Bottom;
            }
            const double marginDip = 3.0;
            double drawX = minX - marginDip;
            double drawY = minY - marginDip;
            double drawW = Math.Max(8.0, (maxX - minX) + marginDip * 2);
            double drawH = Math.Max(8.0, (maxY - minY) + marginDip * 2);

            // Supersample SDF so curved rims are razor-sharp at 125%/150%/200% DPI and inside preview Viewbox (zero mosaic!)
            var dpi = VisualTreeHelper.GetDpi(this);
            double hostDpiX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double hostDpiY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            double superFactor = _mergeAnimating ? 1.5 : 2.0;
            double renderScaleX = Math.Clamp(Math.Max(hostDpiX, _dpiX) * superFactor, 1.5, 3.0);
            double renderScaleY = Math.Clamp(Math.Max(hostDpiY, _dpiY) * superFactor, 1.5, 3.0);
            int pxW = Math.Clamp((int)Math.Ceiling(drawW * renderScaleX), 8, 2000);
            int pxH = Math.Clamp((int)Math.Ceiling(drawH * renderScaleY), 8, 560);
            double bdScaleX = renderScaleX / Math.Max(0.1, _dpiX);
            double bdScaleY = renderScaleY / Math.Max(0.1, _dpiY);

            double rainbowPhase = _animateRainbow
                ? ((Environment.TickCount64 - _rainbowStartMs) / 2800.0) % 1.0
                : 0.0;

            var kcCfg = _config.Keycap;
            bool cssOptical = kcCfg.CustomCssEnabled && !string.IsNullOrWhiteSpace(kcCfg.CustomCss) &&
                              (KeycapCssEngine.GetCached(kcCfg.CustomCss).Keycap.BackdropBlur.HasValue ||
                               KeycapCssEngine.GetCached(kcCfg.CustomCss).Keycap.Refraction.HasValue);
            bool isLiquidGlass = kcCfg.HasLiquidGlass || cssOptical;
            bool isClearOnly = kcCfg.TransparentFill && !isLiquidGlass;

            // Fast cache key so static settled groups reuse the exact frozen bitmap with 0 allocations
            string sig = BuildCacheSignature(rects, drawX, drawY, pxW, pxH, smoothK, rainbowPhase, isLiquidGlass, isClearOnly, kcCfg);
            if (!string.Equals(sig, _cachedSignature, StringComparison.Ordinal) || _cachedBitmap == null)
            {
                var keyRects = new List<MetaballKeyRect>(rects.Count);
                foreach (var (ctrl, b) in rects)
                {
                    keyRects.Add(new MetaballKeyRect(
                        (b.Left - drawX) * renderScaleX,
                        (b.Top - drawY) * renderScaleY,
                        b.Width * renderScaleX,
                        b.Height * renderScaleY,
                        ctrl.SurfaceCornerRadius * renderScaleY,
                        ctrl.SurfacePrimaryColor,
                        ctrl.SurfaceBorderColor));
                }

                var cssProps = kcCfg.CustomCssEnabled && !string.IsNullOrWhiteSpace(kcCfg.CustomCss)
                    ? KeycapCssEngine.GetCached(kcCfg.CustomCss).Keycap
                    : null;

                double borderW = kcCfg.BorderEnabled ? kcCfg.BorderWidth : 0.0;
                if (cssProps?.BorderWidth.HasValue == true) borderW = cssProps.BorderWidth.Value;
                if (_rainbowRim && borderW < 1.6) borderW = 1.8;

                var opts = new MetaballRenderOptions(
                    IsLiquidGlass: isLiquidGlass,
                    IsTransparentClear: isClearOnly,
                    UseRealBackdrop: kcCfg.LiquidRealBackdrop || cssOptical,
                    RainbowRim: _rainbowRim,
                    RainbowPhase: rainbowPhase,
                    Refraction: cssProps?.Refraction ?? kcCfg.LiquidRefraction,
                    Dispersion: cssProps?.Dispersion ?? kcCfg.LiquidDispersion,
                    BlurRadius: cssProps?.BackdropBlur ?? kcCfg.LiquidBlurRadius,
                    Saturation: cssProps?.BackdropSaturate ?? 1.18,
                    BorderWidth: borderW * renderScaleX,
                    SmoothK: smoothK * renderScaleX,
                    AccentColor: GlassBrushes.KeycapAccent(kcCfg),
                    Opacity: cssProps?.Opacity ?? 1.0);

                int bdOffX = _backdropOriginX + (int)Math.Round(drawX * _dpiX);
                int bdOffY = _backdropOriginY + (int)Math.Round(drawY * _dpiY);
                _cachedBitmap = LiquidGlassRefractor.RenderMetaballGroup(
                    _backdrop, bdOffX, bdOffY, pxW, pxH, keyRects, opts, bdScaleX, bdScaleY);
                _cachedSignature = sig;
                _cachedDrawRect = new Rect(drawX, drawY, drawW, drawH);
            }

            if (_cachedBitmap != null)
            {
                dc.DrawImage(_cachedBitmap, _cachedDrawRect);
            }
        }

        private string BuildCacheSignature(
            List<(KeycapControl Ctrl, Rect Bounds)> rects,
            double drawX, double drawY, int pxW, int pxH,
            double smoothK, double rainbowPhase,
            bool isLiquidGlass, bool isClearOnly, KeycapSettings kc)
        {
            var sb = new System.Text.StringBuilder(160);
            sb.Append(Math.Round(drawX, 1)).Append(',').Append(Math.Round(drawY, 1)).Append(',')
              .Append(pxW).Append('x').Append(pxH).Append('|')
              .Append(Math.Round(smoothK, 1)).Append('|')
              .Append(_animateRainbow ? Math.Round(rainbowPhase, 2) : 0).Append('|')
              .Append(isLiquidGlass).Append(',').Append(isClearOnly).Append(',')
              .Append(_rainbowRim).Append(',').Append(kc.LiquidRealBackdrop).Append(',')
              .Append(kc.LiquidRefraction).Append(',').Append(kc.LiquidDispersion).Append(',').Append(kc.LiquidBlurRadius).Append('|')
              .Append(_backdrop?.CapturedAtMs ?? 0).Append(',').Append(_backdropOriginX).Append(',').Append(_backdropOriginY).Append('|');
            foreach (var (ctrl, b) in rects)
            {
                sb.Append(Math.Round(b.Left, 1)).Append(',').Append(Math.Round(b.Top, 1)).Append(',')
                  .Append(Math.Round(b.Width, 1)).Append(',').Append(Math.Round(b.Height, 1)).Append(',')
                  .Append(ctrl.SurfacePrimaryColor).Append(',').Append(ctrl.SurfaceBorderColor).Append(';');
            }
            return sb.ToString();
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
    }
}
