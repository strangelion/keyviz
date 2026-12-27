using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Keyviz.Native;

namespace Keyviz.Helpers
{
    public sealed class BackdropSnapshot
    {
        public byte[] Pixels { get; }
        public int Width { get; }
        public int Height { get; }
        public int ScreenLeft { get; }
        public int ScreenTop { get; }
        public long CapturedAtMs { get; }

        public BackdropSnapshot(byte[] pixels, int width, int height, int screenLeft, int screenTop, long capturedAtMs)
        {
            Pixels = pixels;
            Width = width;
            Height = height;
            ScreenLeft = screenLeft;
            ScreenTop = screenTop;
            CapturedAtMs = capturedAtMs;
        }
    }

    public readonly record struct LiquidGlassOptions(
        double CornerRadius,
        double Refraction,
        double Dispersion,
        int BlurRadius,
        double Saturation = 1.18,
        Color? Tint = null,
        double TintStrength = 0.0);

    public readonly record struct MetaballKeyRect(
        double X,
        double Y,
        double Width,
        double Height,
        double CornerRadius,
        Color FillColor,
        Color BorderColor);

    public readonly record struct MetaballRenderOptions(
        bool IsLiquidGlass,
        bool IsTransparentClear,
        bool UseRealBackdrop,
        bool RainbowRim,
        double RainbowPhase,
        double Refraction,
        double Dispersion,
        int BlurRadius,
        double Saturation,
        double BorderWidth,
        double SmoothK,
        Color AccentColor,
        double Opacity = 1.0);

    /// <summary>
    /// Pure native WPF/Win32 optical Liquid Glass refractor.
    /// Performs rounded-rect SDF meniscus normal lensing, RGB chromatic dispersion,
    /// fast 2-pass box blur, vibrancy boost, Fresnel rim and caustic specular lighting
    /// in managed BGRA32 memory with zero external dependencies and zero idle CPU.
    /// </summary>
    public static class LiquidGlassRefractor
    {
        /// <summary>
        /// Captures a raw BGRA32 screenshot of the given virtual-screen rectangle via Win32 GDI BitBlt.
        /// Call right before showing the overlay window so the captured backdrop is 100% clean
        /// without self-capture or WDA_EXCLUDEFROMCAPTURE.
        /// </summary>
        private const long MaxCapturePixels = 2_000_000; // <= ~8 MB BGRA32 cap to prevent OOM

        public static BackdropSnapshot? CaptureDesktopRegion(int screenX, int screenY, int width, int height)
        {
            if (width <= 0 || height <= 0 || width > 4096 || height > 2160 || (long)width * height > MaxCapturePixels) return null;

            IntPtr screenDc = IntPtr.Zero;
            IntPtr memDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;

            try
            {
                screenDc = Win32Native.GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero) return null;

                memDc = Win32Native.CreateCompatibleDC(screenDc);
                if (memDc == IntPtr.Zero) return null;

                var bmi = new Win32Native.BITMAPINFO
                {
                    bmiHeader = new Win32Native.BITMAPINFOHEADER
                    {
                        biSize = (uint)Marshal.SizeOf<Win32Native.BITMAPINFOHEADER>(),
                        biWidth = width,
                        biHeight = -height, // top-down DIB
                        biPlanes = 1,
                        biBitCount = 32,
                        biCompression = 0 // BI_RGB
                    }
                };

                hBitmap = Win32Native.CreateDIBSection(memDc, ref bmi, Win32Native.DIB_RGB_COLORS, out IntPtr bitsPtr, IntPtr.Zero, 0);
                if (hBitmap == IntPtr.Zero || bitsPtr == IntPtr.Zero) return null;

                oldObj = Win32Native.SelectObject(memDc, hBitmap);
                if (!Win32Native.BitBlt(memDc, 0, 0, width, height, screenDc, screenX, screenY, Win32Native.SRCCOPY))
                {
                    return null;
                }

                byte[] pixels = new byte[width * height * 4];
                Marshal.Copy(bitsPtr, pixels, 0, pixels.Length);
                // Ensure opaque alpha on desktop pixels
                for (int i = 3; i < pixels.Length; i += 4)
                {
                    pixels[i] = 255;
                }

                return new BackdropSnapshot(pixels, width, height, screenX, screenY, Environment.TickCount64);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) Win32Native.SelectObject(memDc, oldObj);
                if (hBitmap != IntPtr.Zero) Win32Native.DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) Win32Native.DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) Win32Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        /// <summary>
        /// Synthesizes a high-contrast colorful backdrop matching SettingsWindow's preview stage
        /// (with subtle geometric grid lines and glowing orbs) so optical lens bending and chromatic
        /// dispersion are immediately visible in the Settings preview.
        /// </summary>
        public static BackdropSnapshot RenderPreviewBackdrop(int width, int height)
        {
            width = Math.Clamp(width, 32, 1024);
            height = Math.Clamp(height, 32, 512);
            byte[] pixels = new byte[width * height * 4];

            for (int y = 0; y < height; y++)
            {
                double ny = y / (double)Math.Max(1, height - 1);
                int row = y * width * 4;
                for (int x = 0; x < width; x++)
                {
                    double nx = x / (double)Math.Max(1, width - 1);
                    double t = Math.Clamp(nx * 0.78 + ny * 0.22, 0.0, 1.0);

                    // Multi-stop aurora gradient matching Settings preview card
                    double r, g, b;
                    if (t < 0.35)
                    {
                        double k = t / 0.35;
                        r = 24 + k * (36 - 24);
                        g = 43 + k * (73 - 43);
                        b = 67 + k * (88 - 67);
                    }
                    else if (t < 0.7)
                    {
                        double k = (t - 0.35) / 0.35;
                        r = 36 + k * (73 - 36);
                        g = 73 + k * (58 - 73);
                        b = 88 + k * (97 - 88);
                    }
                    else
                    {
                        double k = (t - 0.7) / 0.3;
                        r = 73 + k * (34 - 73);
                        g = 58 + k * (28 - 58);
                        b = 97 + k * (52 - 97);
                    }

                    // Soft luminous orbs to showcase refraction bending
                    double d1 = (nx - 0.22) * (nx - 0.22) * 3.0 + (ny - 0.35) * (ny - 0.35) * 4.5;
                    double orb1 = Math.Exp(-d1 * 7.5);
                    double d2 = (nx - 0.56) * (nx - 0.56) * 3.0 + (ny - 0.65) * (ny - 0.65) * 4.5;
                    double orb2 = Math.Exp(-d2 * 7.5);
                    double d3 = (nx - 0.84) * (nx - 0.84) * 3.2 + (ny - 0.30) * (ny - 0.30) * 4.5;
                    double orb3 = Math.Exp(-d3 * 8.0);

                    r += orb1 * 45 + orb2 * 135 + orb3 * 95;
                    g += orb1 * 135 + orb2 * 65 + orb3 * 45;
                    b += orb1 * 165 + orb2 * 145 + orb3 * 135;

                    // Crisp subtle diagonal/grid lines so edge lensing bend is unmistakable
                    bool gridX = (x % 18) == 0;
                    bool gridY = (y % 18) == 0;
                    if (gridX || gridY)
                    {
                        r += 24;
                        g += 30;
                        b += 38;
                    }

                    int idx = row + x * 4;
                    pixels[idx + 0] = ClampByte(b);
                    pixels[idx + 1] = ClampByte(g);
                    pixels[idx + 2] = ClampByte(r);
                    pixels[idx + 3] = 255;
                }
            }

            return new BackdropSnapshot(pixels, width, height, 0, 0, Environment.TickCount64);
        }

        /// <summary>
        /// Pre-blurs a captured backdrop once into a frozen BitmapSource so vector-clipped
        /// Liquid Glass groups can render real optical backdrop refraction at 60 FPS with
        /// zero per-frame pixel loops or GC allocations.
        /// </summary>
        public static BitmapSource? CreateBlurredBackdropImage(
            BackdropSnapshot? backdrop,
            int blurRadius,
            double saturation = 1.18,
            Color? tintColor = null,
            double tintStrength = 0.0)
        {
            if (backdrop == null || backdrop.Pixels == null || backdrop.Width < 2 || backdrop.Height < 2) return null;
            if (backdrop.Pixels.Length < (long)backdrop.Width * backdrop.Height * 4) return null;

            int w = backdrop.Width;
            int h = backdrop.Height;
            byte[] copy = new byte[w * h * 4];
            Buffer.BlockCopy(backdrop.Pixels, 0, copy, 0, copy.Length);

            int r = Math.Clamp(blurRadius, 0, 16);
            if (r > 0)
            {
                BoxBlurBgra(copy, w, h, r);
                if (r >= 2) BoxBlurBgra(copy, w, h, Math.Max(1, r / 2));
            }

            double sat = double.IsFinite(saturation) ? Math.Clamp(saturation, 0.5, 2.2) : 1.18;
            double tintAlpha = tintColor.HasValue && double.IsFinite(tintStrength)
                ? Math.Clamp(tintStrength, 0.0, 0.65)
                : 0.0;
            bool hasTint = tintAlpha > 0.005;
            double tR = tintColor?.R ?? 0;
            double tG = tintColor?.G ?? 0;
            double tB = tintColor?.B ?? 0;

            if (Math.Abs(sat - 1.0) > 0.01 || hasTint)
            {
                for (int i = 0; i < copy.Length; i += 4)
                {
                    double b = copy[i + 0];
                    double g = copy[i + 1];
                    double rCh = copy[i + 2];
                    if (Math.Abs(sat - 1.0) > 0.01)
                    {
                        double luma = 0.299 * rCh + 0.587 * g + 0.114 * b;
                        b = luma + (b - luma) * sat;
                        g = luma + (g - luma) * sat;
                        rCh = luma + (rCh - luma) * sat;
                    }
                    if (hasTint)
                    {
                        b = b * (1.0 - tintAlpha) + tB * tintAlpha;
                        g = g * (1.0 - tintAlpha) + tG * tintAlpha;
                        rCh = rCh * (1.0 - tintAlpha) + tR * tintAlpha;
                    }
                    copy[i + 0] = ClampByte(b);
                    copy[i + 1] = ClampByte(g);
                    copy[i + 2] = ClampByte(rCh);
                    copy[i + 3] = 255;
                }
            }

            var wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, w, h), copy, w * 4, 0);
            wb.Freeze();
            return wb;
        }

        /// <summary>
        /// Renders a physically-inspired Liquid Glass lens image for a keycap rectangle located at
        /// (offsetX, offsetY) inside the provided BackdropSnapshot.
        /// </summary>
        public static BitmapSource? RenderRefractedGlass(
            BackdropSnapshot backdrop,
            int offsetX,
            int offsetY,
            int width,
            int height,
            LiquidGlassOptions options)
        {
            if (backdrop == null || backdrop.Pixels == null || backdrop.Width <= 0 || backdrop.Height <= 0) return null;
            if (backdrop.Pixels.Length < (long)backdrop.Width * backdrop.Height * 4) return null;
            if (width < 4 || height < 4) return null;
            width = Math.Min(width, 1024);
            height = Math.Min(height, 512);

            double refraction = double.IsFinite(options.Refraction) ? Math.Clamp(options.Refraction, 0.0, 2.5) : 1.0;
            double dispersion = double.IsFinite(options.Dispersion) ? Math.Clamp(options.Dispersion, 0.0, 1.2) : 0.45;
            int blurRadius = Math.Clamp(options.BlurRadius, 0, 16);
            double saturation = double.IsFinite(options.Saturation) ? Math.Clamp(options.Saturation, 0.5, 2.2) : 1.18;
            double safeCornerRadius = double.IsFinite(options.CornerRadius) ? options.CornerRadius : 10.0;
            double safeTintStrength = double.IsFinite(options.TintStrength) ? options.TintStrength : 0.0;

            int pad = Math.Clamp((int)Math.Ceiling(refraction * 14.0 + blurRadius + 4), 4, 28);
            int srcW = width + pad * 2;
            int srcH = height + pad * 2;
            byte[] patch = ExtractPaddedPatch(backdrop, offsetX - pad, offsetY - pad, srcW, srcH);

            if (blurRadius > 0)
            {
                int r1 = Math.Max(1, blurRadius);
                int r2 = Math.Max(1, blurRadius / 2);
                BoxBlurBgra(patch, srcW, srcH, r1);
                BoxBlurBgra(patch, srcW, srcH, r2);
            }

            byte[] output = new byte[width * height * 4];
            double halfW = width * 0.5;
            double halfH = height * 0.5;
            double maxR = Math.Min(halfW, halfH) - 0.5;
            double cornerR = Math.Clamp(safeCornerRadius, 1.0, Math.Max(1.0, maxR));
            double innerHalfW = Math.Max(0.5, halfW - cornerR);
            double innerHalfH = Math.Max(0.5, halfH - cornerR);
            double bezel = Math.Clamp(Math.Min(width, height) * 0.34, 7.0, 22.0);
            double maxBend = 11.0 * refraction;
            double domeBend = 2.0 * refraction;
            double dispScale = dispersion * 0.42;

            bool hasTint = options.Tint.HasValue && safeTintStrength > 0.001;
            double tintR = hasTint ? options.Tint!.Value.R : 0;
            double tintG = hasTint ? options.Tint!.Value.G : 0;
            double tintB = hasTint ? options.Tint!.Value.B : 0;
            double tintAlpha = hasTint ? Math.Clamp(safeTintStrength, 0.0, 0.75) : 0.0;

            for (int y = 0; y < height; y++)
            {
                double py = (y + 0.5) - halfH;
                double ay = Math.Abs(py);
                double qy = ay - innerHalfH;
                int rowOut = y * width * 4;

                for (int x = 0; x < width; x++)
                {
                    double px = (x + 0.5) - halfW;
                    double ax = Math.Abs(px);
                    double qx = ax - innerHalfW;

                    // Exact Rounded-Rectangle Signed Distance Field
                    double ox = qx > 0 ? qx : 0;
                    double oy = qy > 0 ? qy : 0;
                    double outsideLen = Math.Sqrt(ox * ox + oy * oy);
                    double insideMax = Math.Max(qx, qy);
                    double sdf = outsideLen + (insideMax < 0 ? insideMax : 0) - cornerR;

                    if (sdf > 0.5) continue;

                    double edgeAlpha = sdf > -0.5 ? (0.5 - sdf) : 1.0;
                    double depth = Math.Max(0.0, -sdf);

                    // Outward unit normal from SDF gradient
                    double nx, ny;
                    if (outsideLen > 1e-5)
                    {
                        nx = (ox / outsideLen) * (px >= 0 ? 1.0 : -1.0);
                        ny = (oy / outsideLen) * (py >= 0 ? 1.0 : -1.0);
                    }
                    else if (qx > qy)
                    {
                        nx = px >= 0 ? 1.0 : -1.0;
                        ny = 0.0;
                    }
                    else
                    {
                        nx = 0.0;
                        ny = py >= 0 ? 1.0 : -1.0;
                    }

                    // Meniscus lens curve (strong optical bending around curved rim, subtle dome in center)
                    double edgeT = Math.Clamp(depth / bezel, 0.0, 1.0);
                    double rimFactor = Math.Pow(1.0 - edgeT, 1.65);
                    double bend = rimFactor * maxBend;

                    // Pull light inward at bezel (convex droplet/pill magnifying rim)
                    double dispX = -nx * bend - (px / Math.Max(1.0, halfW)) * domeBend;
                    double dispY = -ny * bend - (py / Math.Max(1.0, halfH)) * domeBend;

                    double baseX = x + pad;
                    double baseY = y + pad;

                    double rVal, gVal, bVal;
                    if (dispScale > 0.005 && (Math.Abs(dispX) > 0.05 || Math.Abs(dispY) > 0.05))
                    {
                        rVal = SampleChannelBilinear(patch, srcW, srcH, baseX + dispX * (1.0 + dispScale), baseY + dispY * (1.0 + dispScale), 2);
                        gVal = SampleChannelBilinear(patch, srcW, srcH, baseX + dispX, baseY + dispY, 1);
                        bVal = SampleChannelBilinear(patch, srcW, srcH, baseX + dispX * (1.0 - dispScale), baseY + dispY * (1.0 - dispScale), 0);
                    }
                    else
                    {
                        SampleRgbBilinear(patch, srcW, srcH, baseX + dispX, baseY + dispY, out rVal, out gVal, out bVal);
                    }

                    // Vibrancy saturation boost
                    if (Math.Abs(saturation - 1.0) > 0.01)
                    {
                        double luma = 0.299 * rVal + 0.587 * gVal + 0.114 * bVal;
                        rVal = luma + (rVal - luma) * saturation;
                        gVal = luma + (gVal - luma) * saturation;
                        bVal = luma + (bVal - luma) * saturation;
                    }

                    // Optional tint (e.g., gamepad button color or CSS glass tint)
                    if (hasTint)
                    {
                        rVal = rVal * (1.0 - tintAlpha) + tintR * tintAlpha;
                        gVal = gVal * (1.0 - tintAlpha) + tintG * tintAlpha;
                        bVal = bVal * (1.0 - tintAlpha) + tintB * tintAlpha;
                    }

                    // Top-left directional specular highlight + bottom-right caustic bounce + Fresnel rim
                    double rimBand = 1.0 - edgeT;
                    double topLeftDot = Math.Max(0.0, -(nx * 0.64 + ny * 0.77));
                    double botRightDot = Math.Max(0.0, nx * 0.56 + ny * 0.83);
                    double spec = Math.Pow(topLeftDot, 2.2) * rimBand * rimBand * 92.0;
                    double caustic = Math.Pow(botRightDot, 2.6) * rimBand * rimBand * 52.0;
                    double fresnel = Math.Pow(1.0 - Math.Clamp(depth / (bezel * 0.52), 0.0, 1.0), 2.3) * 44.0;

                    // Subtle milky translucent lift on top dome
                    double topSheen = Math.Max(0.0, 1.0 - (y / (double)Math.Max(1, height)) * 2.2) * 14.0;

                    rVal += spec + caustic * 0.58 + fresnel + topSheen;
                    gVal += spec + caustic * 0.92 + fresnel + topSheen;
                    bVal += spec * 1.04 + caustic * 1.15 + fresnel * 1.08 + topSheen * 1.05;

                    int idx = rowOut + x * 4;
                    double a = edgeAlpha * 0.94;
                    // Premultiplied Pbgra32 for crisp WPF compositing
                    output[idx + 0] = ClampByte(bVal * a);
                    output[idx + 1] = ClampByte(gVal * a);
                    output[idx + 2] = ClampByte(rVal * a);
                    output[idx + 3] = ClampByte(a * 255.0);
                }
            }

            var wb = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, width, height), output, width * 4, 0);
            wb.Freeze();
            return wb;
        }

        /// <summary>
        /// Renders ONE continuous smooth-union (polynomial smin metaball SDF) liquid surface
        /// fusing all keycaps in a group seamlessly with zero internal vertical borders,
        /// continuous optical refraction + chromatic dispersion across concave liquid necks,
        /// Fresnel specular rim lighting, and optional animated rainbow perimeter.
        /// </summary>
        public static BitmapSource? RenderMetaballGroup(
            BackdropSnapshot? backdrop,
            int backdropOffsetX,
            int backdropOffsetY,
            int width,
            int height,
            System.Collections.Generic.IReadOnlyList<MetaballKeyRect> keys,
            MetaballRenderOptions opts,
            double backdropScaleX = 1.0,
            double backdropScaleY = 1.0)
        {
            if (keys == null || keys.Count == 0 || width < 6 || height < 6) return null;
            width = Math.Min(width, 2000);
            height = Math.Min(height, 560);
            if ((long)width * height > 960_000) return null;

            double refraction = double.IsFinite(opts.Refraction) ? Math.Clamp(opts.Refraction, 0.0, 2.5) : 1.0;
            double dispersion = double.IsFinite(opts.Dispersion) ? Math.Clamp(opts.Dispersion, 0.0, 1.2) : 0.45;
            int blurRadius = Math.Clamp(opts.BlurRadius, 0, 16);
            double saturation = double.IsFinite(opts.Saturation) ? Math.Clamp(opts.Saturation, 0.5, 2.2) : 1.18;
            double borderW = double.IsFinite(opts.BorderWidth) ? Math.Clamp(opts.BorderWidth, 0.0, 12.0) : 1.6;
            double smoothK = double.IsFinite(opts.SmoothK) ? Math.Clamp(opts.SmoothK, 2.0, 128.0) : 32.0;
            double masterOpacity = double.IsFinite(opts.Opacity) ? Math.Clamp(opts.Opacity, 0.05, 1.0) : 1.0;
            double bdScaleX = double.IsFinite(backdropScaleX) && backdropScaleX > 0.1 ? backdropScaleX : 1.0;
            double bdScaleY = double.IsFinite(backdropScaleY) && backdropScaleY > 0.1 ? backdropScaleY : 1.0;

            bool hasBackdrop = opts.IsLiquidGlass && opts.UseRealBackdrop &&
                               backdrop != null && backdrop.Pixels != null &&
                               backdrop.Width > 0 && backdrop.Height > 0 &&
                               backdrop.Pixels.Length >= (long)backdrop.Width * backdrop.Height * 4;

            // Sample backdrop at its native pixel resolution (avoids unnecessary over-blurring when supersampling SDF at 2x)
            int bdW = Math.Max(4, (int)Math.Ceiling(width / bdScaleX));
            int bdH = Math.Max(4, (int)Math.Ceiling(height / bdScaleY));
            int pad = hasBackdrop ? Math.Clamp((int)Math.Ceiling(refraction * 14.0 + blurRadius + 4), 4, 28) : 0;
            int srcW = bdW + pad * 2;
            int srcH = bdH + pad * 2;
            byte[]? patch = null;
            if (hasBackdrop)
            {
                patch = ExtractPaddedPatch(backdrop!, backdropOffsetX - pad, backdropOffsetY - pad, srcW, srcH);
                if (blurRadius > 0)
                {
                    int r1 = Math.Max(1, blurRadius);
                    int r2 = Math.Max(1, blurRadius / 2);
                    BoxBlurBgra(patch, srcW, srcH, r1);
                    BoxBlurBgra(patch, srcW, srcH, r2);
                }
            }

            // Precompute rounded-droplet parameters per keycap (plump pill-like corners ensure authentic C2 concave waists)
            int n = keys.Count;
            var cx = new double[n];
            var cy = new double[n];
            var ihw = new double[n];
            var ihh = new double[n];
            var rad = new double[n];
            var fillR = new double[n];
            var fillG = new double[n];
            var fillB = new double[n];
            var fillA = new double[n];
            var rimR = new double[n];
            var rimG = new double[n];
            var rimB = new double[n];
            double minKeyH = double.MaxValue;

            for (int i = 0; i < n; i++)
            {
                var k = keys[i];
                double kw = Math.Max(4.0, k.Width);
                double kh = Math.Max(4.0, k.Height);
                minKeyH = Math.Min(minKeyH, kh);
                cx[i] = k.X + kw * 0.5;
                cy[i] = k.Y + kh * 0.5;
                double maxR = Math.Min(kw, kh) * 0.48;
                double effR = Math.Clamp(Math.Max(k.CornerRadius, kh * 0.44), 4.0, Math.Max(4.0, maxR));
                rad[i] = effR;
                ihw[i] = Math.Max(0.5, kw * 0.5 - effR);
                ihh[i] = Math.Max(0.5, kh * 0.5 - effR);
                fillR[i] = k.FillColor.R;
                fillG[i] = k.FillColor.G;
                fillB[i] = k.FillColor.B;
                fillA[i] = k.FillColor.A / 255.0;
                rimR[i] = k.BorderColor.R;
                rimG[i] = k.BorderColor.G;
                rimB[i] = k.BorderColor.B;
            }
            if (!double.IsFinite(minKeyH) || minKeyH < 8) minKeyH = 44.0;

            // Step 1: Evaluate smooth-union SDF + smoothly blended color field on padded (width+2) x (height+2) grid
            int gw = width + 2;
            int gh = height + 2;
            var sdfGrid = new float[gw * gh];
            var blendR = new byte[width * height];
            var blendG = new byte[width * height];
            var blendB = new byte[width * height];
            var blendA = new byte[width * height];
            var blendRimR = new byte[width * height];
            var blendRimG = new byte[width * height];
            var blendRimB = new byte[width * height];

            for (int gy = 0; gy < gh; gy++)
            {
                double py = gy - 0.5;
                int gRow = gy * gw;
                bool insideImgY = gy >= 1 && gy <= height;
                int imgRow = (gy - 1) * width;

                for (int gx = 0; gx < gw; gx++)
                {
                    double px = gx - 0.5;

                    double d = RoundedRectSdf(px - cx[0], py - cy[0], ihw[0], ihh[0], rad[0]);
                    double cr = fillR[0], cg = fillG[0], cb = fillB[0], ca = fillA[0];
                    double br = rimR[0], bg = rimG[0], bb = rimB[0];

                    for (int i = 1; i < n; i++)
                    {
                        double di = RoundedRectSdf(px - cx[i], py - cy[i], ihw[i], ihh[i], rad[i]);
                        double h = Math.Clamp(0.5 + 0.5 * (di - d) / smoothK, 0.0, 1.0);
                        d = di * (1.0 - h) + d * h - smoothK * h * (1.0 - h);

                        if (insideImgY && gx >= 1 && gx <= width)
                        {
                            double inv = 1.0 - h;
                            cr = cr * h + fillR[i] * inv;
                            cg = cg * h + fillG[i] * inv;
                            cb = cb * h + fillB[i] * inv;
                            ca = ca * h + fillA[i] * inv;
                            br = br * h + rimR[i] * inv;
                            bg = bg * h + rimG[i] * inv;
                            bb = bb * h + rimB[i] * inv;
                        }
                    }

                    sdfGrid[gRow + gx] = (float)d;
                    if (insideImgY && gx >= 1 && gx <= width)
                    {
                        int pIdx = imgRow + (gx - 1);
                        blendR[pIdx] = ClampByte(cr);
                        blendG[pIdx] = ClampByte(cg);
                        blendB[pIdx] = ClampByte(cb);
                        blendA[pIdx] = ClampByte(ca * 255.0);
                        blendRimR[pIdx] = ClampByte(br);
                        blendRimG[pIdx] = ClampByte(bg);
                        blendRimB[pIdx] = ClampByte(bb);
                    }
                }
            }

            // Step 2: Shade unified metaball surface with singularity-free 3D meniscus normals & smooth AA
            byte[] output = new byte[width * height * 4];
            double bezel = Math.Clamp(minKeyH * 0.34, 8.0, 44.0);
            double maxBend = 10.5 * refraction; // in native backdrop pixels
            double dispScale = dispersion * 0.42;
            double rimThickness = opts.RainbowRim ? Math.Max(borderW, 2.0 * bdScaleX) : borderW;
            double aaHalf = 0.85; // smooth sub-pixel anti-aliasing width

            for (int y = 0; y < height; y++)
            {
                int gRow = (y + 1) * gw;
                int pRow = y * width;
                int outRow = y * width * 4;
                double bdY = y / bdScaleY + pad;

                for (int x = 0; x < width; x++)
                {
                    int gIdx = gRow + (x + 1);
                    double sdf = sdfGrid[gIdx];
                    if (sdf > aaHalf * 2.5) continue;

                    // Singularity-free true gradient normal:
                    // At outer perimeter |grad| ≈ 1.0 -> full curved liquid meniscus tilt.
                    // At saddle centers between fused keycaps |grad| -> 0.0 -> smoothly flattens to (0, 0, 1),
                    // completely eliminating any X-shaped pinch/bowtie crease in the connecting neck!
                    double gxGrad = (sdfGrid[gIdx + 1] - sdfGrid[gIdx - 1]) * 0.5;
                    double gyGrad = (sdfGrid[gIdx + gw] - sdfGrid[gIdx - gw]) * 0.5;
                    double gSq = gxGrad * gxGrad + gyGrad * gyGrad;
                    double gMag = Math.Sqrt(gSq);
                    double gWeight = SmoothStep(0.0, 0.85, gMag);
                    double invLen = gMag > 1e-5 ? (gWeight / gMag) : 0.0;
                    double nx = gxGrad * invLen;
                    double ny = gyGrad * invLen;

                    // First-order Euclidean distance correction (sdf / |grad|) so outer AA and border stroke
                    // remain strictly uniform pixel width even inside concave smin valleys!
                    double euclidSdf = sdf / Math.Max(0.32, gMag);
                    if (euclidSdf > aaHalf) continue;

                    double edgeAlpha = SmoothStep(aaHalf, -aaHalf, euclidSdf);
                    double depth = Math.Max(0.0, -euclidSdf);

                    int pIdx = pRow + x;
                    double rVal, gVal, bVal, outAlpha;

                    double edgeT = Math.Clamp(depth / bezel, 0.0, 1.0);
                    double rimBand = 1.0 - edgeT;
                    // Damp lighting smoothly where saddle gradient vanishes
                    double topLeftDot = Math.Max(0.0, -(nx * 0.62 + ny * 0.78));
                    double botRightDot = Math.Max(0.0, nx * 0.56 + ny * 0.83);

                    if (opts.IsLiquidGlass)
                    {
                        if (hasBackdrop && patch != null)
                        {
                            double bend = Math.Pow(rimBand, 1.75) * maxBend;
                            double dispX = -nx * bend;
                            double dispY = -ny * bend;
                            double baseX = x / bdScaleX + pad;

                            if (dispScale > 0.005 && (Math.Abs(dispX) > 0.05 || Math.Abs(dispY) > 0.05))
                            {
                                rVal = SampleChannelBilinear(patch, srcW, srcH, baseX + dispX * (1.0 + dispScale), bdY + dispY * (1.0 + dispScale), 2);
                                gVal = SampleChannelBilinear(patch, srcW, srcH, baseX + dispX, bdY + dispY, 1);
                                bVal = SampleChannelBilinear(patch, srcW, srcH, baseX + dispX * (1.0 - dispScale), bdY + dispY * (1.0 - dispScale), 0);
                            }
                            else
                            {
                                SampleRgbBilinear(patch, srcW, srcH, baseX + dispX, bdY + dispY, out rVal, out gVal, out bVal);
                            }

                            if (Math.Abs(saturation - 1.0) > 0.01)
                            {
                                double luma = 0.299 * rVal + 0.587 * gVal + 0.114 * bVal;
                                rVal = luma + (rVal - luma) * saturation;
                                gVal = luma + (gVal - luma) * saturation;
                                bVal = luma + (bVal - luma) * saturation;
                            }

                            double rimCurve = rimBand * rimBand * gWeight;
                            double spec = Math.Pow(topLeftDot, 2.2) * rimCurve * 86.0;
                            double caustic = Math.Pow(botRightDot, 2.4) * rimCurve * 48.0;
                            double fresnel = Math.Pow(1.0 - Math.Clamp(depth / (bezel * 0.45), 0.0, 1.0), 2.3) * 44.0 * gWeight;
                            double topSheen = Math.Max(0.0, 1.0 - (y / (double)Math.Max(1, height)) * 2.2) * 14.0;

                            rVal += spec + caustic * 0.58 + fresnel + topSheen;
                            gVal += spec + caustic * 0.92 + fresnel + topSheen;
                            bVal += spec * 1.04 + caustic * 1.15 + fresnel * 1.08 + topSheen * 1.05;
                            outAlpha = edgeAlpha * 0.95;
                        }
                        else
                        {
                            double rimCurve = rimBand * rimBand * gWeight;
                            double spec = Math.Pow(topLeftDot, 2.0) * rimCurve * 155.0;
                            double caustic = Math.Pow(botRightDot, 2.2) * rimCurve * 95.0;
                            double fresnel = Math.Pow(rimBand, 2.2) * 85.0 * gWeight;
                            rVal = 58 + spec + caustic * 0.55 + fresnel * 0.85;
                            gVal = 110 + spec + caustic * 0.92 + fresnel * 0.95;
                            bVal = 155 + spec + caustic * 1.12 + fresnel;
                            outAlpha = edgeAlpha * Math.Clamp(0.18 + rimBand * 0.42 * gWeight, 0.18, 0.72);
                        }
                    }
                    else if (opts.IsTransparentClear)
                    {
                        rVal = 235;
                        gVal = 248;
                        bVal = 255;
                        outAlpha = edgeAlpha * 0.03;
                    }
                    else
                    {
                        rVal = blendR[pIdx];
                        gVal = blendG[pIdx];
                        bVal = blendB[pIdx];
                        double baseA = Math.Max(0.35, blendA[pIdx] / 255.0);

                        double rimCurve = rimBand * rimBand * gWeight;
                        double spec = Math.Pow(topLeftDot, 2.2) * rimCurve * 72.0;
                        double topSheen = Math.Max(0.0, 1.0 - (y / (double)Math.Max(1, height)) * 2.3) * 22.0;
                        double botShade = Math.Pow(botRightDot, 2.0) * rimCurve * 20.0;

                        rVal = rVal + spec + topSheen - botShade;
                        gVal = gVal + spec + topSheen - botShade;
                        bVal = bVal + spec + topSheen - botShade;
                        outAlpha = edgeAlpha * baseA;
                    }

                    // Razor-smooth anti-aliased continuous outer border around the ENTIRE fused metaball perimeter
                    if (rimThickness > 0.2 && depth < rimThickness + aaHalf)
                    {
                        double innerRimAA = SmoothStep(rimThickness + aaHalf, rimThickness - aaHalf, depth);
                        double rimCov = edgeAlpha * innerRimAA;

                        double rr, rg, rb;
                        if (opts.RainbowRim)
                        {
                            double u = (x / (double)Math.Max(1, width)) * 0.85 + (y / (double)Math.Max(1, height)) * 0.25 + opts.RainbowPhase;
                            SampleRainbowStop(u, out rr, out rg, out rb);
                        }
                        else if (opts.IsLiquidGlass)
                        {
                            double specBoost = Math.Max(0.28, topLeftDot * 0.82 + botRightDot * 0.62);
                            rr = 178 + 77 * specBoost;
                            rg = 216 + 39 * specBoost;
                            rb = 246 + 9 * specBoost;
                        }
                        else
                        {
                            rr = blendRimR[pIdx];
                            rg = blendRimG[pIdx];
                            rb = blendRimB[pIdx];
                        }

                        if (opts.IsTransparentClear)
                        {
                            // Pure anti-aliased rim over clear interior (zero jagged inner step!)
                            double rimAlpha = rimCov * 0.94;
                            double totalA = Math.Max(outAlpha, rimAlpha);
                            if (totalA > 1e-4)
                            {
                                double wRim = rimAlpha / totalA;
                                rVal = rVal * (1.0 - wRim) + rr * wRim;
                                gVal = gVal * (1.0 - wRim) + rg * wRim;
                                bVal = bVal * (1.0 - wRim) + rb * wRim;
                            }
                            outAlpha = totalA;
                        }
                        else
                        {
                            double blendW = innerRimAA * (opts.IsLiquidGlass && !opts.RainbowRim ? 0.72 : 0.92);
                            rVal = rVal * (1.0 - blendW) + rr * blendW;
                            gVal = gVal * (1.0 - blendW) + rg * blendW;
                            bVal = bVal * (1.0 - blendW) + rb * blendW;
                            outAlpha = Math.Max(outAlpha, rimCov * (opts.IsLiquidGlass && !opts.RainbowRim ? 0.78 : 0.95));
                        }
                    }

                    double a = Math.Clamp(outAlpha * masterOpacity, 0.0, 1.0);
                    int idx = outRow + x * 4;
                    output[idx + 0] = ClampByte(bVal * a);
                    output[idx + 1] = ClampByte(gVal * a);
                    output[idx + 2] = ClampByte(rVal * a);
                    output[idx + 3] = ClampByte(a * 255.0);
                }
            }

            var wb = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, width, height), output, width * 4, 0);
            wb.Freeze();
            return wb;
        }

        private static double SmoothStep(double edge0, double edge1, double x)
        {
            double denom = edge1 - edge0;
            if (Math.Abs(denom) < 1e-9) return x >= edge1 ? 1.0 : 0.0;
            double t = Math.Clamp((x - edge0) / denom, 0.0, 1.0);
            return t * t * (3.0 - 2.0 * t);
        }

        private static double RoundedRectSdf(double px, double py, double innerHalfW, double innerHalfH, double radius)
        {
            double qx = Math.Abs(px) - innerHalfW;
            double qy = Math.Abs(py) - innerHalfH;
            double ox = qx > 0 ? qx : 0;
            double oy = qy > 0 ? qy : 0;
            double outLen = Math.Sqrt(ox * ox + oy * oy);
            double inMax = Math.Max(qx, qy);
            return outLen + (inMax < 0 ? inMax : 0) - radius;
        }

        private static void SampleRainbowStop(double t, out double r, out double g, out double b)
        {
            // Seamless cyclic 4-stop rainbow matching GlassBrushes.CreateAnimatedRainbowRimBrush
            double u = t - Math.Floor(t);
            double s = u * 4.0;
            int idx = (int)s % 4;
            double f = s - Math.Floor(s);
            (double R, double G, double B) c0 = idx switch
            {
                0 => (0x38, 0xBD, 0xF8),
                1 => (0x81, 0x8C, 0xF8),
                2 => (0xF4, 0x72, 0xB6),
                _ => (0x34, 0xD3, 0x99)
            };
            (double R, double G, double B) c1 = idx switch
            {
                0 => (0x81, 0x8C, 0xF8),
                1 => (0xF4, 0x72, 0xB6),
                2 => (0x34, 0xD3, 0x99),
                _ => (0x38, 0xBD, 0xF8)
            };
            r = c0.R + (c1.R - c0.R) * f;
            g = c0.G + (c1.G - c0.G) * f;
            b = c0.B + (c1.B - c0.B) * f;
        }

        private static byte[] ExtractPaddedPatch(BackdropSnapshot src, int startX, int startY, int w, int h)
        {
            byte[] dst = new byte[w * h * 4];
            int sw = src.Width;
            int sh = src.Height;
            byte[] sp = src.Pixels;

            for (int y = 0; y < h; y++)
            {
                int sy = Math.Clamp(startY + y, 0, sh - 1);
                int sRow = sy * sw * 4;
                int dRow = y * w * 4;
                for (int x = 0; x < w; x++)
                {
                    int sx = Math.Clamp(startX + x, 0, sw - 1);
                    int sIdx = sRow + sx * 4;
                    int dIdx = dRow + x * 4;
                    dst[dIdx + 0] = sp[sIdx + 0];
                    dst[dIdx + 1] = sp[sIdx + 1];
                    dst[dIdx + 2] = sp[sIdx + 2];
                    dst[dIdx + 3] = 255;
                }
            }
            return dst;
        }

        private static void BoxBlurBgra(byte[] pixels, int w, int h, int radius)
        {
            if (radius <= 0 || w < 2 || h < 2) return;
            byte[] temp = new byte[pixels.Length];
            int win = radius * 2 + 1;

            // Horizontal pass
            for (int y = 0; y < h; y++)
            {
                int row = y * w * 4;
                int sumB = 0, sumG = 0, sumR = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int cx = Math.Clamp(k, 0, w - 1);
                    int idx = row + cx * 4;
                    sumB += pixels[idx + 0];
                    sumG += pixels[idx + 1];
                    sumR += pixels[idx + 2];
                }
                for (int x = 0; x < w; x++)
                {
                    int dIdx = row + x * 4;
                    temp[dIdx + 0] = (byte)(sumB / win);
                    temp[dIdx + 1] = (byte)(sumG / win);
                    temp[dIdx + 2] = (byte)(sumR / win);
                    temp[dIdx + 3] = 255;

                    int remX = Math.Clamp(x - radius, 0, w - 1);
                    int addX = Math.Clamp(x + radius + 1, 0, w - 1);
                    int rIdx = row + remX * 4;
                    int aIdx = row + addX * 4;
                    sumB += pixels[aIdx + 0] - pixels[rIdx + 0];
                    sumG += pixels[aIdx + 1] - pixels[rIdx + 1];
                    sumR += pixels[aIdx + 2] - pixels[rIdx + 2];
                }
            }

            // Vertical pass
            for (int x = 0; x < w; x++)
            {
                int col = x * 4;
                int sumB = 0, sumG = 0, sumR = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int cy = Math.Clamp(k, 0, h - 1);
                    int idx = cy * w * 4 + col;
                    sumB += temp[idx + 0];
                    sumG += temp[idx + 1];
                    sumR += temp[idx + 2];
                }
                for (int y = 0; y < h; y++)
                {
                    int dIdx = y * w * 4 + col;
                    pixels[dIdx + 0] = (byte)(sumB / win);
                    pixels[dIdx + 1] = (byte)(sumG / win);
                    pixels[dIdx + 2] = (byte)(sumR / win);
                    pixels[dIdx + 3] = 255;

                    int remY = Math.Clamp(y - radius, 0, h - 1);
                    int addY = Math.Clamp(y + radius + 1, 0, h - 1);
                    int rIdx = remY * w * 4 + col;
                    int aIdx = addY * w * 4 + col;
                    sumB += temp[aIdx + 0] - temp[rIdx + 0];
                    sumG += temp[aIdx + 1] - temp[rIdx + 1];
                    sumR += temp[aIdx + 2] - temp[rIdx + 2];
                }
            }
        }

        private static double SampleChannelBilinear(byte[] img, int w, int h, double fx, double fy, int ch)
        {
            fx = Math.Clamp(fx, 0, w - 1.001);
            fy = Math.Clamp(fy, 0, h - 1.001);
            int x0 = (int)fx;
            int y0 = (int)fy;
            int x1 = Math.Min(x0 + 1, w - 1);
            int y1 = Math.Min(y0 + 1, h - 1);
            double tx = fx - x0;
            double ty = fy - y0;

            int i00 = (y0 * w + x0) * 4 + ch;
            int i10 = (y0 * w + x1) * 4 + ch;
            int i01 = (y1 * w + x0) * 4 + ch;
            int i11 = (y1 * w + x1) * 4 + ch;

            double top = img[i00] + (img[i10] - img[i00]) * tx;
            double bot = img[i01] + (img[i11] - img[i01]) * tx;
            return top + (bot - top) * ty;
        }

        private static void SampleRgbBilinear(byte[] img, int w, int h, double fx, double fy, out double r, out double g, out double b)
        {
            fx = Math.Clamp(fx, 0, w - 1.001);
            fy = Math.Clamp(fy, 0, h - 1.001);
            int x0 = (int)fx;
            int y0 = (int)fy;
            int x1 = Math.Min(x0 + 1, w - 1);
            int y1 = Math.Min(y0 + 1, h - 1);
            double tx = fx - x0;
            double ty = fy - y0;

            int i00 = (y0 * w + x0) * 4;
            int i10 = (y0 * w + x1) * 4;
            int i01 = (y1 * w + x0) * 4;
            int i11 = (y1 * w + x1) * 4;

            double w00 = (1 - tx) * (1 - ty);
            double w10 = tx * (1 - ty);
            double w01 = (1 - tx) * ty;
            double w11 = tx * ty;

            b = img[i00] * w00 + img[i10] * w10 + img[i01] * w01 + img[i11] * w11;
            g = img[i00 + 1] * w00 + img[i10 + 1] * w10 + img[i01 + 1] * w01 + img[i11 + 1] * w11;
            r = img[i00 + 2] * w00 + img[i10 + 2] * w10 + img[i01 + 2] * w01 + img[i11 + 2] * w11;
        }

        private static byte ClampByte(double v) =>
            v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)Math.Round(v);
    }
}
