using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Keyviz.Controls
{
    public sealed class EffectPicker : WrapPanel
    {
        private static readonly (string Id, string Label, bool StreamOnly)[] Options =
        {
            ("rainbow-rim", "彩虹流光框", false),
            ("orbit", "双星追光", false),
            ("aurora", "极光晕染", false),
            ("stars", "星芒散落", false),
            ("ripple", "渐隐波纹", false),
            ("prism-glow", "棱镜色散光晕", false),
            ("neon-scan", "赛博激光扫描", false),
            ("droplet", "水滴粘连张力", true),
            ("jelly", "果冻 Q 弹", true),
            ("liquid-splash", "液态飞溅涟漪", true),
            ("glitch", "故障切片", true),
            ("double-ripple", "棱镜双波纹", true),
            ("shimmer", "折光扫掠", true),
            ("pulse", "弹性回弹", true),
            ("impact", "光核冲击", true),
            ("sparks", "粒子迸发", true)
        };

        private readonly Dictionary<string, CheckBox> _choices = new();
        public event EventHandler? Changed;
        public string Value { get; private set; } = "none";

        public EffectPicker()
        {
            foreach (var (id, label, streamOnly) in Options)
            {
                var check = new CheckBox
                {
                    Content = label, Width = 144, Margin = new Thickness(0, 4, 20, 4),
                    Visibility = streamOnly ? Visibility.Collapsed : Visibility.Visible
                };
                check.Click += (_, _) =>
                {
                    var selected = _choices.Where(pair => pair.Key != id && pair.Value.IsChecked == true)
                                           .Select(pair => pair.Key).ToList();
                    if (check.IsChecked == true) selected.Add(id);
                    SetSelection(string.Join(",", selected));
                    Changed?.Invoke(this, EventArgs.Empty);
                };
                _choices.Add(id, check);
                Children.Add(check);
            }
        }

        public bool StreamOptions
        {
            get => _choices["impact"].Visibility == Visibility.Visible;
            set
            {
                foreach (var option in Options.Where(o => o.StreamOnly))
                    _choices[option.Id].Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public void SetSelection(string? value)
        {
            var enabled = Normalize(value).Split(',');
            foreach (var pair in _choices)
                pair.Value.IsChecked = pair.Value.Visibility == Visibility.Visible && enabled.Contains(pair.Key);
            Value = Normalize(string.Join(",", _choices.Where(p => p.Value.IsChecked == true).Select(p => p.Key)));
        }

        public static string Normalize(string? value)
        {
            var enabled = new HashSet<string>();
            foreach (var id in (value ?? "").ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries))
            {
                if (!Options.Any(o => o.Id == id)) continue;
                // Impact owns both the expanding wave and the spring transform; jelly and pulse share PulseScale.
                if (id == "impact") enabled.ExceptWith(new[] { "ripple", "double-ripple", "pulse", "jelly" });
                if (id == "jelly") enabled.ExceptWith(new[] { "pulse", "impact" });
                if (id == "pulse") enabled.ExceptWith(new[] { "jelly", "impact" });
                if (id is "ripple" or "double-ripple")
                {
                    enabled.Remove("impact");
                    enabled.Remove(id == "ripple" ? "double-ripple" : "ripple");
                }
                enabled.Add(id);
            }
            return enabled.Count == 0 ? "none" : string.Join(",", Options.Where(o => enabled.Contains(o.Id)).Select(o => o.Id));
        }
    }
}
