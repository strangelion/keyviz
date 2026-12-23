using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Keyviz.Helpers;
using Keyviz.Models;
using Keyviz.Services;

namespace Keyviz.Controls
{
    public partial class MascotOverlayControl : UserControl
    {
        private static readonly HashSet<string> LeftHandKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Escape", "BackQuote", "Tab", "CapsLock", "ShiftLeft", "ControlLeft", "MetaLeft", "Alt",
            "F1", "F2", "F3", "F4", "F5",
            "Num1", "Num2", "Num3", "Num4", "Num5",
            "KeyQ", "KeyW", "KeyE", "KeyR", "KeyT",
            "KeyA", "KeyS", "KeyD", "KeyF", "KeyG",
            "KeyZ", "KeyX", "KeyC", "KeyV", "KeyB",
            "Space"
        };

        private MascotSettings _settings = new MascotSettings();
        private bool _editMode;
        private long _lastActivityMs = Environment.TickCount64;
        private long _pawDownUntilMs;
        private long _mouseClickUntilMs, _leftToeUntil, _rightToeUntil;
        private bool _leftClick, _rightClick;
        private readonly Dictionary<string, Border> _keys = new();
        private readonly HashSet<string> _heldKeys = new();
        private readonly HashSet<string> _incoming = new();
        private double _targetX = 211, _targetY = 107, _mx, _my;
        private long _lastFrame;
        private bool _animating, _mouseDown;
        private Brush _idleInk = Brushes.Black, _activeInk = Brushes.White;
        private long _nextBlinkMs = Environment.TickCount64 + 3400;
        private long _blinkEndMs;

        private string _loadedSpriteDir = string.Empty;
        private readonly Dictionary<string, BitmapImage> _sprites = new Dictionary<string, BitmapImage>(StringComparer.OrdinalIgnoreCase);

        private SolidColorBrush _accentBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x86, 0xFF));
        private SolidColorBrush _keyIdleBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0));
        private SolidColorBrush _mouseIdleBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0));

        public bool IsUsingCustomSprites => _sprites.ContainsKey("idle");
        public string CurrentPoseName { get; private set; } = "idle";

        public event Action? CloseRequested;
        public event Action? LockRequested;

        public double EditHeaderHeightDip
        {
            get
            {
                if (EditBar.Visibility != Visibility.Visible) return 0;
                double h = EditBar.ActualHeight > 0 ? EditBar.ActualHeight : 22;
                return (h + EditBar.Margin.Top + EditBar.Margin.Bottom) * Math.Max(0.5, RootScale.ScaleY);
            }
        }

        public MascotOverlayControl()
        {
            InitializeComponent();
            foreach (var key in MascotKeyboard.Keys)
            {
                var tile = new Border
                {
                    Width = key.Width, Height = 13, CornerRadius = new CornerRadius(3),
                    Child = new TextBlock
                    {
                        RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(180),
                        Text = key.Label, FontSize = key.Width < 20 && key.Label.Length > 1 ? 7 : 10,
                        FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.Bold,
                        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
                    }
                };
                Canvas.SetLeft(tile, key.X);
                Canvas.SetTop(tile, key.Y);
                KeyDeck.Children.Add(tile);
                _keys.Add(key.Id, tile);
            }
            Unloaded += (_, _) => StopMotion();
            ApplyTheme("classic-cat", "#3A86FF");
        }

        public static (bool IsLeftHand, int ZoneIndex) ClassifyKeyHand(string keyName)
        {
            if (string.IsNullOrEmpty(keyName)) return (true, 1);

            if (LeftHandKeys.Contains(keyName))
            {
                if (keyName is "Escape" or "BackQuote" or "Tab" or "CapsLock" or "ShiftLeft" or "ControlLeft" or "Num1" or "KeyQ" or "KeyA" or "KeyZ" or "F1")
                    return (true, 0);
                if (keyName is "Num2" or "Num3" or "KeyW" or "KeyE" or "KeyS" or "KeyD" or "KeyX" or "KeyC" or "Alt" or "MetaLeft" or "F2" or "F3")
                    return (true, 1);
                return (true, 2);
            }

            if (keyName is "Num6" or "Num7" or "Num8" or "KeyY" or "KeyU" or "KeyI" or "KeyH" or "KeyJ" or "KeyK" or "KeyN" or "KeyM" or "F6" or "F7" or "F8")
                return (false, 3);
            return (false, 4);
        }

        public void ApplyConfig(MascotSettings settings, bool editMode)
        {
            _settings = settings;
            _editMode = editMode;

            RootScale.ScaleX = settings.Scale;
            RootScale.ScaleY = settings.Scale;
            Opacity = editMode ? 1.0 : settings.Opacity;

            EditBar.Visibility = editMode ? Visibility.Visible : Visibility.Collapsed;
            OuterPanel.BorderThickness = new Thickness(editMode ? 1.5 : 0);
            OuterPanel.BorderBrush = editMode
                ? new SolidColorBrush(Color.FromArgb(200, 0x3A, 0x86, 0xFF))
                : Brushes.Transparent;
            OuterPanel.Background = editMode
                ? new SolidColorBrush(Color.FromArgb(32, 0x3A, 0x86, 0xFF))
                : Brushes.Transparent;

            ApplyTheme(settings.Theme, settings.AccentColor);
            ReloadCustomSpritesIfNeeded(settings.CustomSpriteDir);

            bool useCustom = IsUsingCustomSprites;
            VectorScene.Visibility = useCustom ? Visibility.Collapsed : Visibility.Visible;
            CustomSpriteImage.Visibility = useCustom ? Visibility.Visible : Visibility.Collapsed;
            if (useCustom && CustomSpriteImage.Source == null && _sprites.TryGetValue("idle", out var idleImg))
            {
                CustomSpriteImage.Source = idleImg;
            }
            if (!settings.ShowKeyBadge)
            {
                KeyBadgeBorder.Visibility = Visibility.Collapsed;
            }
        }

        private void ApplyTheme(string? theme, string? accentHex)
        {
            Color accentColor = UiHelpers.ParseColor(accentHex, Color.FromRgb(0x3A, 0x86, 0xFF));
            _accentBrush = new SolidColorBrush(accentColor);
            _accentBrush.Freeze();

            Color fur, earInner, stroke, deskTop, padFill;
            bool isCyber = string.Equals(theme, "cyber-cat", StringComparison.OrdinalIgnoreCase);
            bool isShiba = string.Equals(theme, "shiba", StringComparison.OrdinalIgnoreCase);

            if (isCyber)
            {
                fur = Color.FromRgb(0x28, 0x2E, 0x3E);
                earInner = accentColor;
                stroke = Color.FromRgb(0x0F, 0x17, 0x2A);
                deskTop = Color.FromRgb(0x16, 0x1B, 0x28);
                padFill = Color.FromRgb(0x25, 0x2C, 0x3F);
                _keyIdleBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55));
                _mouseIdleBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55));
            }
            else if (isShiba)
            {
                fur = Color.FromRgb(0xE8, 0x9F, 0x52);
                earInner = Color.FromRgb(0xFF, 0xD9, 0xB8);
                stroke = Color.FromRgb(0x4A, 0x2E, 0x1B);
                deskTop = Color.FromRgb(0xF8, 0xF1, 0xE5);
                padFill = Color.FromRgb(0xDF, 0xD1, 0xBE);
                _keyIdleBrush = new SolidColorBrush(Color.FromRgb(0xEB, 0xDF, 0xCE));
                _mouseIdleBrush = new SolidColorBrush(Color.FromRgb(0xE8, 0xDC, 0xCC));
            }
            else
            {
                fur = Color.FromRgb(0xFF, 0xF6, 0xE7);
                earInner = Color.FromRgb(0xFF, 0xB3, 0xC6);
                stroke = Color.FromRgb(0x36, 0x2D, 0x40);
                deskTop = Color.FromRgb(0xD8, 0xDE, 0xF2);
                padFill = Color.FromRgb(0xC9, 0xCF, 0xD8);
                _keyIdleBrush = new SolidColorBrush(Color.FromRgb(0xE9, 0xED, 0xF3));
                _mouseIdleBrush = new SolidColorBrush(Color.FromRgb(0xE9, 0xED, 0xF3));
            }

            _keyIdleBrush.Freeze();
            _mouseIdleBrush.Freeze();

            var furBrush = new SolidColorBrush(fur);
            var innerBrush = new SolidColorBrush(earInner);
            var strokeBrush = new SolidColorBrush(stroke);

            CatBodyPath.Fill = furBrush;
            CatBodyPath.Stroke = strokeBrush;
            LeftEarInner.Fill = innerBrush;
            RightEarInner.Fill = innerBrush;

            MouseArmFill.Stroke = MousePalm.Fill = MouseLeftToe.Fill = MouseRightToe.Fill = furBrush;
            MouseArmOutline.Stroke = MousePalm.Stroke = MouseLeftToe.Stroke = MouseRightToe.Stroke = strokeBrush;
            ArmFur.Stroke = PawFill.Fill = furBrush;
            ArmOutline.Stroke = PawFill.Stroke = strokeBrush;
            _idleInk = isCyber ? Brushes.White : Brushes.MidnightBlue;
            _activeInk = (accentColor.R * 299 + accentColor.G * 587 + accentColor.B * 114) > 147000
                ? Brushes.Black : Brushes.White;
            foreach (var (id, tile) in _keys) PaintKey(tile, _heldKeys.Contains(id));

            GpLeftPawFill.Fill = furBrush;
            GpLeftPawFill.Stroke = strokeBrush;
            GpRightPawFill.Fill = furBrush;
            GpRightPawFill.Stroke = strokeBrush;

            var eyeBrush = new SolidColorBrush(isCyber ? Color.FromRgb(0xF1, 0xF5, 0xF9) : stroke);
            LeftEyeOpen.Fill = eyeBrush;
            RightEyeOpen.Fill = eyeBrush;
            LeftEyeBlink.Stroke = eyeBrush;
            RightEyeBlink.Stroke = eyeBrush;
            LeftEyeHappy.Stroke = eyeBrush;
            RightEyeHappy.Stroke = eyeBrush;
            MouthPath.Stroke = eyeBrush;

            DeskSurface.Fill = new SolidColorBrush(deskTop);
            DeskSurface.Stroke = strokeBrush;
            MousePadShape.Fill = new SolidColorBrush(padFill);
            DeskRgbLine.Stroke = _accentBrush;
            DeskRgbLine.Visibility = isCyber ? Visibility.Visible : Visibility.Collapsed;
            HeadsetGlowArc.Stroke = _accentBrush;

            CyberHeadsetGroup.Visibility = isCyber ? Visibility.Visible : Visibility.Collapsed;
            ShibaMarksGroup.Visibility = isShiba ? Visibility.Visible : Visibility.Collapsed;

            KeyBadgeBorder.BorderBrush = _accentBrush;
        }

        private void ReloadCustomSpritesIfNeeded(string? dir)
        {
            string normalized = dir?.Trim() ?? string.Empty;
            if (string.Equals(_loadedSpriteDir, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _loadedSpriteDir = normalized;
            _sprites.Clear();

            if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized))
            {
                return;
            }

            string[] names = { "idle", "left", "right", "both", "mouse", "mouse_left", "mouse_right", "gamepad" };
            foreach (var name in names)
            {
                string path = System.IO.Path.Combine(normalized, name + ".png");
                if (!File.Exists(path)) continue;
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(path, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();
                    _sprites[name] = bmp;
                }
                catch (Exception ex)
                {
                    DiagLog.Write($"Mascot sprite load failed ({path}): {ex.Message}");
                }
            }
        }

        public void UpdateInputState(
            IReadOnlyCollection<string> pressedKeys,
            IReadOnlyCollection<MouseButtonKind> pressedMouseButtons,
            int wheelDir,
            double normMouseX,
            double normMouseY,
            ActiveInputMode inputMode,
            GamepadSnapshot? primaryGamepad,
            long nowMs)
        {
            bool useGamepadPose = _settings.SwitchToGamepadPose &&
                                  inputMode == ActiveInputMode.Gamepad &&
                                  primaryGamepad.HasValue &&
                                  primaryGamepad.Value.Connected;

            bool leftActive = false;
            bool rightKeyActive = false;
            _incoming.Clear();

            if (!useGamepadPose)
            {
                foreach (var k in pressedKeys)
                {
                    if (KeyMaps.IsMouseKey(k) || KeyMaps.IsGamepadKey(k)) continue;
                    _incoming.Add(k);
                    var (isLeft, _) = ClassifyKeyHand(k);
                    if (isLeft) leftActive = true;
                    else rightKeyActive = true;
                }
            }

            if (!_heldKeys.SetEquals(_incoming))
            {
                foreach (string id in _heldKeys)
                    if (!_incoming.Contains(id) && _keys.TryGetValue(id, out var old)) PaintKey(old, false);
                string? target = null;
                foreach (string id in _incoming)
                {
                    if (!_keys.TryGetValue(id, out var tile)) continue;
                    if (!_heldKeys.Contains(id))
                    {
                        PaintKey(tile, true);
                        target = id;
                    }
                    else target ??= id;
                }
                _heldKeys.Clear();
                _heldKeys.UnionWith(_incoming);
                if (_incoming.Count != 0)
                {
                    if (target != null)
                    {
                        var tile = _keys[target];
                        _targetX = Canvas.GetLeft(tile) + tile.Width / 2;
                        _targetY = Canvas.GetTop(tile) - 11;
                    }
                    else (_targetX, _targetY) = (211, 107);
                }
            }
            bool keyAny = leftActive || rightKeyActive;
            bool mouseL = pressedMouseButtons.Contains(MouseButtonKind.Left);
            bool mouseR = pressedMouseButtons.Contains(MouseButtonKind.Right);
            bool mouseAny = pressedMouseButtons.Count > 0 || wheelDir != 0;

            if (keyAny) _pawDownUntilMs = nowMs + 95;
            if (mouseAny) _mouseClickUntilMs = nowMs + 100;

            bool anyActivity = keyAny || mouseAny ||
                               (useGamepadPose && primaryGamepad!.Value.Buttons != GamepadButton.None);
            if (anyActivity)
            {
                _lastActivityMs = nowMs;
            }

            bool pawSlap = keyAny || nowMs < _pawDownUntilMs;

            // Update desk props visibility
            KeyboardMouseProps.Visibility = useGamepadPose ? Visibility.Collapsed : Visibility.Visible;
            MiniGamepadProps.Visibility = useGamepadPose ? Visibility.Visible : Visibility.Collapsed;
            GamepadPawsGroup.Visibility = useGamepadPose ? Visibility.Visible : Visibility.Collapsed;

            if (useGamepadPose && primaryGamepad.HasValue)
            {
                var gp = primaryGamepad.Value;
                bool leftGp = (gp.Buttons & (GamepadButton.DPadUp | GamepadButton.DPadDown | GamepadButton.DPadLeft | GamepadButton.DPadRight | GamepadButton.LS)) != 0
                              || Math.Abs(gp.LeftStickX) > 0.25f || Math.Abs(gp.LeftStickY) > 0.25f;
                bool rightGp = (gp.Buttons & (GamepadButton.South | GamepadButton.East | GamepadButton.West | GamepadButton.North | GamepadButton.RS)) != 0
                               || Math.Abs(gp.RightStickX) > 0.25f || Math.Abs(gp.RightStickY) > 0.25f;
                MiniGpLeftGlow.Fill = leftGp ? _accentBrush : _keyIdleBrush;
                MiniGpRightGlow.Fill = rightGp ? _accentBrush : _keyIdleBrush;
                MiniGpLbGlow.Fill = (gp.Buttons & (GamepadButton.LB | GamepadButton.LT)) != 0 ? _accentBrush : _keyIdleBrush;
                MiniGpRbGlow.Fill = (gp.Buttons & (GamepadButton.RB | GamepadButton.RT)) != 0 ? _accentBrush : _keyIdleBrush;

                MouseArmGroup.Visibility = Visibility.Collapsed;
                KeyboardArm.Visibility = Visibility.Collapsed;
                _mouseDown = false;
                HeadMotion.X = HeadMotion.Y = 0;
                CurrentPoseName = "gamepad";
            }
            else
            {
                MouseArmGroup.Visibility = Visibility.Visible;

                KeyboardArm.Visibility = Visibility.Visible;
                _mx = _settings.FollowMouseOnPad ? (Math.Clamp(normMouseX, 0, 1) - .5) * 19 : 0;
                _my = _settings.FollowMouseOnPad ? (Math.Clamp(normMouseY, 0, 1) - .5) * 14 : 0;
                _mouseDown = mouseAny;
                _leftClick = mouseL;
                _rightClick = mouseR;
                if (mouseL) _leftToeUntil = nowMs + 100;
                if (mouseR) _rightToeUntil = nowMs + 100;
                MiniWheel.Stroke = wheelDir != 0 || pressedMouseButtons.Contains(MouseButtonKind.Middle) ? _accentBrush : Brushes.DarkSlateBlue;
                MiniMouseLmb.Fill = mouseL ? _accentBrush : _mouseIdleBrush;
                MiniMouseRmb.Fill = mouseR ? _accentBrush : _mouseIdleBrush;
                if (!_animating && !IsUsingCustomSprites && IsLoaded)
                {
                    _lastFrame = nowMs;
                    CompositionTarget.Rendering += Animate;
                    _animating = true;
                }

                if (leftActive && rightKeyActive) CurrentPoseName = "both";
                else if (leftActive) CurrentPoseName = "left";
                else if (rightKeyActive) CurrentPoseName = "right";
                else if (mouseL) CurrentPoseName = "mouse_left";
                else if (mouseR) CurrentPoseName = "mouse_right";
                else if (mouseAny) CurrentPoseName = "mouse";
                else CurrentPoseName = "idle";
            }

            bool isHappy = !useGamepadPose && (pawSlap || nowMs < _mouseClickUntilMs);
            UpdateEyes(nowMs, isHappy);

            if (_settings.ShowKeyBadge)
            {
                string badge = BuildBadgeText(pressedKeys, pressedMouseButtons, useGamepadPose ? primaryGamepad : null);
                if (!string.IsNullOrEmpty(badge))
                {
                    KeyBadgeText.Text = badge;
                    KeyBadgeBorder.Visibility = Visibility.Visible;
                }
                else
                {
                    KeyBadgeBorder.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                KeyBadgeBorder.Visibility = Visibility.Collapsed;
            }

            if (IsUsingCustomSprites)
            {
                BitmapImage? chosen = CurrentPoseName switch
                {
                    "both" => _sprites.GetValueOrDefault("both") ?? _sprites.GetValueOrDefault("left") ?? _sprites.GetValueOrDefault("idle"),
                    "left" => _sprites.GetValueOrDefault("left") ?? _sprites.GetValueOrDefault("idle"),
                    "right" => _sprites.GetValueOrDefault("right") ?? _sprites.GetValueOrDefault("idle"),
                    "mouse_left" => _sprites.GetValueOrDefault("mouse_left") ?? _sprites.GetValueOrDefault("mouse") ?? _sprites.GetValueOrDefault("idle"),
                    "mouse_right" => _sprites.GetValueOrDefault("mouse_right") ?? _sprites.GetValueOrDefault("mouse") ?? _sprites.GetValueOrDefault("idle"),
                    "mouse" => _sprites.GetValueOrDefault("mouse") ?? _sprites.GetValueOrDefault("idle"),
                    "gamepad" => _sprites.GetValueOrDefault("gamepad") ?? _sprites.GetValueOrDefault("idle"),
                    _ => _sprites.GetValueOrDefault("idle")
                };
                if (chosen != null)
                {
                    CustomSpriteImage.Source = chosen;
                }
            }
        }

        private static string BuildBadgeText(
            IReadOnlyCollection<string> pressedKeys,
            IReadOnlyCollection<MouseButtonKind> pressedMouseButtons,
            GamepadSnapshot? gp)
        {
            var parts = new List<string>(4);
            if (gp.HasValue && gp.Value.Connected && gp.Value.Buttons != GamepadButton.None)
            {
                foreach (GamepadButton btn in Enum.GetValues(typeof(GamepadButton)))
                {
                    if (btn == GamepadButton.None) continue;
                    if ((gp.Value.Buttons & btn) != 0)
                    {
                        parts.Add(KeyMaps.GetGamepadButtonVisual(btn, gp.Value.DetectedLayout).Label);
                        if (parts.Count >= 3) break;
                    }
                }
            }
            else
            {
                foreach (var k in pressedKeys)
                {
                    if (KeyMaps.IsMouseKey(k) || KeyMaps.IsGamepadKey(k)) continue;
                    var info = KeyMaps.GetDisplayInfo(k);
                    parts.Add(info.ShortLabel ?? info.Label);
                    if (parts.Count >= 3) break;
                }
                if (parts.Count < 3)
                {
                    foreach (var mb in pressedMouseButtons)
                    {
                        parts.Add(mb switch
                        {
                            MouseButtonKind.Left => "LMB",
                            MouseButtonKind.Right => "RMB",
                            MouseButtonKind.Middle => "MMB",
                            MouseButtonKind.Back => "MB4",
                            MouseButtonKind.Forward => "MB5",
                            _ => mb.ToString()
                        });
                        if (parts.Count >= 3) break;
                    }
                }
            }

            return string.Join(" + ", parts);
        }

        private void PaintKey(Border key, bool active)
        {
            key.Background = active ? _accentBrush : _keyIdleBrush;
            ((TextBlock)key.Child).Foreground = active ? _activeInk : _idleInk;
            key.Opacity = active ? 1 : .92;
        }

        private void StopMotion()
        {
            CompositionTarget.Rendering -= Animate;
            _animating = false;
        }

        private void Animate(object? sender, EventArgs args)
        {
            if (!IsVisible || IsUsingCustomSprites || CurrentPoseName == "gamepad")
            {
                StopMotion();
                return;
            }
            long now = Environment.TickCount64;
            double dt = Math.Clamp(now - _lastFrame, 1, 64);
            _lastFrame = now;
            bool down = _heldKeys.Count > 0 || now < _pawDownUntilMs;
            double blend = 1 - Math.Exp(-dt / (down ? 32 : 62));
            double error = 0;
            double Follow(double current, double target)
            {
                double delta = target - current;
                if (Math.Abs(delta) < .08) return target;
                error += Math.Abs(delta);
                return current + delta * blend;
            }

            ArmOutline.X2 = ArmFur.X2 = PawMotion.X = Follow(PawMotion.X, down ? _targetX : 211);
            ArmOutline.X1 = ArmFur.X1 = Math.Clamp(PawMotion.X + 28, 136, 207);
            ArmOutline.Y2 = ArmFur.Y2 = PawMotion.Y = Follow(PawMotion.Y, down ? _targetY : 107);
            HeadMotion.X = Follow(HeadMotion.X, down ? (_targetX - 163) * .043 : 0);
            HeadMotion.Y = Follow(HeadMotion.Y, down ? 3 : 0);
            // The paw drives the mouse. Both share a grip point and rotate with the forearm.
            MouseArmTransform.X = Follow(MouseArmTransform.X, _mx);
            MouseArmTransform.Y = Follow(MouseArmTransform.Y, _my);
            double gripX = MouseArmOutline.X2 = MouseArmFill.X2 = 38 + MouseArmTransform.X;
            double gripY = MouseArmOutline.Y2 = MouseArmFill.Y2 = 146 + MouseArmTransform.Y;
            MouseAngle.Angle = Math.Atan2(70 - gripX, gripY - 107) * 120 / Math.PI;
            LeftToePress.Y = Follow(LeftToePress.Y, _leftClick || now < _leftToeUntil ? 4 : 0);
            RightToePress.Y = Follow(RightToePress.Y, _rightClick || now < _rightToeUntil ? 4 : 0);
            if (error == 0 && (_heldKeys.Count > 0 || !down) &&
                (_leftClick || now >= _leftToeUntil) && (_rightClick || now >= _rightToeUntil)) StopMotion();
        }

        private void UpdateEyes(long nowMs, bool isHappy)
        {
            if (isHappy)
            {
                EyesOpenGroup.Visibility = Visibility.Collapsed;
                EyesBlinkGroup.Visibility = Visibility.Collapsed;
                EyesHappyGroup.Visibility = Visibility.Visible;
                return;
            }

            EyesHappyGroup.Visibility = Visibility.Collapsed;
            bool blinking = nowMs < _blinkEndMs;
            EyesOpenGroup.Visibility = blinking ? Visibility.Collapsed : Visibility.Visible;
            EyesBlinkGroup.Visibility = blinking ? Visibility.Visible : Visibility.Collapsed;
        }

        public void TickAnimation(long nowMs)
        {
            if (_heldKeys.Count > 0 || _mouseDown)
                _lastActivityMs = nowMs;

            if (nowMs >= _nextBlinkMs)
            {
                _blinkEndMs = nowMs + 130;
                _nextBlinkMs = nowMs + 3200 + ((nowMs * 17) % 1800);
            }

            bool isHappy = CurrentPoseName != "gamepad" &&
                (_heldKeys.Count > 0 || _mouseDown || nowMs < _pawDownUntilMs || nowMs < _mouseClickUntilMs);
            UpdateEyes(nowMs, isHappy);

            if (_editMode || !_settings.AutoHideWhenIdle)
            {
                Opacity = _editMode ? 1.0 : _settings.Opacity;
                return;
            }

            long idleMs = nowMs - _lastActivityMs;
            long thresholdMs = _settings.IdleHideSeconds * 1000L;
            if (idleMs <= thresholdMs)
            {
                Opacity = _settings.Opacity;
            }
            else
            {
                double fade = Math.Clamp(1.0 - (idleMs - thresholdMs) / 450.0, 0.0, 1.0);
                Opacity = _settings.Opacity * fade;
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
