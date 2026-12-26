using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Keyviz.Helpers
{
    public sealed record KeycapCssPreset(string Id, string Name, string Css);

    public sealed class KeycapCssProperties
    {
        public Brush? Background { get; set; }
        public Color? TextColor { get; set; }
        public Brush? BorderBrush { get; set; }
        public double? BorderWidth { get; set; }
        public CornerRadius? BorderRadius { get; set; }
        public Thickness? Padding { get; set; }
        public double? FontSize { get; set; }
        public FontWeight? FontWeight { get; set; }
        public FontFamily? FontFamily { get; set; }
        public double? Opacity { get; set; }
        public Transform? Transform { get; set; }
        public Color? ShadowColor { get; set; }
        public double ShadowBlur { get; set; }
        public bool ShadowInset { get; set; }
        public int? BackdropBlur { get; set; }
        public double? BackdropSaturate { get; set; }
        public double? Refraction { get; set; }
        public double? Dispersion { get; set; }
        public string? AnimationEffect { get; set; }
        public int? AnimationDurationMs { get; set; }

        public void MergeFrom(KeycapCssProperties other)
        {
            if (other.Background != null) Background = other.Background;
            if (other.TextColor.HasValue) TextColor = other.TextColor;
            if (other.BorderBrush != null) BorderBrush = other.BorderBrush;
            if (other.BorderWidth.HasValue) BorderWidth = other.BorderWidth;
            if (other.BorderRadius.HasValue) BorderRadius = other.BorderRadius;
            if (other.Padding.HasValue) Padding = other.Padding;
            if (other.FontSize.HasValue) FontSize = other.FontSize;
            if (other.FontWeight.HasValue) FontWeight = other.FontWeight;
            if (other.FontFamily != null) FontFamily = other.FontFamily;
            if (other.Opacity.HasValue) Opacity = other.Opacity;
            if (other.Transform != null) Transform = other.Transform;
            if (other.ShadowColor.HasValue)
            {
                ShadowColor = other.ShadowColor;
                ShadowBlur = other.ShadowBlur;
                ShadowInset = other.ShadowInset;
            }
            if (other.BackdropBlur.HasValue) BackdropBlur = other.BackdropBlur;
            if (other.BackdropSaturate.HasValue) BackdropSaturate = other.BackdropSaturate;
            if (other.Refraction.HasValue) Refraction = other.Refraction;
            if (other.Dispersion.HasValue) Dispersion = other.Dispersion;
            if (!string.IsNullOrEmpty(other.AnimationEffect)) AnimationEffect = other.AnimationEffect;
            if (other.AnimationDurationMs.HasValue) AnimationDurationMs = other.AnimationDurationMs;
        }
    }

    public sealed class KeycapCssStyleSheet
    {
        public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);
        public KeycapCssProperties Keycap { get; } = new();
        public KeycapCssProperties KeycapActive { get; } = new();
        public KeycapCssProperties KeycapModifier { get; } = new();
        public KeycapCssProperties KeycapGamepad { get; } = new();
        public KeycapCssProperties Group { get; } = new();
        public List<string> Warnings { get; } = new();
        public int RuleCount { get; set; }

        public bool HasAnyRules => RuleCount > 0;

        public KeycapCssProperties ResolveKeycap(bool isPressed, bool isModifier, bool isGamepad)
        {
            var merged = new KeycapCssProperties();
            merged.MergeFrom(Keycap);
            if (isModifier) merged.MergeFrom(KeycapModifier);
            if (isGamepad) merged.MergeFrom(KeycapGamepad);
            if (isPressed) merged.MergeFrom(KeycapActive);
            return merged;
        }
    }

    /// <summary>
    /// Lightweight zero-dependency CSS-subset parser & style resolver for Keyviz keycaps.
    /// Supports :root variables, keycap / keycap:active / keycap.modifier / keycap.gamepad / group,
    /// gradients, borders, border-radius, padding, typography, transforms, lightweight vector box-shadow,
    /// backdrop-filter (connected to LiquidGlassRefractor), and built-in physics animations.
    /// </summary>
    public static class KeycapCssEngine
    {
        private const int MaxCssLength = 32768;
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);
        private static readonly Regex CommentRegex = new(@"/\*[\s\S]*?\*/", RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex BlockRegex = new(@"([^{}]+)\{([^{}]*)\}", RegexOptions.Multiline | RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex VarRegex = new(@"var\(\s*(--[a-zA-Z0-9_-]+)\s*(?:,\s*([^)]+))?\)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex BlurRegex = new(@"blur\(\s*([\d.]+)\s*px\s*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex SatRegex = new(@"saturate\(\s*([\d.]+)(%?)\s*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex TransformFnRegex = new(@"([a-zA-Z]+)\(([^)]*)\)", RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex RgbaRegex = new(@"^rgba?\(\s*([\d.]+)\s*,\s*([\d.]+)\s*,\s*([\d.]+)(?:\s*,\s*([\d.]+%?))?\s*\)$", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);

        private static string _cachedSource = string.Empty;
        private static KeycapCssStyleSheet _cachedSheet = new();
        private static readonly object CacheLock = new();

        public static readonly KeycapCssPreset[] Presets =
        {
            new("liquid-droplet", "液态水滴玻璃", """
                :root {
                  --accent: #7dd3fc;
                }
                keycap {
                  background: linear-gradient(135deg, rgba(225, 245, 255, 0.22), rgba(56, 189, 248, 0.14));
                  color: #f8fafc;
                  border: 1.5px solid rgba(255, 255, 255, 0.65);
                  border-radius: 16px;
                  backdrop-filter: blur(5px) saturate(1.25);
                  --refraction: 1.25;
                  --dispersion: 0.48;
                  box-shadow: 0 0 14px rgba(125, 211, 252, 0.42);
                  animation: droplet 680ms;
                }
                keycap:active {
                  transform: scale(0.96);
                  border-color: var(--accent);
                }
                group {
                  background: transparent;
                  border: none;
                }
                """),

            new("candy-jelly", "Q弹糖果果冻", """
                keycap {
                  background: linear-gradient(160deg, #ff7eb3, #ff758c 55%, #f97316);
                  color: #ffffff;
                  border: 2px solid rgba(255, 255, 255, 0.6);
                  border-radius: 999px;
                  padding: 8px 18px;
                  box-shadow: 0 0 16px rgba(255, 117, 140, 0.55);
                  animation: jelly 520ms;
                }
                keycap.modifier {
                  background: linear-gradient(160deg, #60a5fa, #a855f7);
                }
                keycap:active {
                  transform: scale(1.06, 0.90);
                }
                group {
                  background: rgba(15, 23, 42, 0.45);
                  border: 1px solid rgba(255, 255, 255, 0.22);
                  border-radius: 999px;
                }
                """),

            new("cyber-neon", "赛博霓虹故障", """
                :root {
                  --cyan: #22d3ee;
                  --pink: #f43f5e;
                }
                keycap {
                  background: linear-gradient(180deg, #0b1020, #161028);
                  color: var(--cyan);
                  border: 1.8px solid var(--cyan);
                  border-radius: 6px;
                  font-family: Consolas;
                  box-shadow: 0 0 14px rgba(34, 211, 238, 0.65);
                  animation: glitch 260ms, neon-scan 500ms;
                }
                keycap.modifier {
                  color: var(--pink);
                  border-color: var(--pink);
                  box-shadow: 0 0 14px rgba(244, 63, 94, 0.65);
                }
                keycap:active {
                  transform: translateY(2px) skewX(-3deg);
                }
                group {
                  background: rgba(6, 10, 22, 0.86);
                  border: 1px solid rgba(34, 211, 238, 0.4);
                  border-radius: 10px;
                }
                """),

            new("vision-glass", "VisionOS 悬浮胶囊", """
                keycap {
                  background: rgba(255, 255, 255, 0.14);
                  color: #ffffff;
                  border: 1.2px solid rgba(255, 255, 255, 0.55);
                  border-radius: 999px;
                  padding: 7px 16px;
                  backdrop-filter: blur(8px) saturate(1.3);
                  --refraction: 0.95;
                  --dispersion: 0.32;
                  animation: shimmer 550ms;
                }
                keycap:active {
                  background: rgba(255, 255, 255, 0.28);
                  transform: scale(0.95);
                }
                group {
                  background: transparent;
                  border: none;
                }
                """),

            new("retro-terminal", "复古荧光终端", """
                keycap {
                  background: #06140c;
                  color: #4ade80;
                  border: 1.5px solid #22c55e;
                  border-radius: 4px;
                  font-family: Consolas;
                  font-weight: bold;
                  box-shadow: 0 0 10px rgba(34, 197, 94, 0.5);
                  animation: neon-scan 480ms;
                }
                keycap:active {
                  background: #14532d;
                  color: #dcfce7;
                  transform: translateY(2px);
                }
                group {
                  background: rgba(4, 12, 8, 0.9);
                  border: 1px solid #15803d;
                  border-radius: 6px;
                }
                """)
        };

        public static KeycapCssStyleSheet GetCached(string? css)
        {
            string normalized = css ?? string.Empty;
            lock (CacheLock)
            {
                if (string.Equals(_cachedSource, normalized, StringComparison.Ordinal))
                {
                    return _cachedSheet;
                }
                _cachedSource = normalized;
                _cachedSheet = Parse(normalized);
                return _cachedSheet;
            }
        }

        public static KeycapCssStyleSheet Parse(string? css)
        {
            var sheet = new KeycapCssStyleSheet();
            if (string.IsNullOrWhiteSpace(css)) return sheet;
            if (css.Length > MaxCssLength)
            {
                sheet.Warnings.Add($"CSS 内容超出上限（最多 {MaxCssLength} 字符），已自动截断");
                css = css[..MaxCssLength];
            }

            try
            {
                // Strip /* ... */ comments
                string cleaned = CommentRegex.Replace(css, string.Empty);

                // Match selector { declarations }
                var matches = BlockRegex.Matches(cleaned);

                // First pass: collect :root variables so var(--x) works anywhere
                foreach (Match m in matches)
                {
                    string sel = m.Groups[1].Value.Trim();
                    if (string.Equals(sel, ":root", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var (prop, val) in ParseDeclarations(m.Groups[2].Value))
                        {
                            if (prop.StartsWith("--", StringComparison.Ordinal))
                            {
                                sheet.Variables[prop] = val;
                            }
                        }
                    }
                }

                // Second pass: parse rules
                foreach (Match m in matches)
                {
                    string rawSelector = m.Groups[1].Value.Trim();
                    string body = m.Groups[2].Value;
                    if (string.Equals(rawSelector, ":root", StringComparison.OrdinalIgnoreCase)) continue;

                    var decls = ParseDeclarations(body);
                    var targets = ResolveSelectors(rawSelector, sheet);
                    if (targets.Count == 0)
                    {
                        sheet.Warnings.Add($"未识别的选择器: {rawSelector}");
                        continue;
                    }

                    var props = new KeycapCssProperties();
                    foreach (var (rawProp, rawVal) in decls)
                    {
                        string val = SubstituteVariables(rawVal, sheet.Variables);
                        ApplyProperty(props, rawProp, val, sheet.Warnings);
                    }

                    foreach (var target in targets)
                    {
                        target.MergeFrom(props);
                    }
                    sheet.RuleCount++;
                }

                if (sheet.RuleCount == 0 && !string.IsNullOrWhiteSpace(cleaned) && sheet.Warnings.Count == 0)
                {
                    sheet.Warnings.Add("未找到有效的 CSS 规则块，示例: keycap { border-radius: 16px; }");
                }
            }
            catch (RegexMatchTimeoutException)
            {
                sheet.Warnings.Add("CSS 规则过于复杂，解析超时");
            }

            return sheet;
        }

        private static List<(string Prop, string Val)> ParseDeclarations(string body)
        {
            var list = new List<(string, string)>();
            foreach (var part in body.Split(';'))
            {
                string trimmed = part.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;
                int colon = trimmed.IndexOf(':');
                if (colon <= 0 || colon >= trimmed.Length - 1) continue;
                string prop = trimmed[..colon].Trim().ToLowerInvariant();
                string val = trimmed[(colon + 1)..].Trim();
                if (!string.IsNullOrEmpty(prop) && !string.IsNullOrEmpty(val))
                {
                    list.Add((prop, val));
                }
            }
            return list;
        }

        private static string SubstituteVariables(string val, Dictionary<string, string> vars)
        {
            if (!val.Contains("var(", StringComparison.OrdinalIgnoreCase)) return val;
            return VarRegex.Replace(val, m =>
            {
                string name = m.Groups[1].Value;
                if (vars.TryGetValue(name, out var resolved)) return resolved;
                return m.Groups[2].Success ? m.Groups[2].Value.Trim() : m.Value;
            });
        }

        private static List<KeycapCssProperties> ResolveSelectors(string selectorList, KeycapCssStyleSheet sheet)
        {
            var result = new List<KeycapCssProperties>();
            foreach (var raw in selectorList.Split(','))
            {
                string s = raw.Trim().ToLowerInvariant();
                switch (s)
                {
                    case "keycap":
                    case ".keycap":
                    case "*":
                        result.Add(sheet.Keycap);
                        break;
                    case "keycap:active":
                    case ".keycap:active":
                    case ":active":
                        result.Add(sheet.KeycapActive);
                        break;
                    case "keycap.modifier":
                    case ".modifier":
                    case "modifier":
                        result.Add(sheet.KeycapModifier);
                        break;
                    case "keycap.gamepad":
                    case ".gamepad":
                    case "gamepad":
                        result.Add(sheet.KeycapGamepad);
                        break;
                    case "group":
                    case ".group":
                    case "container":
                        result.Add(sheet.Group);
                        break;
                }
            }
            return result;
        }

        private static void ApplyProperty(KeycapCssProperties p, string prop, string val, List<string> warnings)
        {
            switch (prop)
            {
                case "background":
                case "background-color":
                    if (TryParseBrush(val, out var bg)) p.Background = bg;
                    else warnings.Add($"无效背景值: {val}");
                    break;

                case "color":
                    if (TryParseCssColor(val, out var tc)) p.TextColor = tc;
                    else warnings.Add($"无效文字颜色: {val}");
                    break;

                case "border":
                    if (string.Equals(val, "none", StringComparison.OrdinalIgnoreCase) || val == "0")
                    {
                        p.BorderWidth = 0;
                        p.BorderBrush = Brushes.Transparent;
                    }
                    else
                    {
                        ParseBorderShorthand(val, p, warnings);
                    }
                    break;

                case "border-width":
                    if (TryParsePx(val, out var bw)) p.BorderWidth = Math.Clamp(bw, 0, 14);
                    else warnings.Add($"无效边框宽度: {val}");
                    break;

                case "border-color":
                    if (TryParseBrush(val, out var bb)) p.BorderBrush = bb;
                    else warnings.Add($"无效边框颜色: {val}");
                    break;

                case "border-radius":
                    if (TryParseCornerRadius(val, out var cr)) p.BorderRadius = cr;
                    else warnings.Add($"无效圆角: {val}");
                    break;

                case "padding":
                    if (TryParseThickness(val, out var pad)) p.Padding = pad;
                    else warnings.Add($"无效内边距: {val}");
                    break;

                case "font-size":
                    if (TryParsePx(val, out var fs)) p.FontSize = Math.Clamp(fs, 10, 96);
                    else warnings.Add($"无效字体大小: {val}");
                    break;

                case "font-weight":
                    p.FontWeight = val.ToLowerInvariant() switch
                    {
                        "thin" or "100" or "200" => FontWeights.Thin,
                        "light" or "300" => FontWeights.Light,
                        "normal" or "400" => FontWeights.Normal,
                        "medium" or "500" => FontWeights.Medium,
                        "semibold" or "600" => FontWeights.SemiBold,
                        "bold" or "700" => FontWeights.Bold,
                        "extrabold" or "800" or "900" => FontWeights.ExtraBold,
                        _ => FontWeights.SemiBold
                    };
                    break;

                case "font-family":
                {
                    string cleaned = val.Replace("\"", string.Empty).Replace("'", string.Empty).Trim();
                    if (!string.IsNullOrEmpty(cleaned))
                    {
                        try { p.FontFamily = new FontFamily(cleaned); } catch { }
                    }
                    break;
                }

                case "opacity":
                    if (TryParseNum(val, out var op))
                        p.Opacity = Math.Clamp(op, 0.05, 1.0);
                    else warnings.Add($"无效透明度: {val}");
                    break;

                case "transform":
                    if (TryParseTransform(val, out var tf)) p.Transform = tf;
                    else warnings.Add($"无效变换: {val}");
                    break;

                case "box-shadow":
                    ParseBoxShadow(val, p);
                    break;

                case "backdrop-filter":
                    ParseBackdropFilter(val, p);
                    break;

                case "--refraction":
                    if (TryParseNum(val, out var refr))
                        p.Refraction = Math.Clamp(refr, 0.0, 2.5);
                    break;

                case "--dispersion":
                    if (TryParseNum(val, out var disp))
                        p.Dispersion = Math.Clamp(disp, 0.0, 1.2);
                    break;

                case "animation":
                    ParseAnimation(val, p);
                    break;

                default:
                    if (!prop.StartsWith("--", StringComparison.Ordinal))
                    {
                        warnings.Add($"暂不支持属性: {prop}");
                    }
                    break;
            }
        }

        private static void ParseBorderShorthand(string val, KeycapCssProperties p, List<string> warnings)
        {
            // e.g., "2px solid rgba(255,255,255,0.6)"
            var tokens = SplitTopLevelSpaces(val);
            bool foundAny = false;
            foreach (var tok in tokens)
            {
                if (string.Equals(tok, "solid", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tok, "dashed", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (TryParsePx(tok, out var px))
                {
                    p.BorderWidth = Math.Clamp(px, 0, 14);
                    foundAny = true;
                }
                else if (TryParseBrush(tok, out var br))
                {
                    p.BorderBrush = br;
                    foundAny = true;
                }
            }
            if (!foundAny) warnings.Add($"无效边框简写: {val}");
        }

        private static void ParseBoxShadow(string val, KeycapCssProperties p)
        {
            if (string.Equals(val, "none", StringComparison.OrdinalIgnoreCase))
            {
                p.ShadowColor = Colors.Transparent;
                p.ShadowBlur = 0;
                return;
            }
            var tokens = SplitTopLevelSpaces(val);
            bool inset = false;
            double blur = 10;
            Color? col = null;
            var pxVals = new List<double>();
            foreach (var tok in tokens)
            {
                if (string.Equals(tok, "inset", StringComparison.OrdinalIgnoreCase)) inset = true;
                else if (TryParsePx(tok, out var px)) pxVals.Add(px);
                else if (TryParseCssColor(tok, out var c)) col = c;
            }
            if (pxVals.Count >= 3) blur = Math.Clamp(pxVals[2], 0, 32);
            else if (pxVals.Count == 1) blur = Math.Clamp(pxVals[0], 0, 32);
            if (col.HasValue)
            {
                p.ShadowColor = col.Value;
                p.ShadowBlur = blur;
                p.ShadowInset = inset;
            }
        }

        private static void ParseBackdropFilter(string val, KeycapCssProperties p)
        {
            if (string.Equals(val, "none", StringComparison.OrdinalIgnoreCase))
            {
                p.BackdropBlur = 0;
                return;
            }
            var blurMatch = BlurRegex.Match(val);
            if (blurMatch.Success && TryParseNum(blurMatch.Groups[1].Value, out var b))
            {
                p.BackdropBlur = Math.Clamp((int)Math.Round(b), 0, 16);
            }
            var satMatch = SatRegex.Match(val);
            if (satMatch.Success && TryParseNum(satMatch.Groups[1].Value, out var s))
            {
                if (satMatch.Groups[2].Value == "%") s /= 100.0;
                p.BackdropSaturate = Math.Clamp(s, 0.5, 2.2);
            }
        }

        private static void ParseAnimation(string val, KeycapCssProperties p)
        {
            var effects = new List<string>();
            int? durMs = null;
            foreach (var segment in val.Split(','))
            {
                foreach (var tok in segment.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    string lower = tok.ToLowerInvariant();
                    if (lower.EndsWith("ms", StringComparison.Ordinal) &&
                        double.TryParse(lower[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var ms))
                    {
                        durMs = Math.Clamp((int)Math.Round(ms), 80, 1500);
                    }
                    else if (lower.EndsWith("s", StringComparison.Ordinal) &&
                             double.TryParse(lower[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var sec))
                    {
                        durMs = Math.Clamp((int)Math.Round(sec * 1000), 80, 1500);
                    }
                    else if (lower is "droplet" or "jelly" or "liquid-splash" or "glitch" or "neon-scan" or "prism-glow"
                             or "shimmer" or "ripple" or "double-ripple" or "pulse" or "impact" or "sparks"
                             or "rainbow-rim" or "orbit" or "aurora" or "stars")
                    {
                        effects.Add(lower);
                    }
                }
            }
            if (effects.Count > 0) p.AnimationEffect = string.Join(",", effects.Distinct());
            if (durMs.HasValue) p.AnimationDurationMs = durMs.Value;
        }

        private static bool TryParseTransform(string val, out Transform? transform)
        {
            transform = null;
            if (string.Equals(val, "none", StringComparison.OrdinalIgnoreCase))
            {
                transform = Transform.Identity;
                return true;
            }

            var group = new TransformGroup();
            foreach (Match m in TransformFnRegex.Matches(val))
            {
                string name = m.Groups[1].Value.ToLowerInvariant();
                var args = m.Groups[2].Value.Split(',', StringSplitOptions.TrimEntries);
                switch (name)
                {
                    case "scale":
                        if (args.Length >= 1 && TryParseNum(args[0], out var sx))
                        {
                            double sy = args.Length >= 2 && TryParseNum(args[1], out var s2) ? s2 : sx;
                            group.Children.Add(new ScaleTransform(Math.Clamp(sx, 0.3, 2.5), Math.Clamp(sy, 0.3, 2.5)));
                        }
                        break;
                    case "scalex":
                        if (args.Length >= 1 && TryParseNum(args[0], out var scx))
                            group.Children.Add(new ScaleTransform(Math.Clamp(scx, 0.3, 2.5), 1.0));
                        break;
                    case "scaley":
                        if (args.Length >= 1 && TryParseNum(args[0], out var scy))
                            group.Children.Add(new ScaleTransform(1.0, Math.Clamp(scy, 0.3, 2.5)));
                        break;
                    case "translate":
                        if (args.Length >= 1 && TryParsePx(args[0], out var tx))
                        {
                            double ty = args.Length >= 2 && TryParsePx(args[1], out var t2) ? t2 : 0;
                            group.Children.Add(new TranslateTransform(Math.Clamp(tx, -40, 40), Math.Clamp(ty, -40, 40)));
                        }
                        break;
                    case "translatex":
                        if (args.Length >= 1 && TryParsePx(args[0], out var trx))
                            group.Children.Add(new TranslateTransform(Math.Clamp(trx, -40, 40), 0));
                        break;
                    case "translatey":
                        if (args.Length >= 1 && TryParsePx(args[0], out var trY))
                            group.Children.Add(new TranslateTransform(0, Math.Clamp(trY, -40, 40)));
                        break;
                    case "rotate":
                        if (args.Length >= 1 && TryParseDeg(args[0], out var deg))
                            group.Children.Add(new RotateTransform(Math.Clamp(deg, -45, 45)));
                        break;
                    case "skewx":
                        if (args.Length >= 1 && TryParseDeg(args[0], out var skx))
                            group.Children.Add(new SkewTransform(Math.Clamp(skx, -30, 30), 0));
                        break;
                    case "skewy":
                        if (args.Length >= 1 && TryParseDeg(args[0], out var sky))
                            group.Children.Add(new SkewTransform(0, Math.Clamp(sky, -30, 30)));
                        break;
                }
            }

            if (group.Children.Count == 0) return false;
            group.Freeze();
            transform = group;
            return true;
        }

        public static bool TryParseBrush(string val, out Brush? brush)
        {
            brush = null;
            val = val.Trim();
            if (string.Equals(val, "transparent", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "none", StringComparison.OrdinalIgnoreCase))
            {
                brush = Brushes.Transparent;
                return true;
            }
            if (val.StartsWith("linear-gradient(", StringComparison.OrdinalIgnoreCase) && val.EndsWith(')'))
            {
                return TryParseLinearGradient(val[16..^1], out brush);
            }
            if (val.StartsWith("radial-gradient(", StringComparison.OrdinalIgnoreCase) && val.EndsWith(')'))
            {
                return TryParseRadialGradient(val[16..^1], out brush);
            }
            if (TryParseCssColor(val, out var col))
            {
                brush = UiHelpers.GetFrozenBrush(col);
                return true;
            }
            return false;
        }

        private static bool TryParseLinearGradient(string inner, out Brush? brush)
        {
            brush = null;
            var parts = SplitTopLevelCommas(inner);
            if (parts.Count < 2) return false;

            double angleDeg = 180.0; // CSS default: top to bottom
            int startIdx = 0;
            string first = parts[0].Trim().ToLowerInvariant();
            if (first.EndsWith("deg", StringComparison.Ordinal) && TryParseDeg(first, out var deg))
            {
                angleDeg = deg;
                startIdx = 1;
            }
            else if (first.StartsWith("to ", StringComparison.Ordinal))
            {
                angleDeg = first switch
                {
                    "to top" => 0,
                    "to top right" or "to right top" => 45,
                    "to right" => 90,
                    "to bottom right" or "to right bottom" => 135,
                    "to bottom" => 180,
                    "to bottom left" or "to left bottom" => 225,
                    "to left" => 270,
                    "to top left" or "to left top" => 315,
                    _ => 180
                };
                startIdx = 1;
            }

            var stops = ParseGradientStops(parts.Skip(startIdx).ToList());
            if (stops.Count < 2) return false;

            // Convert CSS angle (0deg = up, 90deg = right, 180deg = down) to WPF unit square points
            double rad = (angleDeg - 90.0) * Math.PI / 180.0;
            double dx = Math.Cos(rad) * 0.5;
            double dy = Math.Sin(rad) * 0.5;
            var lgb = new LinearGradientBrush
            {
                StartPoint = new Point(0.5 - dx, 0.5 - dy),
                EndPoint = new Point(0.5 + dx, 0.5 + dy)
            };
            foreach (var (col, offset) in stops) lgb.GradientStops.Add(new GradientStop(col, offset));
            lgb.Freeze();
            brush = lgb;
            return true;
        }

        private static bool TryParseRadialGradient(string inner, out Brush? brush)
        {
            brush = null;
            var parts = SplitTopLevelCommas(inner);
            int startIdx = parts.Count > 0 && !TryParseGradientStop(parts[0], out _, out _) ? 1 : 0;
            var stops = ParseGradientStops(parts.Skip(startIdx).ToList());
            if (stops.Count < 2) return false;

            var rgb = new RadialGradientBrush();
            foreach (var (col, offset) in stops) rgb.GradientStops.Add(new GradientStop(col, offset));
            rgb.Freeze();
            brush = rgb;
            return true;
        }

        private static List<(Color Color, double Offset)> ParseGradientStops(List<string> items)
        {
            var raw = new List<(Color Color, double? Offset)>();
            foreach (var item in items)
            {
                if (TryParseGradientStop(item, out var c, out var off)) raw.Add((c, off));
            }
            var result = new List<(Color, double)>(raw.Count);
            int count = raw.Count;
            for (int i = 0; i < count; i++)
            {
                double offset = raw[i].Offset ?? (count > 1 ? i / (double)(count - 1) : 0.0);
                result.Add((raw[i].Color, Math.Clamp(offset, 0.0, 1.0)));
            }
            return result;
        }

        private static bool TryParseGradientStop(string raw, out Color color, out double? offset)
        {
            color = Colors.Transparent;
            offset = null;
            var tokens = SplitTopLevelSpaces(raw.Trim());
            if (tokens.Count == 0) return false;
            if (!TryParseCssColor(tokens[0], out color)) return false;
            if (tokens.Count >= 2 && tokens[1].EndsWith('%') &&
                double.TryParse(tokens[1][..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
            {
                offset = pct / 100.0;
            }
            return true;
        }

        public static bool TryParseCssColor(string val, out Color color)
        {
            color = Colors.Transparent;
            val = val.Trim();
            if (string.Equals(val, "transparent", StringComparison.OrdinalIgnoreCase))
            {
                color = Colors.Transparent;
                return true;
            }

            if (val.StartsWith('#'))
            {
                string h = val[1..];
                if (h.Length == 3)
                {
                    h = $"{h[0]}{h[0]}{h[1]}{h[1]}{h[2]}{h[2]}";
                }
                else if (h.Length == 4)
                {
                    // CSS #RGBA -> WPF #AARRGGBB
                    h = $"{h[3]}{h[3]}{h[0]}{h[0]}{h[1]}{h[1]}{h[2]}{h[2]}";
                }
                return ColorMath.TryParseHex("#" + h, out color);
            }

            var rgbaMatch = RgbaRegex.Match(val);
            if (rgbaMatch.Success &&
                TryParseNum(rgbaMatch.Groups[1].Value, out var rNum) &&
                TryParseNum(rgbaMatch.Groups[2].Value, out var gNum) &&
                TryParseNum(rgbaMatch.Groups[3].Value, out var bNum))
            {
                byte r = (byte)Math.Clamp(Math.Round(rNum), 0, 255);
                byte g = (byte)Math.Clamp(Math.Round(gNum), 0, 255);
                byte b = (byte)Math.Clamp(Math.Round(bNum), 0, 255);
                byte a = 255;
                if (rgbaMatch.Groups[4].Success)
                {
                    string aStr = rgbaMatch.Groups[4].Value;
                    if (aStr.EndsWith('%'))
                    {
                        if (!TryParseNum(aStr[..^1], out var aPct)) return false;
                        a = (byte)Math.Clamp(Math.Round(aPct * 2.55), 0, 255);
                    }
                    else
                    {
                        if (!TryParseNum(aStr, out var aFrac)) return false;
                        a = (byte)Math.Clamp(Math.Round(aFrac * 255.0), 0, 255);
                    }
                }
                color = Color.FromArgb(a, r, g, b);
                return true;
            }

            try
            {
                var obj = ColorConverter.ConvertFromString(val);
                if (obj is Color c)
                {
                    color = c;
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TryParsePx(string s, out double px)
        {
            s = s.Trim().ToLowerInvariant();
            if (s.EndsWith("px", StringComparison.Ordinal)) s = s[..^2];
            return TryParseNum(s, out px);
        }

        private static bool TryParseDeg(string s, out double deg)
        {
            s = s.Trim().ToLowerInvariant();
            if (s.EndsWith("deg", StringComparison.Ordinal)) s = s[..^3];
            return TryParseNum(s, out deg);
        }

        private static bool TryParseNum(string s, out double num) =>
            double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out num) && double.IsFinite(num);

        private static bool TryParseCornerRadius(string val, out CornerRadius cr)
        {
            cr = default;
            var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var nums = new List<double>();
            foreach (var p in parts)
            {
                if (!TryParsePx(p, out var v)) return false;
                nums.Add(Math.Clamp(v, 0, 64));
            }
            cr = nums.Count switch
            {
                1 => new CornerRadius(nums[0]),
                2 => new CornerRadius(nums[0], nums[1], nums[0], nums[1]),
                4 => new CornerRadius(nums[0], nums[1], nums[2], nums[3]),
                _ => default
            };
            return nums.Count is 1 or 2 or 4;
        }

        private static bool TryParseThickness(string val, out Thickness th)
        {
            th = default;
            var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var nums = new List<double>();
            foreach (var p in parts)
            {
                if (!TryParsePx(p, out var v)) return false;
                nums.Add(Math.Clamp(v, 0, 48));
            }
            th = nums.Count switch
            {
                1 => new Thickness(nums[0]),
                2 => new Thickness(nums[1], nums[0], nums[1], nums[0]),
                4 => new Thickness(nums[3], nums[0], nums[1], nums[2]),
                _ => default
            };
            return nums.Count is 1 or 2 or 4;
        }

        private static List<string> SplitTopLevelCommas(string s)
        {
            var result = new List<string>();
            int depth = 0, start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')') depth = Math.Max(0, depth - 1);
                else if (s[i] == ',' && depth == 0)
                {
                    result.Add(s[start..i].Trim());
                    start = i + 1;
                }
            }
            if (start <= s.Length) result.Add(s[start..].Trim());
            return result;
        }

        private static List<string> SplitTopLevelSpaces(string s)
        {
            var result = new List<string>();
            int depth = 0, start = -1;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '(') { if (start < 0) start = i; depth++; }
                else if (c == ')') depth = Math.Max(0, depth - 1);
                else if (char.IsWhiteSpace(c) && depth == 0)
                {
                    if (start >= 0) { result.Add(s[start..i]); start = -1; }
                }
                else if (start < 0) start = i;
            }
            if (start >= 0) result.Add(s[start..]);
            return result;
        }
    }
}
