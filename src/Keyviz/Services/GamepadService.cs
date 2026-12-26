using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using Keyviz.Models;
using Keyviz.Native;

namespace Keyviz.Services
{
    public sealed class GamepadService : IDisposable
    {
        private const int PollIntervalMs = 8; // ~120Hz XInput polling

        private sealed class HidDeviceState
        {
            public IntPtr Handle;
            public string DevicePath = string.Empty;
            public string DeviceName = string.Empty;
            public GamepadLayoutKind Layout;
            public bool IsSony;
            public bool IsSwitch;
            public int AssignedSlot;
            public byte[]? PreparsedData;
            public Win32Native.HIDP_CAPS Caps;
            public Win32Native.HIDP_VALUE_CAPS[] ValueCaps = Array.Empty<Win32Native.HIDP_VALUE_CAPS>();
            public GamepadSnapshot LastSnapshot = GamepadSnapshot.Disconnected;
        }

        private readonly ConfigService _configService;
        private readonly object _stateLock = new object();

        // XInput slots 0..3
        private readonly GamepadSnapshot[] _xinputSnapshots = new GamepadSnapshot[XInputNative.MaxControllers];
        // Non-XInput HID devices keyed by hDevice
        private readonly Dictionary<IntPtr, HidDeviceState> _hidDevices = new Dictionary<IntPtr, HidDeviceState>();
        // Simulation override
        private bool _simulating;
        private readonly List<GamepadSnapshot> _simulatedSnapshots = new List<GamepadSnapshot>();
        private int _lastActiveSlot = 0;

        private Thread? _pollThread;
        private CancellationTokenSource? _cts;
        private readonly AutoResetEvent _pollWake = new AutoResetEvent(false);
        private HwndSource? _rawInputSource;
        private CancellationTokenSource? _simCts;

        private static readonly GamepadButton[] AllButtons = (GamepadButton[])Enum.GetValues(typeof(GamepadButton));

        public bool IsSimulating => _simulating;

        public event Action<IReadOnlyList<GamepadSnapshot>, GamepadSnapshot>? SnapshotsChanged;
        public event Action<int, GamepadButton, bool, GamepadLayoutKind>? ButtonChanged;
        public event Action? GamepadActivityDetected;

        public static bool HasActiveInput(in GamepadSnapshot snap)
        {
            if (!snap.Connected) return false;
            return snap.Buttons != GamepadButton.None ||
                   snap.LeftTrigger >= 0.15f ||
                   snap.RightTrigger >= 0.15f ||
                   MathF.Abs(snap.LeftStickX) >= 0.12f ||
                   MathF.Abs(snap.LeftStickY) >= 0.12f ||
                   MathF.Abs(snap.RightStickX) >= 0.12f ||
                   MathF.Abs(snap.RightStickY) >= 0.12f;
        }

        public GamepadService(ConfigService configService)
        {
            _configService = configService;
            for (int i = 0; i < XInputNative.MaxControllers; i++)
            {
                _xinputSnapshots[i] = GamepadSnapshot.Disconnected;
            }
        }

        public static bool IsXInputDevicePath(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath)) return false;
            return devicePath.Contains("IG_", StringComparison.OrdinalIgnoreCase);
        }

        public static GamepadLayoutKind DetectLayoutFromDevicePath(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath)) return GamepadLayoutKind.Xbox;
            if (devicePath.Contains("VID_054C", StringComparison.OrdinalIgnoreCase)) return GamepadLayoutKind.PlayStation;
            if (devicePath.Contains("VID_057E", StringComparison.OrdinalIgnoreCase)) return GamepadLayoutKind.Switch;
            return GamepadLayoutKind.Xbox;
        }

        public void Start()
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();

            StartRawInputListener();
            StartXInputPollingThread(_cts.Token);
        }

        public void Stop()
        {
            StopTestSimulation();
            _cts?.Cancel();
            _pollWake.Set();
            _pollThread?.Join(500);
            _pollThread = null;
            _cts?.Dispose();
            _cts = null;

            if (_rawInputSource != null)
            {
                _rawInputSource.RemoveHook(RawInputWndProc);
                _rawInputSource.Dispose();
                _rawInputSource = null;
            }

            lock (_stateLock)
            {
                _hidDevices.Clear();
                for (int i = 0; i < _xinputSnapshots.Length; i++)
                {
                    _xinputSnapshots[i] = GamepadSnapshot.Disconnected;
                }
            }
        }

        public IReadOnlyList<GamepadSnapshot> GetConnectedControllers()
        {
            lock (_stateLock)
            {
                return BuildActiveListLocked();
            }
        }

        public GamepadSnapshot GetPrimarySnapshot()
        {
            lock (_stateLock)
            {
                var list = BuildActiveListLocked();
                return SelectPrimaryLocked(list);
            }
        }

        private List<GamepadSnapshot> BuildActiveListLocked()
        {
            if (_simulating && _simulatedSnapshots.Count > 0)
            {
                return new List<GamepadSnapshot>(_simulatedSnapshots);
            }

            var result = new List<GamepadSnapshot>(6);
            for (int i = 0; i < _xinputSnapshots.Length; i++)
            {
                if (_xinputSnapshots[i].Connected)
                {
                    result.Add(_xinputSnapshots[i]);
                }
            }

            foreach (var dev in _hidDevices.Values)
            {
                if (dev.LastSnapshot.Connected)
                {
                    result.Add(dev.LastSnapshot);
                }
            }

            result.Sort((a, b) => a.SlotIndex.CompareTo(b.SlotIndex));
            return result;
        }

        private GamepadSnapshot SelectPrimaryLocked(List<GamepadSnapshot> active)
        {
            if (active.Count == 0) return GamepadSnapshot.Disconnected;

            var cfg = _configService.Current.Gamepad;
            if (string.Equals(cfg.MultiControllerMode, "specific-slot", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var s in active)
                {
                    if (s.SlotIndex == cfg.ControllerIndex) return s;
                }
            }

            // Auto-active: prefer last active slot or most recent timestamp
            GamepadSnapshot best = active[0];
            foreach (var s in active)
            {
                if (s.LastActiveUtcMs > best.LastActiveUtcMs)
                {
                    best = s;
                }
                else if (s.LastActiveUtcMs == best.LastActiveUtcMs && s.SlotIndex == _lastActiveSlot)
                {
                    best = s;
                }
            }
            return best;
        }

        private void StartXInputPollingThread(CancellationToken token)
        {
            _pollThread = new Thread(() =>
            {
                var buttonDiffs = new List<(int Slot, GamepadButton Button, bool Pressed, GamepadLayoutKind Layout)>(8);
                long lastActivityMs = 0;

                while (!token.IsCancellationRequested)
                {
                    int sleepMs = 2000;
                    try
                    {
                        var cfg = _configService.Current.Gamepad;
                        if (cfg.Enabled && !_simulating)
                        {
                            long nowMs = Environment.TickCount64;
                            float deadzone = (float)cfg.StickDeadzone;
                            float triggerThreshold = (float)cfg.TriggerThreshold;
                            bool anyChanged = false;
                            bool anyConnected = false;
                            bool anyActiveNow = false;
                            buttonDiffs.Clear();

                            for (int slot = 0; slot < XInputNative.MaxControllers; slot++)
                            {
                                bool connected = XInputNative.TryGetState(slot, out var state);
                                GamepadSnapshot prev;
                                lock (_stateLock)
                                {
                                    prev = _xinputSnapshots[slot];
                                }

                                if (connected)
                                {
                                    anyConnected = true;
                                    var next = XInputNative.DecodeXInputState(
                                        slot, in state.Gamepad, deadzone, triggerThreshold, prev.Buttons, prev.LastActiveUtcMs);

                                    bool hasInputDiff = next.HasSignificantDifference(in prev, 0.01f);
                                    if (hasInputDiff || !prev.Connected)
                                    {
                                        bool activeInput = HasActiveInput(in next);

                                        if (activeInput || !prev.Connected)
                                        {
                                            next = next with { LastActiveUtcMs = nowMs };
                                            if (activeInput)
                                            {
                                                _lastActiveSlot = slot;
                                                lastActivityMs = nowMs;
                                                anyActiveNow = true;
                                            }
                                        }

                                        if (prev.Buttons != next.Buttons)
                                        {
                                            CollectButtonDiffs(slot, prev.Buttons, next.Buttons, next.DetectedLayout, buttonDiffs);
                                        }

                                        lock (_stateLock)
                                        {
                                            _xinputSnapshots[slot] = next;
                                        }
                                        anyChanged = true;
                                    }
                                }
                                else if (prev.Connected)
                                {
                                    if (prev.Buttons != GamepadButton.None)
                                    {
                                        CollectButtonDiffs(slot, prev.Buttons, GamepadButton.None, prev.DetectedLayout, buttonDiffs);
                                    }
                                    lock (_stateLock)
                                    {
                                        _xinputSnapshots[slot] = GamepadSnapshot.Disconnected;
                                    }
                                    anyChanged = true;
                                }
                            }

                            if (anyChanged)
                            {
                                EmitSnapshotsChanged();
                                if (anyActiveNow) GamepadActivityDetected?.Invoke();
                                foreach (var d in buttonDiffs)
                                {
                                    ButtonChanged?.Invoke(d.Slot, d.Button, d.Pressed, d.Layout);
                                }
                            }

                            // Adaptive polling rate to minimize CPU overhead (wakes immediately via _pollWake on hot-plug)
                            if (!anyConnected) sleepMs = 2000;
                            else if (nowMs - lastActivityMs <= 2000) sleepMs = 16; // ~60Hz while actively using gamepad
                            else sleepMs = 120; // ~8Hz while connected & idle
                        }
                    }
                    catch
                    {
                        // Keep polling resilient even if a controller disconnects mid-frame
                    }

                    _pollWake.WaitOne(sleepMs);
                }
            })
            {
                IsBackground = true,
                Name = "Keyviz-XInput-Poll",
                Priority = ThreadPriority.Normal
            };
            _pollThread.Start();
        }

        private void StartRawInputListener()
        {
            var parameters = new HwndSourceParameters("KeyvizRawInputHost")
            {
                ParentWindow = Win32Native.HWND_MESSAGE,
                Width = 0,
                Height = 0,
                WindowStyle = 0
            };

            _rawInputSource = new HwndSource(parameters);
            _rawInputSource.AddHook(RawInputWndProc);

            var devices = new[]
            {
                new Win32Native.RAWINPUTDEVICE
                {
                    usUsagePage = 0x01, // Generic Desktop
                    usUsage = 0x05,     // Gamepad
                    dwFlags = Win32Native.RIDEV_INPUTSINK | Win32Native.RIDEV_DEVNOTIFY,
                    hwndTarget = _rawInputSource.Handle
                },
                new Win32Native.RAWINPUTDEVICE
                {
                    usUsagePage = 0x01, // Generic Desktop
                    usUsage = 0x04,     // Joystick
                    dwFlags = Win32Native.RIDEV_INPUTSINK | Win32Native.RIDEV_DEVNOTIFY,
                    hwndTarget = _rawInputSource.Handle
                }
            };

            Win32Native.RegisterRawInputDevices(
                devices,
                (uint)devices.Length,
                (uint)Marshal.SizeOf<Win32Native.RAWINPUTDEVICE>());
        }

        private IntPtr RawInputWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (!_configService.Current.Gamepad.Enabled || _simulating)
            {
                return IntPtr.Zero;
            }

            if (msg == Win32Native.WM_INPUT)
            {
                ProcessRawInput(lParam);
            }
            else if (msg == Win32Native.WM_INPUT_DEVICE_CHANGE)
            {
                int change = wParam.ToInt32();
                if (change == Win32Native.GIDC_ARRIVAL || change == Win32Native.GIDC_REMOVAL)
                {
                    _pollWake.Set();
                }
                if (change == Win32Native.GIDC_REMOVAL)
                {
                    bool removed = false;
                    GamepadSnapshot prev = GamepadSnapshot.Disconnected;
                    lock (_stateLock)
                    {
                        if (_hidDevices.TryGetValue(lParam, out var dev))
                        {
                            prev = dev.LastSnapshot;
                            _hidDevices.Remove(lParam);
                            removed = true;
                        }
                    }
                    if (removed)
                    {
                        if (prev.Buttons != GamepadButton.None)
                        {
                            var diffs = new List<(int, GamepadButton, bool, GamepadLayoutKind)>();
                            CollectButtonDiffs(prev.SlotIndex, prev.Buttons, GamepadButton.None, prev.DetectedLayout, diffs);
                            foreach (var d in diffs) ButtonChanged?.Invoke(d.Item1, d.Item2, d.Item3, d.Item4);
                        }
                        EmitSnapshotsChanged();
                    }
                }
            }

            return IntPtr.Zero;
        }

        private void ProcessRawInput(IntPtr hRawInput)
        {
            uint size = 0;
            uint headerSize = (uint)Marshal.SizeOf<Win32Native.RAWINPUTHEADER>();
            Win32Native.GetRawInputData(hRawInput, Win32Native.RID_INPUT, IntPtr.Zero, ref size, headerSize);
            if (size == 0 || size > 4096) return;

            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (Win32Native.GetRawInputData(hRawInput, Win32Native.RID_INPUT, buffer, ref size, headerSize) != size)
                {
                    return;
                }

                var header = Marshal.PtrToStructure<Win32Native.RAWINPUTHEADER>(buffer);
                if (header.dwType != Win32Native.RIM_TYPEHID) return;

                var device = GetOrRegisterHidDevice(header.hDevice);
                if (device == null || device.PreparsedData == null) return;

                var rawHid = Marshal.PtrToStructure<Win32Native.RAWHID>(IntPtr.Add(buffer, (int)headerSize));
                if (rawHid.dwSizeHid == 0 || rawHid.dwCount == 0) return;

                int dataOffset = (int)headerSize + Marshal.SizeOf<Win32Native.RAWHID>();
                int reportLen = (int)rawHid.dwSizeHid;
                if (dataOffset + reportLen > size) return;

                byte[] report = new byte[reportLen];
                Marshal.Copy(IntPtr.Add(buffer, dataOffset), report, 0, reportLen);

                ParseHidReport(device, report);
            }
            catch
            {
                // Ignore malformed HID packets
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private HidDeviceState? GetOrRegisterHidDevice(IntPtr hDevice)
        {
            lock (_stateLock)
            {
                if (_hidDevices.TryGetValue(hDevice, out var existing))
                {
                    return existing;
                }
            }

            // Query device path and skip XInput devices ("IG_") to prevent duplicates!
            string devicePath = QueryDevicePath(hDevice);
            if (IsXInputDevicePath(devicePath))
            {
                return null;
            }

            byte[]? preparsed = QueryPreparsedData(hDevice);
            if (preparsed == null || preparsed.Length == 0) return null;

            GCHandle pin = GCHandle.Alloc(preparsed, GCHandleType.Pinned);
            try
            {
                IntPtr ppPtr = pin.AddrOfPinnedObject();
                if (Win32Native.HidP_GetCaps(ppPtr, out var caps) != Win32Native.HIDP_STATUS_SUCCESS)
                {
                    return null;
                }

                // Ensure it is a gamepad or joystick
                if (caps.UsagePage != 0x01 || (caps.Usage != 0x04 && caps.Usage != 0x05))
                {
                    return null;
                }

                ushort valueCapsLen = caps.NumberInputValueCaps;
                var valueCaps = new Win32Native.HIDP_VALUE_CAPS[valueCapsLen];
                if (valueCapsLen > 0)
                {
                    Win32Native.HidP_GetValueCaps(Win32Native.HidP_Input, valueCaps, ref valueCapsLen, ppPtr);
                }

                var layout = DetectLayoutFromDevicePath(devicePath);
                bool isSony = layout == GamepadLayoutKind.PlayStation;
                bool isSwitch = layout == GamepadLayoutKind.Switch;

                string label = isSony
                    ? (devicePath.Contains("0CE6", StringComparison.OrdinalIgnoreCase) || devicePath.Contains("0DF2", StringComparison.OrdinalIgnoreCase)
                        ? "DualSense (HID)" : "DualShock 4 (HID)")
                    : isSwitch ? "Switch Pro (HID)" : "HID Gamepad";

                lock (_stateLock)
                {
                    int slot = NextAvailableHidSlotLocked();
                    var state = new HidDeviceState
                    {
                        Handle = hDevice,
                        DevicePath = devicePath,
                        DeviceName = $"{label} P{slot + 1}",
                        Layout = layout,
                        IsSony = isSony,
                        IsSwitch = isSwitch,
                        AssignedSlot = slot,
                        PreparsedData = preparsed,
                        Caps = caps,
                        ValueCaps = valueCaps,
                        LastSnapshot = new GamepadSnapshot(
                            Connected: true,
                            SlotIndex: slot,
                            DeviceName: $"{label} P{slot + 1}",
                            Source: "HID",
                            DetectedLayout: layout,
                            Buttons: GamepadButton.None,
                            0f, 0f, 0f, 0f, 0f, 0f,
                            LastActiveUtcMs: Environment.TickCount64)
                    };
                    _hidDevices[hDevice] = state;
                    return state;
                }
            }
            finally
            {
                pin.Free();
            }
        }

        private int NextAvailableHidSlotLocked()
        {
            var used = new HashSet<int>();
            for (int i = 0; i < _xinputSnapshots.Length; i++)
            {
                if (_xinputSnapshots[i].Connected) used.Add(i);
            }
            foreach (var d in _hidDevices.Values) used.Add(d.AssignedSlot);

            for (int slot = 0; slot < 8; slot++)
            {
                if (!used.Contains(slot)) return slot;
            }
            return 4;
        }

        private void ParseHidReport(HidDeviceState device, byte[] report)
        {
            if (device.PreparsedData == null) return;
            var cfg = _configService.Current.Gamepad;
            float deadzone = (float)cfg.StickDeadzone;
            float triggerThreshold = (float)cfg.TriggerThreshold;

            GCHandle pin = GCHandle.Alloc(device.PreparsedData, GCHandleType.Pinned);
            try
            {
                IntPtr ppPtr = pin.AddrOfPinnedObject();

                // Read pressed buttons from UsagePage 0x09 (Button)
                uint maxUsages = 32;
                var usages = new ushort[maxUsages];
                int status = Win32Native.HidP_GetUsages(
                    Win32Native.HidP_Input, 0x09, 0, usages, ref maxUsages, ppPtr, report, (uint)report.Length);

                GamepadButton buttons = GamepadButton.None;
                if (status == Win32Native.HIDP_STATUS_SUCCESS)
                {
                    for (int i = 0; i < maxUsages; i++)
                    {
                        buttons |= MapHidButtonUsage(usages[i], device.IsSony, device.IsSwitch);
                    }
                }

                float rawLX = 0f, rawLY = 0f, rawRX = 0f, rawRY = 0f;
                float lt = 0f, rt = 0f;

                foreach (var vc in device.ValueCaps)
                {
                    if (vc.UsagePage != 0x01 && vc.UsagePage != 0x02) continue;
                    ushort usage = vc.IsRange != 0 ? vc.Range.UsageMin : vc.NotRange.Usage;
                    if (Win32Native.HidP_GetUsageValue(
                            Win32Native.HidP_Input, vc.UsagePage, vc.LinkCollection, usage,
                            out uint rawVal, ppPtr, report, (uint)report.Length) != Win32Native.HIDP_STATUS_SUCCESS)
                    {
                        continue;
                    }

                    float norm01 = NormalizeHidValue(rawVal, vc.LogicalMin, vc.LogicalMax);
                    float normSigned = norm01 * 2f - 1f;

                    if (vc.UsagePage == 0x01)
                    {
                        switch (usage)
                        {
                            case 0x30: rawLX = normSigned; break;              // X
                            case 0x31: rawLY = -normSigned; break;             // Y (invert so up is +1)
                            case 0x32:                                         // Z
                                if (device.IsSony) rawRX = normSigned;
                                else lt = norm01;
                                break;
                            case 0x33:                                         // Rx
                                if (device.IsSony) lt = norm01;
                                else rawRX = normSigned;
                                break;
                            case 0x34:                                         // Ry
                                if (device.IsSony) rt = norm01;
                                else rawRY = -normSigned;
                                break;
                            case 0x35:                                         // Rz
                                if (device.IsSony) rawRY = -normSigned;
                                else rt = norm01;
                                break;
                            case 0x39:                                         // Hat switch (D-Pad)
                                buttons |= DecodeHatSwitch((int)rawVal, vc.LogicalMin, vc.LogicalMax);
                                break;
                        }
                    }
                    else if (vc.UsagePage == 0x02) // Simulation controls (triggers)
                    {
                        if (usage == 0xC5) lt = norm01; // Brake
                        else if (usage == 0xC4) rt = norm01; // Accelerator
                    }
                }

                var (lx, ly) = XInputNative.ApplyRadialDeadzone(rawLX, rawLY, deadzone);
                var (rx, ry) = XInputNative.ApplyRadialDeadzone(rawRX, rawRY, deadzone);

                if (lt >= triggerThreshold) buttons |= GamepadButton.LT;
                if (rt >= triggerThreshold) buttons |= GamepadButton.RT;

                var prev = device.LastSnapshot;
                long nowMs = Environment.TickCount64;
                var next = new GamepadSnapshot(
                    Connected: true,
                    SlotIndex: device.AssignedSlot,
                    DeviceName: device.DeviceName,
                    Source: "HID",
                    DetectedLayout: device.Layout,
                    Buttons: buttons,
                    LeftStickX: lx,
                    LeftStickY: ly,
                    RightStickX: rx,
                    RightStickY: ry,
                    LeftTrigger: lt,
                    RightTrigger: rt,
                    LastActiveUtcMs: prev.LastActiveUtcMs);

                if (!next.HasSignificantDifference(in prev, 0.01f)) return;

                bool activeInput = HasActiveInput(in next);
                if (activeInput)
                {
                    next = next with { LastActiveUtcMs = nowMs };
                    _lastActiveSlot = device.AssignedSlot;
                }

                var diffs = new List<(int Slot, GamepadButton Button, bool Pressed, GamepadLayoutKind Layout)>();
                if (prev.Buttons != next.Buttons)
                {
                    CollectButtonDiffs(device.AssignedSlot, prev.Buttons, next.Buttons, next.DetectedLayout, diffs);
                }

                lock (_stateLock)
                {
                    device.LastSnapshot = next;
                }

                EmitSnapshotsChanged();
                if (activeInput) GamepadActivityDetected?.Invoke();
                foreach (var d in diffs) ButtonChanged?.Invoke(d.Slot, d.Button, d.Pressed, d.Layout);
            }
            finally
            {
                pin.Free();
            }
        }

        private static GamepadButton MapHidButtonUsage(ushort usage, bool isSony, bool isSwitch)
        {
            if (isSony)
            {
                // DualShock 4 / DualSense / ViGEm DS4 standard button order
                return usage switch
                {
                    1 => GamepadButton.West,   // Square
                    2 => GamepadButton.South,  // Cross
                    3 => GamepadButton.East,   // Circle
                    4 => GamepadButton.North,  // Triangle
                    5 => GamepadButton.LB,     // L1
                    6 => GamepadButton.RB,     // R1
                    7 => GamepadButton.LT,     // L2 digital
                    8 => GamepadButton.RT,     // R2 digital
                    9 => GamepadButton.Back,   // Share / Create
                    10 => GamepadButton.Start, // Options
                    11 => GamepadButton.LS,    // L3
                    12 => GamepadButton.RS,    // R3
                    13 => GamepadButton.Guide, // PS button
                    _ => GamepadButton.None
                };
            }

            if (isSwitch)
            {
                return usage switch
                {
                    1 => GamepadButton.South,  // B
                    2 => GamepadButton.East,   // A
                    3 => GamepadButton.West,   // Y
                    4 => GamepadButton.North,  // X
                    5 => GamepadButton.LB,     // L
                    6 => GamepadButton.RB,     // R
                    7 => GamepadButton.LT,     // ZL
                    8 => GamepadButton.RT,     // ZR
                    9 => GamepadButton.Back,   // -
                    10 => GamepadButton.Start, // +
                    11 => GamepadButton.LS,    // L3
                    12 => GamepadButton.RS,    // R3
                    13 => GamepadButton.Guide, // Home
                    _ => GamepadButton.None
                };
            }

            // Generic HID / DirectInput gamepad
            return usage switch
            {
                1 => GamepadButton.South,
                2 => GamepadButton.East,
                3 => GamepadButton.West,
                4 => GamepadButton.North,
                5 => GamepadButton.LB,
                6 => GamepadButton.RB,
                7 => GamepadButton.Back,
                8 => GamepadButton.Start,
                9 => GamepadButton.LS,
                10 => GamepadButton.RS,
                11 => GamepadButton.Guide,
                _ => GamepadButton.None
            };
        }

        private static GamepadButton DecodeHatSwitch(int val, int min, int max)
        {
            int pos = val - min;
            int range = max - min;
            if (range == 7)
            {
                return pos switch
                {
                    0 => GamepadButton.DPadUp,
                    1 => GamepadButton.DPadUp | GamepadButton.DPadRight,
                    2 => GamepadButton.DPadRight,
                    3 => GamepadButton.DPadRight | GamepadButton.DPadDown,
                    4 => GamepadButton.DPadDown,
                    5 => GamepadButton.DPadDown | GamepadButton.DPadLeft,
                    6 => GamepadButton.DPadLeft,
                    7 => GamepadButton.DPadLeft | GamepadButton.DPadUp,
                    _ => GamepadButton.None
                };
            }
            return GamepadButton.None;
        }

        private static float NormalizeHidValue(uint rawVal, int min, int max)
        {
            if (max <= min) return 0.5f;
            return Math.Clamp((rawVal - min) / (float)(max - min), 0f, 1f);
        }

        private static string QueryDevicePath(IntPtr hDevice)
        {
            uint size = 0;
            Win32Native.GetRawInputDeviceInfo(hDevice, Win32Native.RIDI_DEVICENAME, IntPtr.Zero, ref size);
            if (size == 0) return string.Empty;

            IntPtr ptr = Marshal.AllocHGlobal((int)(size * 2 + 2));
            try
            {
                uint res = Win32Native.GetRawInputDeviceInfo(hDevice, Win32Native.RIDI_DEVICENAME, ptr, ref size);
                return res > 0 && res != uint.MaxValue ? Marshal.PtrToStringUni(ptr) ?? string.Empty : string.Empty;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        private static byte[]? QueryPreparsedData(IntPtr hDevice)
        {
            uint size = 0;
            Win32Native.GetRawInputDeviceInfo(hDevice, Win32Native.RIDI_PREPARSEDDATA, IntPtr.Zero, ref size);
            if (size == 0 || size > 65536) return null;

            IntPtr ptr = Marshal.AllocHGlobal((int)size);
            try
            {
                uint res = Win32Native.GetRawInputDeviceInfo(hDevice, Win32Native.RIDI_PREPARSEDDATA, ptr, ref size);
                if (res == uint.MaxValue) return null;
                byte[] data = new byte[size];
                Marshal.Copy(ptr, data, 0, (int)size);
                return data;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        private static void CollectButtonDiffs(
            int slot,
            GamepadButton prev,
            GamepadButton next,
            GamepadLayoutKind layout,
            List<(int, GamepadButton, bool, GamepadLayoutKind)> target)
        {
            var changed = prev ^ next;
            if (changed == GamepadButton.None) return;

            for (int i = 0; i < AllButtons.Length; i++)
            {
                var btn = AllButtons[i];
                if (btn == GamepadButton.None) continue;
                if ((changed & btn) != 0)
                {
                    target.Add((slot, btn, (next & btn) != 0, layout));
                }
            }
        }

        private void EmitSnapshotsChanged()
        {
            IReadOnlyList<GamepadSnapshot> list;
            GamepadSnapshot primary;
            lock (_stateLock)
            {
                var active = BuildActiveListLocked();
                primary = SelectPrimaryLocked(active);
                list = active;
            }
            SnapshotsChanged?.Invoke(list, primary);
        }

        public async Task RunTestSimulationAsync()
        {
            StopTestSimulation();
            _simCts = new CancellationTokenSource();
            var token = _simCts.Token;
            _simulating = true;

            try
            {
                bool showTwo = string.Equals(_configService.Current.Gamepad.MultiControllerMode, "show-all", StringComparison.OrdinalIgnoreCase);
                const int durationMs = 3000;
                const int stepMs = 33;
                int elapsed = 0;

                GamepadButton prevBtns = GamepadButton.None;
                try
                {
                    while (elapsed < durationMs && !token.IsCancellationRequested)
                    {
                        float t = elapsed / (float)durationMs;
                        float angle = t * MathF.PI * 4f;
                        float lx = MathF.Cos(angle) * 0.9f;
                        float ly = MathF.Sin(angle) * 0.9f;
                        float rx = MathF.Cos(-angle * 1.2f) * 0.8f;
                        float ry = MathF.Sin(-angle * 1.2f) * 0.8f;
                        float lt = (MathF.Sin(t * MathF.PI * 4f) + 1f) * 0.5f;
                        float rt = (MathF.Cos(t * MathF.PI * 4f) + 1f) * 0.5f;

                        GamepadButton btns = GamepadButton.None;
                        int phase = (int)(t * 8f) % 8;
                        btns |= phase switch
                        {
                            0 => GamepadButton.South,
                            1 => GamepadButton.East,
                            2 => GamepadButton.West,
                            3 => GamepadButton.North,
                            4 => GamepadButton.LB | GamepadButton.DPadUp,
                            5 => GamepadButton.RB | GamepadButton.DPadRight,
                            6 => GamepadButton.DPadDown | GamepadButton.LS,
                            _ => GamepadButton.DPadLeft | GamepadButton.RS
                        };
                        if (lt > 0.35f) btns |= GamepadButton.LT;
                        if (rt > 0.35f) btns |= GamepadButton.RT;

                        long now = Environment.TickCount64;
                        var p1 = new GamepadSnapshot(
                            true, 0, "Simulated Xbox Controller", "Simulated", GamepadLayoutKind.Xbox,
                            btns, lx, ly, rx, ry, lt, rt, now);

                        lock (_stateLock)
                        {
                            _simulatedSnapshots.Clear();
                            _simulatedSnapshots.Add(p1);
                            if (showTwo)
                            {
                                var p2 = new GamepadSnapshot(
                                    true, 1, "Simulated DualSense", "Simulated", GamepadLayoutKind.PlayStation,
                                    btns, -lx, -ly, -rx, -ry, rt, lt, now);
                                _simulatedSnapshots.Add(p2);
                            }
                        }

                        EmitSnapshotsChanged();
                        GamepadActivityDetected?.Invoke();
                        if (btns != prevBtns)
                        {
                            var diffs = new List<(int Slot, GamepadButton Button, bool Pressed, GamepadLayoutKind Layout)>();
                            CollectButtonDiffs(0, prevBtns, btns, GamepadLayoutKind.Xbox, diffs);
                            foreach (var d in diffs) ButtonChanged?.Invoke(d.Slot, d.Button, d.Pressed, d.Layout);
                            prevBtns = btns;
                        }

                        await Task.Delay(stepMs, token).ConfigureAwait(false);
                        elapsed += stepMs;
                    }
                }
                finally
                {
                    if (prevBtns != GamepadButton.None)
                    {
                        var releaseDiffs = new List<(int Slot, GamepadButton Button, bool Pressed, GamepadLayoutKind Layout)>();
                        CollectButtonDiffs(0, prevBtns, GamepadButton.None, GamepadLayoutKind.Xbox, releaseDiffs);
                        foreach (var d in releaseDiffs) ButtonChanged?.Invoke(d.Slot, d.Button, d.Pressed, d.Layout);
                    }
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                _simulating = false;
                lock (_stateLock)
                {
                    _simulatedSnapshots.Clear();
                }
                EmitSnapshotsChanged();
            }
        }

        public void StopTestSimulation()
        {
            _simCts?.Cancel();
            _simCts?.Dispose();
            _simCts = null;
            _simulating = false;
            lock (_stateLock)
            {
                _simulatedSnapshots.Clear();
            }
        }

        public void Dispose()
        {
            Stop();
            _pollWake.Dispose();
        }
    }
}
