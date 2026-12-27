using System;
using System.Collections.Generic;

namespace Keyviz.Models
{
    public sealed class AppConfig
    {
        public int ConfigVersion { get; set; } = 4;
        public GeneralSettings General { get; set; } = new GeneralSettings();
        public AppearanceSettings Appearance { get; set; } = new AppearanceSettings();
        public KeycapSettings Keycap { get; set; } = new KeycapSettings();
        public MouseSettings Mouse { get; set; } = new MouseSettings();
        public GameKeysSettings GameKeys { get; set; } = new GameKeysSettings();
        public GamepadSettings Gamepad { get; set; } = new GamepadSettings();
        public TelemetrySettings Telemetry { get; set; } = new TelemetrySettings();
        public ObsSettings Obs { get; set; } = new ObsSettings();
        public MascotSettings Mascot { get; set; } = new MascotSettings();
    }

    public sealed class GeneralSettings
    {
        public string Language { get; set; } = "zh-CN";
        public string Theme { get; set; } = "dark"; // "dark" | "light"
        public bool StartWithWindows { get; set; } = false;
        public bool AutoCheckUpdates { get; set; } = false;
        public string UpdateRepo { get; set; } = "strangelion/keyviz";
        public string LastUpdateCheckUtc { get; set; } = string.Empty;
        public bool HideHudOnStartup { get; set; } = false;
        public bool HideDesktopOverlaysInGame { get; set; } = false;
        public string GameProcessWhitelist { get; set; } = string.Empty;
        public bool AutoSwitchInputMode { get; set; } = true;
        public bool SoftwareRendering { get; set; } = true;
        public bool ShowKeycapStream { get; set; } = true;
        public string Filter { get; set; } = "modifiers"; // "none" | "modifiers" | "gaming" | "custom"
        public List<string> AllowedKeys { get; set; } = new List<string>
        {
            "ControlLeft",
            "MetaLeft",
            "Alt"
        };
        public bool ShowEventHistory { get; set; } = false;
        public int MaxHistory { get; set; } = 5;
        public int LingerDurationMs { get; set; } = 5000;
        public bool ShowMouseEvents { get; set; } = true;
        public int DragThreshold { get; set; } = 50;
        public List<string> ToggleShortcut { get; set; } = new List<string>
        {
            "ShiftLeft",
            "F10"
        };
        public List<string> EditPositionShortcut { get; set; } = new List<string>
        {
            "ShiftLeft",
            "F9"
        };
    }

    public sealed class AppearanceSettings
    {
        public string? MonitorName { get; set; }
        public string StreamingMonitorMode { get; set; } = "auto-virtual"; // "auto-virtual" | "virtual-only" | "secondary" | "follow-appearance" | deviceName
        public string FlexDirection { get; set; } = "column"; // "row" | "column"
        public string Alignment { get; set; } = "bottom-center";
        public int MarginX { get; set; } = 24;
        public int MarginY { get; set; } = 24;
        public bool UseCustomPosition { get; set; } = false;
        public double CustomX { get; set; } = 0;
        public double CustomY { get; set; } = 0;
        public string Animation { get; set; } = "fade"; // "none" | "fade" | "zoom" | "spring" | "float" | "drop" | "slide" | "pop-tilt" | "typewriter" | "wave" | "liquid-bud" | "jelly-pop" | "flip-3d" | "bloom" | "vortex" | "elastic-curtain"
        public string ExitAnimation { get; set; } = "auto"; // "auto" (match entry) | "none" | any entry animation id
        public int AnimationDurationMs { get; set; } = 220;
        public string KeycapEffect { get; set; } = "none"; // Comma-separated effect IDs, including legacy single values.
        public string KeycapStyle { get; set; } = "lowprofile"; // "minimal" | "laptop" | "lowprofile" | "pbt" | "glass" | "neon" | "capsule"
    }

    public sealed class KeycapSettings
    {
        public bool ShowIcon { get; set; } = true;
        public bool ShowSymbol { get; set; } = true;
        public bool ShowPressCount { get; set; } = true;
        public bool TransparentFill { get; set; }
        public string TransparentMaterial { get; set; } = "clear";
        public string LiquidGlassVariant { get; set; } = "regular"; // "regular" | "clear" | "frosted" | "tinted" | "obsidian" | "prism"
        public bool LiquidRealBackdrop { get; set; } = true;
        public bool LiquidLiveBackdrop { get; set; } = true;
        public double LiquidRefraction { get; set; } = 0.95;
        public double LiquidDispersion { get; set; } = 0.35;
        public int LiquidBlurRadius { get; set; } = 4;
        public double KeySpacing { get; set; } = 7.0;
        public bool CustomCssEnabled { get; set; } = false;
        public string CustomCss { get; set; } = string.Empty;

        internal bool HasLiquidGlass =>
            TransparentFill && string.Equals(TransparentMaterial, "liquid-glass", StringComparison.OrdinalIgnoreCase);
        public int FontSize { get; set; } = 30;
        public string Caps { get; set; } = "capitalize"; // "uppercase" | "capitalize" | "lowercase"
        public string Variant { get; set; } = "text-short"; // "icon" | "text" | "text-short"
        public string TextAlignment { get; set; } = "center"; // "top-left" .. "bottom-right"
        public string IconAlignment { get; set; } = "flex-end"; // "flex-start" | "center" | "flex-end"
        public string Color { get; set; } = "#FFFFFF";
        public string SecondaryColor { get; set; } = "#E2E2E2";
        public bool UseGradient { get; set; } = true;
        public string TextColor { get; set; } = "#111111";
        public bool HighlightModifier { get; set; } = false;
        public string ModifierColor { get; set; } = "#3A86FF";
        public string ModifierSecondaryColor { get; set; } = "#2563EB";
        public string ModifierTextColor { get; set; } = "#FFFFFF";
        public string ModifierBorderColor { get; set; } = "#1D4ED8";
        public bool BorderEnabled { get; set; } = true;
        public double BorderWidth { get; set; } = 2.0;
        public string BorderColor { get; set; } = "#1A1A1A";
        public double BorderRadius { get; set; } = 10.0;
        public bool BackgroundEnabled { get; set; } = true;
        public string BackgroundStyle { get; set; } = "solid"; // "solid" | "frosted-dark" | "frosted-light" | "neon-border" | "aurora"
        public string BackgroundColor { get; set; } = "#CC18181B";
    }

    public sealed class MouseSettings
    {
        public bool ShowClicks { get; set; } = false;
        public int ClickSize { get; set; } = 120;
        public string ClickColor { get; set; } = "#009DFF";
        public bool KeepHighlight { get; set; } = false;
        public bool ShowIndicator { get; set; } = true;
        public bool KeepIndicator { get; set; } = false;
        public int IndicatorSize { get; set; } = 44;
        public int IndicatorOffsetX { get; set; } = 36;
        public int IndicatorOffsetY { get; set; } = 36;
    }

    public sealed class GameKeysSettings
    {
        public string Effects { get; set; } = "none";
        public bool Enabled { get; set; } = true;
        public string Alignment { get; set; } = "bottom-right";
        public int MarginX { get; set; } = 20;
        public int MarginY { get; set; } = 20;
        public bool UseCustomPosition { get; set; } = false;
        public double CustomX { get; set; } = 0;
        public double CustomY { get; set; } = 0;
        public double Scale { get; set; } = 1.0;
        public double Opacity { get; set; } = 0.88;
        public string Theme { get; set; } = "dark"; // "dark" | "light" | "glass"
        public string AccentColor { get; set; } = "#3A86FF";
        public bool ShowMouseButtons { get; set; } = true;
        public bool ShowNumberRow { get; set; } = true;
        public bool AutoHideWhenIdle { get; set; } = false;
        public int IdleHideSeconds { get; set; } = 5;
        public List<string> VisibleKeys { get; set; } = CreateDefaultVisibleKeys();

        public static List<string> CreateDefaultVisibleKeys() => new List<string>
        {
            "Escape", "Num1", "Num2", "Num3", "Num4", "Tab",
            "KeyQ", "KeyW", "KeyE", "KeyR",
            "ShiftLeft", "KeyA", "KeyS", "KeyD", "KeyF",
            "ControlLeft", "Space", "Alt",
            "LMB", "RMB", "SCR", "MB5", "MB4"
        };

        public static List<string> PresetFps() => new List<string>
        {
            "Escape", "Num1", "Num2", "Num3", "Num4", "Tab",
            "KeyQ", "KeyW", "KeyE", "KeyR",
            "ShiftLeft", "KeyA", "KeyS", "KeyD", "KeyF",
            "KeyC", "ControlLeft", "Space",
            "LMB", "RMB", "SCR", "MB5", "MB4"
        };

        public static List<string> PresetActionRpg() => new List<string>
        {
            "Escape", "Num1", "Num2", "Num3", "Num4", "Num5", "Tab",
            "KeyQ", "KeyW", "KeyE", "KeyR", "KeyT",
            "ShiftLeft", "KeyA", "KeyS", "KeyD", "KeyF", "KeyG",
            "KeyZ", "KeyX", "KeyC", "KeyV",
            "ControlLeft", "Space", "Alt",
            "LMB", "RMB", "SCR", "MB5", "MB4"
        };

        public static List<string> PresetMinimalWasd() => new List<string>
        {
            "KeyW", "ShiftLeft", "KeyA", "KeyS", "KeyD", "Space"
        };

        public static List<string> PresetArrowsNumpad() => new List<string>
        {
            "UpArrow", "DownArrow", "LeftArrow", "RightArrow",
            "NumLock", "KpDivide", "KpMultiply", "KpMinus",
            "Kp7", "Kp8", "Kp9", "KpPlus",
            "Kp4", "Kp5", "Kp6",
            "Kp1", "Kp2", "Kp3", "KpReturn",
            "Kp0", "KpDecimal"
        };

        public static List<string> PresetAll() => new List<string>(KeyboardLayout.AllKeyIds);
    }

    public sealed class GamepadSettings
    {
        public string Effects { get; set; } = "none";
        public bool Enabled { get; set; } = true;
        public bool ShowOverlay { get; set; } = true;
        public bool ShowInKeycapStream { get; set; } = false;
        public string Layout { get; set; } = "auto"; // "auto" | "xbox" | "playstation" | "switch"
        public string MultiControllerMode { get; set; } = "auto-active"; // "auto-active" | "show-all" | "specific-slot"
        public int ControllerIndex { get; set; } = 0; // 0..3 when MultiControllerMode == "specific-slot"
        public string Alignment { get; set; } = "bottom-right";
        public int MarginX { get; set; } = 20;
        public int MarginY { get; set; } = 20;
        public bool UseCustomPosition { get; set; } = false;
        public double CustomX { get; set; } = 0;
        public double CustomY { get; set; } = 0;
        public double Scale { get; set; } = 1.0;
        public double Opacity { get; set; } = 0.92;
        public string Theme { get; set; } = "dark"; // "dark" | "light" | "glass"
        public string AccentColor { get; set; } = "#3A86FF";
        public bool UseFaceButtonColors { get; set; } = true;
        public double StickDeadzone { get; set; } = 0.15;
        public double TriggerThreshold { get; set; } = 0.25;
        public bool AutoHideWhenIdle { get; set; } = false;
        public int IdleHideSeconds { get; set; } = 5;
    }

    public sealed class TelemetrySettings
    {
        public bool Enabled { get; set; } = true;
        public bool RecordKeyboard { get; set; } = true;
        public bool RecordMouse { get; set; } = true;
        public bool RecordGamepad { get; set; } = true;
        public int RetentionDays { get; set; } = 7;
        public int MaxRecords { get; set; } = 20000;
        public int MaxFileSizeMb { get; set; } = 5;
    }

    public sealed class ObsSettings
    {
        public bool Enabled { get; set; } = false;
        public int Port { get; set; } = 19876;
        public bool HideDesktopWhenObsConnected { get; set; } = false;
    }

    public sealed class MascotSettings
    {
        public bool Enabled { get; set; } = false;
        public string Theme { get; set; } = "classic-cat"; // "classic-cat" | "cyber-cat" | "shiba"
        public double Scale { get; set; } = 1.0;
        public double Opacity { get; set; } = 0.96;
        public string AccentColor { get; set; } = "#3A86FF";
        public bool FollowMouseOnPad { get; set; } = true;
        public bool SwitchToGamepadPose { get; set; } = true;
        public bool ShowKeyBadge { get; set; } = true;
        public string CustomSpriteDir { get; set; } = "";
        public bool AutoHideWhenIdle { get; set; } = false;
        public int IdleHideSeconds { get; set; } = 5;
        public string Alignment { get; set; } = "bottom-left";
        public int MarginX { get; set; } = 20;
        public int MarginY { get; set; } = 20;
        public bool UseCustomPosition { get; set; } = false;
        public double CustomX { get; set; } = 0;
        public double CustomY { get; set; } = 0;
    }
}
