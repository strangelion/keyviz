using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Keyviz.Native;

namespace Keyviz.Helpers
{
    /// <summary>
    /// Captures the live desktop and windows directly beneath KeycapStreamWindow WITHOUT
    /// self-capture, flicker, or WDA_EXCLUDEFROMCAPTURE (keeping Sunshine/OBS 100% compatible).
    /// </summary>
    public static class LiveBackdropCapturer
    {
        private const long MaxCapturePixels = 2_000_000;
        private const int MaxWindowDim = 3840;
        private const int MaxWindowHeight = 2160;
        private const long WS_EX_TOPMOST = 0x00000008L;

        private readonly record struct WindowLayer(IntPtr Hwnd, Win32Native.RECT Rect, bool IsLayered);

        public static BackdropSnapshot? CaptureBehindOverlay(
            IntPtr overlayHwnd,
            int screenX,
            int screenY,
            int width,
            int height,
            BackdropSnapshot? desktopBase)
        {
            if (width <= 0 || height <= 0 || width > 4096 || height > 2160 || (long)width * height > MaxCapturePixels)
            {
                return null;
            }

            uint selfPid = (uint)Environment.ProcessId;
            var target = new Win32Native.RECT
            {
                Left = screenX,
                Top = screenY,
                Right = screenX + width,
                Bottom = screenY + height
            };

            var layers = new List<WindowLayer>(16);
            IntPtr shellWallpaperHwnd = IntPtr.Zero;
            var shellWallpaperRect = default(Win32Native.RECT);
            bool fullyCovered = false;
            var classBuf = new StringBuilder(64);

            try
            {
                Win32Native.EnumWindows((hwnd, _) =>
                {
                    if (hwnd == IntPtr.Zero || hwnd == overlayHwnd) return true;
                    if (!Win32Native.IsWindowVisible(hwnd) || Win32Native.IsIconic(hwnd)) return true;

                    if (Win32Native.DwmGetWindowAttribute(hwnd, Win32Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                    {
                        return true;
                    }

                    long exStyle = Win32Native.GetWindowLongPtr(hwnd, Win32Native.GWL_EXSTYLE);
                    Win32Native.GetWindowThreadProcessId(hwnd, out uint pid);
                    if (pid == selfPid && ((exStyle & WS_EX_TOPMOST) != 0 || (exStyle & Win32Native.WS_EX_TRANSPARENT) != 0))
                    {
                        // Skip our own overlay HUDs, but allow SettingsWindow so glass refracts it live
                        return true;
                    }

                    if (!TryGetVisualRect(hwnd, out var rect)) return true;
                    if (rect.Right <= rect.Left || rect.Bottom <= rect.Top) return true;
                    if (!Intersects(rect, target)) return true;

                    classBuf.Clear();
                    int clen = Win32Native.GetClassNameW(hwnd, classBuf, classBuf.Capacity);
                    string cls = clen > 0 ? classBuf.ToString() : string.Empty;
                    if (cls is "Progman" or "WorkerW")
                    {
                        if (shellWallpaperHwnd == IntPtr.Zero)
                        {
                            shellWallpaperHwnd = hwnd;
                            shellWallpaperRect = rect;
                        }
                        return true;
                    }
                    if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                    {
                        // Include taskbar as a normal layer when visible under our glass
                    }

                    bool isLayered = (exStyle & Win32Native.WS_EX_LAYERED) != 0;
                    layers.Add(new WindowLayer(hwnd, rect, isLayered));

                    if (!isLayered &&
                        rect.Left <= target.Left && rect.Top <= target.Top &&
                        rect.Right >= target.Right && rect.Bottom >= target.Bottom)
                    {
                        fullyCovered = true;
                        return false; // Nothing beneath this opaque fullscreen/covering window is visible
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
                return null;
            }

            IntPtr screenDc = IntPtr.Zero;
            IntPtr dstDc = IntPtr.Zero;
            IntPtr dstBmp = IntPtr.Zero;
            IntPtr dstOld = IntPtr.Zero;

            try
            {
                screenDc = Win32Native.GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero) return null;

                dstDc = Win32Native.CreateCompatibleDC(screenDc);
                if (dstDc == IntPtr.Zero) return null;

                var bmi = new Win32Native.BITMAPINFO
                {
                    bmiHeader = new Win32Native.BITMAPINFOHEADER
                    {
                        biSize = (uint)Marshal.SizeOf<Win32Native.BITMAPINFOHEADER>(),
                        biWidth = width,
                        biHeight = -height,
                        biPlanes = 1,
                        biBitCount = 32,
                        biCompression = 0
                    }
                };

                dstBmp = Win32Native.CreateDIBSection(dstDc, ref bmi, Win32Native.DIB_RGB_COLORS, out IntPtr dstBits, IntPtr.Zero, 0);
                if (dstBmp == IntPtr.Zero || dstBits == IntPtr.Zero) return null;
                dstOld = Win32Native.SelectObject(dstDc, dstBmp);

                byte[] result = new byte[width * height * 4];
                bool seeded = false;

                // Seed with desktopBase when available (covers wallpaper & edge fallbacks cleanly)
                if (desktopBase != null && desktopBase.Pixels.Length >= (long)desktopBase.Width * desktopBase.Height * 4)
                {
                    CopyRegion(desktopBase, screenX, screenY, result, width, height);
                    seeded = true;
                }

                // Write seeded base into DIB so GDI blits compose on top of it
                if (seeded)
                {
                    Marshal.Copy(result, 0, dstBits, result.Length);
                }
                else if (shellWallpaperHwnd != IntPtr.Zero && !fullyCovered)
                {
                    TryBlitWindow(screenDc, dstDc, shellWallpaperHwnd, shellWallpaperRect, target, width, height, requireNonBlack: true);
                }

                // Composite intersecting windows bottom-to-top
                for (int i = layers.Count - 1; i >= 0; i--)
                {
                    var layer = layers[i];
                    TryBlitWindow(screenDc, dstDc, layer.Hwnd, layer.Rect, target, width, height, requireNonBlack: true);
                }

                Marshal.Copy(dstBits, result, 0, result.Length);

                // Ensure fully opaque alpha for downstream blur/refraction
                for (int i = 3; i < result.Length; i += 4)
                {
                    result[i] = 255;
                }

                return new BackdropSnapshot(result, width, height, screenX, screenY, Environment.TickCount64);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (dstOld != IntPtr.Zero && dstDc != IntPtr.Zero) Win32Native.SelectObject(dstDc, dstOld);
                if (dstBmp != IntPtr.Zero) Win32Native.DeleteObject(dstBmp);
                if (dstDc != IntPtr.Zero) Win32Native.DeleteDC(dstDc);
                if (screenDc != IntPtr.Zero) Win32Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        /// <summary>
        /// Samples an 8x4 grid of pixels into a 64-bit FNV-1a hash so static desktops skip blur & redraw.
        /// </summary>
        public static ulong ComputeFastContentHash(BackdropSnapshot? snap)
        {
            if (snap == null || snap.Pixels == null || snap.Width <= 0 || snap.Height <= 0) return 0UL;
            int w = snap.Width;
            int h = snap.Height;
            byte[] p = snap.Pixels;
            if (p.Length < (long)w * h * 4) return 0UL;

            const ulong fnvOffset = 14695981039346656037UL;
            const ulong fnvPrime = 1099511628211UL;
            ulong hash = fnvOffset;

            hash = (hash ^ (ulong)w) * fnvPrime;
            hash = (hash ^ (ulong)h) * fnvPrime;
            hash = (hash ^ (ulong)(uint)snap.ScreenLeft) * fnvPrime;
            hash = (hash ^ (ulong)(uint)snap.ScreenTop) * fnvPrime;

            const int cols = 8;
            const int rows = 4;
            for (int ry = 0; ry < rows; ry++)
            {
                int y = Math.Clamp((int)(((ry + 0.5) / rows) * h), 0, h - 1);
                int rowOff = y * w * 4;
                for (int cx = 0; cx < cols; cx++)
                {
                    int x = Math.Clamp((int)(((cx + 0.5) / cols) * w), 0, w - 1);
                    int idx = rowOff + x * 4;
                    hash = (hash ^ p[idx + 0]) * fnvPrime;
                    hash = (hash ^ p[idx + 1]) * fnvPrime;
                    hash = (hash ^ p[idx + 2]) * fnvPrime;
                }
            }
            return hash;
        }

        private static bool TryBlitWindow(
            IntPtr screenDc,
            IntPtr dstDc,
            IntPtr hwnd,
            Win32Native.RECT winRect,
            Win32Native.RECT target,
            int dstW,
            int dstH,
            bool requireNonBlack)
        {
            int winW = winRect.Right - winRect.Left;
            int winH = winRect.Bottom - winRect.Top;
            if (winW <= 0 || winH <= 0 || winW > MaxWindowDim || winH > MaxWindowHeight) return false;

            int ix0 = Math.Max(winRect.Left, target.Left);
            int iy0 = Math.Max(winRect.Top, target.Top);
            int ix1 = Math.Min(winRect.Right, target.Right);
            int iy1 = Math.Min(winRect.Bottom, target.Bottom);
            int iw = ix1 - ix0;
            int ih = iy1 - iy0;
            if (iw <= 0 || ih <= 0) return false;

            IntPtr winDc = IntPtr.Zero;
            IntPtr winBmp = IntPtr.Zero;
            IntPtr winOld = IntPtr.Zero;
            try
            {
                winDc = Win32Native.CreateCompatibleDC(screenDc);
                if (winDc == IntPtr.Zero) return false;

                var bmi = new Win32Native.BITMAPINFO
                {
                    bmiHeader = new Win32Native.BITMAPINFOHEADER
                    {
                        biSize = (uint)Marshal.SizeOf<Win32Native.BITMAPINFOHEADER>(),
                        biWidth = winW,
                        biHeight = -winH,
                        biPlanes = 1,
                        biBitCount = 32,
                        biCompression = 0
                    }
                };
                winBmp = Win32Native.CreateDIBSection(winDc, ref bmi, Win32Native.DIB_RGB_COLORS, out IntPtr winBits, IntPtr.Zero, 0);
                if (winBmp == IntPtr.Zero || winBits == IntPtr.Zero) return false;
                winOld = Win32Native.SelectObject(winDc, winBmp);

                if (!Win32Native.PrintWindow(hwnd, winDc, Win32Native.PW_RENDERFULLCONTENT))
                {
                    return false;
                }

                int srcX = ix0 - winRect.Left;
                int srcY = iy0 - winRect.Top;

                if (requireNonBlack && !HasNonBlackSample(winBits, winW, winH, srcX, srcY, iw, ih))
                {
                    return false;
                }

                int dx = Math.Clamp(ix0 - target.Left, 0, dstW - 1);
                int dy = Math.Clamp(iy0 - target.Top, 0, dstH - 1);
                return Win32Native.BitBlt(dstDc, dx, dy, iw, ih, winDc, srcX, srcY, Win32Native.SRCCOPY);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (winOld != IntPtr.Zero && winDc != IntPtr.Zero) Win32Native.SelectObject(winDc, winOld);
                if (winBmp != IntPtr.Zero) Win32Native.DeleteObject(winBmp);
                if (winDc != IntPtr.Zero) Win32Native.DeleteDC(winDc);
            }
        }

        private static bool HasNonBlackSample(IntPtr bits, int winW, int winH, int sx, int sy, int iw, int ih)
        {
            const int sxSteps = 4;
            const int sySteps = 3;
            byte[] px = new byte[3];
            for (int ry = 0; ry < sySteps; ry++)
            {
                int y = Math.Clamp(sy + (int)(((ry + 0.5) / sySteps) * ih), 0, winH - 1);
                for (int rx = 0; rx < sxSteps; rx++)
                {
                    int x = Math.Clamp(sx + (int)(((rx + 0.5) / sxSteps) * iw), 0, winW - 1);
                    int byteOff = (y * winW + x) * 4;
                    Marshal.Copy(IntPtr.Add(bits, byteOff), px, 0, 3);
                    if (px[0] > 0 || px[1] > 0 || px[2] > 0) return true;
                }
            }
            return false;
        }

        private static void CopyRegion(BackdropSnapshot src, int dstOriginX, int dstOriginY, byte[] dst, int dstW, int dstH)
        {
            int sw = src.Width;
            int sh = src.Height;
            byte[] sp = src.Pixels;
            for (int y = 0; y < dstH; y++)
            {
                int sy = Math.Clamp(dstOriginY + y - src.ScreenTop, 0, sh - 1);
                int sRow = sy * sw * 4;
                int dRow = y * dstW * 4;
                for (int x = 0; x < dstW; x++)
                {
                    int sx = Math.Clamp(dstOriginX + x - src.ScreenLeft, 0, sw - 1);
                    int sIdx = sRow + sx * 4;
                    int dIdx = dRow + x * 4;
                    dst[dIdx + 0] = sp[sIdx + 0];
                    dst[dIdx + 1] = sp[sIdx + 1];
                    dst[dIdx + 2] = sp[sIdx + 2];
                    dst[dIdx + 3] = 255;
                }
            }
        }

        private static bool TryGetVisualRect(IntPtr hwnd, out Win32Native.RECT rect)
        {
            if (Win32Native.DwmGetWindowAttribute(hwnd, Win32Native.DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<Win32Native.RECT>()) == 0)
            {
                return true;
            }
            return Win32Native.GetWindowRect(hwnd, out rect);
        }

        private static bool Intersects(Win32Native.RECT a, Win32Native.RECT b) =>
            a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;
    }
}
