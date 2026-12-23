using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Keyviz.Helpers;
using Keyviz.Models;

namespace Keyviz.Controls
{
    public partial class GamepadSilhouetteControl : UserControl
    {
        private const double StickTravel = 10.0;
        private const double TriggerHeight = 21.0;

        private Brush _idleBtnBg = Brushes.DimGray;
        private Brush _idleBtnBorder = Brushes.Gray;
        private Brush _idleBtnFg = Brushes.White;
        private Brush _idleStickFill = Brushes.SlateGray;
        private Brush _idleBumperBg = Brushes.DimGray;
        private Brush _idleTriggerBg = Brushes.Black;
        private Brush _accentBrush = Brushes.DodgerBlue;
        private Brush _triggerFillBrush = Brushes.DodgerBlue;
        private readonly Brush _whiteBrush = Brushes.White;
        private bool _useFaceColors = true;
        private string _configuredLayout = "auto";

        public GamepadSilhouetteControl()
        {
            InitializeComponent();
        }

        public void ApplySettings(GamepadSettings settings)
        {
            bool isLight = string.Equals(settings.Theme, "light", StringComparison.OrdinalIgnoreCase);
            bool isGlass = string.Equals(settings.Theme, "glass", StringComparison.OrdinalIgnoreCase);
            _useFaceColors = settings.UseFaceButtonColors;
            _configuredLayout = settings.Layout;
            var accentColor = UiHelpers.ParseColor(settings.AccentColor, Color.FromRgb(0x3A, 0x86, 0xFF));
            PressLights.Configure(settings.Effects, accentColor);
            _accentBrush = new SolidColorBrush(accentColor);
            var accentLight = Color.FromRgb(
                (byte)Math.Min(255, accentColor.R + (255 - accentColor.R) * 0.22),
                (byte)Math.Min(255, accentColor.G + (255 - accentColor.G) * 0.22),
                (byte)Math.Min(255, accentColor.B + (255 - accentColor.B) * 0.22));
            _triggerFillBrush = new LinearGradientBrush(
                accentLight,
                accentColor,
                new Point(0, 0),
                new Point(0, 1));

            if (isGlass)
            {
                BodyShape.Fill = new LinearGradientBrush(Color.FromArgb(0xAE, 0x16, 0x20, 0x33), Color.FromArgb(0x8A, 0x0D, 0x13, 0x22), new Point(0, 0), new Point(1, 1));
                BodyShape.Stroke = GlassBrushes.CreateGlassRimBrush(isLight: false);
                InnerRim.Stroke = new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255));
                LeftGripSeam.Stroke = InnerRim.Stroke;
                RightGripSeam.Stroke = InnerRim.Stroke;

                _idleBtnBg = new SolidColorBrush(Color.FromArgb(0x85, 0x24, 0x30, 0x46));
                _idleBumperBg = new SolidColorBrush(Color.FromArgb(0x78, 0x1E, 0x29, 0x3B));
                _idleTriggerBg = new SolidColorBrush(Color.FromArgb(0x72, 0x16, 0x20, 0x32));
                _idleBtnBorder = new SolidColorBrush(Color.FromArgb(0x88, 255, 255, 255));
                _idleBtnFg = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC));
                _idleStickFill = new SolidColorBrush(Color.FromArgb(0xB8, 0x33, 0x41, 0x55));
            }
            else
            {
                BodyShape.Fill = isLight
                    ? new LinearGradientBrush(Color.FromArgb(236, 238, 242, 247), Color.FromArgb(240, 220, 227, 236), new Point(0, 0), new Point(0, 1))
                    : new LinearGradientBrush(Color.FromArgb(235, 27, 33, 48), Color.FromArgb(240, 16, 20, 31), new Point(0, 0), new Point(0, 1));
                BodyShape.Stroke = isLight
                    ? new SolidColorBrush(Color.FromArgb(145, 51, 65, 85))
                    : new SolidColorBrush(Color.FromArgb(136, 255, 255, 255));
                InnerRim.Stroke = isLight
                    ? new SolidColorBrush(Color.FromArgb(42, 15, 23, 42))
                    : new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
                LeftGripSeam.Stroke = InnerRim.Stroke;
                RightGripSeam.Stroke = InnerRim.Stroke;

                _idleBtnBg = isLight
                    ? new SolidColorBrush(Color.FromArgb(228, 203, 213, 225))
                    : new SolidColorBrush(Color.FromArgb(221, 35, 42, 58));
                _idleBumperBg = isLight
                    ? new SolidColorBrush(Color.FromArgb(228, 198, 208, 222))
                    : new SolidColorBrush(Color.FromArgb(212, 35, 42, 58));
                _idleTriggerBg = isLight
                    ? new SolidColorBrush(Color.FromArgb(220, 208, 216, 228))
                    : new SolidColorBrush(Color.FromArgb(204, 24, 30, 44));
                _idleBtnBorder = isLight
                    ? new SolidColorBrush(Color.FromArgb(140, 100, 116, 139))
                    : new SolidColorBrush(Color.FromArgb(115, 255, 255, 255));
                _idleBtnFg = isLight
                    ? new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B))
                    : new SolidColorBrush(Color.FromArgb(245, 241, 245, 249));
                _idleStickFill = isLight
                    ? new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8))
                    : new SolidColorBrush(Color.FromRgb(0x2E, 0x37, 0x4B));
            }

            LtBg.Fill = _idleTriggerBg;
            RtBg.Fill = _idleTriggerBg;
            LtFill.Fill = _triggerFillBrush;
            RtFill.Fill = _triggerFillBrush;
            LtBorder.BorderBrush = _idleBtnBorder;
            RtBorder.BorderBrush = _idleBtnBorder;

            var wellFill = isLight
                ? new RadialGradientBrush(Color.FromArgb(205, 190, 200, 214), Color.FromArgb(230, 216, 224, 234))
                : new RadialGradientBrush(Color.FromArgb(225, 7, 9, 15), Color.FromArgb(238, 18, 23, 34));
            LeftStickWell.Fill = wellFill;
            RightStickWell.Fill = wellFill;

            DPadDish.Fill = isLight
                ? new SolidColorBrush(Color.FromArgb(180, 185, 196, 210))
                : new SolidColorBrush(Color.FromArgb(170, 10, 13, 21));
            DPadCenter.Fill = isLight
                ? new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1))
                : new SolidColorBrush(Color.FromRgb(0x26, 0x2D, 0x3E));

            SlotBadge.Background = isLight
                ? new SolidColorBrush(Color.FromArgb(195, 226, 232, 240))
                : new SolidColorBrush(Color.FromArgb(153, 10, 13, 20));
            SlotText.Foreground = _idleBtnFg;
        }

        public void UpdateSnapshot(in GamepadSnapshot snapshot)
        {
            var layout = KeyMaps.ResolveGamepadLayout(_configuredLayout, snapshot.DetectedLayout);
            string layoutShort = layout switch
            {
                GamepadLayoutKind.PlayStation => "PS",
                GamepadLayoutKind.Switch => "NS",
                _ => "Xbox"
            };
            SlotText.Text = snapshot.Connected
                ? $"P{snapshot.SlotIndex + 1} · {layoutShort}"
                : $"— · {layoutShort}";

            GuideGlyph.Text = layout switch
            {
                GamepadLayoutKind.PlayStation => "PS",
                GamepadLayoutKind.Switch => "⌂",
                _ => "✕"
            };
            GuideGlyph.FontSize = layout == GamepadLayoutKind.PlayStation ? 7.5 : 10;

            var vSouth = KeyMaps.GetGamepadButtonVisual(GamepadButton.South, layout);
            var vEast = KeyMaps.GetGamepadButtonVisual(GamepadButton.East, layout);
            var vWest = KeyMaps.GetGamepadButtonVisual(GamepadButton.West, layout);
            var vNorth = KeyMaps.GetGamepadButtonVisual(GamepadButton.North, layout);
            var vLb = KeyMaps.GetGamepadButtonVisual(GamepadButton.LB, layout);
            var vRb = KeyMaps.GetGamepadButtonVisual(GamepadButton.RB, layout);
            var vLt = KeyMaps.GetGamepadButtonVisual(GamepadButton.LT, layout);
            var vRt = KeyMaps.GetGamepadButtonVisual(GamepadButton.RT, layout);

            TxtSouth.Text = vSouth.ShortLabel;
            TxtEast.Text = vEast.ShortLabel;
            TxtWest.Text = vWest.ShortLabel;
            TxtNorth.Text = vNorth.ShortLabel;
            LbText.Text = vLb.ShortLabel;
            RbText.Text = vRb.ShortLabel;
            LtText.Text = vLt.ShortLabel;
            RtText.Text = vRt.ShortLabel;

            SetFaceButton(BtnSouth, TxtSouth, snapshot.IsPressed(GamepadButton.South), vSouth.ColorHex);
            SetFaceButton(BtnEast, TxtEast, snapshot.IsPressed(GamepadButton.East), vEast.ColorHex);
            SetFaceButton(BtnWest, TxtWest, snapshot.IsPressed(GamepadButton.West), vWest.ColorHex);
            SetFaceButton(BtnNorth, TxtNorth, snapshot.IsPressed(GamepadButton.North), vNorth.ColorHex);

            // Curved bumpers (100% seamless Path fill)
            SetPathButton(LbPath, LbText, snapshot.IsPressed(GamepadButton.LB));
            SetPathButton(RbPath, RbText, snapshot.IsPressed(GamepadButton.RB));

            // Triggers (0..1 continuous rounded-geometry-clipped fill)
            float lt = Math.Clamp(snapshot.LeftTrigger, 0f, 1f);
            float rt = Math.Clamp(snapshot.RightTrigger, 0f, 1f);
            LtFill.Height = lt * TriggerHeight;
            RtFill.Height = rt * TriggerHeight;
            LtBorder.BorderBrush = lt > 0.05f ? _whiteBrush : _idleBtnBorder;
            RtBorder.BorderBrush = rt > 0.05f ? _whiteBrush : _idleBtnBorder;
            LtText.Foreground = lt > 0.4f ? _whiteBrush : _idleBtnFg;
            RtText.Foreground = rt > 0.4f ? _whiteBrush : _idleBtnFg;

            // Center cluster
            BackBtn.Background = snapshot.IsPressed(GamepadButton.Back) ? _accentBrush : _idleBtnBg;
            StartBtn.Background = snapshot.IsPressed(GamepadButton.Start) ? _accentBrush : _idleBtnBg;
            GuideBtn.Fill = snapshot.IsPressed(GamepadButton.Guide) ? _accentBrush : _idleBtnBg;

            // D-Pad
            DPadUp.Background = snapshot.IsPressed(GamepadButton.DPadUp) ? _accentBrush : _idleBtnBg;
            DPadDown.Background = snapshot.IsPressed(GamepadButton.DPadDown) ? _accentBrush : _idleBtnBg;
            DPadLeft.Background = snapshot.IsPressed(GamepadButton.DPadLeft) ? _accentBrush : _idleBtnBg;
            DPadRight.Background = snapshot.IsPressed(GamepadButton.DPadRight) ? _accentBrush : _idleBtnBg;

            // Sticks (invert Y because screen Y increases downward)
            LeftStickTransform.X = snapshot.LeftStickX * StickTravel;
            LeftStickTransform.Y = -snapshot.LeftStickY * StickTravel;
            RightStickTransform.X = snapshot.RightStickX * StickTravel;
            RightStickTransform.Y = -snapshot.RightStickY * StickTravel;

            bool lsPressed = snapshot.IsPressed(GamepadButton.LS);
            bool rsPressed = snapshot.IsPressed(GamepadButton.RS);
            LeftStickOuter.Fill = lsPressed ? _accentBrush : _idleStickFill;
            LeftStickWell.Stroke = lsPressed ? _accentBrush : _idleBtnBorder;
            RightStickOuter.Fill = rsPressed ? _accentBrush : _idleStickFill;
            RightStickWell.Stroke = rsPressed ? _accentBrush : _idleBtnBorder;

            PressLights.Update(BtnSouth, snapshot.IsPressed(GamepadButton.South));
            PressLights.Update(BtnEast, snapshot.IsPressed(GamepadButton.East));
            PressLights.Update(BtnWest, snapshot.IsPressed(GamepadButton.West));
            PressLights.Update(BtnNorth, snapshot.IsPressed(GamepadButton.North));
            PressLights.Update(LbPath, snapshot.IsPressed(GamepadButton.LB));
            PressLights.Update(RbPath, snapshot.IsPressed(GamepadButton.RB));
            PressLights.Update(LtBorder, snapshot.IsPressed(GamepadButton.LT));
            PressLights.Update(RtBorder, snapshot.IsPressed(GamepadButton.RT));
            PressLights.Update(DPadUp, snapshot.IsPressed(GamepadButton.DPadUp));
            PressLights.Update(DPadDown, snapshot.IsPressed(GamepadButton.DPadDown));
            PressLights.Update(DPadLeft, snapshot.IsPressed(GamepadButton.DPadLeft));
            PressLights.Update(DPadRight, snapshot.IsPressed(GamepadButton.DPadRight));
            PressLights.Update(LeftStickOuter, snapshot.IsPressed(GamepadButton.LS));
            PressLights.Update(RightStickOuter, snapshot.IsPressed(GamepadButton.RS));
            PressLights.Update(StartBtn, snapshot.IsPressed(GamepadButton.Start));
            PressLights.Update(BackBtn, snapshot.IsPressed(GamepadButton.Back));
            PressLights.Update(GuideBtn, snapshot.IsPressed(GamepadButton.Guide));
        }

        private void SetFaceButton(Border border, TextBlock label, bool pressed, string colorHex)
        {
            var faceColor = UiHelpers.ParseColor(colorHex, Color.FromRgb(0x3A, 0x86, 0xFF));
            if (pressed)
            {
                border.Background = _useFaceColors ? new SolidColorBrush(faceColor) : _accentBrush;
                border.BorderBrush = _whiteBrush;
                label.Foreground = _whiteBrush;
            }
            else
            {
                border.Background = _idleBtnBg;
                border.BorderBrush = _useFaceColors
                    ? new SolidColorBrush(Color.FromArgb(170, faceColor.R, faceColor.G, faceColor.B))
                    : _idleBtnBorder;
                label.Foreground = _idleBtnFg;
            }
        }

        private void SetPathButton(Path path, TextBlock label, bool pressed)
        {
            path.Fill = pressed ? _accentBrush : _idleBumperBg;
            path.Stroke = pressed ? _whiteBrush : _idleBtnBorder;
            label.Foreground = pressed ? _whiteBrush : _idleBtnFg;
        }
    }
}
