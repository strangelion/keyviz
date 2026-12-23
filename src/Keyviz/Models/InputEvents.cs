using System;
using System.Collections.Generic;

namespace Keyviz.Models
{
    public readonly struct KeyInputEvent
    {
        public bool Pressed { get; init; }
        public string Name { get; init; }
    }

    public enum MouseButtonKind
    {
        Left,
        Right,
        Middle,
        Back,
        Forward,
        Other
    }

    public readonly struct MouseButtonInputEvent
    {
        public bool Pressed { get; init; }
        public MouseButtonKind Button { get; init; }
    }

    public readonly struct MouseMoveInputEvent
    {
        public double X { get; init; }
        public double Y { get; init; }
    }

    public readonly struct MouseWheelInputEvent
    {
        public int DeltaX { get; init; }
        public int DeltaY { get; init; }
    }

    [Flags]
    public enum GamepadButton
    {
        None = 0,
        South = 1 << 0,      // Xbox A / PS Cross / Switch B
        East = 1 << 1,       // Xbox B / PS Circle / Switch A
        West = 1 << 2,       // Xbox X / PS Square / Switch Y
        North = 1 << 3,      // Xbox Y / PS Triangle / Switch X
        LB = 1 << 4,         // L1 / L
        RB = 1 << 5,         // R1 / R
        LT = 1 << 6,         // L2 / ZL (digital threshold)
        RT = 1 << 7,         // R2 / ZR (digital threshold)
        Back = 1 << 8,       // View / Share / -
        Start = 1 << 9,      // Menu / Options / +
        Guide = 1 << 10,     // Xbox / PS / Home
        LS = 1 << 11,        // L3
        RS = 1 << 12,        // R3
        DPadUp = 1 << 13,
        DPadDown = 1 << 14,
        DPadLeft = 1 << 15,
        DPadRight = 1 << 16
    }

    public enum GamepadLayoutKind
    {
        Xbox,
        PlayStation,
        Switch
    }

    public readonly record struct GamepadSnapshot(
        bool Connected,
        int SlotIndex,
        string DeviceName,
        string Source,
        GamepadLayoutKind DetectedLayout,
        GamepadButton Buttons,
        float LeftStickX,
        float LeftStickY,
        float RightStickX,
        float RightStickY,
        float LeftTrigger,
        float RightTrigger,
        long LastActiveUtcMs)
    {
        public static GamepadSnapshot Disconnected => new GamepadSnapshot(
            Connected: false,
            SlotIndex: -1,
            DeviceName: string.Empty,
            Source: string.Empty,
            DetectedLayout: GamepadLayoutKind.Xbox,
            Buttons: GamepadButton.None,
            LeftStickX: 0f,
            LeftStickY: 0f,
            RightStickX: 0f,
            RightStickY: 0f,
            LeftTrigger: 0f,
            RightTrigger: 0f,
            LastActiveUtcMs: 0L);

        public bool IsPressed(GamepadButton button) => (Buttons & button) == button;

        public bool HasSignificantDifference(in GamepadSnapshot other, float axisEpsilon = 0.01f)
        {
            if (Connected != other.Connected) return true;
            if (SlotIndex != other.SlotIndex) return true;
            if (Buttons != other.Buttons) return true;
            if (DetectedLayout != other.DetectedLayout) return true;
            if (MathF.Abs(LeftStickX - other.LeftStickX) > axisEpsilon) return true;
            if (MathF.Abs(LeftStickY - other.LeftStickY) > axisEpsilon) return true;
            if (MathF.Abs(RightStickX - other.RightStickX) > axisEpsilon) return true;
            if (MathF.Abs(RightStickY - other.RightStickY) > axisEpsilon) return true;
            if (MathF.Abs(LeftTrigger - other.LeftTrigger) > axisEpsilon) return true;
            if (MathF.Abs(RightTrigger - other.RightTrigger) > axisEpsilon) return true;
            return false;
        }
    }

    public sealed class KeyEventItem
    {
        public string Name { get; }
        public int PressedCount { get; set; }
        public long LastPressedAtMs { get; private set; }
        public bool IsReleased { get; private set; }
        public bool IsModifier { get; }
        public bool IsGamepad { get; }
        public GamepadButton? GamepadButton { get; }
        public bool IsMouse { get; }
        public bool IsArrow => Name.EndsWith("Arrow", StringComparison.Ordinal);

        public KeyEventItem(string name, long nowMs, GamepadButton? gamepadButton = null)
        {
            Name = name;
            PressedCount = 1;
            LastPressedAtMs = nowMs;
            GamepadButton = gamepadButton;
            IsGamepad = gamepadButton.HasValue;
            IsModifier = !IsGamepad && KeyMaps.IsModifier(name);
            IsMouse = KeyMaps.IsMouseKey(name);
        }

        public void Release(long nowMs)
        {
            IsReleased = true;
            LastPressedAtMs = nowMs;
        }

        public void Press(long nowMs)
        {
            IsReleased = false;
            PressedCount += 1;
            LastPressedAtMs = nowMs;
        }
    }

    public sealed class KeyGroup
    {
        public List<KeyEventItem> Keys { get; set; } = new List<KeyEventItem>();
        public long CreatedAtMs { get; set; }
        public long? ArchivedAtMs { get; set; }
        public long Id { get; set; }
    }
}
