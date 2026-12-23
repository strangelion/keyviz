using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Keyviz.Helpers;
using Keyviz.Models;

namespace Keyviz.Controls
{
    public partial class GameKeysOverlayControl : UserControl
    {
        private readonly Dictionary<string, Border> _keyBorders = new Dictionary<string, Border>(StringComparer.Ordinal);
        private readonly Dictionary<string, (double Left, double Top, double Width, double Height)> _keyBounds =
            new Dictionary<string, (double, double, double, double)>(StringComparer.Ordinal);
        private Brush _idleBg = Brushes.DimGray;
        private Brush _idleBorder = Brushes.Gray;
        private Brush _idleFg = Brushes.White;
        private Brush _activeBg = Brushes.DodgerBlue;
        private Brush _activeBorder = Brushes.White;
        private Brush _activeFg = Brushes.White;

        private Brush _mouseBodyBg = Brushes.DimGray;
        private Brush _mouseZoneIdle = Brushes.Gray;
        private Brush _mouseWheelIdle = Brushes.Black;
        private Brush _mouseChevronIdle = Brushes.Gray;

        private bool _showLmb = true;
        private bool _showRmb = true;
        private bool _showScr = true;
        private bool _showMb5 = true;
        private bool _showMb4 = true;

        private GameKeysSettings _settings = new GameKeysSettings();
        private bool _editMode;
        private bool _hasActiveInput;
        private bool _isHiddenByIdle;
        private long _lastActivityMs;

        private string _lastLayoutSignature = string.Empty;

        public int RenderedKeyCount => _keyBorders.Count;

        public (double Left, double Top, double Width, double Height)? GetKeyBounds(string keyId) =>
            _keyBounds.TryGetValue(keyId, out var bounds) ? bounds : null;

        public event Action? CloseRequested;
        public event Action? LockRequested;

        public double EditHeaderHeightDip
        {
            get
            {
                if (EditBar.Visibility != Visibility.Visible) return 0;
                double h = EditBar.ActualHeight > 0 ? EditBar.ActualHeight : 22;
                return (h + EditBar.Margin.Top + EditBar.Margin.Bottom) * Math.Max(0.5, PanelScale.ScaleY);
            }
        }

        public GameKeysOverlayControl()
        {
            InitializeComponent();
        }

        public void ApplyConfig(GameKeysSettings settings, bool editMode)
        {
            _settings = settings;
            _editMode = editMode;
            if (_lastActivityMs == 0)
            {
                _lastActivityMs = Environment.TickCount64;
            }

            Visibility = (settings.Enabled || editMode) ? Visibility.Visible : Visibility.Collapsed;
            PanelScale.ScaleX = settings.Scale;
            PanelScale.ScaleY = settings.Scale;
            UpdateOpacity(Environment.TickCount64);

            EditBar.Visibility = editMode ? Visibility.Visible : Visibility.Collapsed;

            bool isLight = string.Equals(settings.Theme, "light", StringComparison.OrdinalIgnoreCase);
            bool isGlass = string.Equals(settings.Theme, "glass", StringComparison.OrdinalIgnoreCase);
            var accent = UiHelpers.ParseColor(settings.AccentColor, Color.FromRgb(0x3A, 0x86, 0xFF));

            PressLights.Configure(settings.Effects, accent);
            if (isGlass)
            {
                OuterFrame.Background = GlassBrushes.CreateGlassPanelBackground(isLight: false);
                OuterFrame.BorderBrush = editMode ? new SolidColorBrush(accent) : GlassBrushes.CreateGlassRimBrush(isLight: false);
                OuterFrame.BorderThickness = new Thickness(editMode ? 2 : 1.25);

                _idleBg = GlassBrushes.CreateGlassTileBackground(isLight: false);
                _idleBorder = GlassBrushes.CreateGlassRimBrush(isLight: false, 0.75);
                _idleFg = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC));

                _activeBg = new SolidColorBrush(accent);
                _activeBorder = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255));
                _activeFg = Brushes.White;

                _mouseBodyBg = new SolidColorBrush(Color.FromArgb(0x8A, 0x18, 0x22, 0x34));
                _mouseZoneIdle = new SolidColorBrush(Color.FromArgb(0x78, 0x24, 0x30, 0x44));
                _mouseWheelIdle = new SolidColorBrush(Color.FromArgb(0xB0, 0x0F, 0x17, 0x2A));
                _mouseChevronIdle = new SolidColorBrush(Color.FromArgb(115, 255, 255, 255));
            }
            else
            {
                OuterFrame.Background = isLight
                    ? new SolidColorBrush(Color.FromArgb(215, 245, 247, 250))
                    : new SolidColorBrush(Color.FromArgb(210, 16, 18, 24));
                OuterFrame.BorderBrush = editMode
                    ? new SolidColorBrush(accent)
                    : (isLight ? new SolidColorBrush(Color.FromArgb(95, 0, 0, 0)) : new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)));
                OuterFrame.BorderThickness = new Thickness(editMode ? 2 : 1);

                _idleBg = isLight
                    ? new SolidColorBrush(Color.FromArgb(225, 226, 232, 240))
                    : new SolidColorBrush(Color.FromArgb(190, 40, 44, 54));
                _idleBorder = isLight
                    ? new SolidColorBrush(Color.FromArgb(110, 100, 116, 139))
                    : new SolidColorBrush(Color.FromArgb(80, 255, 255, 255));
                _idleFg = isLight
                    ? new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B))
                    : new SolidColorBrush(Color.FromArgb(238, 241, 245, 249));

                _activeBg = new SolidColorBrush(accent);
                _activeBorder = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
                _activeFg = Brushes.White;

                _mouseBodyBg = isLight
                    ? new SolidColorBrush(Color.FromArgb(220, 219, 226, 236))
                    : new SolidColorBrush(Color.FromArgb(206, 30, 35, 46));
                _mouseZoneIdle = isLight
                    ? new SolidColorBrush(Color.FromArgb(210, 230, 235, 242))
                    : new SolidColorBrush(Color.FromArgb(195, 42, 48, 62));
                _mouseWheelIdle = isLight
                    ? new SolidColorBrush(Color.FromArgb(220, 180, 192, 208))
                    : new SolidColorBrush(Color.FromArgb(225, 18, 22, 32));
                _mouseChevronIdle = isLight
                    ? new SolidColorBrush(Color.FromArgb(80, 30, 41, 59))
                    : new SolidColorBrush(Color.FromArgb(72, 255, 255, 255));
            }

            var normalized = KeyboardLayout.NormalizeKeyList(settings.VisibleKeys);
            var layout = KeyboardLayout.ComputeGameKeysLayout(normalized, settings.ShowNumberRow, settings.ShowMouseButtons);

            // Rebuild dynamic keyboard blocks only when VisibleKeys / ShowNumberRow / theme changed
            string sig = $"{string.Join(",", normalized)}|{settings.ShowNumberRow}|{isLight}|{settings.AccentColor}";
            if (!string.Equals(sig, _lastLayoutSignature, StringComparison.Ordinal))
            {
                _lastLayoutSignature = sig;
                RebuildKeyboardBlocks(layout);
            }
            else
            {
                foreach (var b in _keyBorders.Values)
                {
                    SetBorderVisual(b, false);
                }
            }

            // Vector mouse visibility & theming
            _showLmb = layout.ShowLmb;
            _showRmb = layout.ShowRmb;
            _showScr = layout.ShowScr;
            _showMb5 = layout.ShowMb5;
            _showMb4 = layout.ShowMb4;

            MouseColumn.Visibility = layout.ShowMouse ? Visibility.Visible : Visibility.Collapsed;
            MouseColumn.Margin = new Thickness(_keyBorders.Count > 0 ? 10 : 0, 0, 0, 0);

            MouseBody.Fill = _mouseBodyBg;
            MouseBody.Stroke = _idleBorder;
            MouseHSeam.Stroke = _idleBorder;
            MouseVSeam.Stroke = _idleBorder;
            MousePalmAccent.Stroke = isLight
                ? new SolidColorBrush(Color.FromArgb(55, 30, 41, 59))
                : new SolidColorBrush(Color.FromArgb(55, 255, 255, 255));

            MouseLmb.Opacity = _showLmb ? 1.0 : 0.25;
            MouseLmbText.Opacity = _showLmb ? 1.0 : 0.25;
            MouseRmb.Opacity = _showRmb ? 1.0 : 0.25;
            MouseRmbText.Opacity = _showRmb ? 1.0 : 0.25;
            MouseWheelShape.Opacity = _showScr ? 1.0 : 0.25;
            MouseScrollUp.Opacity = _showScr ? 1.0 : 0.0;
            MouseScrollDown.Opacity = _showScr ? 1.0 : 0.0;
            MouseForward.Visibility = _showMb5 ? Visibility.Visible : Visibility.Collapsed;
            MouseBack.Visibility = _showMb4 ? Visibility.Visible : Visibility.Collapsed;

            MouseLmb.Fill = _mouseZoneIdle;
            MouseRmb.Fill = _mouseZoneIdle;
            MouseLmbText.Foreground = _idleFg;
            MouseRmbText.Foreground = _idleFg;
            MouseWheelShape.Background = _mouseWheelIdle;
            MouseWheelShape.BorderBrush = _idleBorder;
            MouseScrollUp.Foreground = _mouseChevronIdle;
            MouseScrollDown.Foreground = _mouseChevronIdle;
            MouseForward.Background = _mouseZoneIdle;
            MouseForward.BorderBrush = _idleBorder;
            MouseBack.Background = _mouseZoneIdle;
            MouseBack.BorderBrush = _idleBorder;
        }

        private void RebuildKeyboardBlocks(GameKeysFullLayout layout)
        {
            KeyboardBlocksHost.Children.Clear();
            PressLights.Clear();
            _keyBorders.Clear();
            _keyBounds.Clear();

            for (int b = 0; b < layout.Blocks.Length; b++)
            {
                var block = layout.Blocks[b];
                var canvas = new Canvas
                {
                    Width = block.Width,
                    Height = block.Height,
                    VerticalAlignment = VerticalAlignment.Bottom
                };
                if (b > 0)
                {
                    canvas.Margin = new Thickness(12, 0, 0, 0);
                }

                foreach (var k in block.Keys)
                {
                    var border = new Border
                    {
                        Width = k.Width,
                        Height = k.Height,
                        CornerRadius = new CornerRadius(5),
                        BorderThickness = new Thickness(1),
                        Child = new TextBlock
                        {
                            Text = k.Label,
                            FontSize = k.FontSize,
                            FontWeight = FontWeights.Bold,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    Canvas.SetLeft(border, k.Left);
                    Canvas.SetTop(border, k.Top);
                    SetBorderVisual(border, false);
                    _keyBorders[k.Id] = border;
                    _keyBounds[k.Id] = (k.Left, k.Top, k.Width, k.Height);
                    canvas.Children.Add(border);
                }

                KeyboardBlocksHost.Children.Add(canvas);
            }

            KeyboardBlocksHost.Visibility = layout.Blocks.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        public void UpdateState(
            IReadOnlyCollection<string> pressedKeys,
            IReadOnlyCollection<MouseButtonKind> pressedMouseButtons,
            int wheelDir)
        {
            if (Visibility != Visibility.Visible) return;

            var pressedSet = pressedKeys as HashSet<string>;
            bool Has(string k)
            {
                if (pressedSet != null) return pressedSet.Contains(k);
                foreach (var p in pressedKeys) if (p == k) return true;
                return false;
            }

            _hasActiveInput = pressedKeys.Count > 0 || pressedMouseButtons.Count > 0 || wheelDir != 0;
            if (_hasActiveInput)
            {
                _lastActivityMs = Environment.TickCount64;
                UpdateOpacity(_lastActivityMs);
            }

            foreach (var kv in _keyBorders)
            {
                bool active = Has(kv.Key);
                SetBorderVisual(kv.Value, active);
                PressLights.Update(kv.Value, active);
            }

            if (MouseColumn.Visibility != Visibility.Visible) return;

            bool lmb = false, rmb = false, mmb = false, back = false, fwd = false;
            foreach (var mb in pressedMouseButtons)
            {
                switch (mb)
                {
                    case MouseButtonKind.Left: lmb = true; break;
                    case MouseButtonKind.Right: rmb = true; break;
                    case MouseButtonKind.Middle: mmb = true; break;
                    case MouseButtonKind.Back: back = true; break;
                    case MouseButtonKind.Forward: fwd = true; break;
                }
            }

            PressLights.Update(MouseLmb, _showLmb && lmb);
            PressLights.Update(MouseRmb, _showRmb && rmb);
            PressLights.Update(MouseWheelShape, _showScr && (mmb || wheelDir != 0));
            PressLights.Update(MouseForward, _showMb5 && fwd);
            PressLights.Update(MouseBack, _showMb4 && back);
            if (_showLmb)
            {
                MouseLmb.Fill = lmb ? _activeBg : _mouseZoneIdle;
                MouseLmbText.Foreground = lmb ? _activeFg : _idleFg;
            }
            if (_showRmb)
            {
                MouseRmb.Fill = rmb ? _activeBg : _mouseZoneIdle;
                MouseRmbText.Foreground = rmb ? _activeFg : _idleFg;
            }
            if (_showScr)
            {
                bool wheelActive = mmb || wheelDir != 0;
                MouseWheelShape.Background = wheelActive ? _activeBg : _mouseWheelIdle;
                MouseWheelShape.BorderBrush = wheelActive ? _activeBorder : _idleBorder;
                MouseScrollUp.Foreground = wheelDir > 0 ? _activeBg : _mouseChevronIdle;
                MouseScrollDown.Foreground = wheelDir < 0 ? _activeBg : _mouseChevronIdle;
            }
            if (_showMb5)
            {
                MouseForward.Background = fwd ? _activeBg : _mouseZoneIdle;
                MouseForward.BorderBrush = fwd ? _activeBorder : _idleBorder;
            }
            if (_showMb4)
            {
                MouseBack.Background = back ? _activeBg : _mouseZoneIdle;
                MouseBack.BorderBrush = back ? _activeBorder : _idleBorder;
            }
        }

        private void SetBorderVisual(Border border, bool active)
        {
            border.Background = active ? _activeBg : _idleBg;
            border.BorderBrush = active ? _activeBorder : _idleBorder;
            if (border.Child is TextBlock tb)
            {
                tb.Foreground = active ? _activeFg : _idleFg;
            }
        }

        public void UpdateOpacity(long nowMs)
        {
            if (_editMode)
            {
                BeginAnimation(OpacityProperty, null);
                _isHiddenByIdle = false;
                Opacity = 1.0;
                return;
            }

            bool shouldHide = _settings.AutoHideWhenIdle &&
                              !_hasActiveInput &&
                              _lastActivityMs > 0 &&
                              (nowMs - _lastActivityMs) > _settings.IdleHideSeconds * 1000L;

            if (shouldHide != _isHiddenByIdle)
            {
                _isHiddenByIdle = shouldHide;
                double target = shouldHide ? 0.0 : _settings.Opacity;
                BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(200))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            }
            else if (!_isHiddenByIdle)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = _settings.Opacity;
            }
        }

        private void LockBtn_Click(object sender, RoutedEventArgs e)
        {
            LockRequested?.Invoke();
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e)
        {
            CloseRequested?.Invoke();
        }
    }
}
