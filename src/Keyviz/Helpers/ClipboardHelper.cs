using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Keyviz.Native;

namespace Keyviz.Helpers
{
    public static class ClipboardHelper
    {
        public static async Task<bool> SetTextAsync(string? text, int maxRetries = 6)
        {
            text ??= string.Empty;
            byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");

            for (int attempt = 0; attempt < Math.Max(1, maxRetries); attempt++)
            {
                if (TrySetTextOnce(bytes))
                {
                    return true;
                }
                await Task.Delay(20).ConfigureAwait(false);
            }
            return false;
        }

        private static bool TrySetTextOnce(byte[] utf16NullTerminatedBytes)
        {
            if (!Win32Native.OpenClipboard(IntPtr.Zero))
            {
                return false;
            }

            IntPtr hGlobal = IntPtr.Zero;
            bool transferredToOs = false;
            try
            {
                if (!Win32Native.EmptyClipboard())
                {
                    return false;
                }

                hGlobal = Win32Native.GlobalAlloc(Win32Native.GMEM_MOVEABLE, (UIntPtr)utf16NullTerminatedBytes.Length);
                if (hGlobal == IntPtr.Zero)
                {
                    return false;
                }

                IntPtr target = Win32Native.GlobalLock(hGlobal);
                if (target == IntPtr.Zero)
                {
                    return false;
                }

                try
                {
                    Marshal.Copy(utf16NullTerminatedBytes, 0, target, utf16NullTerminatedBytes.Length);
                }
                finally
                {
                    Win32Native.GlobalUnlock(hGlobal);
                }

                if (Win32Native.SetClipboardData(Win32Native.CF_UNICODETEXT, hGlobal) != IntPtr.Zero)
                {
                    // Ownership transfers to the OS once SetClipboardData succeeds
                    transferredToOs = true;
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (hGlobal != IntPtr.Zero && !transferredToOs)
                {
                    Win32Native.GlobalFree(hGlobal);
                }
                Win32Native.CloseClipboard();
            }
        }
    }
}
