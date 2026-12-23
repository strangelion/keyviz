using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Keyviz.Controls;
using Keyviz.Helpers;
using Keyviz.Models;
using Keyviz.Native;
using Keyviz.Services;
using Microsoft.Win32;

namespace Keyviz.Windows
{
    public partial class SettingsWindow : Window
    {
        private sealed record ColorScheme(string Name, string Primary, string Secondary, string Text);

        private static readonly ColorScheme[] ColorSchemes =
        {
            new("Silver", "#F8F8F8", "#DCDCDC", "#000000"),
            new("Stone", "#606060", "#4B4B4B", "#F8F8F8"),
            new("Lime", "#606060", "#4B4B4B", "#D6ED17"),
            new("Cyber", "#00B1D2", "#008EA8", "#FDDB27"),
            new("Turquoise", "#42EADD", "#2EC4B8", "#FFFFFF"),
            new("Blue", "#2196F3", "#1976D2", "#FFFFFF"),
            new("Yellow", "#FDDB27", "#DFC019", "#000000"),
            new("Green", "#66BB6A", "#43A047", "#FFFFFF"),
            new("Pink", "#F06292", "#D81B60", "#FFFFFF"),
            new("Red", "#EF5350", "#C62828", "#FFFFFF"),
            new("Pansy", "#673AB7", "#4527A0", "#FFC107"),
            new("Eclipse", "#343148", "#252333", "#D7C49E"),
            new("Bumblebee", "#404040", "#2E2E2E", "#FDDB27"),
            new("Charcoal", "#404040", "#2E2E2E", "#FFFFFF"),
            new("Frosted Dark", "#334155", "#1E293B", "#F8FAFC"),
            new("Frosted Ice", "#E2E8F0", "#CBD5E1", "#0F172A"),
            new("Cyber Neon", "#38BDF8", "#818CF8", "#E0F2FE")
        };

        private sealed record TelemetryRowView(
            string TimeText,
            string AppName,
            string Device,
            string KeyName,
            string HoldText,
            string IntervalAnyText,
            string IntervalSameText);

        private readonly ConfigService _configService;
        private readonly LocalizationService _loc;
        private readonly GamepadService _gamepadService;
        private readonly InputTelemetryService _telemetryService;
        private readonly ObsServerService _obsServer;
        private readonly Action<EditPositionTarget> _toggleEditMode;
        private readonly Action? _restartAsAdmin;
        private readonly Func<(bool KbHook, bool MsHook, bool TrayOk)>? _statusProvider;
        private readonly DispatcherTimer _statsTimer;
        private readonly Random _rng = new Random();

        private bool _loading = true;
        private bool _mascotSimulating;
        private string? _recordingTarget; // "toggle" | "edit" | null
        private readonly List<string> _recordedKeys = new List<string>();

        public SettingsWindow(
            ConfigService configService,
            LocalizationService loc,
            GamepadService gamepadService,
            InputTelemetryService telemetryService,
            ObsServerService obsServer,
            Action<EditPositionTarget> toggleEditMode,
            Func<(bool KbHook, bool MsHook, bool TrayOk)>? statusProvider = null,
            Action? restartAsAdmin = null)
        {
            InitializeComponent();
            _configService = configService;
            _loc = loc;
            _gamepadService = gamepadService;
            _telemetryService = telemetryService;
            _obsServer = obsServer;
            _toggleEditMode = toggleEditMode;
            _statusProvider = statusProvider;
            _restartAsAdmin = restartAsAdmin;

            SourceInitialized += (_, _) =>
            {
                try
                {
                    var hwnd = new WindowInteropHelper(this).Handle;
                    int useDark = 1;
                    Win32Native.DwmSetWindowAttribute(hwnd, Win32Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
                }
                catch { }
            };

            PreviewKeyDown += OnShortcutRecorderKeyDown;

            string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? "Keyviz.exe";
            SunshineHudOnBox.Text = $"cmd /c start \"\" \"{exePath}\" --hud-on";
            SunshineHudOffBox.Text = $"\"{exePath}\" --hud-off";
            SunshineUndoBox.Text = $"\"{exePath}\" --quit";

            // Wire reusable controls
            AppAlignGrid.AlignmentChanged += align =>
            {
                if (_loading) return;
                _configService.Update(c =>
                {
                    c.Appearance.Alignment = align;
                    c.Appearance.UseCustomPosition = false;
                });
            };
            KcTextAlignGrid.AlignmentChanged += align =>
            {
                if (_loading) return;
                _configService.Update(c => c.Keycap.TextAlignment = align);
                RenderKeycapPreview();
            };
            GkAlignGrid.AlignmentChanged += align =>
            {
                if (_loading) return;
                _configService.Update(c =>
                {
                    c.GameKeys.Alignment = align;
                    c.GameKeys.UseCustomPosition = false;
                });
            };
            GpAlignGrid.AlignmentChanged += align =>
            {
                if (_loading) return;
                _configService.Update(c =>
                {
                    c.Gamepad.Alignment = align;
                    c.Gamepad.UseCustomPosition = false;
                });
            };
            CustomFilterPicker.SelectionChanged += keys =>
            {
                if (_loading) return;
                _configService.Update(c => c.General.AllowedKeys = keys);
                CustomFilterCountText.Text = $"已选 {keys.Count} 个按键（按住 Ctrl 点击可批量切换同类按键）";
            };
            GameKeysPicker.SelectionChanged += keys =>
            {
                if (_loading) return;
                bool enableNum = keys.Any(k => KeyboardLayout.NumberRowKeyIds.Contains(k));
                bool enableMouse = keys.Any(k => KeyboardLayout.MouseKeyIds.Contains(k));
                bool needSyncCheck = false;
                _configService.Update(c =>
                {
                    c.GameKeys.VisibleKeys = keys;
                    if (enableNum && !c.GameKeys.ShowNumberRow)
                    {
                        c.GameKeys.ShowNumberRow = true;
                        needSyncCheck = true;
                    }
                    if (enableMouse && !c.GameKeys.ShowMouseButtons)
                    {
                        c.GameKeys.ShowMouseButtons = true;
                        needSyncCheck = true;
                    }
                });
                if (needSyncCheck)
                {
                    _loading = true;
                    GkShowNumberRowCheck.IsChecked = _configService.Current.GameKeys.ShowNumberRow;
                    GkShowMouseCheck.IsChecked = _configService.Current.GameKeys.ShowMouseButtons;
                    _loading = false;
                }
                GkSelectedCountText.Text = $"已选 {keys.Count} 个按键（按住 Ctrl 点击可批量切换同类按键）";
            };

            PopulateMonitors();
            PopulateColorSchemes();
            LoadFromConfig();

            _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _statsTimer.Tick += (_, _) => UpdateStatusReadouts();
            _statsTimer.Start();
            UpdateStatusReadouts();

            Closed += (_, _) => _statsTimer.Stop();
        }

        public void RefreshFromConfig() => LoadFromConfig();

        public void RefreshDisplays()
        {
            bool prev = _loading;
            _loading = true;
            PopulateMonitors();
            SelectComboTag(MonitorCombo, _configService.Current.Appearance.MonitorName ?? "");
            SelectComboTag(StreamMonitorCombo, _configService.Current.Appearance.StreamingMonitorMode);
            _loading = prev;
        }

        private void PopulateMonitors()
        {
            var displays = DisplayService.GetDisplays();

            MonitorCombo.Items.Clear();
            MonitorCombo.Items.Add(new ComboBoxItem { Content = "默认主屏幕", Tag = "" });
            MonitorCombo.Items.Add(new ComboBoxItem { Content = "自动选择虚拟屏 (VDD/Apollo)", Tag = "auto-virtual" });
            MonitorCombo.Items.Add(new ComboBoxItem { Content = "自动选择副屏 (非主屏)", Tag = "secondary" });
            foreach (var d in displays)
            {
                MonitorCombo.Items.Add(new ComboBoxItem
                {
                    Content = d.DisplayLabel,
                    Tag = d.DeviceName,
                    ToolTip = $"{d.DeviceName}\nAdapter: {d.AdapterName}\nMonitor: {d.MonitorName}\nID: {d.MonitorId}"
                });
            }

            if (StreamMonitorCombo != null)
            {
                StreamMonitorCombo.Items.Clear();
                StreamMonitorCombo.Items.Add(new ComboBoxItem { Content = "自动选择虚拟屏 (推荐)", Tag = "auto-virtual" });
                StreamMonitorCombo.Items.Add(new ComboBoxItem { Content = "仅虚拟屏（无虚拟屏时不显示）", Tag = "virtual-only" });
                StreamMonitorCombo.Items.Add(new ComboBoxItem { Content = "自动选择副屏 (非主屏)", Tag = "secondary" });
                StreamMonitorCombo.Items.Add(new ComboBoxItem { Content = "跟随「外观」显示器设置", Tag = "follow-appearance" });
                foreach (var d in displays)
                {
                    StreamMonitorCombo.Items.Add(new ComboBoxItem
                    {
                        Content = d.DisplayLabel,
                        Tag = d.DeviceName,
                        ToolTip = $"{d.DeviceName}\nAdapter: {d.AdapterName}"
                    });
                }
            }
        }

        private void PopulateColorSchemes()
        {
            KcSchemeCombo.Items.Clear();
            foreach (var scheme in ColorSchemes)
            {
                var dot = new Border
                {
                    Width = 14,
                    Height = 14,
                    CornerRadius = new CornerRadius(3),
                    Background = UiHelpers.ParseBrush(scheme.Primary, Colors.White),
                    BorderBrush = UiHelpers.ParseBrush(scheme.Secondary, Colors.Gray),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 7, 0),
                    Child = new TextBlock
                    {
                        Text = "A",
                        FontSize = 8.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = UiHelpers.ParseBrush(scheme.Text, Colors.Black),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(dot);
                row.Children.Add(new TextBlock { Text = scheme.Name, VerticalAlignment = VerticalAlignment.Center });
                KcSchemeCombo.Items.Add(new ComboBoxItem { Content = row, Tag = scheme.Name });
            }
        }

        private void LoadFromConfig()
        {
            _loading = true;
            var cfg = _configService.Current;

            // General
            SelectComboTag(LanguageCombo, cfg.General.Language);
            ToggleShortcutBtn.Content = FormatShortcut(cfg.General.ToggleShortcut);
            EditShortcutBtn.Content = FormatShortcut(cfg.General.EditPositionShortcut);
            SelectComboTag(FilterCombo, cfg.General.Filter);
            UpdateFilterUi(cfg.General.Filter, cfg.General.AllowedKeys);
            ShowHistoryCheck.IsChecked = cfg.General.ShowEventHistory;
            SelectComboTag(HistoryDirCombo, cfg.Appearance.FlexDirection);
            MaxHistorySlider.Value = cfg.General.MaxHistory;
            MaxHistoryVal.Text = cfg.General.MaxHistory.ToString();
            bool isAdmin = StartupService.IsRunningAsAdministrator();
            AdminStatusDesc.Text = isAdmin
                ? "● 管理员模式（可捕获管理员权限游戏并置顶显示）"
                : "○ 普通权限（部分管理员游戏内可能无法捕获输入）";
            AdminStatusDesc.Foreground = new SolidColorBrush(isAdmin ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromRgb(0xFB, 0xBF, 0x24));
            RestartAdminBtn.IsEnabled = !isAdmin;
            RestartAdminBtn.Content = isAdmin ? "✓ 已是管理员" : "🛡 以管理员身份重启";
            StartWithWindowsCheck.IsChecked = StartupService.IsEnabled();
            ElevatedStartupCheck.IsChecked = StartupService.IsElevatedStartupEnabled();
            HideHudOnStartupCheck.IsChecked = cfg.General.HideHudOnStartup;
            HideDesktopInGameCheck.IsChecked = cfg.General.HideDesktopOverlaysInGame;
            GameWhitelistBox.Text = cfg.General.GameProcessWhitelist;
            ShowKeycapStreamCheck.IsChecked = cfg.General.ShowKeycapStream;
            AutoSwitchCheck.IsChecked = cfg.General.AutoSwitchInputMode;
            SoftwareRenderCheck.IsChecked = cfg.General.SoftwareRendering;

            // Appearance
            SelectComboTag(MonitorCombo, cfg.Appearance.MonitorName ?? "");
            SelectComboTag(StreamMonitorCombo, cfg.Appearance.StreamingMonitorMode);
            AppAlignGrid.SelectedAlignment = cfg.Appearance.Alignment;
            AppMarginXBox.Text = cfg.Appearance.MarginX.ToString();
            AppMarginYBox.Text = cfg.Appearance.MarginY.ToString();
            AppMarginLinkToggle.IsChecked = cfg.Appearance.MarginX == cfg.Appearance.MarginY;
            AppMarginYBox.IsEnabled = AppMarginLinkToggle.IsChecked != true;
            LingerSlider.Value = cfg.General.LingerDurationMs;
            LingerVal.Text = $"{cfg.General.LingerDurationMs / 1000.0:F1}s";
            SelectComboTag(KcAnimCombo, cfg.Appearance.Animation);
            SelectComboTag(KcEffectCombo, cfg.Appearance.KeycapEffect);
            AnimDurSlider.Value = cfg.Appearance.AnimationDurationMs;
            AnimDurVal.Text = $"{cfg.Appearance.AnimationDurationMs}ms";

            // Keycap
            SelectComboTag(KcStyleCombo, cfg.Appearance.KeycapStyle);
            KcTextAlignGrid.SelectedAlignment = cfg.Keycap.TextAlignment;
            KcFontSizeSlider.Value = cfg.Keycap.FontSize;
            KcFontSizeVal.Text = $"{cfg.Keycap.FontSize}px";
            SelectComboTag(KcVariantCombo, cfg.Keycap.Variant);
            KcCapUpper.IsChecked = string.Equals(cfg.Keycap.Caps, "uppercase", StringComparison.OrdinalIgnoreCase);
            KcCapLower.IsChecked = string.Equals(cfg.Keycap.Caps, "lowercase", StringComparison.OrdinalIgnoreCase);
            KcCapCap.IsChecked = KcCapUpper.IsChecked != true && KcCapLower.IsChecked != true;
            KcTextColorBox.Text = cfg.Keycap.TextColor;
            KcModTextColorBox.Text = cfg.Keycap.ModifierTextColor;
            KcShowIconCheck.IsChecked = cfg.Keycap.ShowIcon;
            KcIconLeft.IsChecked = string.Equals(cfg.Keycap.IconAlignment, "flex-start", StringComparison.OrdinalIgnoreCase);
            KcIconCenter.IsChecked = string.Equals(cfg.Keycap.IconAlignment, "center", StringComparison.OrdinalIgnoreCase);
            KcIconRight.IsChecked = KcIconLeft.IsChecked != true && KcIconCenter.IsChecked != true;
            KcShowSymbolCheck.IsChecked = cfg.Keycap.ShowSymbol;
            KcShowCountCheck.IsChecked = cfg.Keycap.ShowPressCount;
            KcHighlightModCheck.IsChecked = cfg.Keycap.HighlightModifier;
            KcGradientCheck.IsChecked = cfg.Keycap.UseGradient;
            KcColorBox.Text = cfg.Keycap.Color;
            KcSecondaryColorBox.Text = cfg.Keycap.SecondaryColor;
            KcModColorBox.Text = cfg.Keycap.ModifierColor;
            KcModSecondaryColorBox.Text = cfg.Keycap.ModifierSecondaryColor;
            KcBorderEnabledCheck.IsChecked = cfg.Keycap.BorderEnabled;
            KcBorderWidthSlider.Value = cfg.Keycap.BorderWidth;
            KcBorderWidthVal.Text = $"{cfg.Keycap.BorderWidth:F1}px";
            KcBorderColorBox.Text = cfg.Keycap.BorderColor;
            KcModBorderColorBox.Text = cfg.Keycap.ModifierBorderColor;
            KcBorderRadiusSlider.Value = cfg.Keycap.BorderRadius;
            KcBorderRadiusVal.Text = $"{Math.Round(cfg.Keycap.BorderRadius)}px";
            KcBgEnabledCheck.IsChecked = cfg.Keycap.BackgroundEnabled;
            SelectComboTag(KcBgStyleCombo, cfg.Keycap.BackgroundStyle);
            KcBgColorBox.Text = cfg.Keycap.BackgroundColor;
            UpdateModifierRowVisibility(cfg.Keycap.HighlightModifier);
            UpdateAllColorChips();
            RenderKeycapPreview();
            PlayAnimPreview(animate: false);

            // Mouse
            MouseShowClicksCheck.IsChecked = cfg.Mouse.ShowClicks;
            MouseClickSizeSlider.Value = cfg.Mouse.ClickSize;
            MouseClickSizeVal.Text = $"{cfg.Mouse.ClickSize}px";
            MouseClickColorBox.Text = cfg.Mouse.ClickColor;
            MouseKeepHighlightCheck.IsChecked = cfg.Mouse.KeepHighlight;
            MouseShowIndCheck.IsChecked = cfg.Mouse.ShowIndicator;
            MouseKeepIndCheck.IsChecked = cfg.Mouse.KeepIndicator;
            MouseIndSizeSlider.Value = cfg.Mouse.IndicatorSize;
            MouseIndSizeVal.Text = $"{cfg.Mouse.IndicatorSize}px";
            MouseOffsetXBox.Text = cfg.Mouse.IndicatorOffsetX.ToString();
            MouseOffsetYBox.Text = cfg.Mouse.IndicatorOffsetY.ToString();
            MouseOffsetLinkToggle.IsChecked = cfg.Mouse.IndicatorOffsetX == cfg.Mouse.IndicatorOffsetY;
            MouseOffsetYBox.IsEnabled = MouseOffsetLinkToggle.IsChecked != true;
            DragThresholdSlider.Value = cfg.General.DragThreshold;
            DragThresholdVal.Text = $"{cfg.General.DragThreshold}px";
            MouseShowEventsCheck.IsChecked = cfg.General.ShowMouseEvents;
            UpdateChip(MouseClickColorChip, cfg.Mouse.ClickColor);

            // Game Keys
            GkEnabledCheck.IsChecked = cfg.GameKeys.Enabled;
            GkShowNumberRowCheck.IsChecked = cfg.GameKeys.ShowNumberRow;
            GkShowMouseCheck.IsChecked = cfg.GameKeys.ShowMouseButtons;
            GameKeysPicker.SetSelectedKeys(cfg.GameKeys.VisibleKeys);
            GkSelectedCountText.Text = $"已选 {cfg.GameKeys.VisibleKeys.Count} 个按键（按住 Ctrl 点击可批量切换同类按键）";
            GkAlignGrid.SelectedAlignment = cfg.GameKeys.Alignment;
            GkMarginXSlider.Value = cfg.GameKeys.MarginX;
            GkMarginXVal.Text = $"{cfg.GameKeys.MarginX}px";
            GkMarginYSlider.Value = cfg.GameKeys.MarginY;
            GkMarginYVal.Text = $"{cfg.GameKeys.MarginY}px";
            GkScaleSlider.Value = cfg.GameKeys.Scale;
            GkScaleVal.Text = $"{cfg.GameKeys.Scale:F2}x";
            GkOpacitySlider.Value = cfg.GameKeys.Opacity;
            GkOpacityVal.Text = $"{Math.Round(cfg.GameKeys.Opacity * 100)}%";
            SelectComboTag(GkThemeCombo, cfg.GameKeys.Theme);
            GkAccentBox.Text = cfg.GameKeys.AccentColor;
            UpdateChip(GkAccentChip, cfg.GameKeys.AccentColor);
            GkAutoHideCheck.IsChecked = cfg.GameKeys.AutoHideWhenIdle;
            GkIdleSecSlider.Value = cfg.GameKeys.IdleHideSeconds;
            GkIdleSecVal.Text = $"{cfg.GameKeys.IdleHideSeconds}s";

            // Gamepad
            GpEnabledCheck.IsChecked = cfg.Gamepad.Enabled;
            GpShowOverlayCheck.IsChecked = cfg.Gamepad.ShowOverlay;
            GpShowInStreamCheck.IsChecked = cfg.Gamepad.ShowInKeycapStream;
            GpFaceColorsCheck.IsChecked = cfg.Gamepad.UseFaceButtonColors;
            SelectComboTag(GpMultiModeCombo, cfg.Gamepad.MultiControllerMode);
            SelectComboTag(GpSlotCombo, cfg.Gamepad.ControllerIndex.ToString());
            SelectComboTag(GpLayoutCombo, cfg.Gamepad.Layout);
            GpAlignGrid.SelectedAlignment = cfg.Gamepad.Alignment;
            GpMarginXSlider.Value = cfg.Gamepad.MarginX;
            GpMarginXVal.Text = $"{cfg.Gamepad.MarginX}px";
            GpMarginYSlider.Value = cfg.Gamepad.MarginY;
            GpMarginYVal.Text = $"{cfg.Gamepad.MarginY}px";
            GpScaleSlider.Value = cfg.Gamepad.Scale;
            GpScaleVal.Text = $"{cfg.Gamepad.Scale:F2}x";
            GpOpacitySlider.Value = cfg.Gamepad.Opacity;
            GpOpacityVal.Text = $"{Math.Round(cfg.Gamepad.Opacity * 100)}%";
            GpDeadzoneSlider.Value = cfg.Gamepad.StickDeadzone;
            GpDeadzoneVal.Text = $"{Math.Round(cfg.Gamepad.StickDeadzone * 100)}%";
            GpTriggerSlider.Value = cfg.Gamepad.TriggerThreshold;
            GpTriggerVal.Text = $"{Math.Round(cfg.Gamepad.TriggerThreshold * 100)}%";
            SelectComboTag(GpThemeCombo, cfg.Gamepad.Theme);
            GpAccentBox.Text = cfg.Gamepad.AccentColor;
            UpdateChip(GpAccentChip, cfg.Gamepad.AccentColor);
            GpAutoHideCheck.IsChecked = cfg.Gamepad.AutoHideWhenIdle;
            GpIdleSecSlider.Value = cfg.Gamepad.IdleHideSeconds;
            GpIdleSecVal.Text = $"{cfg.Gamepad.IdleHideSeconds}s";

            // Mascot & OBS
            MascotEnabledCheck.IsChecked = cfg.Mascot.Enabled;
            SelectComboTag(MascotThemeCombo, cfg.Mascot.Theme);
            MascotScaleSlider.Value = cfg.Mascot.Scale;
            MascotScaleVal.Text = $"{cfg.Mascot.Scale:F2}x";
            MascotOpacitySlider.Value = cfg.Mascot.Opacity;
            MascotOpacityVal.Text = $"{Math.Round(cfg.Mascot.Opacity * 100)}%";
            MascotAccentBox.Text = cfg.Mascot.AccentColor;
            UpdateChip(MascotAccentChip, cfg.Mascot.AccentColor);
            MascotFollowMouseCheck.IsChecked = cfg.Mascot.FollowMouseOnPad;
            MascotGamepadPoseCheck.IsChecked = cfg.Mascot.SwitchToGamepadPose;
            MascotShowBadgeCheck.IsChecked = cfg.Mascot.ShowKeyBadge;
            MascotAutoHideCheck.IsChecked = cfg.Mascot.AutoHideWhenIdle;
            MascotIdleSecSlider.Value = cfg.Mascot.IdleHideSeconds;
            MascotIdleSecVal.Text = $"{cfg.Mascot.IdleHideSeconds}s";
            MascotSpriteDirBox.Text = cfg.Mascot.CustomSpriteDir;
            MascotPreview?.ApplyConfig(cfg.Mascot, editMode: false);

            ObsEnabledCheck.IsChecked = cfg.Obs.Enabled;
            ObsHideDesktopCheck.IsChecked = cfg.Obs.HideDesktopWhenObsConnected;
            ObsPortBox.Text = cfg.Obs.Port.ToString();
            UpdateObsUrls(cfg.Obs.Port);

            // Telemetry
            TelEnabledCheck.IsChecked = cfg.Telemetry.Enabled;
            TelRecordKbCheck.IsChecked = cfg.Telemetry.RecordKeyboard;
            TelRecordMsCheck.IsChecked = cfg.Telemetry.RecordMouse;
            TelRecordGpCheck.IsChecked = cfg.Telemetry.RecordGamepad;
            TelRetentionSlider.Value = cfg.Telemetry.RetentionDays;
            TelRetentionVal.Text = $"{cfg.Telemetry.RetentionDays}天";
            TelMaxRecordsSlider.Value = cfg.Telemetry.MaxRecords;
            TelMaxRecordsVal.Text = cfg.Telemetry.MaxRecords.ToString();
            TelMaxMbSlider.Value = cfg.Telemetry.MaxFileSizeMb;
            TelMaxMbVal.Text = $"{cfg.Telemetry.MaxFileSizeMb} MB";

            PathsText.Text = $"Config:    {_configService.ConfigPath}\nLog:       {DiagLog.FilePath}\nTelemetry: {_telemetryService.DatabasePath}";

            _loading = false;
            RefreshTelemetryView();
        }

        private void UpdateFilterUi(string filter, List<string> allowedKeys)
        {
            FilterDescText.Text = filter switch
            {
                "none" => "显示所有键盘按键输入",
                "modifiers" => "仅显示修饰键组合（如 Ctrl+C、Win+E）",
                "gaming" => "仅显示游戏常用键位与鼠标事件",
                "custom" => $"自定义过滤器：当前允许 {allowedKeys.Count} 个按键",
                _ => string.Empty
            };
            CustomFilterPanel.Visibility = filter == "custom" ? Visibility.Visible : Visibility.Collapsed;
            CustomFilterPicker.SetSelectedKeys(allowedKeys);
            CustomFilterCountText.Text = $"已选 {allowedKeys.Count} 个按键（按住 Ctrl 点击可批量切换同类按键）";
        }

        private void UpdateModifierRowVisibility(bool show)
        {
            var vis = show ? Visibility.Visible : Visibility.Collapsed;
            KcModTextColorRow.Visibility = vis;
            KcModColorPanel.Visibility = vis;
            KcModBorderColorRow.Visibility = vis;
        }

        private void UpdateAllColorChips()
        {
            var kc = _configService.Current.Keycap;
            UpdateChip(KcTextColorChip, kc.TextColor);
            UpdateChip(KcModTextColorChip, kc.ModifierTextColor);
            UpdateChip(KcColorChip, kc.Color);
            UpdateChip(KcSecondaryColorChip, kc.SecondaryColor);
            UpdateChip(KcModColorChip, kc.ModifierColor);
            UpdateChip(KcModSecondaryColorChip, kc.ModifierSecondaryColor);
            UpdateChip(KcBorderColorChip, kc.BorderColor);
            UpdateChip(KcModBorderColorChip, kc.ModifierBorderColor);
            UpdateChip(KcBgColorChip, kc.BackgroundColor);
        }

        private static void UpdateChip(Border chip, string? hex)
        {
            if (chip == null) return;
            chip.Background = UiHelpers.ParseBrush(hex, Colors.Transparent);
        }

        private void RenderKeycapPreview()
        {
            if (KeycapPreviewHost == null || KeycapPreviewGroup == null) return;
            var cfg = _configService.Current;
            KeycapPreviewHost.Children.Clear();

            if (cfg.Keycap.BackgroundEnabled)
            {
                var accent = UiHelpers.ParseColor(
                    cfg.Keycap.HighlightModifier ? cfg.Keycap.ModifierColor : cfg.GameKeys.AccentColor,
                    Color.FromRgb(0x3A, 0x86, 0xFF));
                GlassBrushes.ApplyGroupBackground(KeycapPreviewGroup, cfg.Keycap, accent, setPadding: false);
                ApplyPreviewGlassLayers(KeycapPreviewGroup, KeycapPreviewGrain, KeycapPreviewSheen, cfg.Keycap);
                KeycapPreviewHost.Margin = new Thickness(12, 9, 12, 9);
            }
            else
            {
                KeycapPreviewGroup.Background = Brushes.Transparent;
                KeycapPreviewGroup.BorderBrush = Brushes.Transparent;
                KeycapPreviewGroup.BorderThickness = new Thickness(0);
                KeycapPreviewGrain.Visibility = Visibility.Collapsed;
                KeycapPreviewSheen.Visibility = Visibility.Collapsed;
                KeycapPreviewHost.Margin = new Thickness(4);
            }

            long now = Environment.TickCount64;
            var sample1 = new KeyEventItem("ControlLeft", now);
            var sample2 = new KeyEventItem("ShiftLeft", now);
            var sample3 = new KeyEventItem("KeyA", now);
            sample3.Press(now);
            var sample4 = new KeyEventItem("Num1", now);

            var samples = new[] { sample1, sample2, sample3, sample4 };
            for (int i = 0; i < samples.Length; i++)
            {
                var kc = new KeycapControl { Margin = new Thickness(i > 0 ? 7 : 0, 0, 0, 0) };
                kc.Bind(samples[i], cfg, isPressed: i == 2, GamepadLayoutKind.Xbox);
                KeycapPreviewHost.Children.Add(kc);
            }
        }

        private void UpdateStatusReadouts()
        {
            var controllers = _gamepadService.GetConnectedControllers();
            if (controllers.Count == 0)
            {
                ConnectedControllersText.Text = _loc["NoControllerConnected"];
            }
            else
            {
                ConnectedControllersText.Text = string.Join("\n", controllers.Select(c =>
                    $"● P{c.SlotIndex + 1}  {c.DeviceName}  [{c.Source} · {c.DetectedLayout}]"));
            }

            TestGamepadBtn.Content = _gamepadService.IsSimulating ? _loc["StopTest"] : _loc["TestPreview"];

            if (_obsServer != null && ObsStatusText != null)
            {
                if (!_configService.Current.Obs.Enabled)
                {
                    ObsStatusText.Text = "○ 未启用";
                    ObsStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B));
                }
                else if (_obsServer.IsRunning)
                {
                    ObsStatusText.Text = $"● 运行中 (127.0.0.1:{_obsServer.ActivePort}) · 已连接 {_obsServer.ConnectedClientCount} 个 OBS 源";
                    ObsStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
                }
                else
                {
                    ObsStatusText.Text = $"▲ 启动失败：{_obsServer.LastError}";
                    ObsStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
                }
            }

            if (_mascotSimulating && MascotPreview != null)
            {
                long now = Environment.TickCount64;
                int step = (int)((now / 260) % 5);
                string[] simKeys = step switch
                {
                    0 => new[] { "KeyW" },
                    1 => new[] { "KeyD" },
                    2 => new[] { "KeyP" },
                    3 => new[] { "KeyW", "KeyJ" },
                    _ => Array.Empty<string>()
                };
                var simMouse = step == 4 ? new[] { MouseButtonKind.Left } : Array.Empty<MouseButtonKind>();
                double nx = 0.5 + Math.Sin(now / 450.0) * 0.4;
                double ny = 0.5 + Math.Cos(now / 600.0) * 0.35;
                MascotPreview.UpdateInputState(simKeys, simMouse, 0, nx, ny, ActiveInputMode.Keyboard, null, now);
                MascotPreview.TickAnimation(now);
            }
            else if (MascotPreview != null && PageBroadcast?.Visibility == Visibility.Visible)
            {
                MascotPreview.TickAnimation(Environment.TickCount64);
            }

            using var proc = Process.GetCurrentProcess();
            double wsMb = proc.WorkingSet64 / (1024.0 * 1024.0);
            double privMb = proc.PrivateMemorySize64 / (1024.0 * 1024.0);
            MemoryText.Text = $"Working Set:   {wsMb:F1} MB\nPrivate Bytes: {privMb:F1} MB";

            string adminTag = StartupService.IsRunningAsAdministrator() ? "🛡 管理员 · " : string.Empty;
            if (_statusProvider != null)
            {
                var (kb, ms, tray) = _statusProvider();
                StatusSummaryText.Text = $"● {adminTag}键鼠 {(kb && ms ? "已就绪" : "异常")} · 托盘 {(tray ? "正常" : "受限")} · {wsMb:F0} MB";
            }
            else
            {
                StatusSummaryText.Text = $"● {adminTag}运行中 · {wsMb:F0} MB";
            }
        }

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (PageGeneral == null) return;
            PageGeneral.Visibility = NavGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageAppearance.Visibility = NavAppearance.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageKeycap.Visibility = NavKeycap.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageMouse.Visibility = NavMouse.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageGameKeys.Visibility = NavGameKeys.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageGamepad.Visibility = NavGamepad.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageBroadcast.Visibility = NavBroadcast.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageTelemetry.Visibility = NavTelemetry.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PageAbout.Visibility = NavAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (NavTelemetry.IsChecked == true)
            {
                RefreshTelemetryView();
            }
        }

        private static void SelectComboTag(ComboBox combo, string tag)
        {
            foreach (ComboBoxItem item in combo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        private static string GetComboTag(ComboBox combo, string fallback) =>
            (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? fallback;

        private static string FormatShortcut(IReadOnlyList<string>? keys)
        {
            if (keys == null || keys.Count == 0) return "未设置";
            return string.Join(" + ", keys.Select(k => k switch
            {
                "ShiftLeft" or "ShiftRight" => "Shift",
                "ControlLeft" or "ControlRight" => "Ctrl",
                "Alt" or "AltGr" => "Alt",
                "MetaLeft" or "MetaRight" => "Win",
                _ => KeyMaps.GetDisplayInfo(k).ShortLabel ?? k
            }));
        }

        // Shortcut Recorder
        private void RecordToggleShortcut_Click(object sender, RoutedEventArgs e) => StartRecording("toggle");
        private void RecordEditShortcut_Click(object sender, RoutedEventArgs e) => StartRecording("edit");

        private void StartRecording(string target)
        {
            _recordingTarget = target;
            _recordedKeys.Clear();
            if (target == "toggle") ToggleShortcutBtn.Content = "请按下组合键… (Esc 取消)";
            else EditShortcutBtn.Content = "请按下组合键… (Esc 取消)";
            Focus();
        }

        private void OnShortcutRecorderKeyDown(object sender, KeyEventArgs e)
        {
            if (_recordingTarget == null) return;
            e.Handled = true;

            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                _recordingTarget = null;
                ToggleShortcutBtn.Content = FormatShortcut(_configService.Current.General.ToggleShortcut);
                EditShortcutBtn.Content = FormatShortcut(_configService.Current.General.EditPositionShortcut);
                return;
            }

            if (key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            {
                return;
            }

            var combo = new List<string>();
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) combo.Add("ControlLeft");
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) combo.Add("ShiftLeft");
            if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt) combo.Add("Alt");
            if ((Keyboard.Modifiers & ModifierKeys.Windows) == ModifierKeys.Windows) combo.Add("MetaLeft");

            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            var keyName = KeyMaps.VirtualKeyToName(vk, false);
            if (string.IsNullOrEmpty(keyName)) return;
            combo.Add(keyName);

            string target = _recordingTarget;
            _recordingTarget = null;
            _configService.Update(c =>
            {
                if (target == "toggle") c.General.ToggleShortcut = combo;
                else c.General.EditPositionShortcut = combo;
            });
            ToggleShortcutBtn.Content = FormatShortcut(_configService.Current.General.ToggleShortcut);
            EditShortcutBtn.Content = FormatShortcut(_configService.Current.General.EditPositionShortcut);
        }

        private void EditPositionBtn_Click(object sender, RoutedEventArgs e)
        {
            string? tag = (sender as FrameworkElement)?.Tag as string;
            var target = tag?.ToLowerInvariant() switch
            {
                "keycap" => EditPositionTarget.KeycapStream,
                "gamekeys" => EditPositionTarget.GameKeys,
                "gamepad" => EditPositionTarget.Gamepad,
                "mascot" => EditPositionTarget.Mascot,
                _ => EditPositionTarget.All
            };
            _toggleEditMode(target);
        }

        private async void CopyHudOnCmd_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(SunshineHudOnBox.Text);
            CopyHudOnBtn.Content = "已复制 ✓";
            await Task.Delay(1200);
            CopyHudOnBtn.Content = "复制";
        }

        private async void CopyHudOffCmd_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(SunshineHudOffBox.Text);
            CopyHudOffBtn.Content = "已复制 ✓";
            await Task.Delay(1200);
            CopyHudOffBtn.Content = "复制";
        }

        private async void CopyUndoCmd_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(SunshineUndoBox.Text);
            CopyUndoBtn.Content = "已复制 ✓";
            await Task.Delay(1200);
            CopyUndoBtn.Content = "复制";
        }

        private void RestartAdminBtn_Click(object sender, RoutedEventArgs e)
        {
            _restartAsAdmin?.Invoke();
        }

        private void ElevatedStartup_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            bool enable = ElevatedStartupCheck.IsChecked == true;
            var (ok, msg) = StartupService.SetElevatedStartupEnabled(enable);
            if (!ok)
            {
                _loading = true;
                ElevatedStartupCheck.IsChecked = !enable;
                _loading = false;
                if (enable && !StartupService.IsRunningAsAdministrator())
                {
                    var res = MessageBox.Show(msg + "\n\n是否现在以管理员身份重启 Keyviz？", "需要管理员权限", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (res == MessageBoxResult.Yes)
                    {
                        _restartAsAdmin?.Invoke();
                    }
                }
                else
                {
                    MessageBox.Show(msg, "管理员开机自启", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            _loading = true;
            StartWithWindowsCheck.IsChecked = StartupService.IsEnabled();
            _loading = false;
            _configService.Update(c => c.General.StartWithWindows = enable || StartupService.IsEnabled());
        }

        private void GameWhitelist_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            string text = GameWhitelistBox.Text.Trim();
            _configService.Update(c => c.General.GameProcessWhitelist = text);
        }

        private void StartWithWindows_Click(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            bool enable = StartWithWindowsCheck.IsChecked == true;
            bool ok = StartupService.SetEnabled(enable);
            if (ok)
            {
                _configService.Update(c => c.General.StartWithWindows = enable);
            }
            else
            {
                _loading = true;
                StartWithWindowsCheck.IsChecked = !enable;
                _loading = false;
                MessageBox.Show("设置开机启动失败，请检查权限或安全软件拦截。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // General handlers
        private void LanguageCombo_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var lang = GetComboTag(LanguageCombo, "zh-CN");
            _loc.CurrentLanguage = lang;
            _configService.Update(c => c.General.Language = lang);
        }

        private void General_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var filter = GetComboTag(FilterCombo, "modifiers");
            var dir = GetComboTag(HistoryDirCombo, "column");
            _configService.Update(c =>
            {
                c.General.Filter = filter;
                c.General.ShowEventHistory = ShowHistoryCheck.IsChecked == true;
                c.Appearance.FlexDirection = dir;
                c.General.HideHudOnStartup = HideHudOnStartupCheck.IsChecked == true;
                c.General.HideDesktopOverlaysInGame = HideDesktopInGameCheck.IsChecked == true;
                c.General.ShowKeycapStream = ShowKeycapStreamCheck.IsChecked == true;
                c.General.AutoSwitchInputMode = AutoSwitchCheck.IsChecked == true;
                c.General.SoftwareRendering = SoftwareRenderCheck.IsChecked == true;
            });
            UpdateFilterUi(filter, _configService.Current.General.AllowedKeys);
        }

        private void General_SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _configService == null || MaxHistoryVal == null || LingerVal == null) return;
            int maxH = (int)Math.Round(MaxHistorySlider.Value);
            int linger = (int)Math.Round(LingerSlider.Value);
            MaxHistoryVal.Text = maxH.ToString();
            LingerVal.Text = $"{linger / 1000.0:F1}s";
            _configService.Update(c =>
            {
                c.General.MaxHistory = maxH;
                c.General.LingerDurationMs = linger;
            });
        }

        private void FilterPresetModifiers_Click(object sender, RoutedEventArgs e)
        {
            var keys = new List<string> { "ControlLeft", "ControlRight", "ShiftLeft", "ShiftRight", "Alt", "AltGr", "MetaLeft", "MetaRight" };
            _configService.Update(c => c.General.AllowedKeys = keys);
            UpdateFilterUi("custom", keys);
        }

        private void FilterPresetAll_Click(object sender, RoutedEventArgs e)
        {
            var keys = KeyboardLayout.AllKeyIds.Where(k => !KeyboardLayout.MouseKeyIds.Contains(k))
                .Concat(KeyboardLayout.FilterMouseKeys.Select(m => m.Id)).ToList();
            _configService.Update(c => c.General.AllowedKeys = keys);
            UpdateFilterUi("custom", keys);
        }

        private void FilterPresetClear_Click(object sender, RoutedEventArgs e)
        {
            var keys = new List<string>();
            _configService.Update(c => c.General.AllowedKeys = keys);
            UpdateFilterUi("custom", keys);
        }

        private void ImportBtn_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "JSON Files (*.json)|*.json" };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    _configService.Import(dlg.FileName);
                    LoadFromConfig();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ExportBtn_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "JSON Files (*.json)|*.json", FileName = "keyviz-config.json" };
            if (dlg.ShowDialog() == true)
            {
                try { _configService.Export(dlg.FileName); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Export Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
        }

        // Appearance handlers
        private void Appearance_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var mon = GetComboTag(MonitorCombo, "");
            _configService.Update(c =>
            {
                c.Appearance.MonitorName = string.IsNullOrEmpty(mon) ? null : mon;
                c.Appearance.Animation = GetComboTag(KcAnimCombo, "fade");
                c.Appearance.KeycapEffect = GetComboTag(KcEffectCombo, "none");
            });
            PlayAnimPreview(animate: true);
        }

        private void ReplayAnimPreview_Click(object sender, RoutedEventArgs e)
        {
            PlayAnimPreview(animate: true);
        }

        private static void ApplyPreviewGlassLayers(Border outer, Border grain, Border sheen, KeycapSettings kc)
        {
            bool showGlass = kc.BackgroundEnabled && GlassBrushes.IsGlassBackgroundStyle(kc.BackgroundStyle);
            if (!showGlass)
            {
                grain.Visibility = Visibility.Collapsed;
                sheen.Visibility = Visibility.Collapsed;
                return;
            }
            double inset = Math.Max(1.0, outer.BorderThickness.Left);
            var innerRadius = new CornerRadius(Math.Max(2, outer.CornerRadius.TopLeft - inset));
            grain.CornerRadius = innerRadius;
            grain.Background = GlassBrushes.FrostedGrain;
            grain.Visibility = Visibility.Visible;
            sheen.CornerRadius = innerRadius;
            sheen.Background = GlassBrushes.CreateTopSheenBrush(GlassBrushes.IsLightBackgroundStyle(kc.BackgroundStyle));
            sheen.Visibility = Visibility.Visible;
        }

        private void PlayAnimPreview(bool animate)
        {
            if (AnimPreviewHost == null || AnimPreviewGroup == null) return;
            var cfg = _configService.Current;
            var accent = UiHelpers.ParseColor(
                cfg.Keycap.HighlightModifier ? cfg.Keycap.ModifierColor : cfg.GameKeys.AccentColor,
                Color.FromRgb(0x3A, 0x86, 0xFF));
            string animKind = cfg.Appearance.Animation?.ToLowerInvariant() ?? "fade";
            string effectKind = cfg.Appearance.KeycapEffect?.ToLowerInvariant() ?? "none";

            AnimPreviewGroup.BeginAnimation(OpacityProperty, null);
            AnimPreviewGroup.Opacity = 1.0;
            AnimPreviewGroup.RenderTransform = Transform.Identity;
            AnimPreviewHost.Children.Clear();
            if (cfg.Keycap.BackgroundEnabled)
            {
                GlassBrushes.ApplyGroupBackground(AnimPreviewGroup, cfg.Keycap, accent, setPadding: false);
                if (effectKind == "rainbow-rim")
                {
                    AnimPreviewGroup.BorderBrush = GlassBrushes.CreateAnimatedRainbowRimBrush(animate: true);
                    AnimPreviewGroup.BorderThickness = new Thickness(1.6);
                }
                ApplyPreviewGlassLayers(AnimPreviewGroup, AnimPreviewGrain, AnimPreviewSheen, cfg.Keycap);
                AnimPreviewHost.Margin = new Thickness(10, 7, 10, 7);
            }
            else
            {
                AnimPreviewGroup.Background = Brushes.Transparent;
                AnimPreviewGroup.BorderBrush = Brushes.Transparent;
                AnimPreviewGroup.BorderThickness = new Thickness(0);
                AnimPreviewGrain.Visibility = Visibility.Collapsed;
                AnimPreviewSheen.Visibility = Visibility.Collapsed;
                AnimPreviewHost.Margin = new Thickness(4);
            }

            long now = Environment.TickCount64;
            var items = new[]
            {
                new KeyEventItem("ControlLeft", now),
                new KeyEventItem("ShiftLeft", now),
                new KeyEventItem("KeyK", now)
            };

            // Preview at a compact readable font size without mutating user config
            var previewCfg = ConfigService.Deserialize(ConfigService.Serialize(cfg)) ?? cfg;
            previewCfg.Keycap.FontSize = Math.Clamp(cfg.Keycap.FontSize, 14, 22);

            var controls = new List<KeycapControl>(items.Length);
            for (int i = 0; i < items.Length; i++)
            {
                var kc = new KeycapControl { Margin = new Thickness(i > 0 ? 6 : 0, 0, 0, 0) };
                kc.Bind(items[i], previewCfg, isPressed: i == 2, GamepadLayoutKind.Xbox);
                AnimPreviewHost.Children.Add(kc);
                controls.Add(kc);
            }

            if (!animate) return;

            if (animKind == "wave")
            {
                for (int i = 0; i < controls.Count; i++)
                {
                    KeycapStreamWindow.PlayEntryAnimation(controls[i], "wave", cfg.Appearance.AnimationDurationMs, i);
                }
            }
            else if (animKind != "none")
            {
                KeycapStreamWindow.PlayEntryAnimation(AnimPreviewGroup, animKind, cfg.Appearance.AnimationDurationMs);
            }

            if (effectKind == "shimmer")
            {
                foreach (var c in controls) c.PlayShimmer(cfg.Appearance.AnimationDurationMs);
            }
            else if (effectKind == "ripple")
            {
                foreach (var c in controls) c.PlayRipple(accent, cfg.Appearance.AnimationDurationMs);
            }
            else if (effectKind == "pulse")
            {
                foreach (var c in controls) c.PlayPressPulse(cfg.Appearance.AnimationDurationMs);
            }
        }

        private void Appearance_SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _configService == null || AnimDurVal == null) return;
            int dur = (int)Math.Round(AnimDurSlider.Value);
            AnimDurVal.Text = $"{dur}ms";
            _configService.Update(c => c.Appearance.AnimationDurationMs = dur);
        }

        private void AppMarginLink_Click(object sender, RoutedEventArgs e)
        {
            bool linked = AppMarginLinkToggle.IsChecked == true;
            AppMarginYBox.IsEnabled = !linked;
            if (linked && int.TryParse(AppMarginXBox.Text, out int mx))
            {
                AppMarginYBox.Text = mx.ToString();
                _configService.Update(c => { c.Appearance.MarginX = mx; c.Appearance.MarginY = mx; });
            }
        }

        private void AppMargin_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (!int.TryParse(AppMarginXBox.Text, out int mx)) mx = _configService.Current.Appearance.MarginX;
            if (!int.TryParse(AppMarginYBox.Text, out int my)) my = _configService.Current.Appearance.MarginY;
            mx = Math.Clamp(mx, 0, 400);
            my = AppMarginLinkToggle.IsChecked == true ? mx : Math.Clamp(my, 0, 400);
            AppMarginXBox.Text = mx.ToString();
            AppMarginYBox.Text = my.ToString();
            _configService.Update(c =>
            {
                c.Appearance.MarginX = mx;
                c.Appearance.MarginY = my;
                c.Appearance.UseCustomPosition = false;
            });
        }

        private void AppResetPos_Click(object sender, RoutedEventArgs e)
        {
            _configService.Update(c =>
            {
                c.Appearance.UseCustomPosition = false;
                c.Appearance.Alignment = "bottom-center";
                c.Appearance.MarginX = 24;
                c.Appearance.MarginY = 24;
            });
            LoadFromConfig();
        }

        // Keycap handlers
        private void KeycapStyle_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            string style = GetComboTag(KcStyleCombo, "lowprofile");
            bool autoSwitchedBg = false;
            _configService.Update(c =>
            {
                c.Appearance.KeycapStyle = style;
                if (style == "minimal")
                {
                    c.Keycap.Variant = "icon";
                    c.Keycap.HighlightModifier = false;
                    c.Keycap.ShowIcon = true;
                }
                else if (style == "glass" && string.Equals(c.Keycap.BackgroundStyle, "solid", StringComparison.OrdinalIgnoreCase))
                {
                    c.Keycap.BackgroundStyle = "frosted-dark";
                    autoSwitchedBg = true;
                }
            });
            if (style == "minimal" || autoSwitchedBg) LoadFromConfig();
            else
            {
                RenderKeycapPreview();
                PlayAnimPreview(animate: false);
            }
        }

        private void KcSchemeCombo_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || KcSchemeCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string name) return;
            var scheme = ColorSchemes.FirstOrDefault(s => s.Name == name);
            if (scheme == null) return;
            _configService.Update(c =>
            {
                c.Keycap.Color = scheme.Primary;
                c.Keycap.SecondaryColor = scheme.Secondary;
                c.Keycap.BorderColor = scheme.Secondary;
                c.Keycap.TextColor = scheme.Text;
            });
            LoadFromConfig();
        }

        private void KcRandomize_Click(object sender, RoutedEventArgs e)
        {
            var scheme = ColorSchemes[_rng.Next(ColorSchemes.Length)];
            var modScheme = ColorSchemes[_rng.Next(ColorSchemes.Length)];
            _configService.Update(c =>
            {
                c.Keycap.Color = scheme.Primary;
                c.Keycap.SecondaryColor = scheme.Secondary;
                c.Keycap.BorderColor = scheme.Secondary;
                c.Keycap.TextColor = scheme.Text;
                c.Keycap.UseGradient = _rng.Next(2) == 0;
                c.Keycap.ShowIcon = _rng.Next(2) == 0;
                c.Keycap.ShowSymbol = _rng.Next(2) == 0;
                c.Keycap.BorderRadius = _rng.Next(4, 22);
                if (c.Keycap.HighlightModifier)
                {
                    c.Keycap.ModifierColor = modScheme.Primary;
                    c.Keycap.ModifierSecondaryColor = modScheme.Secondary;
                    c.Keycap.ModifierBorderColor = modScheme.Secondary;
                    c.Keycap.ModifierTextColor = modScheme.Text;
                }
            });
            LoadFromConfig();
        }

        private void Keycap_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            bool highlightMod = KcHighlightModCheck.IsChecked == true;
            _configService.Update(c =>
            {
                c.Keycap.Variant = GetComboTag(KcVariantCombo, "text-short");
                c.Keycap.ShowIcon = KcShowIconCheck.IsChecked == true;
                c.Keycap.ShowSymbol = KcShowSymbolCheck.IsChecked == true;
                c.Keycap.ShowPressCount = KcShowCountCheck.IsChecked == true;
                c.Keycap.HighlightModifier = highlightMod;
                c.Keycap.UseGradient = KcGradientCheck.IsChecked == true;
                c.Keycap.BorderEnabled = KcBorderEnabledCheck.IsChecked == true;
                c.Keycap.BackgroundEnabled = KcBgEnabledCheck.IsChecked == true;
                c.Keycap.BackgroundStyle = GetComboTag(KcBgStyleCombo, "solid");
            });
            UpdateModifierRowVisibility(highlightMod);
            RenderKeycapPreview();
            PlayAnimPreview(animate: false);
        }

        private void KcCaps_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            string caps = KcCapUpper.IsChecked == true ? "uppercase" : KcCapLower.IsChecked == true ? "lowercase" : "capitalize";
            _configService.Update(c => c.Keycap.Caps = caps);
            RenderKeycapPreview();
        }

        private void KcIconAlign_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            string align = KcIconLeft.IsChecked == true ? "flex-start" : KcIconCenter.IsChecked == true ? "center" : "flex-end";
            _configService.Update(c => c.Keycap.IconAlignment = align);
            RenderKeycapPreview();
        }

        private void Keycap_SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _configService == null || KcFontSizeVal == null || KcBorderWidthVal == null || KcBorderRadiusVal == null) return;
            int fs = (int)Math.Round(KcFontSizeSlider.Value);
            double bw = Math.Round(KcBorderWidthSlider.Value, 1);
            double br = Math.Round(KcBorderRadiusSlider.Value);
            KcFontSizeVal.Text = $"{fs}px";
            KcBorderWidthVal.Text = $"{bw:F1}px";
            KcBorderRadiusVal.Text = $"{br}px";
            _configService.Update(c =>
            {
                c.Keycap.FontSize = fs;
                c.Keycap.BorderWidth = bw;
                c.Keycap.BorderRadius = br;
            });
            RenderKeycapPreview();
        }

        private void Keycap_ColorLostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _configService.Update(c =>
            {
                c.Keycap.TextColor = KcTextColorBox.Text.Trim();
                c.Keycap.ModifierTextColor = KcModTextColorBox.Text.Trim();
                c.Keycap.Color = KcColorBox.Text.Trim();
                c.Keycap.SecondaryColor = KcSecondaryColorBox.Text.Trim();
                c.Keycap.ModifierColor = KcModColorBox.Text.Trim();
                c.Keycap.ModifierSecondaryColor = KcModSecondaryColorBox.Text.Trim();
                c.Keycap.BorderColor = KcBorderColorBox.Text.Trim();
                c.Keycap.ModifierBorderColor = KcModBorderColorBox.Text.Trim();
                c.Keycap.BackgroundColor = KcBgColorBox.Text.Trim();
            });
            UpdateAllColorChips();
            RenderKeycapPreview();
        }

        private void KcTextColorSwatch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string hex)
            {
                KcTextColorBox.Text = hex;
                _configService.Update(c => c.Keycap.TextColor = hex);
                UpdateChip(KcTextColorChip, hex);
                RenderKeycapPreview();
            }
        }

        private void KcBgColorSwatch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string hex)
            {
                KcBgColorBox.Text = hex;
                _configService.Update(c => c.Keycap.BackgroundColor = hex);
                UpdateChip(KcBgColorChip, hex);
                RenderKeycapPreview();
            }
        }

        // Mouse handlers
        private void Mouse_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _configService.Update(c =>
            {
                c.Mouse.ShowClicks = MouseShowClicksCheck.IsChecked == true;
                c.Mouse.KeepHighlight = MouseKeepHighlightCheck.IsChecked == true;
                c.Mouse.ShowIndicator = MouseShowIndCheck.IsChecked == true;
                c.Mouse.KeepIndicator = MouseKeepIndCheck.IsChecked == true;
                c.General.ShowMouseEvents = MouseShowEventsCheck.IsChecked == true;
            });
        }

        private void Mouse_SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _configService == null || MouseClickSizeVal == null || MouseIndSizeVal == null || DragThresholdVal == null) return;
            int cs = (int)Math.Round(MouseClickSizeSlider.Value);
            int ind = (int)Math.Round(MouseIndSizeSlider.Value);
            int dt = (int)Math.Round(DragThresholdSlider.Value);
            MouseClickSizeVal.Text = $"{cs}px";
            MouseIndSizeVal.Text = $"{ind}px";
            DragThresholdVal.Text = $"{dt}px";
            _configService.Update(c =>
            {
                c.Mouse.ClickSize = cs;
                c.Mouse.IndicatorSize = ind;
                c.General.DragThreshold = dt;
            });
        }

        private void MouseColorSwatch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string hex)
            {
                MouseClickColorBox.Text = hex;
                _configService.Update(c => c.Mouse.ClickColor = hex);
                UpdateChip(MouseClickColorChip, hex);
            }
        }

        private void MouseColor_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var hex = MouseClickColorBox.Text.Trim();
            _configService.Update(c => c.Mouse.ClickColor = hex);
            UpdateChip(MouseClickColorChip, hex);
        }

        private void MouseOffsetLink_Click(object sender, RoutedEventArgs e)
        {
            bool linked = MouseOffsetLinkToggle.IsChecked == true;
            MouseOffsetYBox.IsEnabled = !linked;
            if (linked && int.TryParse(MouseOffsetXBox.Text, out int ox))
            {
                MouseOffsetYBox.Text = ox.ToString();
                _configService.Update(c => { c.Mouse.IndicatorOffsetX = ox; c.Mouse.IndicatorOffsetY = ox; });
            }
        }

        private void MouseOffset_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (!int.TryParse(MouseOffsetXBox.Text, out int ox)) ox = _configService.Current.Mouse.IndicatorOffsetX;
            if (!int.TryParse(MouseOffsetYBox.Text, out int oy)) oy = _configService.Current.Mouse.IndicatorOffsetY;
            ox = Math.Clamp(ox, -200, 200);
            oy = MouseOffsetLinkToggle.IsChecked == true ? ox : Math.Clamp(oy, -200, 200);
            MouseOffsetXBox.Text = ox.ToString();
            MouseOffsetYBox.Text = oy.ToString();
            _configService.Update(c => { c.Mouse.IndicatorOffsetX = ox; c.Mouse.IndicatorOffsetY = oy; });
        }

        // Game Keys handlers
        private void GameKeys_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _configService.Update(c =>
            {
                c.GameKeys.Enabled = GkEnabledCheck.IsChecked == true;
                c.GameKeys.ShowNumberRow = GkShowNumberRowCheck.IsChecked == true;
                c.GameKeys.ShowMouseButtons = GkShowMouseCheck.IsChecked == true;
                c.GameKeys.Theme = GetComboTag(GkThemeCombo, "dark");
                c.GameKeys.AutoHideWhenIdle = GkAutoHideCheck.IsChecked == true;
            });
        }

        private void GkResetPos_Click(object sender, RoutedEventArgs e)
        {
            _configService.Update(c =>
            {
                c.GameKeys.Alignment = "bottom-right";
                c.GameKeys.MarginX = 20;
                c.GameKeys.MarginY = 20;
                c.GameKeys.UseCustomPosition = false;
            });
            LoadFromConfig();
        }

        private void GameKeys_SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _configService == null || GkMarginXVal == null || GkOpacityVal == null || GkIdleSecVal == null) return;
            int mx = (int)Math.Round(GkMarginXSlider.Value);
            int my = (int)Math.Round(GkMarginYSlider.Value);
            double scale = Math.Round(GkScaleSlider.Value, 2);
            double op = Math.Round(GkOpacitySlider.Value, 2);
            int idleSec = (int)Math.Round(GkIdleSecSlider.Value);
            GkMarginXVal.Text = $"{mx}px";
            GkMarginYVal.Text = $"{my}px";
            GkScaleVal.Text = $"{scale:F2}x";
            GkOpacityVal.Text = $"{Math.Round(op * 100)}%";
            GkIdleSecVal.Text = $"{idleSec}s";
            _configService.Update(c =>
            {
                c.GameKeys.MarginX = mx;
                c.GameKeys.MarginY = my;
                c.GameKeys.Scale = scale;
                c.GameKeys.Opacity = op;
                c.GameKeys.IdleHideSeconds = idleSec;
            });
        }

        private void GkSwatch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string hex)
            {
                GkAccentBox.Text = hex;
                _configService.Update(c => c.GameKeys.AccentColor = hex);
                UpdateChip(GkAccentChip, hex);
            }
        }

        private void GameKeys_AccentLostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var hex = GkAccentBox.Text.Trim();
            _configService.Update(c => c.GameKeys.AccentColor = hex);
            UpdateChip(GkAccentChip, hex);
        }

        private void ApplyVisibleKeyPreset(List<string> keys)
        {
            _configService.Update(c =>
            {
                c.GameKeys.VisibleKeys = new List<string>(keys);
                c.GameKeys.ShowNumberRow = keys.Any(k => KeyboardLayout.NumberRowKeyIds.Contains(k));
                c.GameKeys.ShowMouseButtons = keys.Any(k => KeyboardLayout.MouseKeyIds.Contains(k));
            });
            _loading = true;
            GkShowNumberRowCheck.IsChecked = _configService.Current.GameKeys.ShowNumberRow;
            GkShowMouseCheck.IsChecked = _configService.Current.GameKeys.ShowMouseButtons;
            GameKeysPicker.SetSelectedKeys(_configService.Current.GameKeys.VisibleKeys);
            GkSelectedCountText.Text = $"已选 {_configService.Current.GameKeys.VisibleKeys.Count} 个按键（按住 Ctrl 点击可批量切换同类按键）";
            _loading = false;
        }

        private void PresetFps_Click(object sender, RoutedEventArgs e) => ApplyVisibleKeyPreset(GameKeysSettings.PresetFps());
        private void PresetActionRpg_Click(object sender, RoutedEventArgs e) => ApplyVisibleKeyPreset(GameKeysSettings.PresetActionRpg());
        private void PresetMinimal_Click(object sender, RoutedEventArgs e) => ApplyVisibleKeyPreset(GameKeysSettings.PresetMinimalWasd());
        private void PresetArrowsNumpad_Click(object sender, RoutedEventArgs e) => ApplyVisibleKeyPreset(GameKeysSettings.PresetArrowsNumpad());
        private void PresetAll_Click(object sender, RoutedEventArgs e) => ApplyVisibleKeyPreset(GameKeysSettings.PresetAll());
        private void PresetClear_Click(object sender, RoutedEventArgs e) => ApplyVisibleKeyPreset(new List<string>());

        // Gamepad handlers
        private async void TestGamepadBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_gamepadService.IsSimulating)
            {
                _gamepadService.StopTestSimulation();
                UpdateStatusReadouts();
                return;
            }
            TestGamepadBtn.Content = _loc["StopTest"];
            await _gamepadService.RunTestSimulationAsync();
            Dispatcher.Invoke(UpdateStatusReadouts);
        }

        private void Gamepad_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _configService.Update(c =>
            {
                c.Gamepad.Enabled = GpEnabledCheck.IsChecked == true;
                c.Gamepad.ShowOverlay = GpShowOverlayCheck.IsChecked == true;
                c.Gamepad.ShowInKeycapStream = GpShowInStreamCheck.IsChecked == true;
                c.Gamepad.UseFaceButtonColors = GpFaceColorsCheck.IsChecked == true;
                c.Gamepad.MultiControllerMode = GetComboTag(GpMultiModeCombo, "auto-active");
                c.Gamepad.ControllerIndex = int.TryParse(GetComboTag(GpSlotCombo, "0"), out int s) ? s : 0;
                c.Gamepad.Layout = GetComboTag(GpLayoutCombo, "auto");
                c.Gamepad.Theme = GetComboTag(GpThemeCombo, "dark");
                c.Gamepad.AutoHideWhenIdle = GpAutoHideCheck.IsChecked == true;
            });
        }

        private void GpResetPos_Click(object sender, RoutedEventArgs e)
        {
            _configService.Update(c =>
            {
                c.Gamepad.Alignment = "bottom-right";
                c.Gamepad.MarginX = 20;
                c.Gamepad.MarginY = 20;
                c.Gamepad.UseCustomPosition = false;
            });
            LoadFromConfig();
        }

        private void Gamepad_SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _configService == null || GpMarginXVal == null || GpIdleSecVal == null) return;
            int mx = (int)Math.Round(GpMarginXSlider.Value);
            int my = (int)Math.Round(GpMarginYSlider.Value);
            double scale = Math.Round(GpScaleSlider.Value, 2);
            double op = Math.Round(GpOpacitySlider.Value, 2);
            double dz = Math.Round(GpDeadzoneSlider.Value, 2);
            double tr = Math.Round(GpTriggerSlider.Value, 2);
            int idleSec = (int)Math.Round(GpIdleSecSlider.Value);

            GpMarginXVal.Text = $"{mx}px";
            GpMarginYVal.Text = $"{my}px";
            GpScaleVal.Text = $"{scale:F2}x";
            GpOpacityVal.Text = $"{Math.Round(op * 100)}%";
            GpDeadzoneVal.Text = $"{Math.Round(dz * 100)}%";
            GpTriggerVal.Text = $"{Math.Round(tr * 100)}%";
            GpIdleSecVal.Text = $"{idleSec}s";

            _configService.Update(c =>
            {
                c.Gamepad.MarginX = mx;
                c.Gamepad.MarginY = my;
                c.Gamepad.Scale = scale;
                c.Gamepad.Opacity = op;
                c.Gamepad.StickDeadzone = dz;
                c.Gamepad.TriggerThreshold = tr;
                c.Gamepad.IdleHideSeconds = idleSec;
            });
        }

        private void GpSwatch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string hex)
            {
                GpAccentBox.Text = hex;
                _configService.Update(c => c.Gamepad.AccentColor = hex);
                UpdateChip(GpAccentChip, hex);
            }
        }

        private void Gamepad_AccentLostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            var hex = GpAccentBox.Text.Trim();
            _configService.Update(c => c.Gamepad.AccentColor = hex);
            UpdateChip(GpAccentChip, hex);
        }

        private void StreamMonitorCombo_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || StreamMonitorCombo == null) return;
            string mode = GetComboTag(StreamMonitorCombo, "auto-virtual");
            _configService.Update(c => c.Appearance.StreamingMonitorMode = mode);
        }

        private void RefreshMonitors_Click(object sender, RoutedEventArgs e)
        {
            RefreshDisplays();
        }

        // Mascot & OBS handlers
        private void UpdateObsUrls(int port)
        {
            if (ObsUrlBongoBox == null) return;
            ObsUrlBongoBox.Text = $"http://127.0.0.1:{port}/bongo";
            ObsUrlKeysBox.Text = $"http://127.0.0.1:{port}/keys";
            ObsUrlGamepadBox.Text = $"http://127.0.0.1:{port}/gamepad";
            ObsUrlKeycapsBox.Text = $"http://127.0.0.1:{port}/keycaps";
        }

        private void Mascot_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _configService.Update(c =>
            {
                c.Mascot.Enabled = MascotEnabledCheck.IsChecked == true;
                c.Mascot.Theme = GetComboTag(MascotThemeCombo, "classic-cat");
                c.Mascot.FollowMouseOnPad = MascotFollowMouseCheck.IsChecked == true;
                c.Mascot.SwitchToGamepadPose = MascotGamepadPoseCheck.IsChecked == true;
                c.Mascot.ShowKeyBadge = MascotShowBadgeCheck.IsChecked == true;
                c.Mascot.AutoHideWhenIdle = MascotAutoHideCheck.IsChecked == true;
            });
            MascotPreview?.ApplyConfig(_configService.Current.Mascot, editMode: false);
        }

        private void Mascot_SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _configService == null || MascotScaleVal == null || MascotOpacityVal == null || MascotIdleSecVal == null) return;
            double scale = Math.Round(MascotScaleSlider.Value, 2);
            double op = Math.Round(MascotOpacitySlider.Value, 2);
            int idleSec = (int)Math.Round(MascotIdleSecSlider.Value);
            MascotScaleVal.Text = $"{scale:F2}x";
            MascotOpacityVal.Text = $"{Math.Round(op * 100)}%";
            MascotIdleSecVal.Text = $"{idleSec}s";
            _configService.Update(c =>
            {
                c.Mascot.Scale = scale;
                c.Mascot.Opacity = op;
                c.Mascot.IdleHideSeconds = idleSec;
            });
        }

        private void MascotSwatch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string hex)
            {
                MascotAccentBox.Text = hex;
                _configService.Update(c => c.Mascot.AccentColor = hex);
                UpdateChip(MascotAccentChip, hex);
                MascotPreview?.ApplyConfig(_configService.Current.Mascot, editMode: false);
            }
        }

        private void Mascot_AccentLostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            string hex = MascotAccentBox.Text.Trim();
            _configService.Update(c => c.Mascot.AccentColor = hex);
            UpdateChip(MascotAccentChip, hex);
            MascotPreview?.ApplyConfig(_configService.Current.Mascot, editMode: false);
        }

        private void MascotSimBtn_Click(object sender, RoutedEventArgs e)
        {
            _mascotSimulating = !_mascotSimulating;
            MascotSimBtn.Content = _mascotSimulating ? "停止模拟" : "模拟敲击";
            if (!_mascotSimulating && MascotPreview != null)
            {
                MascotPreview.UpdateInputState(Array.Empty<string>(), Array.Empty<MouseButtonKind>(), 0, 0.5, 0.5, ActiveInputMode.Keyboard, null, Environment.TickCount64);
            }
        }

        private void MascotPickSpriteDir_Click(object sender, RoutedEventArgs e)
        {
            using var dlg = new Forms.FolderBrowserDialog
            {
                Description = "选择包含 idle.png / left.png / right.png / mouse.png 的立绘文件夹"
            };
            if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
            {
                MascotSpriteDirBox.Text = dlg.SelectedPath;
                _configService.Update(c => c.Mascot.CustomSpriteDir = dlg.SelectedPath);
                MascotPreview?.ApplyConfig(_configService.Current.Mascot, editMode: false);
            }
        }

        private void MascotClearSpriteDir_Click(object sender, RoutedEventArgs e)
        {
            MascotSpriteDirBox.Text = string.Empty;
            _configService.Update(c => c.Mascot.CustomSpriteDir = string.Empty);
            MascotPreview?.ApplyConfig(_configService.Current.Mascot, editMode: false);
        }

        private void MascotResetPos_Click(object sender, RoutedEventArgs e)
        {
            _configService.Update(c =>
            {
                c.Mascot.UseCustomPosition = false;
                c.Mascot.Alignment = "bottom-left";
                c.Mascot.MarginX = 20;
                c.Mascot.MarginY = 20;
            });
        }

        private void Obs_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _configService.Update(c =>
            {
                c.Obs.Enabled = ObsEnabledCheck.IsChecked == true;
                c.Obs.HideDesktopWhenObsConnected = ObsHideDesktopCheck.IsChecked == true;
            });
            UpdateStatusReadouts();
        }

        private void ObsApplyPort_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(ObsPortBox.Text.Trim(), out int port) || port < 1024 || port > 65535)
            {
                MessageBox.Show("请输入有效的端口号（1024–65535）。", "端口无效", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _configService.Update(c => c.Obs.Port = port);
            UpdateObsUrls(port);
            UpdateStatusReadouts();
        }

        private void ObsOpenDashboard_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                int port = _configService.Current.Obs.Port;
                if (!_configService.Current.Obs.Enabled)
                {
                    ObsEnabledCheck.IsChecked = true;
                    _configService.Update(c => c.Obs.Enabled = true);
                    UpdateStatusReadouts();
                }
                Process.Start(new ProcessStartInfo { FileName = $"http://127.0.0.1:{port}/", UseShellExecute = true });
            }
            catch { }
        }

        private async void ObsCopyUrl_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string route) return;
            string url = $"http://127.0.0.1:{_configService.Current.Obs.Port}/{route}";
            Clipboard.SetText(url);
            btn.Content = "已复制 ✓";
            await Task.Delay(1200);
            btn.Content = "复制";
        }

        // Telemetry handlers
        private void Telemetry_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _configService.Update(c =>
            {
                c.Telemetry.Enabled = TelEnabledCheck.IsChecked == true;
                c.Telemetry.RecordKeyboard = TelRecordKbCheck.IsChecked == true;
                c.Telemetry.RecordMouse = TelRecordMsCheck.IsChecked == true;
                c.Telemetry.RecordGamepad = TelRecordGpCheck.IsChecked == true;
            });
        }

        private void Telemetry_SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _configService == null || TelRetentionVal == null || TelMaxRecordsVal == null || TelMaxMbVal == null) return;
            int days = (int)Math.Round(TelRetentionSlider.Value);
            int maxRec = (int)Math.Round(TelMaxRecordsSlider.Value);
            int maxMb = (int)Math.Round(TelMaxMbSlider.Value);
            TelRetentionVal.Text = $"{days}天";
            TelMaxRecordsVal.Text = maxRec.ToString();
            TelMaxMbVal.Text = $"{maxMb} MB";
            _configService.Update(c =>
            {
                c.Telemetry.RetentionDays = days;
                c.Telemetry.MaxRecords = maxRec;
                c.Telemetry.MaxFileSizeMb = maxMb;
            });
        }

        private void TelFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            RefreshTelemetryTableOnly();
        }

        private void TelKeyFilter_Changed(object sender, TextChangedEventArgs e)
        {
            if (_loading) return;
            RefreshTelemetryTableOnly();
        }

        private void TelRefresh_Click(object sender, RoutedEventArgs e)
        {
            _telemetryService.Flush();
            RefreshTelemetryView();
        }

        private void TelPrune_Click(object sender, RoutedEventArgs e)
        {
            int removed = _telemetryService.PruneNow();
            RefreshTelemetryView();
            MessageBox.Show($"清理完成，已移除 {removed} 条过期或超限记录。", "数据清理", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void TelExportCsv_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Filter = "CSV 文件 (*.csv)|*.csv",
                FileName = $"keyviz-telemetry-{DateTime.Now:yyyyMMdd-HHmmss}.csv"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    _telemetryService.Flush();
                    string appFilter = GetComboTag(TelAppFilterCombo, "__ALL__");
                    _telemetryService.ExportCsv(dlg.FileName, appFilter, TelKeyFilterBox.Text);
                    MessageBox.Show($"已导出到：{dlg.FileName}", "导出成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void TelOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dir = System.IO.Path.GetDirectoryName(_telemetryService.DatabasePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{dir}\"", UseShellExecute = true });
                }
            }
            catch { }
        }

        private void TelClear_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("确定要清空所有本地按键测量记录吗？此操作不可恢复。", "清空确认", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                _telemetryService.ClearAll();
                RefreshTelemetryView();
            }
        }

        private void RefreshTelemetryView()
        {
            if (TelAppFilterCombo == null) return;
            bool prevLoading = _loading;
            _loading = true;

            string prevApp = GetComboTag(TelAppFilterCombo, "__ALL__");
            TelAppFilterCombo.Items.Clear();
            TelAppFilterCombo.Items.Add(new ComboBoxItem { Content = "全部应用", Tag = "__ALL__" });
            foreach (var app in _telemetryService.GetRecordedApps())
            {
                TelAppFilterCombo.Items.Add(new ComboBoxItem { Content = app, Tag = app });
            }
            SelectComboTag(TelAppFilterCombo, prevApp);

            _loading = prevLoading;
            RefreshTelemetryTableOnly();
        }

        private void RefreshTelemetryTableOnly()
        {
            if (TelListView == null || TelStatCount == null) return;
            string appFilter = GetComboTag(TelAppFilterCombo, "__ALL__");
            var (summary, recent) = _telemetryService.Query(appFilter, TelKeyFilterBox?.Text, 300);

            TelStatCount.Text = summary.Count.ToString();
            TelStatAvgHold.Text = $"{summary.AvgHoldMs:0.0} ms";
            TelStatAvgInterval.Text = $"{summary.AvgIntervalMs:0.0} ms";
            TelStatP95Interval.Text = $"{summary.P95IntervalMs:0.0} ms";

            double sizeKb = summary.FileBytes / 1024.0;
            TelStorageInfoText.Text = $"已存储 {summary.TotalStoredCount} 条记录 · {sizeKb:0.1} KB · {_telemetryService.DatabasePath}";

            TelListView.ItemsSource = recent.Select(r => new TelemetryRowView(
                r.TimestampUtc.ToLocalTime().ToString("HH:mm:ss.fff"),
                r.AppName,
                r.Device,
                r.KeyName,
                r.HoldMs.ToString("0.0"),
                r.IntervalAnyMs.HasValue ? r.IntervalAnyMs.Value.ToString("0.0") : "-",
                r.IntervalSameKeyMs.HasValue ? r.IntervalSameKeyMs.Value.ToString("0.0") : "-")).ToList();
        }
    }
}
