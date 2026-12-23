using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Keyviz.Models;

namespace Keyviz.Services
{
    public sealed class ConfigService
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private string _configPath;

        public AppConfig Current { get; private set; } = new AppConfig();
        public string ConfigPath => _configPath;

        public event Action<AppConfig>? ConfigChanged;

        public ConfigService(string? customConfigPath = null)
        {
            if (!string.IsNullOrWhiteSpace(customConfigPath))
            {
                _configPath = customConfigPath;
            }
            else
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                _configPath = Path.Combine(appData, "Keyviz", "config.json");
            }
        }

        public static string Serialize(AppConfig config) => JsonSerializer.Serialize(config, JsonOptions);

        public static AppConfig? Deserialize(string json) => JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);

        public void Load()
        {
            try
            {
                string portablePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
                if (!File.Exists(_configPath) && File.Exists(portablePath))
                {
                    _configPath = portablePath;
                }

                if (!File.Exists(_configPath))
                {
                    Current = new AppConfig();
                    Save();
                    DiagLog.Write($"Config active at {_configPath}");
                    return;
                }

                var json = File.ReadAllText(_configPath);
                var loaded = Deserialize(json);
                Current = loaded ?? new AppConfig();
                bool migrated = MigrateIfNeeded(Current);
                Normalize(Current);
                if (migrated)
                {
                    Save();
                }
                DiagLog.Write($"Config loaded from {_configPath} (v{Current.ConfigVersion})");
            }
            catch (Exception ex)
            {
                DiagLog.Write($"Config load failed ({_configPath}): {ex.Message}");
                Current = new AppConfig();
            }
        }

        public static bool MigrateIfNeeded(AppConfig cfg)
        {
            bool migrated = false;
            cfg.General ??= new GeneralSettings();
            cfg.Mouse ??= new MouseSettings();
            cfg.GameKeys ??= new GameKeysSettings();

            if (cfg.ConfigVersion < 2)
            {
                cfg.General.AutoSwitchInputMode = true;
                cfg.General.SoftwareRendering = true;
                if (!cfg.GameKeys.UseCustomPosition && cfg.GameKeys.MarginX == 305)
                {
                    cfg.GameKeys.MarginX = 20;
                }
                cfg.ConfigVersion = 2;
                migrated = true;
            }

            if (cfg.ConfigVersion < 3)
            {
                // Restore original Keyviz desktop visualizations while keeping software rendering & filter="modifiers"
                cfg.General.ShowKeycapStream = true;
                cfg.Mouse.ShowIndicator = true;
                cfg.ConfigVersion = 3;
                migrated = true;
            }

            if (cfg.ConfigVersion < 4)
            {
                cfg.Appearance ??= new AppearanceSettings();
                if (!cfg.Appearance.UseCustomPosition && cfg.Appearance.MarginX == 80 && cfg.Appearance.MarginY == 80)
                {
                    cfg.Appearance.MarginX = 24;
                    cfg.Appearance.MarginY = 24;
                }
                cfg.ConfigVersion = 4;
                migrated = true;
            }

            return migrated;
        }

        public void Save()
        {
            string[] candidates =
            {
                _configPath,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Keyviz", "config.json")
            };

            string? lastError = null;
            foreach (var path in candidates)
            {
                try
                {
                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(path, Serialize(Current));
                    if (!string.Equals(_configPath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        _configPath = path;
                        DiagLog.Write($"Config switched to writable path: {path}");
                    }
                    return;
                }
                catch (Exception ex)
                {
                    lastError = $"{path}: {ex.Message}";
                }
            }

            if (lastError != null)
            {
                DiagLog.Write($"Config save failed on all candidates. Last error: {lastError}");
            }
        }

        public void Update(Action<AppConfig> mutator, bool saveImmediately = true)
        {
            mutator(Current);
            Normalize(Current);
            if (saveImmediately)
            {
                Save();
            }
            ConfigChanged?.Invoke(Current);
        }

        public void Import(string filePath)
        {
            var json = File.ReadAllText(filePath);
            var loaded = Deserialize(json) ?? throw new InvalidDataException("Invalid configuration file.");
            Normalize(loaded);
            Current = loaded;
            Save();
            ConfigChanged?.Invoke(Current);
        }

        public void Export(string filePath)
        {
            File.WriteAllText(filePath, Serialize(Current));
        }

        private static void Normalize(AppConfig cfg)
        {
            cfg.General ??= new GeneralSettings();
            cfg.Appearance ??= new AppearanceSettings();
            cfg.Keycap ??= new KeycapSettings();
            cfg.Mouse ??= new MouseSettings();
            cfg.GameKeys ??= new GameKeysSettings();
            cfg.Gamepad ??= new GamepadSettings();
            cfg.Telemetry ??= new TelemetrySettings();
            cfg.Obs ??= new ObsSettings();
            cfg.Mascot ??= new MascotSettings();

            cfg.General.MaxHistory = Math.Clamp(cfg.General.MaxHistory, 1, 20);
            cfg.General.LingerDurationMs = Math.Clamp(cfg.General.LingerDurationMs, 300, 30000);
            cfg.General.DragThreshold = Math.Clamp(cfg.General.DragThreshold, 10, 500);
            cfg.General.AllowedKeys = KeyboardLayout.NormalizeKeyList(cfg.General.AllowedKeys ?? new());
            cfg.General.GameProcessWhitelist ??= string.Empty;
            cfg.General.ToggleShortcut ??= new System.Collections.Generic.List<string> { "ShiftLeft", "F10" };
            cfg.General.EditPositionShortcut ??= new System.Collections.Generic.List<string> { "ShiftLeft", "F9" };

            cfg.Appearance.AnimationDurationMs = Math.Clamp(cfg.Appearance.AnimationDurationMs, 50, 1000);
            if (string.IsNullOrWhiteSpace(cfg.Appearance.StreamingMonitorMode))
            {
                cfg.Appearance.StreamingMonitorMode = "auto-virtual";
            }
            cfg.Keycap.FontSize = Math.Clamp(cfg.Keycap.FontSize, 12, 96);
            cfg.Keycap.BorderWidth = Math.Clamp(cfg.Keycap.BorderWidth, 0, 12);
            cfg.Keycap.BorderRadius = Math.Clamp(cfg.Keycap.BorderRadius, 0, 48);
            if (string.IsNullOrWhiteSpace(cfg.Keycap.TextAlignment))
            {
                cfg.Keycap.TextAlignment = "center";
            }
            if (string.IsNullOrWhiteSpace(cfg.Keycap.IconAlignment))
            {
                cfg.Keycap.IconAlignment = "flex-end";
            }
            if (string.IsNullOrWhiteSpace(cfg.Keycap.ModifierSecondaryColor))
            {
                cfg.Keycap.ModifierSecondaryColor = "#2563EB";
            }
            if (string.IsNullOrWhiteSpace(cfg.Keycap.ModifierBorderColor))
            {
                cfg.Keycap.ModifierBorderColor = "#1D4ED8";
            }

            cfg.Mouse.ClickSize = Math.Clamp(cfg.Mouse.ClickSize, 30, 300);
            cfg.Mouse.IndicatorSize = Math.Clamp(cfg.Mouse.IndicatorSize, 20, 120);

            cfg.GameKeys.Scale = Math.Clamp(cfg.GameKeys.Scale, 0.5, 2.0);
            cfg.GameKeys.Opacity = Math.Clamp(cfg.GameKeys.Opacity, 0.2, 1.0);
            cfg.GameKeys.IdleHideSeconds = Math.Clamp(cfg.GameKeys.IdleHideSeconds, 1, 60);
            cfg.GameKeys.VisibleKeys = KeyboardLayout.NormalizeKeyList(cfg.GameKeys.VisibleKeys);

            cfg.Gamepad.Scale = Math.Clamp(cfg.Gamepad.Scale, 0.5, 2.0);
            cfg.Gamepad.Opacity = Math.Clamp(cfg.Gamepad.Opacity, 0.2, 1.0);
            cfg.Gamepad.StickDeadzone = Math.Clamp(cfg.Gamepad.StickDeadzone, 0.05, 0.45);
            cfg.Gamepad.TriggerThreshold = Math.Clamp(cfg.Gamepad.TriggerThreshold, 0.05, 0.90);
            cfg.Gamepad.IdleHideSeconds = Math.Clamp(cfg.Gamepad.IdleHideSeconds, 1, 60);
            cfg.Gamepad.ControllerIndex = Math.Clamp(cfg.Gamepad.ControllerIndex, 0, 3);
            if (string.IsNullOrWhiteSpace(cfg.Gamepad.MultiControllerMode))
            {
                cfg.Gamepad.MultiControllerMode = "auto-active";
            }

            cfg.Telemetry.RetentionDays = Math.Clamp(cfg.Telemetry.RetentionDays, 1, 90);
            cfg.Telemetry.MaxRecords = Math.Clamp(cfg.Telemetry.MaxRecords, 1000, 100000);
            cfg.Telemetry.MaxFileSizeMb = Math.Clamp(cfg.Telemetry.MaxFileSizeMb, 1, 50);

            cfg.Obs.Port = Math.Clamp(cfg.Obs.Port, 1024, 65535);

            cfg.Mascot.Scale = Math.Clamp(cfg.Mascot.Scale, 0.5, 2.0);
            cfg.Mascot.Opacity = Math.Clamp(cfg.Mascot.Opacity, 0.2, 1.0);
            cfg.Mascot.IdleHideSeconds = Math.Clamp(cfg.Mascot.IdleHideSeconds, 1, 60);
            if (string.IsNullOrWhiteSpace(cfg.Mascot.Theme))
            {
                cfg.Mascot.Theme = "classic-cat";
            }
            if (string.IsNullOrWhiteSpace(cfg.Mascot.AccentColor))
            {
                cfg.Mascot.AccentColor = "#3A86FF";
            }
            cfg.Mascot.CustomSpriteDir ??= string.Empty;
        }
    }
}
