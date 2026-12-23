using System;
using System.Runtime.InteropServices;
using Keyviz.Models;

namespace Keyviz.Native
{
    public static class XInputNative
    {
        public const int MaxControllers = 4;
        public const int ErrorSuccess = 0;
        public const int ErrorDeviceNotConnected = 1167;

        public const ushort XINPUT_GAMEPAD_DPAD_UP = 0x0001;
        public const ushort XINPUT_GAMEPAD_DPAD_DOWN = 0x0002;
        public const ushort XINPUT_GAMEPAD_DPAD_LEFT = 0x0004;
        public const ushort XINPUT_GAMEPAD_DPAD_RIGHT = 0x0008;
        public const ushort XINPUT_GAMEPAD_START = 0x0010;
        public const ushort XINPUT_GAMEPAD_BACK = 0x0020;
        public const ushort XINPUT_GAMEPAD_LEFT_THUMB = 0x0040;
        public const ushort XINPUT_GAMEPAD_RIGHT_THUMB = 0x0080;
        public const ushort XINPUT_GAMEPAD_LEFT_SHOULDER = 0x0100;
        public const ushort XINPUT_GAMEPAD_RIGHT_SHOULDER = 0x0200;
        public const ushort XINPUT_GAMEPAD_GUIDE = 0x0400;
        public const ushort XINPUT_GAMEPAD_A = 0x1000;
        public const ushort XINPUT_GAMEPAD_B = 0x2000;
        public const ushort XINPUT_GAMEPAD_X = 0x4000;
        public const ushort XINPUT_GAMEPAD_Y = 0x8000;

        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int XInputGetStateDelegate(uint dwUserIndex, out XINPUT_STATE pState);

        private static readonly object LoadLock = new object();
        private static bool _initialized;
        private static XInputGetStateDelegate? _getState;
        private static string? _loadedDll;

        public static bool IsAvailable
        {
            get
            {
                EnsureLoaded();
                return _getState != null;
            }
        }

        public static string? LoadedLibrary => _loadedDll;

        private static void EnsureLoaded()
        {
            if (_initialized) return;
            lock (LoadLock)
            {
                if (_initialized) return;
                _initialized = true;

                string[] candidates = { "xinput1_4.dll", "xinput1_3.dll", "xinput9_1_0.dll" };
                foreach (var dll in candidates)
                {
                    if (NativeLibrary.TryLoad(dll, out var handle))
                    {
                        if (NativeLibrary.TryGetExport(handle, "XInputGetState", out var proc))
                        {
                            _getState = Marshal.GetDelegateForFunctionPointer<XInputGetStateDelegate>(proc);
                            _loadedDll = dll;
                            return;
                        }
                        NativeLibrary.Free(handle);
                    }
                }
            }
        }

        public static bool TryGetState(int userIndex, out XINPUT_STATE state)
        {
            state = default;
            if (userIndex < 0 || userIndex >= MaxControllers) return false;
            EnsureLoaded();
            if (_getState == null) return false;

            int result = _getState((uint)userIndex, out state);
            return result == ErrorSuccess;
        }

        public static (float X, float Y) ApplyRadialDeadzone(float x, float y, float deadzone)
        {
            deadzone = Math.Clamp(deadzone, 0f, 0.9f);
            float magnitude = MathF.Sqrt(x * x + y * y);
            if (magnitude <= deadzone || magnitude < 1e-6f)
            {
                return (0f, 0f);
            }

            float clampedMag = MathF.Min(magnitude, 1f);
            float rescaledMag = (clampedMag - deadzone) / (1f - deadzone);
            float nx = x / magnitude;
            float ny = y / magnitude;
            return (nx * rescaledMag, ny * rescaledMag);
        }

        public static GamepadSnapshot DecodeXInputState(
            int slot,
            in XINPUT_GAMEPAD pad,
            float deadzone,
            float triggerThreshold,
            GamepadButton previousButtons,
            long nowMs)
        {
            float rawLX = Math.Clamp(pad.sThumbLX / 32767f, -1f, 1f);
            float rawLY = Math.Clamp(pad.sThumbLY / 32767f, -1f, 1f);
            float rawRX = Math.Clamp(pad.sThumbRX / 32767f, -1f, 1f);
            float rawRY = Math.Clamp(pad.sThumbRY / 32767f, -1f, 1f);

            var (lx, ly) = ApplyRadialDeadzone(rawLX, rawLY, deadzone);
            var (rx, ry) = ApplyRadialDeadzone(rawRX, rawRY, deadzone);

            float lt = pad.bLeftTrigger / 255f;
            float rt = pad.bRightTrigger / 255f;

            float releaseThreshold = MathF.Max(0.05f, triggerThreshold - 0.05f);
            bool ltWasPressed = (previousButtons & GamepadButton.LT) == GamepadButton.LT;
            bool rtWasPressed = (previousButtons & GamepadButton.RT) == GamepadButton.RT;
            bool ltPressed = ltWasPressed ? lt >= releaseThreshold : lt >= triggerThreshold;
            bool rtPressed = rtWasPressed ? rt >= releaseThreshold : rt >= triggerThreshold;

            GamepadButton buttons = GamepadButton.None;
            ushort w = pad.wButtons;
            if ((w & XINPUT_GAMEPAD_A) != 0) buttons |= GamepadButton.South;
            if ((w & XINPUT_GAMEPAD_B) != 0) buttons |= GamepadButton.East;
            if ((w & XINPUT_GAMEPAD_X) != 0) buttons |= GamepadButton.West;
            if ((w & XINPUT_GAMEPAD_Y) != 0) buttons |= GamepadButton.North;
            if ((w & XINPUT_GAMEPAD_LEFT_SHOULDER) != 0) buttons |= GamepadButton.LB;
            if ((w & XINPUT_GAMEPAD_RIGHT_SHOULDER) != 0) buttons |= GamepadButton.RB;
            if (ltPressed) buttons |= GamepadButton.LT;
            if (rtPressed) buttons |= GamepadButton.RT;
            if ((w & XINPUT_GAMEPAD_BACK) != 0) buttons |= GamepadButton.Back;
            if ((w & XINPUT_GAMEPAD_START) != 0) buttons |= GamepadButton.Start;
            if ((w & XINPUT_GAMEPAD_GUIDE) != 0) buttons |= GamepadButton.Guide;
            if ((w & XINPUT_GAMEPAD_LEFT_THUMB) != 0) buttons |= GamepadButton.LS;
            if ((w & XINPUT_GAMEPAD_RIGHT_THUMB) != 0) buttons |= GamepadButton.RS;
            if ((w & XINPUT_GAMEPAD_DPAD_UP) != 0) buttons |= GamepadButton.DPadUp;
            if ((w & XINPUT_GAMEPAD_DPAD_DOWN) != 0) buttons |= GamepadButton.DPadDown;
            if ((w & XINPUT_GAMEPAD_DPAD_LEFT) != 0) buttons |= GamepadButton.DPadLeft;
            if ((w & XINPUT_GAMEPAD_DPAD_RIGHT) != 0) buttons |= GamepadButton.DPadRight;

            return new GamepadSnapshot(
                Connected: true,
                SlotIndex: slot,
                DeviceName: $"Xbox / XInput P{slot + 1}",
                Source: "XInput",
                DetectedLayout: GamepadLayoutKind.Xbox,
                Buttons: buttons,
                LeftStickX: lx,
                LeftStickY: ly,
                RightStickX: rx,
                RightStickY: ry,
                LeftTrigger: lt,
                RightTrigger: rt,
                LastActiveUtcMs: nowMs);
        }
    }
}
