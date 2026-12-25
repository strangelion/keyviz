using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Keyviz.Native;

namespace Keyviz.Services
{
    public readonly record struct DisplayRect(int Left, int Top, int Width, int Height)
    {
        public int Right => Left + Width;
        public int Bottom => Top + Height;
    }

    public sealed record DisplayInfo(
        string DeviceName,
        int Index,
        string MonitorName,
        string AdapterName,
        string MonitorId,
        bool IsPrimary,
        bool IsVirtual,
        DisplayRect Bounds,
        DisplayRect WorkingArea)
    {
        public string DisplayLabel
        {
            get
            {
                string virt = IsVirtual ? " [虚拟屏]" : string.Empty;
                string prim = IsPrimary ? " ★主屏" : string.Empty;
                string adapter = string.IsNullOrWhiteSpace(AdapterName) ? string.Empty : $" · {ShortenAdapter(AdapterName)}";
                return $"显示器 {Index} · {Bounds.Width}×{Bounds.Height}{virt}{prim}{adapter}";
            }
        }

        private static string ShortenAdapter(string name)
        {
            string trimmed = name.Trim();
            return trimmed.Length > 26 ? trimmed.Substring(0, 26) + "…" : trimmed;
        }
    }

    public static class DisplayService
    {
        private static readonly string[] VirtualKeywords =
        {
            "virtual",
            "vdd",
            "idd",
            "indirect display",
            "sudomaker",
            "apollo",
            "parsec",
            "spacedesk",
            "mikethetech",
            "mtt",
            "meta virtual",
            "deskreen",
            "superdisplay",
            "twomon",
            "amyuni",
            "usbmmidd",
            "luminon",
            "displaylink",
            "headless",
            "dummy",
            "rdpdd"
        };

        private static readonly DisplayInfo FallbackPrimary = new DisplayInfo(
            @"\\.\DISPLAY1",
            1,
            string.Empty,
            string.Empty,
            string.Empty,
            IsPrimary: true,
            IsVirtual: false,
            new DisplayRect(0, 0, 1920, 1080),
            new DisplayRect(0, 0, 1920, 1040));

        public static bool IsVirtualDisplayMetadata(string? adapterName, string? monitorName, string? monitorId)
        {
            return ContainsVirtualKeyword(adapterName)
                   || ContainsVirtualKeyword(monitorName)
                   || ContainsVirtualKeyword(monitorId);
        }

        private static bool ContainsVirtualKeyword(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            foreach (var kw in VirtualKeywords)
            {
                if (value.Contains(kw, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static DisplayInfo GetPrimaryDisplay()
        {
            var displays = GetDisplays();
            return displays.FirstOrDefault(d => d.IsPrimary) ?? displays.FirstOrDefault() ?? FallbackPrimary;
        }

        public static DisplayRect GetMonitorBoundsForWindow(IntPtr hwnd)
        {
            try
            {
                IntPtr hMon = Win32Native.MonitorFromWindow(hwnd, Win32Native.MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero)
                {
                    var mi = new Win32Native.MONITORINFOEXW
                    {
                        cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFOEXW>(),
                        szDevice = string.Empty
                    };
                    if (Win32Native.GetMonitorInfoW(hMon, ref mi))
                    {
                        var r = mi.rcMonitor;
                        return new DisplayRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                    }
                }
            }
            catch { }
            return GetPrimaryDisplay().Bounds;
        }

        public static IReadOnlyList<DisplayInfo> GetDisplays()
        {
            var monitors = new List<(string DeviceName, bool IsPrimary, DisplayRect Bounds, DisplayRect Work)>();
            try
            {
                Win32Native.EnumDisplayMonitors(
                    IntPtr.Zero,
                    IntPtr.Zero,
                    (IntPtr hMonitor, IntPtr hdcMonitor, ref Win32Native.RECT lprcMonitor, IntPtr dwData) =>
                    {
                        var mi = new Win32Native.MONITORINFOEXW
                        {
                            cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFOEXW>(),
                            szDevice = string.Empty
                        };
                        if (Win32Native.GetMonitorInfoW(hMonitor, ref mi))
                        {
                            var b = mi.rcMonitor;
                            var w = mi.rcWork;
                            bool isPrimary = (mi.dwFlags & Win32Native.MONITORINFOF_PRIMARY) != 0;
                            string dev = mi.szDevice ?? string.Empty;
                            monitors.Add((
                                dev,
                                isPrimary,
                                new DisplayRect(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top),
                                new DisplayRect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top)));
                        }
                        return true;
                    },
                    IntPtr.Zero);
            }
            catch (Exception ex)
            {
                DiagLog.Write($"DisplayService monitor enum warning: {ex.Message}");
            }

            if (monitors.Count == 0)
            {
                return Array.Empty<DisplayInfo>();
            }

            // Query adapters once via EnumDisplayDevicesW
            var adapters = new Dictionary<string, Win32Native.DISPLAY_DEVICEW>(StringComparer.OrdinalIgnoreCase);
            try
            {
                uint devIndex = 0;
                while (devIndex < 64)
                {
                    var adapter = new Win32Native.DISPLAY_DEVICEW
                    {
                        cb = (uint)Marshal.SizeOf<Win32Native.DISPLAY_DEVICEW>(),
                        DeviceName = string.Empty,
                        DeviceString = string.Empty,
                        DeviceID = string.Empty,
                        DeviceKey = string.Empty
                    };
                    if (!Win32Native.EnumDisplayDevicesW(null, devIndex, ref adapter, 0))
                    {
                        break;
                    }
                    if (!string.IsNullOrWhiteSpace(adapter.DeviceName))
                    {
                        adapters[adapter.DeviceName] = adapter;
                    }
                    devIndex++;
                }
            }
            catch (Exception ex)
            {
                DiagLog.Write($"DisplayService adapter enum warning: {ex.Message}");
            }

            var result = new List<DisplayInfo>(monitors.Count);
            int idx = 1;
            foreach (var m in monitors)
            {
                adapters.TryGetValue(m.DeviceName, out var adapter);
                string adapterName = adapter.DeviceString ?? string.Empty;
                string monitorName = string.Empty;
                string monitorId = string.Empty;

                if (!string.IsNullOrWhiteSpace(m.DeviceName))
                {
                    try
                    {
                        var mon = new Win32Native.DISPLAY_DEVICEW
                        {
                            cb = (uint)Marshal.SizeOf<Win32Native.DISPLAY_DEVICEW>(),
                            DeviceName = string.Empty,
                            DeviceString = string.Empty,
                            DeviceID = string.Empty,
                            DeviceKey = string.Empty
                        };
                        if (Win32Native.EnumDisplayDevicesW(m.DeviceName, 0, ref mon, 0))
                        {
                            monitorName = mon.DeviceString ?? string.Empty;
                            monitorId = mon.DeviceID ?? string.Empty;
                        }
                    }
                    catch { }
                }

                bool isVirtual = IsVirtualDisplayMetadata(adapterName, monitorName, monitorId);
                result.Add(new DisplayInfo(
                    m.DeviceName,
                    idx,
                    monitorName,
                    adapterName,
                    monitorId,
                    m.IsPrimary,
                    isVirtual,
                    m.Bounds,
                    m.Work));
                idx++;
            }

            return result;
        }

        public static (DisplayInfo? Display, bool Unavailable) ResolveDisplay(
            string? preference,
            IReadOnlyList<DisplayInfo>? displays = null)
        {
            displays ??= GetDisplays();
            if (displays.Count == 0)
            {
                return (null, true);
            }

            var primary = displays.FirstOrDefault(d => d.IsPrimary) ?? displays[0];
            string pref = preference?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(pref) || string.Equals(pref, "primary", StringComparison.OrdinalIgnoreCase))
            {
                return (primary, false);
            }

            if (string.Equals(pref, "auto-virtual", StringComparison.OrdinalIgnoreCase))
            {
                var virt = displays.FirstOrDefault(d => d.IsVirtual);
                if (virt != null) return (virt, false);
                var sec = displays.FirstOrDefault(d => !d.IsPrimary);
                return (sec ?? primary, false);
            }

            if (string.Equals(pref, "virtual-only", StringComparison.OrdinalIgnoreCase))
            {
                var virt = displays.FirstOrDefault(d => d.IsVirtual);
                return virt != null ? (virt, false) : (null, true);
            }

            if (string.Equals(pref, "secondary", StringComparison.OrdinalIgnoreCase))
            {
                var sec = displays.FirstOrDefault(d => !d.IsPrimary);
                return (sec ?? primary, false);
            }

            var exact = displays.FirstOrDefault(d => string.Equals(d.DeviceName, pref, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return (exact, false);

            var fuzzy = displays.FirstOrDefault(d =>
                d.AdapterName.Contains(pref, StringComparison.OrdinalIgnoreCase)
                || d.MonitorName.Contains(pref, StringComparison.OrdinalIgnoreCase));
            if (fuzzy != null) return (fuzzy, false);

            return (primary, false);
        }
    }
}
