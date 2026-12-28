using System;
using System.Collections.Generic;

namespace Keyviz.Models
{
    public sealed record KeyDisplayInfo(
        string Label,
        string? ShortLabel = null,
        string? Glyph = null,
        string? SecondarySymbol = null,
        bool IsModifier = false,
        bool IsMouse = false);

    public sealed record GamepadButtonVisual(
        string Label,
        string ShortLabel,
        string ColorHex,
        bool IsFaceButton = false,
        bool IsDPad = false,
        bool IsShoulder = false);

    public static class KeyMaps
    {
        public const string GamepadPrefix = "Gamepad_";

        private static readonly HashSet<string> ModifierSet = new HashSet<string>(StringComparer.Ordinal)
        {
            "ShiftLeft", "ShiftRight",
            "ControlLeft", "ControlRight",
            "Alt", "AltGr",
            "MetaLeft", "MetaRight",
            "Function"
        };

        private static readonly HashSet<string> MouseKeySet = new HashSet<string>(StringComparer.Ordinal)
        {
            "Left", "Right", "Middle", "Back", "Forward", "Drag", "ScrollUp", "ScrollDown"
        };

        private static readonly Dictionary<string, KeyDisplayInfo> DisplayMap = new Dictionary<string, KeyDisplayInfo>(StringComparer.Ordinal)
        {
            // Modifiers
            ["ShiftLeft"] = new("shift", "shift", "⇧", IsModifier: true),
            ["ShiftRight"] = new("shift", "shift", "⇧", IsModifier: true),
            ["ControlLeft"] = new("control", "ctrl", "⌃", IsModifier: true),
            ["ControlRight"] = new("control", "ctrl", "⌃", IsModifier: true),
            ["Alt"] = new("alt", "alt", "⌥", IsModifier: true),
            ["AltGr"] = new("altgr", "altgr", "⌥", IsModifier: true),
            ["MetaLeft"] = new("win", "win", "⊞", IsModifier: true),
            ["MetaRight"] = new("win", "win", "⊞", IsModifier: true),
            ["CapsLock"] = new("caps lock", "caps", "⇪"),
            ["NumLock"] = new("num lock", "num"),
            ["ScrollLock"] = new("scroll lock", "scrl"),
            ["Function"] = new("fn", "fn", IsModifier: true),

            // Special / editing
            ["Return"] = new("enter", "enter", "↵"),
            ["KpReturn"] = new("enter", "num ↵", "↵"),
            ["Tab"] = new("tab", "tab", "⇥"),
            ["Backspace"] = new("backspace", "back", "⌫"),
            ["Escape"] = new("escape", "esc", "⎋"),
            ["Space"] = new("space", "space", "␣"),
            ["Delete"] = new("delete", "del", "⌦"),
            ["Insert"] = new("insert", "ins"),
            ["Home"] = new("home", "home", "↖"),
            ["End"] = new("end", "end", "↘"),
            ["PageUp"] = new("page up", "pgup", "⇞"),
            ["PageDown"] = new("page down", "pgdn", "⇟"),
            ["PrintScreen"] = new("print screen", "prtsc"),
            ["Pause"] = new("pause", "pause"),
            ["Apps"] = new("menu", "menu", "☰"),

            // Arrows
            ["UpArrow"] = new("up", "↑", "↑"),
            ["DownArrow"] = new("down", "↓", "↓"),
            ["LeftArrow"] = new("left", "←", "←"),
            ["RightArrow"] = new("right", "→", "→"),

            // Numbers
            ["Num1"] = new("1", SecondarySymbol: "!"),
            ["Num2"] = new("2", SecondarySymbol: "@"),
            ["Num3"] = new("3", SecondarySymbol: "#"),
            ["Num4"] = new("4", SecondarySymbol: "$"),
            ["Num5"] = new("5", SecondarySymbol: "%"),
            ["Num6"] = new("6", SecondarySymbol: "^"),
            ["Num7"] = new("7", SecondarySymbol: "&"),
            ["Num8"] = new("8", SecondarySymbol: "*"),
            ["Num9"] = new("9", SecondarySymbol: "("),
            ["Num0"] = new("0", SecondarySymbol: ")"),

            // Punctuation
            ["BackQuote"] = new("`", SecondarySymbol: "~"),
            ["Minus"] = new("-", SecondarySymbol: "_"),
            ["Equal"] = new("=", SecondarySymbol: "+"),
            ["LeftBracket"] = new("[", SecondarySymbol: "{"),
            ["RightBracket"] = new("]", SecondarySymbol: "}"),
            ["BackSlash"] = new("\\", SecondarySymbol: "|"),
            ["SemiColon"] = new(";", SecondarySymbol: ":"),
            ["Quote"] = new("'", SecondarySymbol: "\""),
            ["Comma"] = new(",", SecondarySymbol: "<"),
            ["Dot"] = new(".", SecondarySymbol: ">"),
            ["Slash"] = new("/", SecondarySymbol: "?"),

            // Numpad
            ["Kp0"] = new("0", "num 0"),
            ["Kp1"] = new("1", "num 1"),
            ["Kp2"] = new("2", "num 2"),
            ["Kp3"] = new("3", "num 3"),
            ["Kp4"] = new("4", "num 4"),
            ["Kp5"] = new("5", "num 5"),
            ["Kp6"] = new("6", "num 6"),
            ["Kp7"] = new("7", "num 7"),
            ["Kp8"] = new("8", "num 8"),
            ["Kp9"] = new("9", "num 9"),
            ["KpPlus"] = new("+"),
            ["KpMinus"] = new("-"),
            ["KpMultiply"] = new("*"),
            ["KpDivide"] = new("/"),
            ["KpDecimal"] = new("."),

            // Media
            ["VolumeUp"] = new("vol up", "vol+", "🔊"),
            ["VolumeDown"] = new("vol down", "vol-", "🔉"),
            ["VolumeMute"] = new("mute", "mute", "🔇"),
            ["MediaPlayPause"] = new("play/pause", "play", "⏯"),
            ["MediaNext"] = new("next", "next", "⏭"),
            ["MediaPrev"] = new("prev", "prev", "⏮"),

            // Mouse virtual keys
            ["Left"] = new("left click", "lmb", "🖱", IsMouse: true),
            ["Right"] = new("right click", "rmb", "🖱", IsMouse: true),
            ["Middle"] = new("middle click", "mmb", "🖱", IsMouse: true),
            ["Back"] = new("mouse back", "back", "⇤", IsMouse: true),
            ["Forward"] = new("mouse fwd", "fwd", "⇥", IsMouse: true),
            ["Drag"] = new("drag", "drag", "✥", IsMouse: true),
            ["ScrollUp"] = new("scroll up", "scroll ↑", "↑", IsMouse: true),
            ["ScrollDown"] = new("scroll down", "scroll ↓", "↓", IsMouse: true),
        };

        static KeyMaps()
        {
            for (char c = 'A'; c <= 'Z'; c++)
            {
                DisplayMap[$"Key{c}"] = new KeyDisplayInfo(c.ToString());
            }
            for (int i = 1; i <= 24; i++)
            {
                DisplayMap[$"F{i}"] = new KeyDisplayInfo($"F{i}");
            }
        }

        public static bool IsModifier(string keyName) => ModifierSet.Contains(keyName);
        public static bool IsMouseKey(string keyName) => MouseKeySet.Contains(keyName);

        public static bool IsGamepadKey(string keyName) =>
            keyName.StartsWith(GamepadPrefix, StringComparison.Ordinal);

        public static string ToGamepadKeyName(GamepadButton button) =>
            GamepadPrefix + button.ToString();

        public static bool TryParseGamepadButton(string keyName, out GamepadButton button)
        {
            if (keyName.StartsWith(GamepadPrefix, StringComparison.Ordinal))
            {
                return Enum.TryParse(keyName.AsSpan(GamepadPrefix.Length), out button);
            }
            button = GamepadButton.None;
            return false;
        }

        public static KeyDisplayInfo GetDisplayInfo(string keyName)
        {
            if (DisplayMap.TryGetValue(keyName, out var info))
            {
                return info;
            }
            return new KeyDisplayInfo(keyName);
        }

        public static GamepadLayoutKind ResolveGamepadLayout(string configuredLayout, GamepadLayoutKind detectedLayout)
        {
            return configuredLayout?.ToLowerInvariant() switch
            {
                "xbox" => GamepadLayoutKind.Xbox,
                "playstation" or "ps" => GamepadLayoutKind.PlayStation,
                "switch" or "nintendo" => GamepadLayoutKind.Switch,
                _ => detectedLayout
            };
        }

        public static GamepadButtonVisual GetGamepadButtonVisual(GamepadButton button, GamepadLayoutKind layout)
        {
            return (layout, button) switch
            {
                // Xbox
                (GamepadLayoutKind.Xbox, GamepadButton.South) => new("A", "A", "#22C55E", IsFaceButton: true),
                (GamepadLayoutKind.Xbox, GamepadButton.East) => new("B", "B", "#EF4444", IsFaceButton: true),
                (GamepadLayoutKind.Xbox, GamepadButton.West) => new("X", "X", "#3B82F6", IsFaceButton: true),
                (GamepadLayoutKind.Xbox, GamepadButton.North) => new("Y", "Y", "#EAB308", IsFaceButton: true),
                (GamepadLayoutKind.Xbox, GamepadButton.LB) => new("LB", "LB", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.Xbox, GamepadButton.RB) => new("RB", "RB", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.Xbox, GamepadButton.LT) => new("LT", "LT", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.Xbox, GamepadButton.RT) => new("RT", "RT", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.Xbox, GamepadButton.Back) => new("View", "VIEW", "#64748B"),
                (GamepadLayoutKind.Xbox, GamepadButton.Start) => new("Menu", "MENU", "#64748B"),
                (GamepadLayoutKind.Xbox, GamepadButton.Guide) => new("Xbox", "XBOX", "#22C55E"),
                (GamepadLayoutKind.Xbox, GamepadButton.LS) => new("LS", "LS", "#3A86FF"),
                (GamepadLayoutKind.Xbox, GamepadButton.RS) => new("RS", "RS", "#3A86FF"),

                // PlayStation
                (GamepadLayoutKind.PlayStation, GamepadButton.South) => new("×", "×", "#60A5FA", IsFaceButton: true),
                (GamepadLayoutKind.PlayStation, GamepadButton.East) => new("○", "○", "#F87171", IsFaceButton: true),
                (GamepadLayoutKind.PlayStation, GamepadButton.West) => new("□", "□", "#F472B6", IsFaceButton: true),
                (GamepadLayoutKind.PlayStation, GamepadButton.North) => new("△", "△", "#4ADE80", IsFaceButton: true),
                (GamepadLayoutKind.PlayStation, GamepadButton.LB) => new("L1", "L1", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.PlayStation, GamepadButton.RB) => new("R1", "R1", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.PlayStation, GamepadButton.LT) => new("L2", "L2", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.PlayStation, GamepadButton.RT) => new("R2", "R2", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.PlayStation, GamepadButton.Back) => new("Share", "SHR", "#64748B"),
                (GamepadLayoutKind.PlayStation, GamepadButton.Start) => new("Options", "OPT", "#64748B"),
                (GamepadLayoutKind.PlayStation, GamepadButton.Guide) => new("PS", "PS", "#60A5FA"),
                (GamepadLayoutKind.PlayStation, GamepadButton.LS) => new("L3", "L3", "#3A86FF"),
                (GamepadLayoutKind.PlayStation, GamepadButton.RS) => new("R3", "R3", "#3A86FF"),

                // Switch
                (GamepadLayoutKind.Switch, GamepadButton.South) => new("B", "B", "#3A86FF", IsFaceButton: true),
                (GamepadLayoutKind.Switch, GamepadButton.East) => new("A", "A", "#EF4444", IsFaceButton: true),
                (GamepadLayoutKind.Switch, GamepadButton.West) => new("Y", "Y", "#3A86FF", IsFaceButton: true),
                (GamepadLayoutKind.Switch, GamepadButton.North) => new("X", "X", "#3A86FF", IsFaceButton: true),
                (GamepadLayoutKind.Switch, GamepadButton.LB) => new("L", "L", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.Switch, GamepadButton.RB) => new("R", "R", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.Switch, GamepadButton.LT) => new("ZL", "ZL", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.Switch, GamepadButton.RT) => new("ZR", "ZR", "#3A86FF", IsShoulder: true),
                (GamepadLayoutKind.Switch, GamepadButton.Back) => new("-", "-", "#64748B"),
                (GamepadLayoutKind.Switch, GamepadButton.Start) => new("+", "+", "#64748B"),
                (GamepadLayoutKind.Switch, GamepadButton.Guide) => new("Home", "HOME", "#64748B"),
                (GamepadLayoutKind.Switch, GamepadButton.LS) => new("L3", "L3", "#3A86FF"),
                (GamepadLayoutKind.Switch, GamepadButton.RS) => new("R3", "R3", "#3A86FF"),

                // D-Pad (shared)
                (_, GamepadButton.DPadUp) => new("D-Pad ↑", "↑", "#3A86FF", IsDPad: true),
                (_, GamepadButton.DPadDown) => new("D-Pad ↓", "↓", "#3A86FF", IsDPad: true),
                (_, GamepadButton.DPadLeft) => new("D-Pad ←", "←", "#3A86FF", IsDPad: true),
                (_, GamepadButton.DPadRight) => new("D-Pad →", "→", "#3A86FF", IsDPad: true),

                _ => new(button.ToString(), button.ToString(), "#3A86FF")
            };
        }

        public static string? VirtualKeyToName(uint vkCode, bool isExtended)
        {
            return vkCode switch
            {
                // Letters A-Z
                >= 0x41 and <= 0x5A => $"Key{(char)vkCode}",
                // Top row digits 0-9
                >= 0x30 and <= 0x39 => $"Num{(char)vkCode}",
                // Numpad digits
                >= 0x60 and <= 0x69 => $"Kp{vkCode - 0x60}",
                // Function keys F1-F24
                >= 0x70 and <= 0x87 => $"F{vkCode - 0x70 + 1}",

                // Modifiers
                0xA0 or 0x10 when !isExtended => "ShiftLeft",
                0xA1 => "ShiftRight",
                0xA2 or 0x11 when !isExtended => "ControlLeft",
                0xA3 => "ControlRight",
                0x11 when isExtended => "ControlRight",
                0xA4 or 0x12 when !isExtended => "Alt",
                0xA5 => "AltGr",
                0x12 when isExtended => "AltGr",
                0x5B => "MetaLeft",
                0x5C => "MetaRight",
                0x14 => "CapsLock",
                0x90 => "NumLock",
                0x91 => "ScrollLock",

                // Special / Navigation
                0x08 => "Backspace",
                0x09 => "Tab",
                0x0D => isExtended ? "KpReturn" : "Return",
                0x13 => "Pause",
                0x1B => "Escape",
                0x20 => "Space",
                0x21 => "PageUp",
                0x22 => "PageDown",
                0x23 => "End",
                0x24 => "Home",
                0x25 => "LeftArrow",
                0x26 => "UpArrow",
                0x27 => "RightArrow",
                0x28 => "DownArrow",
                0x2C => "PrintScreen",
                0x2D => "Insert",
                0x2E => "Delete",
                0x5D => "Apps",

                // Numpad operators
                0x6A => "KpMultiply",
                0x6B => "KpPlus",
                0x6D => "KpMinus",
                0x6E => "KpDecimal",
                0x6F => "KpDivide",

                // OEM punctuation (US layout)
                0xBA => "SemiColon",
                0xBB => "Equal",
                0xBC => "Comma",
                0xBD => "Minus",
                0xBE => "Dot",
                0xBF => "Slash",
                0xC0 => "BackQuote",
                0xDB => "LeftBracket",
                0xDC => "BackSlash",
                0xDD => "RightBracket",
                0xDE => "Quote",

                // Media
                0xAD => "VolumeMute",
                0xAE => "VolumeDown",
                0xAF => "VolumeUp",
                0xB0 => "MediaNext",
                0xB1 => "MediaPrev",
                0xB3 => "MediaPlayPause",

                _ => null
            };
        }

        public static bool TryGetVirtualKey(string keyName, out int vkCode)
        {
            if (string.IsNullOrEmpty(keyName) || IsMouseKey(keyName) || IsGamepadKey(keyName))
            {
                vkCode = 0;
                return false;
            }

            if (keyName.Length == 4 && keyName.StartsWith("Key", StringComparison.Ordinal) && keyName[3] >= 'A' && keyName[3] <= 'Z')
            {
                vkCode = keyName[3];
                return true;
            }

            if (keyName.Length == 4 && keyName.StartsWith("Num", StringComparison.Ordinal) && keyName[3] >= '0' && keyName[3] <= '9')
            {
                vkCode = keyName[3];
                return true;
            }

            if (keyName.Length == 3 && keyName.StartsWith("Kp", StringComparison.Ordinal) && keyName[2] >= '0' && keyName[2] <= '9')
            {
                vkCode = 0x60 + (keyName[2] - '0');
                return true;
            }

            if (keyName.Length >= 2 && keyName[0] == 'F' && int.TryParse(keyName.AsSpan(1), out int fNum) && fNum >= 1 && fNum <= 24)
            {
                vkCode = 0x70 + (fNum - 1);
                return true;
            }

            vkCode = keyName switch
            {
                // Modifiers
                "ShiftLeft" => 0xA0,
                "ShiftRight" => 0xA1,
                "ControlLeft" => 0xA2,
                "ControlRight" => 0xA3,
                "Alt" => 0xA4,
                "AltGr" => 0xA5,
                "MetaLeft" => 0x5B,
                "MetaRight" => 0x5C,
                "CapsLock" => 0x14,
                "NumLock" => 0x90,
                "ScrollLock" => 0x91,

                // Special / Navigation
                "Backspace" => 0x08,
                "Tab" => 0x09,
                "Return" or "KpReturn" => 0x0D,
                "Pause" => 0x13,
                "Escape" => 0x1B,
                "Space" => 0x20,
                "PageUp" => 0x21,
                "PageDown" => 0x22,
                "End" => 0x23,
                "Home" => 0x24,
                "LeftArrow" => 0x25,
                "UpArrow" => 0x26,
                "RightArrow" => 0x27,
                "DownArrow" => 0x28,
                "PrintScreen" => 0x2C,
                "Insert" => 0x2D,
                "Delete" => 0x2E,
                "Apps" => 0x5D,

                // Numpad operators
                "KpMultiply" => 0x6A,
                "KpPlus" => 0x6B,
                "KpMinus" => 0x6D,
                "KpDecimal" => 0x6E,
                "KpDivide" => 0x6F,

                // OEM punctuation (US layout)
                "SemiColon" => 0xBA,
                "Equal" => 0xBB,
                "Comma" => 0xBC,
                "Minus" => 0xBD,
                "Dot" => 0xBE,
                "Slash" => 0xBF,
                "BackQuote" => 0xC0,
                "LeftBracket" => 0xDB,
                "BackSlash" => 0xDC,
                "RightBracket" => 0xDD,
                "Quote" => 0xDE,

                // Media
                "VolumeMute" => 0xAD,
                "VolumeDown" => 0xAE,
                "VolumeUp" => 0xAF,
                "MediaNext" => 0xB0,
                "MediaPrev" => 0xB1,
                "MediaPlayPause" => 0xB3,

                _ => 0
            };

            return vkCode != 0;
        }
    }
}
