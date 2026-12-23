using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Keyviz.Models;

namespace Keyviz.Controls
{
    public partial class KeyboardPickerControl : UserControl
    {
        private const double UnitW = 28;
        private const double KeyH = 26;
        private const double Gap = 3;

        private readonly Dictionary<string, ToggleButton> _keyButtons = new Dictionary<string, ToggleButton>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _selectedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _useFilterMouseKeys;
        private bool _suppressEvents;
        private bool _isBuilt;

        public bool LazyInit { get; set; }

        private static readonly Brush KeyIdleBg = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30));
        private static readonly Brush KeyIdleBorder = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        private static readonly Brush KeyIdleFg = new SolidColorBrush(Color.FromRgb(0xB4, 0xC0, 0xD2));
        private static readonly Brush KeyActiveBg = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
        private static readonly Brush KeyActiveBorder = new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD));
        private static readonly Brush KeyActiveFg = Brushes.White;
        private static readonly Brush KeyHoverBg = new SolidColorBrush(Color.FromRgb(0x28, 0x32, 0x48));
        private static readonly Brush MouseShellBg = new SolidColorBrush(Color.FromRgb(0x15, 0x1A, 0x26));
        private static readonly Brush MouseShellBorder = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));

        public bool UseFilterMouseKeys
        {
            get => _useFilterMouseKeys;
            set
            {
                if (_useFilterMouseKeys == value) return;
                _useFilterMouseKeys = value;
                RebuildLayout();
                SyncToggleVisuals();
            }
        }

        public event Action<List<string>>? SelectionChanged;

        public KeyboardPickerControl()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                if (!_isBuilt && !LazyInit)
                {
                    RebuildLayout();
                    SyncToggleVisuals();
                }
            };
            IsVisibleChanged += (_, _) =>
            {
                if (IsVisible && !_isBuilt)
                {
                    RebuildLayout();
                    SyncToggleVisuals();
                }
            };
        }

        private void EnsureBuilt()
        {
            if (!_isBuilt)
            {
                RebuildLayout();
            }
        }

        public void SetSelectedKeys(IEnumerable<string>? keys)
        {
            _suppressEvents = true;
            _selectedKeys.Clear();
            if (keys != null)
            {
                foreach (var k in keys)
                {
                    if (!string.IsNullOrWhiteSpace(k))
                    {
                        _selectedKeys.Add(KeyboardLayout.NormalizeLegacyKeyId(k.Trim()));
                    }
                }
            }
            if (_isBuilt || IsVisible || !LazyInit)
            {
                EnsureBuilt();
                SyncToggleVisuals();
            }
            _suppressEvents = false;
        }

        public IReadOnlyList<string> GetSelectedKeys() =>
            _isBuilt ? _keyButtons.Keys.Where(id => _selectedKeys.Contains(id)).ToList() : _selectedKeys.ToList();

        private void RebuildLayout()
        {
            _isBuilt = true;
            BlocksHost.Children.Clear();
            _keyButtons.Clear();

            var mainBlock = BuildKeyBlock(KeyboardLayout.MainRows);
            var navBlock = BuildKeyBlock(KeyboardLayout.NavRows);
            navBlock.Margin = new Thickness(10, 0, 0, 0);
            var numpadBlock = BuildKeyBlock(KeyboardLayout.NumpadRows);
            numpadBlock.Margin = new Thickness(10, 0, 0, 0);
            var mouseBlock = _useFilterMouseKeys ? BuildFilterMouseBlock() : BuildGameMouseBlock();
            mouseBlock.Margin = new Thickness(12, 0, 0, 0);

            BlocksHost.Children.Add(mainBlock);
            BlocksHost.Children.Add(navBlock);
            BlocksHost.Children.Add(numpadBlock);
            BlocksHost.Children.Add(mouseBlock);
        }

        private Canvas BuildKeyBlock(KeySpec[][] rows)
        {
            double cellPitch = UnitW + Gap;
            double rowPitch = KeyH + Gap;
            var positions = KeyboardLayout.ComputeBlockPositions(rows);
            double totalW = positions.Count > 0 ? positions.Max(p => p.ColX + p.WidthUnits) * cellPitch - Gap : UnitW;
            double totalH = rows.Length * rowPitch - Gap;

            var canvas = new Canvas
            {
                Width = totalW,
                Height = totalH,
                VerticalAlignment = VerticalAlignment.Bottom
            };

            foreach (var p in positions)
            {
                double w = Math.Max(18, p.WidthUnits * cellPitch - Gap);
                double h = Math.Max(18, p.HeightUnits * rowPitch - Gap);
                var btn = CreateKeyToggle(p.Id, p.Label, w, h, new CornerRadius(5));
                Canvas.SetLeft(btn, p.ColX * cellPitch);
                Canvas.SetTop(btn, p.RowY * rowPitch);
                canvas.Children.Add(btn);
            }

            return canvas;
        }

        private FrameworkElement BuildGameMouseBlock()
        {
            // Ergonomic mouse panel with LMB / RMB / Wheel / side buttons MB5 & MB4
            var root = new Border
            {
                Background = MouseShellBg,
                BorderBrush = MouseShellBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(6, 7, 6, 7),
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = KeyH * 6 + Gap * 5
            };

            var grid = new Grid { Width = 104 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left flank side buttons (MB5 / MB4)
            var sideStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var mb5 = CreateKeyToggle("MB5", "MB5", 24, 52, new CornerRadius(6));
            mb5.Margin = new Thickness(0, 0, 0, 6);
            mb5.ToolTip = "前侧键 (MB5 / Forward)";
            var mb4 = CreateKeyToggle("MB4", "MB4", 24, 52, new CornerRadius(6));
            mb4.ToolTip = "后侧键 (MB4 / Back)";
            sideStack.Children.Add(mb5);
            sideStack.Children.Add(mb4);
            Grid.SetColumn(sideStack, 0);
            grid.Children.Add(sideStack);

            // Mouse body buttons (LMB / RMB / SCR)
            var body = new Grid();
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(66) });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var lmb = CreateKeyToggle("LMB", "LMB", double.NaN, 62, new CornerRadius(14, 4, 4, 4));
            lmb.ToolTip = "鼠标左键 (LMB)";
            Grid.SetRow(lmb, 0);
            Grid.SetColumn(lmb, 0);
            body.Children.Add(lmb);

            var rmb = CreateKeyToggle("RMB", "RMB", double.NaN, 62, new CornerRadius(4, 14, 4, 4));
            rmb.ToolTip = "鼠标右键 (RMB)";
            Grid.SetRow(rmb, 0);
            Grid.SetColumn(rmb, 2);
            body.Children.Add(rmb);

            var scr = CreateKeyToggle("SCR", "滚轮/中键", double.NaN, 30, new CornerRadius(6));
            scr.ToolTip = "鼠标中键与滚轮 (SCR)";
            Grid.SetRow(scr, 1);
            Grid.SetColumn(scr, 0);
            Grid.SetColumnSpan(scr, 3);
            body.Children.Add(scr);

            var palm = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4, 4, 18, 18),
                Margin = new Thickness(0, 4, 0, 0),
                Child = new TextBlock
                {
                    Text = "MOUSE",
                    FontSize = 7.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromArgb(0x88, 0xB4, 0xC0, 0xD2)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(palm, 2);
            Grid.SetColumn(palm, 0);
            Grid.SetColumnSpan(palm, 3);
            body.Children.Add(palm);

            Grid.SetColumn(body, 2);
            grid.Children.Add(body);

            root.Child = grid;
            return root;
        }

        private FrameworkElement BuildFilterMouseBlock()
        {
            var root = new Border
            {
                Background = MouseShellBg,
                BorderBrush = MouseShellBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6),
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = KeyH * 6 + Gap * 5
            };

            var stack = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center, Width = 104 };
            var header = new TextBlock
            {
                Text = "鼠标事件",
                FontSize = 8.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            };
            stack.Children.Add(header);

            var grid = new UniformGrid { Rows = 4, Columns = 2 };
            string[][] pairs =
            {
                new[] { "Left", "LMB" },
                new[] { "Right", "RMB" },
                new[] { "Middle", "MMB" },
                new[] { "Drag", "拖拽" },
                new[] { "Forward", "MB5" },
                new[] { "Back", "MB4" },
                new[] { "ScrollUp", "上滚↑" },
                new[] { "ScrollDown", "下滚↓" }
            };

            foreach (var p in pairs)
            {
                var btn = CreateKeyToggle(p[0], p[1], double.NaN, 29, new CornerRadius(5));
                btn.Margin = new Thickness(2);
                btn.ToolTip = p[0];
                grid.Children.Add(btn);
            }

            stack.Children.Add(grid);
            root.Child = stack;
            return root;
        }

        private ToggleButton CreateKeyToggle(string id, string label, double width, double height, CornerRadius cornerRadius)
        {
            double fontSize = label.Length <= 2 ? 9.5 : label.Length <= 4 ? 7.8 : 7.0;
            var tb = new ToggleButton
            {
                Tag = id,
                Height = height,
                Cursor = Cursors.Hand,
                ToolTip = $"{label} ({id}) · Ctrl+点击批量切换同类按键",
                Template = BuildKeyTemplate(cornerRadius, label, fontSize)
            };
            if (!double.IsNaN(width))
            {
                tb.Width = width;
            }
            tb.Click += KeyToggle_Click;
            _keyButtons[id] = tb;
            return tb;
        }

        private static ControlTemplate BuildKeyTemplate(CornerRadius cornerRadius, string label, double fontSize)
        {
            var template = new ControlTemplate(typeof(ToggleButton));
            var borderFactory = new FrameworkElementFactory(typeof(Border)) { Name = "Bd" };
            borderFactory.SetValue(Border.BackgroundProperty, KeyIdleBg);
            borderFactory.SetValue(Border.BorderBrushProperty, KeyIdleBorder);
            borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            borderFactory.SetValue(Border.CornerRadiusProperty, cornerRadius);

            var textFactory = new FrameworkElementFactory(typeof(TextBlock)) { Name = "Txt" };
            textFactory.SetValue(TextBlock.TextProperty, label);
            textFactory.SetValue(TextBlock.FontSizeProperty, fontSize);
            textFactory.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            textFactory.SetValue(TextBlock.ForegroundProperty, KeyIdleFg);
            textFactory.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            textFactory.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);

            borderFactory.AppendChild(textFactory);
            template.VisualTree = borderFactory;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, KeyHoverBg, "Bd"));
            hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, KeyActiveBorder, "Bd"));
            template.Triggers.Add(hoverTrigger);

            var checkedTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, KeyActiveBg, "Bd"));
            checkedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, KeyActiveBorder, "Bd"));
            checkedTrigger.Setters.Add(new Setter(TextBlock.ForegroundProperty, KeyActiveFg, "Txt"));
            template.Triggers.Add(checkedTrigger);

            return template;
        }

        private void KeyToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents || sender is not ToggleButton tb || tb.Tag is not string id) return;

            bool ctrlHeld = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            if (ctrlHeld)
            {
                string cat = KeyboardLayout.GetCategory(id);
                var groupIds = _keyButtons.Keys.Where(k => KeyboardLayout.GetCategory(k) == cat).ToList();
                bool allSelected = groupIds.All(k => _selectedKeys.Contains(k));
                foreach (var k in groupIds)
                {
                    if (allSelected) _selectedKeys.Remove(k);
                    else _selectedKeys.Add(k);
                }
                _suppressEvents = true;
                SyncToggleVisuals();
                _suppressEvents = false;
            }
            else
            {
                if (tb.IsChecked == true) _selectedKeys.Add(id);
                else _selectedKeys.Remove(id);
            }

            SelectionChanged?.Invoke(GetSelectedKeys().ToList());
        }

        private void SyncToggleVisuals()
        {
            foreach (var kv in _keyButtons)
            {
                kv.Value.IsChecked = _selectedKeys.Contains(kv.Key);
            }
        }
    }
}
