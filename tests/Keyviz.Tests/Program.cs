using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Keyviz.Controls;
using Keyviz.Helpers;
using Keyviz.Models;
using Keyviz.Native;
using Keyviz.Services;
using Keyviz.Windows;

namespace Keyviz.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("XInput radial deadzone zeroes small noise", TestRadialDeadzoneInside);
            Run("XInput radial deadzone smoothly rescales outside", TestRadialDeadzoneOutside);
            Run("XInput radial deadzone clamps saturated diagonal to unit circle", TestRadialDeadzoneClamp);
            Run("XInput DecodeXInputState decodes buttons and triggers", TestDecodeXInputButtons);
            Run("XInput trigger hysteresis avoids flicker", TestTriggerHysteresis);
            Run("HID IG_ exclusion skips XInput devices and accepts Sony/Switch", TestHidDeduplicationAndLayout);
            Run("KeyMaps maps Xbox/PlayStation/Switch button labels", TestGamepadKeyMaps);
            Run("KeyMaps maps VK codes including extended Enter", TestVirtualKeyMapping);
            Run("InputStateManager modifiers filter blocks lone letter, allows combo", TestModifiersFilter);
            Run("Custom filter applies per key, wheel and drag independently", TestMixedFilter);
            Run("InputStateManager gaming filter allows WASD/Space/Mouse", TestGamingFilter);
            Run("InputStateManager gamepad button bypasses keyboard modifier filter", TestGamepadStreamBypass);
            Run("InputStateManager repeat key increments PressedCount", TestRepeatKeyCount);
            Run("Split repeats create independent keycaps, preserve chords and expire separately", TestSplitRepeats);
            Run("InputStateManager mouse drag threshold replaces Left with Drag", TestMouseDragThreshold);
            Run("InputStateManager tick expires after linger even when SettingsOpen", TestLingerTick);
            Run("InputStateManager does not append duplicate Drag onto unrelated group", TestNoDuplicateDrag);
            Run("AppConfig JSON roundtrip preserves GameKeys and Gamepad defaults", TestConfigRoundtrip);
            Run("Auto-switch input mode hides keyboard on gamepad activity and ignores passive mouse move", TestAutoSwitchInputMode);
            Run("InputStateManager.NeedsFullscreenOverlay reflects KeycapStream and Mouse flags", TestNeedsFullscreenOverlay);
            Run("ConfigService.MigrateIfNeeded upgrades v1/v2 config to v3 parity defaults", TestConfigMigrationToV3);
            Run("GamepadService.HasActiveInput detects active vs idle snapshots", TestGamepadHasActiveInput);
            Run("No gamepad connected always hides gamepad and keeps keyboard", TestNoGamepadHidesGamepadKeepsKeyboard);
            Run("GameKeysSettings presets, KeyboardLayout 104-key + side buttons, and VisibleKeys roundtrip", TestGameKeysPresetsAndRoundtrip);
            Run("KeyboardLayout normalizes legacy key IDs and deduplicates", TestKeyboardLayoutNormalize);
            Run("GameKeysOverlayControl renders keyboard blocks for all presets (STA)", TestGameKeysOverlayRendersKeyboard);
            Run("KeycapStreamWindow measures non-zero size even while hidden (STA)", TestKeycapStreamWindowSizing);
            Run("Growing chords fit a stable native keycap window (STA)", TestKeycapStreamChordLayout);
            Run("InputStateManager reconciles stuck mouse side button", TestMouseButtonReconciliation);
            Run("GamepadSilhouetteControl renders dark/light themes and full triggers (STA)", TestGamepadSilhouetteRenders);
            Run("InputTelemetryService measures hold/interval, filters by app, persists, exports CSV, and prunes", TestTelemetryHoldIntervalAndCleanup);
            Run("AppConfig JSON roundtrip preserves Telemetry and startup/HUD options", TestConfigTelemetryRoundtrip);
            Run("DisplayService detects virtual displays and resolves monitor modes", TestVirtualDisplayDetectionAndResolution);
            Run("Effect combinations normalize, preserve old settings and round-trip per HUD", TestEffects);
            Run("MascotOverlayControl classifies hands, renders themes, and loads custom sprites (STA)", TestMascotControlAndHandClassification);
            Run("ObsServerService serves HTTP routes and streams SSE events on loopback", TestObsServerHttpAndSse);
            Run("AppConfig JSON roundtrip preserves Obs, Mascot, and StreamingMonitorMode", TestConfigObsMascotVirtualRoundtrip);
            Run("InputStateManager enables mouse move tracking during wheel scroll and visible popup", TestMouseMoveTrackingDuringWheelScroll);
            Run("StartupService builds valid elevated Task Scheduler XML", TestElevatedTaskXmlGeneration);
            Run("SingleInstanceIpcService creates cross-privilege pipe and delivers command", TestIpcPipeServerCrossPrivilegeCreation);
            Run("GameDetectorService identifies games, excludes desktop/browsers, and suppresses tracking", TestGameDetectorAndInGameSuppression);
            Run("KeycapIcons provides unified vector icons and SVG markup for all key families (STA)", TestUnifiedKeycapIconsAndCustomPosition);
            Run("Independent HUD panel positions roundtrip and HudPanelWindow sizes cleanly (STA)", TestIndependentPanelPositionsAndHudWindow);
            Run("EditPositionTarget scopes visibility per panel including when disabled or HideHudOnStartup", TestEditPositionTargetVisibility);
            Run("Frosted glass materials, neon/capsule keycaps, and stream effects work cleanly (STA)", TestFrostedGlassAndEffects);
            Run("KeycapStreamWindow reuses visual tree across KeyUp and adds transparent animation bleed (STA)", TestKeycapStreamReusesVisualsOnKeyUp);
            Run("Keycap transparency and effects apply to the whole group, including Space (STA)", TestKeycapTransparencyAndEffects);
            Run("DisplayService enumerates monitors via pure Win32 without WinForms", TestDisplayServiceWin32Enum);
            Run("InputTelemetryService keeps zero records cached after LoadAndPrune and ReleaseReadCache", TestTelemetryLazyReleaseCache);
            Run("KeycapControl renders transparent text shadow with zero DropShadowEffect (STA)", TestKeycapNoDropShadowEffect);
            Run("UpdateCheckService validates repos, compares versions, parses GitHub JSON and throttles auto-check", TestUpdateCheckVersionAndParsing);
            Run("LiquidGlassRefractor bends backdrop pixels with SDF alpha mask and chromatic dispersion (STA)", TestLiquidGlassRefractorOpticalOutput);
            Run("New physics effects (droplet, jelly, liquid-splash, glitch, prism-glow, neon-scan) normalize and animate (STA)", TestNewPhysicsEffectsNormalizationAndPlay);
            Run("KeycapCssEngine parses selectors, variables, gradients, shadows, backdrop-filter, presets and applies cleanly (STA)", TestCustomCssEngineAndKeycapApply);
            Run("ColorMath HSV/RGB roundtrips accurately and ColorWheelPicker initializes cleanly (STA)", TestColorMathHsvAndColorWheel);
            Run("Gamepad buttons render in KeycapStreamWindow including Liquid Glass optical tint (STA)", TestGamepadKeycapStreamRenderingAndLiquidTint);
            Run("Droplet effect fuses adjacent keycaps with LiquidBridgeLayer metaball bridges (STA)", TestInterKeycapLiquidBridge);
            Run("Special entry animations and choreographed exit animations complete cleanly (STA)", TestSpecialEntryAndExitAnimations);
            Run("Replacing group keeps single-row height via ExitingLayer and narrow keys stay balanced (STA)", TestExitingLayerNoStackAndBalancedKeycap);
            Run("Liquid Glass variants, KeySpacing clamping, squircle contour, and LiveBackdropCapturer work cleanly (STA)", TestLiquidGlassVariantsSpacingAndLiveBackdrop);
            Run("KeyMaps.TryGetVirtualKey roundtrips every mapped VK code and rejects non-keyboard keys", TestKeyMapsReverseVirtualKeyMapping);
            Run("Keyboard and hook reconciliation clears stale keys, orphaned drags, and disconnected gamepad keys", TestKeyboardAndHookReconciliation);
            Run("VM grab detection, silence timeout, and targeted telemetry cancellation protect stuck inputs", TestVmGrabProtectionAndTelemetryCancel);

            Console.WriteLine();
            Console.WriteLine($"Summary: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"[PASS] {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine($"[FAIL] {name}: {ex.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void AssertNear(float actual, float expected, float eps, string label)
        {
            if (MathF.Abs(actual - expected) > eps)
                throw new Exception($"{label}: expected {expected}, got {actual}");
        }

        private static void TestRadialDeadzoneInside()
        {
            var (x, y) = XInputNative.ApplyRadialDeadzone(0.08f, -0.05f, 0.15f);
            AssertNear(x, 0f, 1e-5f, "x");
            AssertNear(y, 0f, 1e-5f, "y");
        }

        private static void TestRadialDeadzoneOutside()
        {
            var (x, y) = XInputNative.ApplyRadialDeadzone(0.575f, 0f, 0.15f);
            AssertNear(x, 0.5f, 0.01f, "x rescaled");
            AssertNear(y, 0f, 1e-5f, "y");
        }

        private static void TestRadialDeadzoneClamp()
        {
            var (x, y) = XInputNative.ApplyRadialDeadzone(1f, 1f, 0.15f);
            float mag = MathF.Sqrt(x * x + y * y);
            Assert(mag <= 1.001f, $"Expected magnitude <= 1.0, got {mag}");
            AssertNear(mag, 1.0f, 0.01f, "clamped diagonal mag");
        }

        private static void TestDecodeXInputButtons()
        {
            var pad = new XInputNative.XINPUT_GAMEPAD
            {
                wButtons = XInputNative.XINPUT_GAMEPAD_A | XInputNative.XINPUT_GAMEPAD_LEFT_SHOULDER | XInputNative.XINPUT_GAMEPAD_DPAD_UP,
                bLeftTrigger = 200,
                bRightTrigger = 10,
                sThumbLX = 32767,
                sThumbLY = 0,
                sThumbRX = 0,
                sThumbRY = -32767
            };

            var snap = XInputNative.DecodeXInputState(1, in pad, 0.15f, 0.25f, GamepadButton.None, 1234);
            Assert(snap.Connected && snap.SlotIndex == 1, "Connected and slot index");
            Assert(snap.IsPressed(GamepadButton.South), "South/A pressed");
            Assert(snap.IsPressed(GamepadButton.LB), "LB pressed");
            Assert(snap.IsPressed(GamepadButton.DPadUp), "DPadUp pressed");
            Assert(snap.IsPressed(GamepadButton.LT), "LT pressed above threshold");
            Assert(!snap.IsPressed(GamepadButton.RT), "RT not pressed");
            AssertNear(snap.LeftStickX, 1.0f, 0.02f, "LX");
            AssertNear(snap.RightStickY, -1.0f, 0.02f, "RY");
        }

        private static void TestTriggerHysteresis()
        {
            // Threshold 0.25 => release threshold 0.20
            var padHold = new XInputNative.XINPUT_GAMEPAD { bLeftTrigger = (byte)Math.Round(0.22f * 255) };
            var snapHeld = XInputNative.DecodeXInputState(0, in padHold, 0.15f, 0.25f, GamepadButton.LT, 100);
            Assert(snapHeld.IsPressed(GamepadButton.LT), "LT should stay held at 0.22 with hysteresis");

            var snapNotStarted = XInputNative.DecodeXInputState(0, in padHold, 0.15f, 0.25f, GamepadButton.None, 100);
            Assert(!snapNotStarted.IsPressed(GamepadButton.LT), "LT should not trigger at 0.22 when previously released");

            var padRelease = new XInputNative.XINPUT_GAMEPAD { bLeftTrigger = (byte)Math.Round(0.15f * 255) };
            var snapReleased = XInputNative.DecodeXInputState(0, in padRelease, 0.15f, 0.25f, GamepadButton.LT, 100);
            Assert(!snapReleased.IsPressed(GamepadButton.LT), "LT should release at 0.15");
        }

        private static void TestHidDeduplicationAndLayout()
        {
            Assert(GamepadService.IsXInputDevicePath(@"\\?\HID#VID_045E&PID_02EA&IG_00#7&1234#"), "IG_ path must be excluded");
            Assert(GamepadService.IsXInputDevicePath(@"\\?\hid#vid_045e&pid_028e&ig_01#abc"), "lowercase ig_ must be excluded");
            Assert(!GamepadService.IsXInputDevicePath(@"\\?\HID#VID_054C&PID_0CE6#6&abcdef#"), "DualSense must NOT be excluded");
            Assert(!GamepadService.IsXInputDevicePath(@"\\?\HID#VID_057E&PID_2009#6&abcdef#"), "Switch Pro must NOT be excluded");

            Assert(GamepadService.DetectLayoutFromDevicePath(@"\\?\HID#VID_054C&PID_0CE6#") == GamepadLayoutKind.PlayStation, "Sony VID => PS");
            Assert(GamepadService.DetectLayoutFromDevicePath(@"\\?\HID#VID_057E&PID_2009#") == GamepadLayoutKind.Switch, "Nintendo VID => Switch");
            Assert(GamepadService.DetectLayoutFromDevicePath(@"\\?\HID#VID_045E&PID_02EA#") == GamepadLayoutKind.Xbox, "MS VID => Xbox");
        }

        private static void TestGamepadKeyMaps()
        {
            Assert(KeyMaps.GetGamepadButtonVisual(GamepadButton.South, GamepadLayoutKind.Xbox).Label == "A", "Xbox South=A");
            Assert(KeyMaps.GetGamepadButtonVisual(GamepadButton.South, GamepadLayoutKind.PlayStation).Label == "×", "PS South=×");
            Assert(KeyMaps.GetGamepadButtonVisual(GamepadButton.South, GamepadLayoutKind.Switch).Label == "B", "Switch South=B");
            Assert(KeyMaps.GetGamepadButtonVisual(GamepadButton.LB, GamepadLayoutKind.PlayStation).Label == "L1", "PS LB=L1");
            Assert(KeyMaps.GetGamepadButtonVisual(GamepadButton.LT, GamepadLayoutKind.Switch).Label == "ZL", "Switch LT=ZL");
        }

        private static void TestVirtualKeyMapping()
        {
            Assert(KeyMaps.VirtualKeyToName(0xA0, false) == "ShiftLeft", "VK_LSHIFT");
            Assert(KeyMaps.VirtualKeyToName(0xA1, true) == "ShiftRight", "VK_RSHIFT");
            Assert(KeyMaps.VirtualKeyToName(0x0D, false) == "Return", "Enter");
            Assert(KeyMaps.VirtualKeyToName(0x0D, true) == "KpReturn", "Extended Enter => KpReturn");
            Assert(KeyMaps.VirtualKeyToName(0x57, false) == "KeyW", "W key");
        }

        private static void TestModifiersFilter()
        {
            var cfg = new AppConfig();
            cfg.General.ShowKeycapStream = true;
            cfg.General.Filter = "modifiers";
            var mgr = new InputStateManager(cfg);

            mgr.OnKeyPress("KeyA", 1000);
            Assert(mgr.Groups.Count == 0, "Lone KeyA must be ignored under modifiers filter");
            Assert(mgr.PressedKeys.Contains("KeyA"), "Physical PressedKeys must still track KeyA for GameKeys panel");
            mgr.OnKeyRelease("KeyA", 1050);

            mgr.OnKeyPress("ControlLeft", 1100);
            mgr.OnKeyPress("KeyC", 1120);
            Assert(mgr.Groups.Count == 1 && mgr.Groups[0].Keys.Count == 2, "Ctrl+C must appear as 1 group of 2 keys");
        }

        private static void TestMixedFilter()
        {
            var cfg = new AppConfig();
            cfg.General.Filter = "custom";
            cfg.General.AllowedKeys = new() { "ControlLeft", "KeyW" };
            var mgr = new InputStateManager(cfg);
            mgr.OnKeyPress("ControlLeft", 1);
            mgr.OnMouseButtonPress(MouseButtonKind.Left, 2);
            mgr.OnMouseMove(200, 0, 3);
            mgr.OnMouseWheel(120, 4);
            mgr.OnKeyPress("KeyP", 5);
            Assert(mgr.Groups.Single().Keys.Single().Name == "ControlLeft", "Ctrl cannot whitelist other inputs");
            Assert(mgr.PressedKeys.Contains("KeyP") && mgr.PressedMouseButtons.Contains(MouseButtonKind.Left), "HUD still sees physical input");
            mgr.OnKeyRelease("ControlLeft", 6);
            mgr.OnKeyPress("KeyW", 7);
            Assert(mgr.Groups.Single().Keys.Single().Name == "KeyW", "Hidden first key must not block or join W");
            cfg.General.AllowedKeys = new() { "Drag" };
            mgr.RefreshStreamFilter(cfg);
            Assert(mgr.Groups.Count == 0, "Stale keys removed after changing the filter");
            mgr.ReleaseAllKeys(8);
            mgr.OnMouseButtonPress(MouseButtonKind.Left, 9);
            mgr.OnMouseMove(400, 0, 10);
            Assert(mgr.Groups.Single().Keys.Single().Name == "Drag", "Drag can be enabled independently");
            mgr.OnMouseButtonRelease(MouseButtonKind.Left, 11);
            Assert(mgr.PressedKeys.Count == 0, "Drag released");
            cfg.General.AllowedKeys = new() { "ControlLeft", "Left" };
            mgr.OnKeyPress("ControlLeft", 12);
            mgr.OnMouseButtonPress(MouseButtonKind.Left, 13);
            mgr.OnMouseMove(600, 0, 14);
            Assert(mgr.Groups.Single().Keys.Select(k => k.Name).SequenceEqual(new[] { "ControlLeft", "Left" }), "Hidden drag stays hidden");
        }

        private static void TestGamingFilter()
        {
            var cfg = new AppConfig();
            cfg.General.ShowKeycapStream = true;
            cfg.General.Filter = "gaming";
            var mgr = new InputStateManager(cfg);

            mgr.OnKeyPress("KeyW", 100);
            Assert(mgr.Groups.Count == 1 && mgr.Groups[0].Keys[0].Name == "KeyW", "WASD allowed under gaming filter");
            mgr.OnKeyRelease("KeyW", 150);

            mgr.OnKeyPress("KeyP", 200);
            Assert(mgr.Groups[0].Keys[0].Name == "KeyW", "Unrelated KeyP ignored under gaming filter");
        }

        private static void TestGamepadStreamBypass()
        {
            var cfg = new AppConfig();
            cfg.General.ShowKeycapStream = true;
            cfg.General.Filter = "modifiers";
            cfg.Gamepad.Enabled = true;
            cfg.Gamepad.ShowInKeycapStream = true;
            var mgr = new InputStateManager(cfg);

            mgr.OnGamepadButton(GamepadButton.South, true, 500);
            Assert(mgr.Groups.Count == 1 && mgr.Groups[0].Keys[0].IsGamepad, "Gamepad button must bypass modifier filter");

            cfg.Gamepad.ShowInKeycapStream = false;
            mgr.OnGamepadButton(GamepadButton.East, true, 600);
            Assert(!mgr.PressedKeys.Contains("Gamepad_East"), "Must respect ShowInKeycapStream=false");
        }

        private static void TestRepeatKeyCount()
        {
            var cfg = new AppConfig();
            cfg.General.ShowKeycapStream = true;
            cfg.General.Filter = "none";
            var mgr = new InputStateManager(cfg);

            mgr.OnKeyPress("KeyW", 100);
            mgr.OnKeyRelease("KeyW", 120);
            mgr.OnKeyPress("KeyW", 150);
            Assert(mgr.Groups.Count == 1 && mgr.Groups[0].Keys[0].PressedCount == 2, "Repeat press count should be 2");
        }

        private static void TestSplitRepeats()
        {
            foreach (bool history in new[] { false, true })
            {
                var cfg = new AppConfig();
                cfg.General.Filter = "custom";
                cfg.General.AllowedKeys = new() { "KeyU", "ControlLeft", "Left", "Drag" };
                cfg.General.ShowEventHistory = history;
                cfg.General.LingerDurationMs = 500;
                cfg.Keycap.ShowPressCount = false;
                var mgr = new InputStateManager(cfg);
                for (int i = 0; i < 3; i++)
                {
                    mgr.OnKeyPress("KeyU", 100 * i);
                    mgr.OnKeyPress("KeyU", 100 * i + 10);
                    if (i < 2) mgr.OnKeyRelease("KeyU", 100 * i + 50);
                }
                var keys = mgr.Groups.Single().Keys;
                Assert(keys.Count == 3 && keys.All(k => k.Name == "KeyU" && k.PressedCount == 1), "Three taps produce U U U");
                Assert(keys[0].IsReleased && keys[1].IsReleased && !keys[2].IsReleased, "Only newest U is down");
                mgr.Tick(560);
                Assert(keys.Count == 2 && keys[0].IsReleased, "Oldest U expires while latest U is held");
                mgr.Tick(900);
                Assert(keys.Count == 1 && !keys[0].IsReleased, "Held U survives");
                mgr.OnKeyRelease("KeyU", 901);
                mgr.Tick(1500);
                Assert(mgr.Groups.Count == 0, "Released sequence disappears");
                mgr.OnKeyPress("ControlLeft", 1600);
                mgr.OnKeyPress("KeyU", 1650);
                mgr.OnKeyRelease("KeyU", 1700);
                mgr.OnKeyPress("KeyU", 1750);
                mgr.OnKeyPress("KeyP", 1780);
                Assert(mgr.Groups.Single().Keys.Select(k => k.Name).SequenceEqual(new[] { "ControlLeft", "KeyU", "KeyU" }), "Split chord keeps one prefix and filters P");
                cfg.Keycap.ShowPressCount = true;
                mgr.RefreshStreamFilter(cfg);
                Assert(mgr.Groups.Single().Keys.Count == 2, "Switching to counts keeps only held keys");
                mgr.ReleaseAllKeys(1800);
                cfg.Keycap.ShowPressCount = false;
                mgr.RefreshStreamFilter(cfg);
                mgr.OnMouseButtonPress(MouseButtonKind.Left, 1850);
                mgr.OnMouseButtonRelease(MouseButtonKind.Left, 1870);
                mgr.OnMouseButtonPress(MouseButtonKind.Left, 1880);
                mgr.OnMouseMove(500, 500, 1900);
                Assert(mgr.Groups.Single().Keys.Select(k => k.Name).SequenceEqual(new[] { "Left", "Drag" }), "Only the latest click turns into a drag");
            }
        }

        private static void TestMouseDragThreshold()
        {
            var cfg = new AppConfig();
            cfg.General.ShowKeycapStream = true;
            cfg.General.Filter = "none";
            cfg.General.ShowMouseEvents = true;
            cfg.General.DragThreshold = 40;
            var mgr = new InputStateManager(cfg);

            mgr.OnMouseMove(100, 100, 10);
            mgr.OnMouseButtonPress(MouseButtonKind.Left, 20);
            mgr.OnMouseMove(110, 110, 30); // distance ~14 < 40
            Assert(mgr.Groups[0].Keys[0].Name == "Left", "Small move stays Left");

            mgr.OnMouseMove(200, 100, 40); // distance 100 > 40
            Assert(mgr.Groups[0].Keys[0].Name == "Drag", "Move past threshold replaces Left with Drag");
        }

        private static void TestLingerTick()
        {
            var cfg = new AppConfig();
            cfg.General.ShowKeycapStream = true;
            cfg.General.Filter = "none";
            cfg.General.LingerDurationMs = 1000;
            var mgr = new InputStateManager(cfg);

            mgr.OnKeyPress("KeyQ", 100);
            mgr.OnKeyRelease("KeyQ", 200);

            mgr.Tick(1199);
            Assert(mgr.Groups.Count == 1, "Key should remain before linger elapses");

            // Even while SettingsOpen is true, keycaps must still auto-expire
            mgr.SettingsOpen = true;
            mgr.Tick(1200);
            Assert(mgr.Groups.Count == 0, "Key must expire after linger elapses even while SettingsOpen");
        }

        private static void TestNoDuplicateDrag()
        {
            var cfg = new AppConfig();
            cfg.General.ShowKeycapStream = true;
            cfg.General.Filter = "modifiers";
            cfg.General.ShowMouseEvents = true;
            cfg.General.DragThreshold = 20;
            var mgr = new InputStateManager(cfg);

            // Press Shift -> creates group [ShiftLeft]
            mgr.OnKeyPress("ShiftLeft", 100);
            mgr.OnKeyRelease("ShiftLeft", 150);
            Assert(mgr.Groups.Count == 1 && mgr.Groups[0].Keys.Count == 1, "Shift group created");

            // Lone mouse drag under modifiers filter should NOT append Drag onto [ShiftLeft]
            mgr.OnMouseMove(0, 0, 200);
            mgr.OnMouseButtonPress(MouseButtonKind.Left, 210);
            mgr.OnMouseMove(100, 0, 250);
            Assert(mgr.Groups[0].Keys.All(k => k.Name != "Drag"), "Filtered mouse drag must not append Drag to unrelated group");
            mgr.OnMouseButtonRelease(MouseButtonKind.Left, 280);
            Assert(!mgr.PressedKeys.Contains("Drag") && !mgr.PressedKeys.Contains("Left"), "Release clears both Drag and Left");
        }

        private static void TestConfigRoundtrip()
        {
            var cfg = new AppConfig();
            Assert(cfg.GameKeys.Alignment == "bottom-right", "Default GameKeys alignment is bottom-right");
            Assert(cfg.Gamepad.Alignment == "bottom-right", "Default Gamepad alignment is bottom-right");

            cfg.GameKeys.UseCustomPosition = true;
            cfg.GameKeys.CustomX = 123;
            cfg.GameKeys.CustomY = 456;
            cfg.Gamepad.MultiControllerMode = "show-all";
            cfg.Gamepad.Layout = "playstation";
            cfg.Keycap.TextAlignment = "top-left";
            cfg.Keycap.IconAlignment = "flex-start";
            cfg.Keycap.ModifierSecondaryColor = "#112233";
            cfg.Keycap.ModifierBorderColor = "#445566";

            string json = ConfigService.Serialize(cfg);
            var restored = ConfigService.Deserialize(json);
            Assert(restored != null, "Deserialized config must not be null");
            Assert(restored!.GameKeys.UseCustomPosition && restored.GameKeys.CustomX == 123 && restored.GameKeys.CustomY == 456, "GameKeys custom position preserved");
            Assert(restored.Gamepad.MultiControllerMode == "show-all", "MultiControllerMode preserved");
            Assert(restored.Gamepad.Layout == "playstation", "Gamepad layout preserved");
            Assert(restored.Keycap.TextAlignment == "top-left", "Keycap.TextAlignment preserved");
            Assert(restored.Keycap.IconAlignment == "flex-start", "Keycap.IconAlignment preserved");
            Assert(restored.Keycap.ModifierSecondaryColor == "#112233", "Keycap.ModifierSecondaryColor preserved");
            Assert(restored.Keycap.ModifierBorderColor == "#445566", "Keycap.ModifierBorderColor preserved");
        }

        private static void TestAutoSwitchInputMode()
        {
            var cfg = new AppConfig();
            var mgr = new InputStateManager(cfg);
            Assert(mgr.CurrentInputMode == ActiveInputMode.Keyboard, "Starts in Keyboard mode");

            mgr.NotifyGamepadActivity();
            Assert(mgr.CurrentInputMode == ActiveInputMode.Gamepad, "Switches to Gamepad on activity");

            mgr.OnMouseMove(500, 300, 100);
            Assert(mgr.CurrentInputMode == ActiveInputMode.Gamepad, "Passive mouse move must NOT leave Gamepad mode");

            mgr.OnKeyPress("KeyW", 200);
            Assert(mgr.CurrentInputMode == ActiveInputMode.Keyboard, "Keyboard press switches back to Keyboard mode");

            mgr.NotifyGamepadActivity();
            Assert(mgr.CurrentInputMode == ActiveInputMode.Gamepad, "Switches back to Gamepad again");

            mgr.OnMouseButtonPress(MouseButtonKind.Left, 300);
            Assert(mgr.CurrentInputMode == ActiveInputMode.Keyboard, "Mouse button click switches back to Keyboard mode");
        }

        private static void TestNeedsFullscreenOverlay()
        {
            var cfg = new AppConfig();
            Assert(InputStateManager.NeedsFullscreenOverlay(cfg), "Default v3 config restores desktop keycap stream & mouse indicator");

            cfg.General.ShowKeycapStream = false;
            cfg.Mouse.ShowClicks = false;
            cfg.Mouse.KeepHighlight = false;
            cfg.Mouse.ShowIndicator = false;
            cfg.Mouse.KeepIndicator = false;
            Assert(!InputStateManager.NeedsFullscreenOverlay(cfg), "Compact HUD mode when stream & mouse overlays are all disabled");

            cfg.General.ShowKeycapStream = true;
            Assert(InputStateManager.NeedsFullscreenOverlay(cfg), "ShowKeycapStream enables fullscreen mode");

            cfg.General.ShowKeycapStream = false;
            cfg.Mouse.ShowClicks = true;
            Assert(InputStateManager.NeedsFullscreenOverlay(cfg), "Mouse.ShowClicks enables fullscreen mode");

            cfg.Mouse.ShowClicks = false;
            cfg.Mouse.ShowIndicator = true;
            Assert(InputStateManager.NeedsFullscreenOverlay(cfg), "Mouse.ShowIndicator enables fullscreen mode");
        }

        private static void TestConfigMigrationToV3()
        {
            var oldV2 = new AppConfig { ConfigVersion = 2 };
            oldV2.General.ShowKeycapStream = false;
            oldV2.Mouse.ShowIndicator = false;
            oldV2.GameKeys.VisibleKeys = new List<string> { "KeyW", "KeyA", "KeyS", "KeyD" };

            bool migratedV2 = ConfigService.MigrateIfNeeded(oldV2);
            Assert(migratedV2, "v2 config should migrate to v4");
            Assert(oldV2.ConfigVersion == 4, "Version upgraded to 4");
            Assert(oldV2.General.ShowKeycapStream, "v3 restores ShowKeycapStream");
            Assert(oldV2.Mouse.ShowIndicator, "v3 restores Mouse.ShowIndicator");
            Assert(oldV2.Appearance.MarginX == 24 && oldV2.Appearance.MarginY == 24, "v4 lowers default 80,80 margin to 24,24");
            Assert(oldV2.GameKeys.VisibleKeys.Count == 4 && oldV2.GameKeys.VisibleKeys.Contains("KeyW"), "User VisibleKeys preserved");
            Assert(!ConfigService.MigrateIfNeeded(oldV2), "Second call must be no-op");

            var oldV1 = new AppConfig { ConfigVersion = 1 };
            oldV1.GameKeys.MarginX = 305;
            oldV1.GameKeys.UseCustomPosition = false;
            oldV1.Appearance.MarginX = 50;
            oldV1.Appearance.MarginY = 30;
            Assert(ConfigService.MigrateIfNeeded(oldV1), "v1 config should migrate");
            Assert(oldV1.ConfigVersion == 4, "v1 upgrades straight to v4");
            Assert(oldV1.General.AutoSwitchInputMode && oldV1.General.SoftwareRendering, "v1 gets v2 flags");
            Assert(oldV1.GameKeys.MarginX == 20, "v1 MarginX reset to 20");
            Assert(oldV1.Appearance.MarginX == 50 && oldV1.Appearance.MarginY == 30, "v4 preserves custom non-default margins");
            Assert(oldV1.General.ShowKeycapStream && oldV1.Mouse.ShowIndicator, "v1 gets v3 restored visualizations");
        }

        private static void TestGamepadHasActiveInput()
        {
            var idle = new GamepadSnapshot(true, 0, "Xbox", "XInput", GamepadLayoutKind.Xbox,
                GamepadButton.None, 0.02f, -0.01f, 0f, 0f, 0.01f, 0f, 100);
            Assert(!GamepadService.HasActiveInput(in idle), "Idle connected controller is not active");

            var pressedBtn = idle with { Buttons = GamepadButton.South };
            Assert(GamepadService.HasActiveInput(in pressedBtn), "Button press counts as active");

            var tiltedStick = idle with { LeftStickX = 0.25f };
            Assert(GamepadService.HasActiveInput(in tiltedStick), "Stick tilt counts as active");

            var pulledTrigger = idle with { RightTrigger = 0.4f };
            Assert(GamepadService.HasActiveInput(in pulledTrigger), "Trigger pull counts as active");
        }

        private static void TestNoGamepadHidesGamepadKeepsKeyboard()
        {
            var cfg = new AppConfig();
            cfg.GameKeys.Enabled = true;
            cfg.Gamepad.Enabled = true;
            cfg.Gamepad.ShowOverlay = true;

            // Even with AutoSwitch ON and inputMode=Gamepad, disconnected hides gamepad & keeps keyboard
            cfg.General.AutoSwitchInputMode = true;
            var r1 = InputStateManager.ComputeHudVisibility(cfg, ActiveInputMode.Gamepad, hasConnectedGamepad: false, editMode: false, simulating: false);
            Assert(r1.ShowGameKeys && !r1.ShowGamepad, "Disconnected + AutoSwitch ON must show keyboard only");

            // Even with AutoSwitch OFF, disconnected hides gamepad & keeps keyboard
            cfg.General.AutoSwitchInputMode = false;
            var r2 = InputStateManager.ComputeHudVisibility(cfg, ActiveInputMode.Keyboard, hasConnectedGamepad: false, editMode: false, simulating: false);
            Assert(r2.ShowGameKeys && !r2.ShowGamepad, "Disconnected + AutoSwitch OFF must show keyboard only");

            // Connected + AutoSwitch ON + Gamepad mode shows gamepad only
            cfg.General.AutoSwitchInputMode = true;
            var r3 = InputStateManager.ComputeHudVisibility(cfg, ActiveInputMode.Gamepad, hasConnectedGamepad: true, editMode: false, simulating: false);
            Assert(!r3.ShowGameKeys && r3.ShowGamepad, "Connected + AutoSwitch ON + Gamepad mode shows gamepad only");

            // Connected + AutoSwitch OFF shows both
            cfg.General.AutoSwitchInputMode = false;
            var r4 = InputStateManager.ComputeHudVisibility(cfg, ActiveInputMode.Keyboard, hasConnectedGamepad: true, editMode: false, simulating: false);
            Assert(r4.ShowGameKeys && r4.ShowGamepad, "Connected + AutoSwitch OFF shows both");

            // Edit mode allows configuring both even without a controller plugged in
            var r5 = InputStateManager.ComputeHudVisibility(cfg, ActiveInputMode.Keyboard, hasConnectedGamepad: false, editMode: true, simulating: false);
            Assert(r5.ShowGameKeys && r5.ShowGamepad, "Edit mode shows both enabled panels");

            // Disconnect notification switches input mode back to Keyboard
            var mgr = new InputStateManager(cfg);
            mgr.NotifyGamepadActivity();
            Assert(mgr.CurrentInputMode == ActiveInputMode.Gamepad, "Switched to Gamepad");
            mgr.NotifyGamepadDisconnected();
            Assert(mgr.CurrentInputMode == ActiveInputMode.Keyboard, "Disconnect switches back to Keyboard");
        }

        private static void TestGameKeysPresetsAndRoundtrip()
        {
            var fps = GameKeysSettings.PresetFps();
            Assert(fps.Contains("KeyW") && fps.Contains("KeyC") && fps.Contains("LMB") && fps.Contains("MB4") && fps.Contains("MB5"), "FPS preset includes W, C, LMB, MB4, MB5");

            var minimal = GameKeysSettings.PresetMinimalWasd();
            Assert(minimal.Count == 6 && minimal.Contains("KeyW") && !minimal.Contains("Num1"), "Minimal preset is compact WASD only");

            var numpad = GameKeysSettings.PresetArrowsNumpad();
            Assert(numpad.Contains("UpArrow") && numpad.Contains("Kp0") && numpad.Contains("KpReturn"), "Arrows+Numpad preset includes arrows and numpad");

            var all = GameKeysSettings.PresetAll();
            Assert(all.Count >= 100 && all.Contains("F12") && all.Contains("MetaRight") && all.Contains("UpArrow") && all.Contains("Kp0") && all.Contains("KpReturn") && all.Contains("MB4") && all.Contains("MB5"),
                $"All preset must contain full 104-key + mouse side buttons, got {all.Count}");

            var cfg = new AppConfig();
            cfg.GameKeys.VisibleKeys = minimal;
            cfg.GameKeys.AutoHideWhenIdle = true;
            cfg.GameKeys.IdleHideSeconds = 12;
            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
            Assert(restored != null && restored.GameKeys.VisibleKeys.Count == 6 && restored.GameKeys.VisibleKeys.Contains("Space"), "VisibleKeys roundtrips through JSON");
            Assert(restored!.GameKeys.AutoHideWhenIdle && restored.GameKeys.IdleHideSeconds == 12, "GameKeys auto-hide fields roundtrip through JSON");
        }

        private static void TestGameKeysOverlayRendersKeyboard()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    // Verify every MainRows row sums to exactly 15.0u
                    for (int r = 0; r < KeyboardLayout.MainRows.Length; r++)
                    {
                        double sum = KeyboardLayout.MainRows[r].Sum(k => k.WidthUnits);
                        Assert(Math.Abs(sum - 15.0) < 1e-6, $"MainRows[{r}] width sum expected 15.0, got {sum}");
                    }

                    var ctrl = new GameKeysOverlayControl();
                    var presets = new (string Name, List<string> Keys, int MinKeys)[]
                    {
                        ("Default", GameKeysSettings.CreateDefaultVisibleKeys(), 15),
                        ("FPS", GameKeysSettings.PresetFps(), 15),
                        ("ActionRPG", GameKeysSettings.PresetActionRpg(), 20),
                        ("Minimal", GameKeysSettings.PresetMinimalWasd(), 6),
                        ("ArrowsNumpad", GameKeysSettings.PresetArrowsNumpad(), 15),
                        ("All", GameKeysSettings.PresetAll(), 90)
                    };

                    foreach (var (name, keys, minKeys) in presets)
                    {
                        var settings = new GameKeysSettings
                        {
                            Enabled = true,
                            ShowNumberRow = true,
                            ShowMouseButtons = true,
                            VisibleKeys = keys
                        };
                        ctrl.ApplyConfig(settings, editMode: false);
                        ctrl.Measure(new Size(2000, 2000));
                        Assert(ctrl.RenderedKeyCount >= minKeys, $"{name}: expected >= {minKeys} rendered keys, got {ctrl.RenderedKeyCount}");
                        if (name != "Minimal")
                        {
                            Assert(ctrl.DesiredSize.Width > 180, $"{name}: expected width > 180, got {ctrl.DesiredSize.Width}");
                        }

                        // Non-overlap check within main block / preset keys
                        if (name == "FPS")
                        {
                            var esc = ctrl.GetKeyBounds("Escape")!.Value;
                            var n1 = ctrl.GetKeyBounds("Num1")!.Value;
                            var kw = ctrl.GetKeyBounds("KeyW")!.Value;
                            var ka = ctrl.GetKeyBounds("KeyA")!.Value;
                            var ks = ctrl.GetKeyBounds("KeyS")!.Value;
                            var kd = ctrl.GetKeyBounds("KeyD")!.Value;
                            var kc = ctrl.GetKeyBounds("KeyC")!.Value;
                            var kf = ctrl.GetKeyBounds("KeyF")!.Value;
                            var sp = ctrl.GetKeyBounds("Space")!.Value;

                            Assert(Math.Abs(esc.Top - n1.Top) < 0.5 && esc.Left < n1.Left, "FPS: Escape tucked left of Num1 on same row");
                            Assert(kw.Left > ka.Left && kw.Left < kd.Left, "FPS: KeyW aligned between KeyA and KeyD");
                            Assert(kc.Left > ks.Left, "FPS: KeyC aligned below KeyD/KeyF, not KeyS");
                            Assert(Math.Abs((sp.Left + sp.Width) - (kf.Left + kf.Width)) < 15, "FPS: Spacebar right edge aligns near KeyF");
                        }

                        if (name == "ArrowsNumpad")
                        {
                            var plus = ctrl.GetKeyBounds("KpPlus")!.Value;
                            var ret = ctrl.GetKeyBounds("KpReturn")!.Value;
                            Assert(plus.Height > 50, $"ArrowsNumpad: KpPlus expected 2u height > 50, got {plus.Height}");
                            Assert(ret.Height > 50, $"ArrowsNumpad: KpReturn expected 2u height > 50, got {ret.Height}");
                        }

                        // Check zero pair overlaps for keys inside the same block
                        var blocks = new[] { KeyboardLayout.MainRows, KeyboardLayout.NavRows, KeyboardLayout.NumpadRows };
                        foreach (var block in blocks)
                        {
                            var bIds = block.SelectMany(r => r).Where(k => !k.IsSpacer && !string.IsNullOrEmpty(k.Id)).Select(k => k.Id).ToList();
                            var rects = bIds.Select(id => (id, b: ctrl.GetKeyBounds(id))).Where(t => t.b.HasValue).Select(t => (t.id, r: t.b!.Value)).ToList();
                            for (int i = 0; i < rects.Count; i++)
                            {
                                for (int j = i + 1; j < rects.Count; j++)
                                {
                                    var a = rects[i].r;
                                    var b = rects[j].r;
                                    bool overlapX = a.Left + 0.5 < b.Left + b.Width && b.Left + 0.5 < a.Left + a.Width;
                                    bool overlapY = a.Top + 0.5 < b.Top + b.Height && b.Top + 0.5 < a.Top + a.Height;
                                    Assert(!(overlapX && overlapY), $"{name}: keys {rects[i].id} and {rects[j].id} overlap!");
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }


        private static void TestKeycapStreamWindowSizing()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using var keeper = new OverlayTopmostKeeper();
                    var win = new KeycapStreamWindow(keeper);
                    var cfg = new AppConfig();
                    cfg.General.ShowKeycapStream = true;
                    var now = Environment.TickCount64;
                    var groups = new List<KeyGroup>
                    {
                        new KeyGroup
                        {
                            Id = 1,
                            CreatedAtMs = now,
                            Keys = new List<KeyEventItem> { new KeyEventItem("ControlLeft", now), new KeyEventItem("KeyC", now) }
                        }
                    };
                    var screen = DisplayService.GetPrimaryDisplay();
                    win.Render(groups, new[] { "ControlLeft", "KeyC" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                    Assert(win.Width > 80 && win.Height > 30, $"KeycapStreamWindow must size above 80x30, got {win.Width}x{win.Height}");
                    win.Close();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }


        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct WindowBounds
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool GetWindowRect(IntPtr window, out WindowBounds bounds);

        private static void TestKeycapStreamChordLayout()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using var keeper = new OverlayTopmostKeeper();
                    var window = new KeycapStreamWindow(keeper);
                    try
                    {
                        var screen = DisplayService.GetPrimaryDisplay();
                        var area = screen.WorkingArea;
                        var cfg = new AppConfig();
                        cfg.General.ShowKeycapStream = true;
                        cfg.Appearance.Animation = "fade";
                        cfg.Appearance.KeycapEffect = "rainbow-rim";
                        cfg.Appearance.KeycapStyle = "minimal";
                        cfg.Appearance.UseCustomPosition = true;
                        cfg.Keycap.TransparentFill = true;
                        cfg.Keycap.TransparentMaterial = "liquid-glass";
                        cfg.Keycap.FontSize = 24;
                        cfg.Keycap.IconAlignment = "center";

                        window.Show();
                        var dpi = VisualTreeHelper.GetDpi(window);
                        cfg.Appearance.CustomX = area.Width / (2 * dpi.DpiScaleX);
                        cfg.Appearance.CustomY = area.Height / dpi.DpiScaleY - 48;

                        long now = Environment.TickCount64;
                        var names = new[] { "KeyW", "ControlLeft", "Space", "KeyD", "ShiftLeft" };
                        var group = new KeyGroup
                        {
                            Id = 17,
                            CreatedAtMs = now,
                            Keys = new List<KeyEventItem> { new(names[0], now) }
                        };
                        void Render() => window.Render(new[] { group }, group.Keys.Select(key => key.Name).ToArray(),
                            cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        Render();

                        var host = (StackPanel)window.FindName("KeycapStreamHost");
                        var root = (Border)window.GetGroupVisualRoot(group.Id)!;
                        var layers = (Grid)root.Child;
                        var panel = (StackPanel)((Border)layers.Children[1]).Child;
                        var firstKey = (KeycapControl)panel.Children[0];
                        var firstSize = firstKey.RenderSize;
                        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                        Assert(GetWindowRect(hwnd, out var initialBounds), "Get initial popup bounds");
                        Assert(firstSize.Width > 0 && firstSize.Height > 0, "First key must have been arranged");

                        foreach (var name in names.Skip(1))
                        {
                            group.Keys.Add(new KeyEventItem(name, now));
                            Render();
                            Assert(GetWindowRect(hwnd, out var bounds), "Get popup bounds after growing the chord");
                            Assert(bounds.Width == initialBounds.Width && bounds.Height == initialBounds.Height,
                                "Adding a key must fit into the existing popup surface");
                            Assert(Math.Abs(firstKey.ActualWidth - firstSize.Width) <= 1 &&
                                   Math.Abs(firstKey.ActualHeight - firstSize.Height) <= 1,
                                "The plain W key must keep its dimensions alongside icon keys");
                            var start = root.PointToScreen(new Point(0, 0));
                            var end = root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight));
                            Assert(start.X >= bounds.Left && end.X <= bounds.Right && start.Y >= bounds.Top && end.Y <= bounds.Bottom,
                                "The first layout of a larger chord must fit inside the native window");
                            Assert(Math.Abs((start.X + end.X) / 2 - (area.Left + area.Width / 2.0)) <= 2,
                                "Appending keys must keep the chosen center anchor");
                        }

                        cfg.Appearance.CustomX = 5;
                        Render();
                        var edge = host.PointToScreen(new Point(0, 0));
                        Assert(edge.X >= area.Left - 1 && edge.X < area.Left + 40 * dpi.DpiScaleX,
                            "Transparent space must not force the keys away from the chosen screen edge");

                        cfg.Keycap.ShowPressCount = false;
                        cfg.Appearance.Animation = "none";
                        cfg.Appearance.KeycapEffect = "none";
                        group.Keys.Clear();
                        group.Keys.Add(new KeyEventItem("ControlLeft", now));
                        for (int i = 0; i < 100; i++)
                        {
                            var tap = new KeyEventItem("KeyU", now + i);
                            if (i != 99) tap.Release(now + i);
                            group.Keys.Add(tap);
                        }
                        Render();
                        root = (Border)window.GetGroupVisualRoot(group.Id)!;
                        layers = (Grid)root.Child;
                        panel = (StackPanel)((Border)layers.Children[1]).Child;
                        Assert(panel.Children.Count == 101, "Split taps must bind separate controls");
                        Assert(panel.Children[0].Visibility == Visibility.Visible &&
                               panel.Children[100].Visibility == Visibility.Visible, "Preserve Ctrl and the latest U");
                        Assert(root.ActualWidth * dpi.DpiScaleX <= area.Width, "A long run of taps should fit the monitor");
                    }
                    finally
                    {
                        window.Close();
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestMouseButtonReconciliation()
        {
            var cfg = new AppConfig();
            var mgr = new InputStateManager(cfg);
            mgr.OnMouseButtonPress(MouseButtonKind.Forward, 100);
            Assert(mgr.HasActiveMouseButtons && mgr.PressedMouseButtons.Contains(MouseButtonKind.Forward), "Forward button pressed");

            // While physically held, reconciliation keeps it pressed
            Assert(!mgr.ReconcileMouseButtons(_ => true, 150), "Held button must not be cleared");
            Assert(mgr.PressedMouseButtons.Contains(MouseButtonKind.Forward), "Forward still pressed");

            // When physically released (missed WM_XBUTTONUP), reconciliation clears it cleanly
            Assert(mgr.ReconcileMouseButtons(_ => false, 200), "Stale button must be cleared");
            Assert(!mgr.HasActiveMouseButtons && mgr.PressedMouseButtons.Count == 0, "PressedMouseButtons empty after reconcile");
        }

        private static void TestGamepadSilhouetteRenders()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var gp = new GamepadSilhouetteControl();
                    var snap = new GamepadSnapshot(
                        true, 0, "Xbox Controller", "XInput", GamepadLayoutKind.Xbox,
                        GamepadButton.South | GamepadButton.LB | GamepadButton.RB | GamepadButton.LT | GamepadButton.RT,
                        0.4f, -0.3f, 0f, 0f, 1.0f, 1.0f, 500);

                    gp.ApplySettings(new GamepadSettings { Theme = "dark", Layout = "auto" });
                    gp.UpdateSnapshot(in snap);
                    gp.Measure(new Size(400, 300));
                    Assert(gp.DesiredSize.Width >= 280 && gp.DesiredSize.Height >= 180, $"Unexpected dark size {gp.DesiredSize}");

                    gp.ApplySettings(new GamepadSettings { Theme = "light", Layout = "playstation" });
                    gp.UpdateSnapshot(in snap);
                    gp.Measure(new Size(400, 300));
                    Assert(gp.DesiredSize.Width >= 280 && gp.DesiredSize.Height >= 180, $"Unexpected light size {gp.DesiredSize}");
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestTelemetryHoldIntervalAndCleanup()
        {
            string tempDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_tel_test_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempDir);
            try
            {
                string dbPath = System.IO.Path.Combine(tempDir, "telemetry.jsonl");
                string csvPath = System.IO.Path.Combine(tempDir, "export.csv");
                string cfgPath = System.IO.Path.Combine(tempDir, "config.json");
                var cfgSvc = new ConfigService(cfgPath);
                cfgSvc.Current.Telemetry.RetentionDays = 7;
                cfgSvc.Current.Telemetry.MaxRecords = 10;

                long ticks = 0;
                const long freq = 1000; // 1 tick = 1 ms for crystal-clear deterministic assertions
                DateTime nowUtc = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
                string currentApp = "GameA";

                using (var tel = new InputTelemetryService(
                    cfgSvc,
                    dbPath,
                    () => (currentApp, currentApp + " Window"),
                    () => ticks,
                    freq,
                    () => nowUtc))
                {
                    // Press 1: GameA / KeyW at t=0, hold 120ms
                    tel.RecordPress("Keyboard", "KeyW");
                    tel.RecordPress("Keyboard", "KeyW"); // duplicate repeat ignored
                    ticks = 120;
                    tel.RecordRelease("Keyboard", "KeyW");

                    // Press 2: GameA / KeyD at t=250, hold 80ms (intervalAny=250, intervalSame=null)
                    ticks = 250;
                    tel.RecordPress("Keyboard", "KeyD");
                    ticks = 330;
                    tel.RecordRelease("Keyboard", "KeyD");

                    // Press 3: GameA / KeyW at t=400, hold 100ms (intervalAny=150, intervalSame=400)
                    ticks = 400;
                    tel.RecordPress("Keyboard", "KeyW");
                    ticks = 500;
                    tel.RecordRelease("Keyboard", "KeyW");

                    // Press 4: GameB / Left at t=600, hold 50ms
                    currentApp = "GameB";
                    ticks = 600;
                    tel.RecordPress("Mouse", "Left");
                    ticks = 650;
                    tel.RecordRelease("Mouse", "Left");

                    // Check GameA query
                    var (sumA, recA) = tel.Query("GameA", null, 50);
                    Assert(sumA.Count == 3, $"GameA count expected 3, got {sumA.Count}");
                    AssertNear((float)sumA.AvgHoldMs, 100f, 0.2f, "GameA AvgHoldMs");
                    AssertNear((float)sumA.AvgIntervalMs, 200f, 0.2f, "GameA AvgIntervalMs");
                    var latestW = recA.First(r => r.KeyName == "KeyW");
                    AssertNear((float)latestW.HoldMs, 100f, 0.1f, "latest KeyW HoldMs");
                    Assert(latestW.IntervalAnyMs.HasValue && Math.Abs(latestW.IntervalAnyMs.Value - 150) < 0.2, "latest KeyW IntervalAnyMs=150");
                    Assert(latestW.IntervalSameKeyMs.HasValue && Math.Abs(latestW.IntervalSameKeyMs.Value - 400) < 0.2, "latest KeyW IntervalSameKeyMs=400");

                    // Check apps list & CSV export
                    var apps = tel.GetRecordedApps();
                    Assert(apps.Count == 2 && apps.Contains("GameA") && apps.Contains("GameB"), "Recorded apps contains GameA & GameB");
                    tel.ExportCsv(csvPath, "GameA", null);
                    var csvLines = System.IO.File.ReadAllLines(csvPath);
                    Assert(csvLines.Length == 4, $"CSV expected header + 3 rows, got {csvLines.Length}");

                    // Flush and add an expired record (10 days old) + verify reload pruning
                    tel.Flush();
                    string expiredLine = "{\"timestampUtc\":\"2026-12-01T00:00:00Z\",\"appName\":\"OldApp\",\"windowTitle\":\"\",\"device\":\"Keyboard\",\"keyName\":\"KeyZ\",\"holdMs\":50}\n";
                    System.IO.File.AppendAllText(dbPath, expiredLine);
                }

                // Reload in fresh instance -> expired record must be pruned automatically
                using (var tel2 = new InputTelemetryService(cfgSvc, dbPath, () => ("GameA", ""), () => 0, freq, () => nowUtc))
                {
                    tel2.LoadAndPrune();
                    var (sumAll, _) = tel2.Query("__ALL__", null, 50);
                    Assert(sumAll.Count == 4, $"Reloaded telemetry should prune expired OldApp and keep 4 records, got {sumAll.Count}");
                    Assert(!tel2.GetRecordedApps().Contains("OldApp"), "OldApp pruned");
                }
            }
            finally
            {
                try { System.IO.Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }

        private static void TestConfigTelemetryRoundtrip()
        {
            var cfg = new AppConfig();
            cfg.General.StartWithWindows = true;
            cfg.General.HideHudOnStartup = true;
            cfg.Telemetry.Enabled = false;
            cfg.Telemetry.RecordGamepad = false;
            cfg.Telemetry.RetentionDays = 14;
            cfg.Telemetry.MaxRecords = 50000;
            cfg.Telemetry.MaxFileSizeMb = 12;

            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
            Assert(restored != null, "Deserialized config not null");
            Assert(restored!.General.StartWithWindows && restored.General.HideHudOnStartup, "Startup & HideHudOnStartup preserved");
            Assert(!restored.Telemetry.Enabled && !restored.Telemetry.RecordGamepad, "Telemetry toggles preserved");
            Assert(restored.Telemetry.RetentionDays == 14 && restored.Telemetry.MaxRecords == 50000 && restored.Telemetry.MaxFileSizeMb == 12,
                "Telemetry limits preserved");
        }

        private static void TestKeyboardLayoutNormalize()
        {
            var normalized = KeyboardLayout.NormalizeKeyList(new[] { "Shift", "Ctrl", "ShiftLeft", "MB4", "mb4", "KeyW", "" });
            Assert(normalized.Contains("ShiftLeft") && !normalized.Contains("Shift"), "Shift normalized to ShiftLeft");
            Assert(normalized.Contains("ControlLeft") && !normalized.Contains("Ctrl"), "Ctrl normalized to ControlLeft");
            Assert(normalized.Count(k => k.Equals("ShiftLeft", StringComparison.OrdinalIgnoreCase)) == 1, "ShiftLeft deduplicated");
            Assert(normalized.Count(k => k.Equals("MB4", StringComparison.OrdinalIgnoreCase)) == 1, "MB4 deduplicated");
        }

        private static void TestVirtualDisplayDetectionAndResolution()
        {
            Assert(DisplayService.IsVirtualDisplayMetadata("Virtual Display Driver", "Generic PnP Monitor", "MONITOR\\MTT1337"), "MTT VDD detected");
            Assert(DisplayService.IsVirtualDisplayMetadata("SudoMaker Virtual Display Adapter", "", ""), "SudoMaker/Apollo detected");
            Assert(DisplayService.IsVirtualDisplayMetadata("IddSampleDriver Device", "", ""), "IddSampleDriver detected");
            Assert(DisplayService.IsVirtualDisplayMetadata("Parsec Virtual Display Adapter", "", ""), "Parsec detected");
            Assert(!DisplayService.IsVirtualDisplayMetadata("NVIDIA GeForce RTX 4090", "LG UltraGear", "MONITOR\\GSM5B82"), "Real NVIDIA GPU must NOT be flagged virtual");
            Assert(!DisplayService.IsVirtualDisplayMetadata("AMD Radeon RX 7900 XTX", "Dell U2723QE", "MONITOR\\DEL4225"), "Real AMD GPU must NOT be flagged virtual");

            var primary = new DisplayInfo(@"\\.\DISPLAY1", 1, "Main", "NVIDIA GeForce RTX 4090", "MON1", true, false,
                new DisplayRect(0, 0, 2560, 1440), new DisplayRect(0, 0, 2560, 1400));
            var secondary = new DisplayInfo(@"\\.\DISPLAY2", 2, "Side", "NVIDIA GeForce RTX 4090", "MON2", false, false,
                new DisplayRect(2560, 0, 1920, 1080), new DisplayRect(2560, 0, 1920, 1040));
            var virt = new DisplayInfo(@"\\.\DISPLAY3", 3, "VDD", "SudoMaker Virtual Display", "MTT1", false, true,
                new DisplayRect(4480, 0, 1920, 1080), new DisplayRect(4480, 0, 1920, 1080));

            var noVirtList = new[] { primary, secondary };
            var allList = new[] { primary, secondary, virt };

            var rPrimary = DisplayService.ResolveDisplay("primary", allList);
            Assert(!rPrimary.Unavailable && rPrimary.Display == primary, "primary resolves primary");

            var rAutoVirt = DisplayService.ResolveDisplay("auto-virtual", allList);
            Assert(!rAutoVirt.Unavailable && rAutoVirt.Display == virt, "auto-virtual prefers virtual display");

            var rAutoVirtFallback = DisplayService.ResolveDisplay("auto-virtual", noVirtList);
            Assert(!rAutoVirtFallback.Unavailable && rAutoVirtFallback.Display == secondary, "auto-virtual falls back to secondary");

            var rVirtOnlyMissing = DisplayService.ResolveDisplay("virtual-only", noVirtList);
            Assert(rVirtOnlyMissing.Unavailable && rVirtOnlyMissing.Display == null, "virtual-only reports unavailable when absent");

            var rVirtOnlyPresent = DisplayService.ResolveDisplay("virtual-only", allList);
            Assert(!rVirtOnlyPresent.Unavailable && rVirtOnlyPresent.Display == virt, "virtual-only picks virtual display when present");

            var rSec = DisplayService.ResolveDisplay("secondary", allList);
            Assert(!rSec.Unavailable && rSec.Display == secondary, "secondary picks non-primary");

            var rExact = DisplayService.ResolveDisplay(@"\\.\DISPLAY3", allList);
            Assert(!rExact.Unavailable && rExact.Display == virt, "exact deviceName resolves");
        }

        private static void TestEffects()
        {
            string[] ids = { "shimmer", "pulse", "ripple", "double-ripple", "impact", "sparks", "rainbow-rim", "aurora", "orbit", "stars" };
            foreach (var id in ids)
                Assert(EffectPicker.Normalize(id) == id, "Single effects must keep their original IDs");
            for (int mask = 0; mask < (1 << ids.Length); mask++)
            {
                string raw = string.Join(",", ids.Where((id, i) => (mask & (1 << i)) != 0));
                string normalized = EffectPicker.Normalize(raw);
                var enabled = normalized.Split(',');
                Assert(normalized == EffectPicker.Normalize(normalized), "Effect normalization is stable");
                Assert(!enabled.Contains("ripple") || !enabled.Contains("double-ripple"), "Only one wave animator");
                Assert(!enabled.Contains("impact") || !enabled.Intersect(new[] { "ripple", "double-ripple", "pulse" }).Any(), "Impact owns pulse and wave");
                foreach (var id in new[] { "orbit", "stars", "rainbow-rim", "aurora", "sparks", "shimmer" })
                    Assert(raw.Contains(id) == enabled.Contains(id), $"Independent layer {id} must survive");
            }
            Assert(EffectPicker.Normalize("impact,pulse") == "pulse", "Latest selection wins");
            var cfg = new AppConfig();
            cfg.Appearance.KeycapEffect = "rainbow-rim,stars";
            cfg.GameKeys.Effects = "orbit,aurora";
            cfg.Gamepad.Effects = "stars,ripple";
            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg))!;
            Assert(restored.Appearance.KeycapEffect == cfg.Appearance.KeycapEffect &&
                   restored.GameKeys.Effects == cfg.GameKeys.Effects && restored.Gamepad.Effects == cfg.Gamepad.Effects,
                "Each HUD persists its own combination");
        }

        private static void TestMascotControlAndHandClassification()
        {
            Assert(MascotOverlayControl.ClassifyKeyHand("KeyW").IsLeftHand, "KeyW is left hand");
            Assert(MascotOverlayControl.ClassifyKeyHand("ShiftLeft").IsLeftHand, "ShiftLeft is left hand");
            Assert(MascotOverlayControl.ClassifyKeyHand("Space").IsLeftHand, "Space is left hand");
            Assert(!MascotOverlayControl.ClassifyKeyHand("KeyP").IsLeftHand, "KeyP is right hand");
            Assert(!MascotOverlayControl.ClassifyKeyHand("Return").IsLeftHand, "Return is right hand");
            Assert(!MascotOverlayControl.ClassifyKeyHand("UpArrow").IsLeftHand, "UpArrow is right hand");
            Assert(!MascotOverlayControl.ClassifyKeyHand("Kp5").IsLeftHand, "Kp5 is right hand");

            string spriteDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_sprite_test_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(spriteDir);
            try
            {
                // Valid 1x1 transparent PNG bytes
                byte[] tinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(spriteDir, "idle.png"), tinyPng);

                Exception? error = null;
                var thread = new Thread(() =>
                {
                    try
                    {
                        var ctrl = new MascotOverlayControl();
                        foreach (var theme in new[] { "classic-cat", "cyber-cat", "shiba" })
                        {
                            ctrl.ApplyConfig(new MascotSettings { Theme = theme, AccentColor = "#FF7AA2" }, editMode: false);
                            ctrl.Measure(new Size(400, 300));
                            Assert(ctrl.DesiredSize.Width >= 240 && ctrl.DesiredSize.Height >= 180, $"Mascot theme {theme} size {ctrl.DesiredSize}");
                        }

                        var tiles = ((Canvas)ctrl.FindName("KeyDeck")).Children.Cast<Border>().ToArray();
                        var rotation = (RotateTransform)((Canvas)ctrl.FindName("KeyboardProp")).RenderTransform;
                        Assert(rotation.Angle == 180 && tiles.Length == 61, "Rotate the whole ANSI board exactly once");
                        Assert(tiles.All(k => k.Child.RenderTransform.Value.IsIdentity), "Labels inherit the board rotation");
                        var w = MascotKeyboard.Keys.Single(k => k.Id == "KeyW");
                        var p = MascotKeyboard.Keys.Single(k => k.Id == "KeyP");
                        var space = MascotKeyboard.Keys.Single(k => k.Id == "Space");
                        Assert(w.X < p.X && space.Y > w.Y, "Source layout is upright");
                        var wCenter = rotation.Transform(new Point(w.X + w.Width / 2, w.Y));
                        var pCenter = rotation.Transform(new Point(p.X + p.Width / 2, p.Y));
                        Assert(wCenter.X > pCenter.X && wCenter.Y > rotation.Transform(new Point(space.X, space.Y)).Y, "Keyboard faces the pet");
                        Assert(MascotKeyboard.Keys.Single(k => k.Id == "KeyA").X > MascotKeyboard.Keys.Single(k => k.Id == "KeyQ").X &&
                               space.Width > w.Width * 6, "Staggered keys and full spacebar width");
                        string[] LitKeys() => tiles.Where(k => k.Opacity == 1).Select(k => ((TextBlock)k.Child).Text).ToArray();
                        long now = Environment.TickCount64;
                        ctrl.UpdateInputState(new[] { "KeyW" }, Array.Empty<MouseButtonKind>(), 0, 0.3, 0.4, ActiveInputMode.Keyboard, null, now);
                        Assert(ctrl.CurrentPoseName == "left", $"Expected left pose, got {ctrl.CurrentPoseName}");

                        Assert(LitKeys().SequenceEqual(new[] { "W" }), "Only W lights up");
                        ctrl.TickAnimation(now + 150);
                        Assert(ctrl.CurrentPoseName == "left", "Held key keeps its pose");
                        ctrl.UpdateInputState(new[] { "KeyW", "KeyJ" }, Array.Empty<MouseButtonKind>(), 0, 0.3, 0.4, ActiveInputMode.Keyboard, null, now + 155);
                        Assert(LitKeys().SequenceEqual(new[] { "W", "J" }), "Two keys light independently");
                        ctrl.UpdateInputState(Array.Empty<string>(), new[] { MouseButtonKind.Left }, 0, 0.3, 0.4, ActiveInputMode.Keyboard, null, now + 170);
                        var left = (System.Windows.Shapes.Path)ctrl.FindName("MiniMouseLmb");
                        var right = (System.Windows.Shapes.Path)ctrl.FindName("MiniMouseRmb");
                        var mouseRotation = ((Canvas)ctrl.FindName("MouseShell")).RenderTransform;
                        var leftBounds = mouseRotation.TransformBounds(left.Data.Bounds);
                        Assert(leftBounds.Left > mouseRotation.TransformBounds(right.Data.Bounds).Left && leftBounds.Top >= 160, "Mouse faces the pet");
                        Assert(left.Fill != right.Fill && LitKeys().Length == 0, "Mouse click does not light the keyboard");

                        ctrl.UpdateInputState(new[] { "KeyP" }, Array.Empty<MouseButtonKind>(), 0, 0.7, 0.4, ActiveInputMode.Keyboard, null, now + 200);
                        Assert(ctrl.CurrentPoseName == "right", $"Expected right pose, got {ctrl.CurrentPoseName}");

                        var gp = new GamepadSnapshot(true, 0, "Xbox", "XInput", GamepadLayoutKind.Xbox, GamepadButton.South, 0, 0, 0, 0, 0, 0, now);
                        ctrl.UpdateInputState(Array.Empty<string>(), Array.Empty<MouseButtonKind>(), 0, 0.5, 0.5, ActiveInputMode.Gamepad, gp, now + 400);
                        Assert(ctrl.CurrentPoseName == "gamepad", $"Expected gamepad pose, got {ctrl.CurrentPoseName}");

                        ctrl.ApplyConfig(new MascotSettings { CustomSpriteDir = spriteDir }, editMode: false);
                        Assert(ctrl.IsUsingCustomSprites, "Custom sprite directory should activate custom sprites");
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
                if (error != null) throw error;
            }
            finally
            {
                try { System.IO.Directory.Delete(spriteDir, recursive: true); } catch { }
            }
        }

        private static void TestObsServerHttpAndSse()
        {
            using var server = new ObsServerService();
            int port = 0;
            for (int candidate = 29876; candidate < 29896; candidate++)
            {
                if (server.Start(candidate))
                {
                    port = candidate;
                    break;
                }
            }
            Assert(port > 0 && server.IsRunning, "ObsServerService failed to bind a loopback test port");

            var sample = ObsInputSnapshot.Empty with { PressedKeys = new[] { "KeyW" }, MascotTheme = "cyber-cat" };
            server.PublishSnapshot(sample);

            using var handler = new System.Net.Http.SocketsHttpHandler { UseProxy = false };
            using var http = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            foreach (var route in new[] { "/", "/bongo", "/keys", "/gamepad", "/keycaps", "/state" })
            {
                System.Net.Http.HttpResponseMessage resp;
                try
                {
                    resp = http.GetAsync($"http://127.0.0.1:{port}{route}").GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    throw new Exception($"GET {route} on port {port} failed: {ex.Message} | inner={ex.InnerException?.GetType().Name}: {ex.InnerException?.Message} | serverLastError={server.LastError}");
                }
                using var respGuard = resp;
                Assert(resp.IsSuccessStatusCode, $"GET {route} expected 200, got {resp.StatusCode}");
                string body = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if (route == "/bongo")
                    Assert(body.Contains("KeyDeck") && body.Contains("KeyW") && !body.Contains("__LAYOUT__") &&
                           body.Contains("requestAnimationFrame") && body.Contains("rotate(180 ") && body.Contains("mouseGrip"), "Browser source uses the shared keyboard layout and frame animation");
                if (route == "/state")
                {
                    Assert(body.Contains("KeyW", StringComparison.Ordinal), "/state must include KeyW");
                    Assert(body.Contains("gameKeysLayout", StringComparison.Ordinal) && body.Contains("\"blocks\"", StringComparison.Ordinal), "/state must include exact gameKeysLayout blocks");
                }
                else if (route != "/")
                {
                    Assert(body.Contains("transparent", StringComparison.OrdinalIgnoreCase) && body.Contains("EventSource", StringComparison.Ordinal),
                        $"{route} must be transparent SSE page");
                }
            }

            // Test SSE initial frame
            using (var sseResp = http.GetAsync($"http://127.0.0.1:{port}/events", System.Net.Http.HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
            {
                Assert(sseResp.IsSuccessStatusCode, "GET /events expected 200");
                using var stream = sseResp.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                using var reader = new System.IO.StreamReader(stream);
                string? line = reader.ReadLine();
                Assert(line != null && line.StartsWith("data:", StringComparison.Ordinal) && line.Contains("KeyW", StringComparison.Ordinal),
                    $"Expected initial SSE data line with KeyW, got: {line}");
            }

            server.Stop();
            Assert(!server.IsRunning && server.ConnectedClientCount == 0, "Stop must clear running state and clients");
        }

        private static void TestConfigObsMascotVirtualRoundtrip()
        {
            var cfg = new AppConfig();
            cfg.Appearance.StreamingMonitorMode = "virtual-only";
            cfg.Obs.Enabled = true;
            cfg.Obs.Port = 20480;
            cfg.Obs.HideDesktopWhenObsConnected = true;
            cfg.Mascot.Enabled = true;
            cfg.Mascot.Theme = "shiba";
            cfg.Mascot.Scale = 1.25;
            cfg.Mascot.Opacity = 0.85;
            cfg.Mascot.AccentColor = "#FF7AA2";
            cfg.Mascot.FollowMouseOnPad = false;
            cfg.Mascot.SwitchToGamepadPose = false;
            cfg.Mascot.ShowKeyBadge = false;
            cfg.Mascot.CustomSpriteDir = @"C:\Sprites\Cat";
            cfg.Mascot.AutoHideWhenIdle = true;
            cfg.Mascot.IdleHideSeconds = 9;

            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
            Assert(restored != null, "Restored config must not be null");
            Assert(restored!.Appearance.StreamingMonitorMode == "virtual-only", "StreamingMonitorMode preserved");
            Assert(restored.Obs.Enabled && restored.Obs.Port == 20480 && restored.Obs.HideDesktopWhenObsConnected, "ObsSettings preserved");
            Assert(restored.Mascot.Enabled && restored.Mascot.Theme == "shiba" && Math.Abs(restored.Mascot.Scale - 1.25) < 1e-6, "Mascot core preserved");
            Assert(restored.Mascot.AccentColor == "#FF7AA2" && !restored.Mascot.FollowMouseOnPad && !restored.Mascot.ShowKeyBadge, "Mascot flags preserved");
            Assert(restored.Mascot.CustomSpriteDir == @"C:\Sprites\Cat" && restored.Mascot.AutoHideWhenIdle && restored.Mascot.IdleHideSeconds == 9, "Mascot extra preserved");
        }

        private static void TestMouseMoveTrackingDuringWheelScroll()
        {
            var cfg = new AppConfig();
            cfg.Mouse.ShowClicks = false;
            cfg.Mouse.KeepHighlight = false;
            cfg.Mouse.ShowIndicator = true;
            cfg.Mouse.KeepIndicator = false;
            cfg.Mascot.Enabled = false;
            cfg.Obs.Enabled = false;

            var mgr = new InputStateManager(cfg);
            Assert(!mgr.NeedsMouseMoveTracking(cfg), "Idle should not track mouse move");

            mgr.OnMouseWheel(120, 1000);
            Assert(mgr.NeedsMouseMoveTracking(cfg), "Wheel scroll must enable mouse move tracking");

            mgr.Tick(1400);
            Assert(!mgr.NeedsMouseMoveTracking(cfg), "Expired wheel scroll should disable mouse move tracking");

            Assert(mgr.NeedsMouseMoveTracking(cfg, obsClientsConnected: false, mousePopupVisible: true),
                "Visible mouse popup must keep tracking mouse move during fade-out");
        }

        private static void TestElevatedTaskXmlGeneration()
        {
            string xml = StartupService.BuildElevatedTaskXml(@"C:\Apps\Keyviz\Keyviz.exe", @"PC\User");
            var doc = System.Xml.Linq.XDocument.Parse(xml);
            System.Xml.Linq.XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            Assert(doc.Root?.Element(ns + "Principals")?.Element(ns + "Principal")?.Element(ns + "RunLevel")?.Value == "HighestAvailable", "RunLevel must be HighestAvailable");
            Assert(doc.Root?.Element(ns + "Settings")?.Element(ns + "ExecutionTimeLimit")?.Value == "PT0S", "ExecutionTimeLimit must be PT0S");
            Assert(doc.Root?.Element(ns + "Settings")?.Element(ns + "DisallowStartIfOnBatteries")?.Value == "false", "Must run on battery");
            Assert(doc.Root?.Element(ns + "Actions")?.Element(ns + "Exec")?.Element(ns + "Command")?.Value == @"C:\Apps\Keyviz\Keyviz.exe", "Command matches exePath");
            Assert(doc.Root?.Element(ns + "Actions")?.Element(ns + "Exec")?.Element(ns + "WorkingDirectory")?.Value == @"C:\Apps\Keyviz", "WorkingDirectory matches parent folder");
        }

        private static void TestIpcPipeServerCrossPrivilegeCreation()
        {
            string testPipe = "Keyviz_Test_IPC_" + Guid.NewGuid().ToString("N");
            using var server = SingleInstanceIpcService.CreatePipeServerStream(testPipe);
            string? received = null;
            var waitTask = System.Threading.Tasks.Task.Run(() =>
            {
                server.WaitForConnection();
                using var reader = new System.IO.StreamReader(server, System.Text.Encoding.UTF8);
                received = reader.ReadToEnd();
            });

            bool sent = SingleInstanceIpcService.TrySendCommand("ping", 1500, testPipe);
            Assert(sent, "TrySendCommand must succeed");
            Assert(waitTask.Wait(2000), "Pipe server wait timed out");
            Assert(received == "ping", $"Expected 'ping', got '{received}'");
        }

        private static void TestGameDetectorAndInGameSuppression()
        {
            Assert(GameDetectorService.EvaluateIsInGame("YuanShen", false, true, ""), "Borderless fullscreen game detected");
            Assert(GameDetectorService.EvaluateIsInGame("cs2", true, false, ""), "D3D fullscreen game detected");
            Assert(!GameDetectorService.EvaluateIsInGame("msedge", false, true, ""), "Fullscreen browser excluded");
            Assert(!GameDetectorService.EvaluateIsInGame("explorer", false, true, ""), "Desktop excluded");
            Assert(GameDetectorService.EvaluateIsInGame("MyWindowedGame", false, false, "YuanShen, MyWindowedGame.exe"), "Custom whitelist matches windowed game");

            var cfg = new AppConfig();
            cfg.Mouse.KeepIndicator = true;
            cfg.Mascot.Enabled = false;
            cfg.General.HideDesktopOverlaysInGame = true;
            cfg.General.GameProcessWhitelist = "YuanShen, cs2";

            var mgr = new InputStateManager(cfg);
            Assert(!mgr.NeedsMouseMoveTracking(cfg, obsClientsConnected: false, mousePopupVisible: false, desktopOverlaysSuppressed: true),
                "Mouse move tracking bypassed while desktop overlays are suppressed in-game");

            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
            Assert(restored != null && restored.General.HideDesktopOverlaysInGame && restored.General.GameProcessWhitelist == "YuanShen, cs2",
                "In-game suppression config roundtrips through JSON");
        }

        private static void TestUnifiedKeycapIconsAndCustomPosition()
        {
            string[] iconKeys =
            {
                "ShiftLeft", "ControlLeft", "Alt", "MetaLeft", "CapsLock",
                "Return", "Tab", "Backspace", "Delete", "Escape", "Space", "UpArrow",
                "Left", "Right", "Middle", "Back", "Forward", "Drag", "ScrollUp", "ScrollDown",
                "VolumeUp", "VolumeMute", "MediaPlayPause"
            };

            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var brush = System.Windows.Media.Brushes.White;
                    foreach (var k in iconKeys)
                    {
                        Assert(KeycapIcons.HasIcon(k), $"Missing vector icon for {k}");
                        var el = KeycapIcons.CreateIcon(k, brush);
                        Assert(el != null, $"CreateIcon returned null for {k}");
                        var svg = KeycapIcons.TryGetSvgMarkup(k);
                        Assert(!string.IsNullOrEmpty(svg) && svg!.Contains("<svg"), $"Invalid SVG markup for {k}");
                    }

                    var cfg = new AppConfig();
                    Assert(cfg.Appearance.MarginX == 24 && cfg.Appearance.MarginY == 24, "Default Appearance margin is 24,24");

                    var now = Environment.TickCount64;
                    foreach (var sampleKey in new[] { "ControlLeft", "ShiftLeft", "Left" })
                    {
                        var kc = new KeycapControl();
                        kc.Bind(new KeyEventItem(sampleKey, now), cfg, isPressed: true, GamepadLayoutKind.Xbox);
                        kc.Measure(new Size(400, 200));
                        Assert(kc.HasVectorIcon, $"KeycapControl should render vector icon for {sampleKey}");
                        Assert(kc.DesiredSize.Width > 20 && kc.DesiredSize.Height > 20, $"KeycapControl size invalid for {sampleKey}: {kc.DesiredSize}");
                    }

                    cfg.Appearance.UseCustomPosition = true;
                    cfg.Appearance.CustomX = 320;
                    cfg.Appearance.CustomY = 820;
                    var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
                    Assert(restored != null && restored.Appearance.UseCustomPosition && restored.Appearance.CustomX == 320 && restored.Appearance.CustomY == 820,
                        "Appearance custom position roundtrips through JSON");
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestIndependentPanelPositionsAndHudWindow()
        {
            var cfg = new AppConfig();
            cfg.GameKeys.UseCustomPosition = true;
            cfg.GameKeys.CustomX = 111;
            cfg.GameKeys.CustomY = 222;
            cfg.Gamepad.UseCustomPosition = true;
            cfg.Gamepad.CustomX = 333;
            cfg.Gamepad.CustomY = 444;
            cfg.Mascot.UseCustomPosition = true;
            cfg.Mascot.CustomX = 555;
            cfg.Mascot.CustomY = 666;
            cfg.Appearance.UseCustomPosition = true;
            cfg.Appearance.CustomX = 777;
            cfg.Appearance.CustomY = 888;

            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
            Assert(restored != null, "Restored config must not be null");
            Assert(restored!.GameKeys.CustomX == 111 && restored.GameKeys.CustomY == 222, "GameKeys position independent");
            Assert(restored.Gamepad.CustomX == 333 && restored.Gamepad.CustomY == 444, "Gamepad position independent");
            Assert(restored.Mascot.CustomX == 555 && restored.Mascot.CustomY == 666, "Mascot position independent");
            Assert(restored.Appearance.CustomX == 777 && restored.Appearance.CustomY == 888, "Appearance position independent");

            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using var keeper = new OverlayTopmostKeeper();
                    var gpCtrl = new GamepadOverlayControl();
                    gpCtrl.ApplyConfig(cfg.Gamepad, editMode: true, forceVisible: true);
                    var win = new HudPanelWindow(keeper, gpCtrl, "Test Gamepad Window");
                    var screen = DisplayService.GetPrimaryDisplay();
                    win.UpdateBoundsAndPosition(screen, "bottom-right", 20, 20, false, 0, 0, gpCtrl.EditHeaderHeightDip, visible: true);
                    Assert(win.Width > 200 && win.Height > 140, $"HudPanelWindow alignment size invalid: {win.Width}x{win.Height}");

                    win.UpdateBoundsAndPosition(screen, "bottom-right", 20, 20, true, 120, 180, gpCtrl.EditHeaderHeightDip, visible: true);
                    Assert(win.Width > 200 && win.Height > 140, $"HudPanelWindow custom size invalid: {win.Width}x{win.Height}");
                    win.Close();

                    var kcWin = new KeycapStreamWindow(keeper);
                    kcWin.SetEditMode(true, cfg, screen);
                    Assert(kcWin.Width >= 160 && kcWin.Height > 32, $"KeycapStreamWindow edit mode size invalid: {kcWin.Width}x{kcWin.Height}");
                    kcWin.SetEditMode(false, cfg, screen);
                    kcWin.Close();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestEditPositionTargetVisibility()
        {
            var cfg = new AppConfig();
            cfg.General.HideHudOnStartup = true;
            cfg.General.ShowKeycapStream = false;
            cfg.GameKeys.Enabled = false;
            cfg.Gamepad.Enabled = true;
            cfg.Gamepad.ShowOverlay = false;
            cfg.Mascot.Enabled = false;

            var rKc = OverlayWindow.ComputeEditPanelVisibility(cfg, EditPositionTarget.KeycapStream);
            Assert(!rKc.ShowGameKeys && !rKc.ShowGamepad && !rKc.ShowMascot && rKc.ShowKeycapStream, "KeycapStream target shows ONLY KeycapStream");

            var rGk = OverlayWindow.ComputeEditPanelVisibility(cfg, EditPositionTarget.GameKeys);
            Assert(rGk.ShowGameKeys && !rGk.ShowGamepad && !rGk.ShowMascot && !rGk.ShowKeycapStream, "GameKeys target shows ONLY GameKeys even when disabled");

            var rGp = OverlayWindow.ComputeEditPanelVisibility(cfg, EditPositionTarget.Gamepad);
            Assert(!rGp.ShowGameKeys && rGp.ShowGamepad && !rGp.ShowMascot && !rGp.ShowKeycapStream, "Gamepad target shows ONLY Gamepad even when ShowOverlay is false");

            var rMs = OverlayWindow.ComputeEditPanelVisibility(cfg, EditPositionTarget.Mascot);
            Assert(!rMs.ShowGameKeys && !rMs.ShowGamepad && rMs.ShowMascot && !rMs.ShowKeycapStream, "Mascot target shows ONLY Mascot even when disabled");

            var rAllHidden = OverlayWindow.ComputeEditPanelVisibility(cfg, EditPositionTarget.All);
            Assert(rAllHidden.ShowGameKeys && rAllHidden.ShowGamepad, "All target with HideHudOnStartup includes GameKeys and Gamepad");

            cfg.General.HideHudOnStartup = false;
            cfg.GameKeys.Enabled = true;
            cfg.Gamepad.ShowOverlay = false;
            cfg.Mascot.Enabled = false;
            cfg.General.ShowKeycapStream = true;
            var rAllNormal = OverlayWindow.ComputeEditPanelVisibility(cfg, EditPositionTarget.All);
            Assert(rAllNormal.ShowGameKeys && !rAllNormal.ShowGamepad && !rAllNormal.ShowMascot && rAllNormal.ShowKeycapStream,
                "All target without HideHudOnStartup follows enabled flags");
        }

        private static void TestFrostedGlassAndEffects()
        {
            var cfg = new AppConfig();
            cfg.Appearance.Animation = "spring";
            cfg.Appearance.KeycapEffect = "shimmer";
            cfg.Appearance.KeycapStyle = "glass";
            cfg.Keycap.BackgroundStyle = "frosted-dark";
            cfg.GameKeys.Theme = "glass";
            cfg.Gamepad.Theme = "glass";

            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
            Assert(restored != null, "Restored config not null");
            Assert(restored!.Appearance.KeycapEffect == "shimmer", "KeycapEffect roundtrips");
            Assert(restored.Keycap.BackgroundStyle == "frosted-dark", "BackgroundStyle roundtrips");
            Assert(restored.GameKeys.Theme == "glass" && restored.Gamepad.Theme == "glass", "Glass theme roundtrips");

            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    Assert(GlassBrushes.FrostedGrain.IsFrozen, "FrostedGrain brush must be frozen");
                    Assert(GlassBrushes.CreateGlassRimBrush(false).IsFrozen, "Dark glass rim must be frozen");
                    Assert(GlassBrushes.CreateGlassRimBrush(true).IsFrozen, "Light glass rim must be frozen");
                    Assert(GlassBrushes.CreateTopSheenBrush(false).IsFrozen, "Top sheen must be frozen");

                    long now = Environment.TickCount64;
                    var item = new KeyEventItem("KeyW", now);
                    foreach (var style in new[] { "glass", "neon", "capsule", "lowprofile", "pbt", "laptop", "minimal" })
                    {
                        cfg.Appearance.KeycapStyle = style;
                        var kc = new KeycapControl();
                        kc.Bind(item, cfg, isPressed: true, GamepadLayoutKind.Xbox);
                        kc.Measure(new Size(200, 120));
                        Assert(kc.DesiredSize.Width > 10 && kc.DesiredSize.Height > 10, $"Keycap style {style} measured cleanly");
                        var pressedSize = kc.DesiredSize;
                        kc.Bind(item, cfg, isPressed: false, GamepadLayoutKind.Xbox);
                        kc.Measure(new Size(200, 120));
                        Assert(kc.DesiredSize == pressedSize, $"Key-up must keep the {style} keycap dimensions stable");
                        var innerFace = (Border)kc.FindName("InnerFace");
                        var shimmer = (Border)kc.FindName("ShimmerSurface");
                        Assert(shimmer.CornerRadius == innerFace.CornerRadius, $"Shimmer must use the {style} face radius before its first render");
                        kc.PlayShimmer(220);
                        kc.PlayRipple(System.Windows.Media.Colors.DeepSkyBlue, 220);
                        kc.PlayPressPulse(180);
                    }

                    foreach (var anim in new[] { "none", "fade", "zoom", "spring", "float", "drop", "slide", "pop-tilt", "typewriter", "wave" })
                    {
                        var el = new System.Windows.Controls.Border();
                        KeycapStreamWindow.PlayEntryAnimation(el, anim, 200, 1);
                    }

                    var gk = new GameKeysOverlayControl();
                    gk.ApplyConfig(new GameKeysSettings { Enabled = false, Theme = "glass" }, editMode: true);
                    Assert(gk.Visibility == Visibility.Visible, "GameKeys must be visible when editMode=true even if disabled");

                    var gp = new GamepadOverlayControl();
                    gp.ApplyConfig(new GamepadSettings { Enabled = true, ShowOverlay = false, Theme = "glass" }, editMode: true, forceVisible: false);
                    Assert(gp.Visibility == Visibility.Visible, "Gamepad must be visible when editMode=true even if ShowOverlay=false");

                    var sil = new GamepadSilhouetteControl();
                    sil.ApplySettings(new GamepadSettings { Theme = "glass" });
                    sil.UpdateSnapshot(GamepadSnapshot.Disconnected);
                    sil.Measure(new Size(400, 300));
                    Assert(sil.DesiredSize.Width > 100, "Gamepad silhouette glass theme renders cleanly");

                    // Verify BuildGroupContainer does not clip CountBadge and keeps rounded frosted layers
                    var container = GlassBrushes.BuildGroupContainer(
                        new System.Windows.Controls.StackPanel(),
                        new KeycapSettings { BackgroundEnabled = true, BackgroundStyle = "frosted-dark", BorderRadius = 10 },
                        System.Windows.Media.Colors.DodgerBlue,
                        new Thickness(10, 7, 10, 7));
                    Assert(container.Padding == new Thickness(0), "Outer group border padding must be 0 so frosted layers fill rounded border");
                    var g = container.Child as System.Windows.Controls.Grid;
                    Assert(g != null && !g.ClipToBounds, "Group inner grid must NOT clip CountBadge");
                    Assert(g!.Children.Count == 2, "Backdrop and keycap content must be separate layers");
                    var glass = (Grid)((Border)g.Children[0]).Child;
                    var grainLayer = (Border)glass.Children[0];
                    var sheenLayer = (Border)glass.Children[1];
                    Assert(grainLayer.CornerRadius.TopLeft > 0 && sheenLayer.CornerRadius.TopLeft > 0, "Frosted layers must have rounded CornerRadius");

                    // Regression test: BeginTime=null disables WPF animations! Verify staggerIndex=0 actually completes to Opacity=1 & resting transform.
                    var animHost = new Window { Width = 200, Height = 120, ShowInTaskbar = false, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, Left = -3000, Top = -3000 };
                    var floatBox = new System.Windows.Controls.Border { Width = 40, Height = 40, Background = System.Windows.Media.Brushes.White };
                    var springBox = new System.Windows.Controls.Border { Width = 40, Height = 40, Background = System.Windows.Media.Brushes.White };
                    var panel = new System.Windows.Controls.StackPanel();
                    panel.Children.Add(floatBox);
                    panel.Children.Add(springBox);
                    animHost.Content = panel;
                    animHost.Show();

                    KeycapStreamWindow.PlayEntryAnimation(floatBox, "float", 100, 0);
                    KeycapStreamWindow.PlayEntryAnimation(springBox, "spring", 100, 0);

                    var frame = new System.Windows.Threading.DispatcherFrame();
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
                    timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
                    timer.Start();
                    System.Windows.Threading.Dispatcher.PushFrame(frame);

                    Assert(floatBox.Opacity >= 0.99, $"float animation stuck! Opacity={floatBox.Opacity}");
                    Assert(Math.Abs(((System.Windows.Media.TranslateTransform)floatBox.RenderTransform).Y) < 0.1,
                        $"float TranslateY stuck! Y={((System.Windows.Media.TranslateTransform)floatBox.RenderTransform).Y}");
                    Assert(springBox.Opacity >= 0.99, $"spring animation stuck! Opacity={springBox.Opacity}");
                    Assert(((System.Windows.Media.ScaleTransform)springBox.RenderTransform).ScaleX >= 0.99,
                        $"spring ScaleX stuck! ScaleX={((System.Windows.Media.ScaleTransform)springBox.RenderTransform).ScaleX}");
                    animHost.Close();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestKeycapStreamReusesVisualsOnKeyUp()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using var keeper = new OverlayTopmostKeeper();
                    var win = new KeycapStreamWindow(keeper);
                    var cfg = new AppConfig();
                    cfg.General.ShowKeycapStream = true;
                    cfg.Appearance.Animation = "float";
                    cfg.Keycap.BackgroundStyle = "frosted-dark";
                    var screen = DisplayService.GetPrimaryDisplay();

                    long now = Environment.TickCount64;
                    var grp = new KeyGroup
                    {
                        Id = 42,
                        CreatedAtMs = now,
                        Keys = new List<KeyEventItem> { new KeyEventItem("KeyS", now) }
                    };

                    // KeyDown render
                    win.Render(new[] { grp }, new[] { "KeyS" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                    Assert(win.ActiveGroupVisualCount == 1, $"Expected 1 active visual group, got {win.ActiveGroupVisualCount}");
                    var rootOnDown = win.GetGroupVisualRoot(42);
                    Assert(rootOnDown != null, "Group visual root must exist after KeyDown");
                    Assert(win.Width >= 96, $"Expected live animation bleed width >= 96, got {win.Width}");
                    Assert(win.Height >= 96, $"Expected live animation bleed height >= 96, got {win.Height}");

                    // KeyUp render (same group, pressed list empty) -> MUST reuse exact same root visual so animation continues smoothly!
                    win.Render(new[] { grp }, Array.Empty<string>(), cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                    var rootOnUp = win.GetGroupVisualRoot(42);
                    Assert(ReferenceEquals(rootOnDown, rootOnUp), "KeyUp MUST reuse the exact same group visual instance instead of rebuilding");

                    win.Close();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestKeycapTransparencyAndEffects()
        {
            var defaults = ConfigService.Deserialize("""{"keycap":{"spaceRippleEnabled":true}}""")!;
            Assert(!defaults.Keycap.TransparentFill, "An older Space preference must not enable transparent fill");
            Assert(defaults.Keycap.TransparentMaterial == "clear", "Existing configurations should keep the clear material");
            defaults.Keycap.TransparentFill = true;
            defaults.Keycap.TransparentMaterial = "liquid-glass";
            var restored = ConfigService.Deserialize(ConfigService.Serialize(defaults))!;
            Assert(restored.Keycap.TransparentFill && restored.Keycap.TransparentMaterial == "liquid-glass",
                "The transparent fill and material preferences must roundtrip");

            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using var keeper = new OverlayTopmostKeeper();
                    var window = new KeycapStreamWindow(keeper);
                    try
                    {
                        var cfg = new AppConfig();
                        cfg.Appearance.Animation = "none";
                        cfg.Appearance.KeycapEffect = "rainbow-rim";
                        cfg.Appearance.KeycapStyle = "neon";
                        cfg.Keycap.BackgroundStyle = "aurora";
                        var screen = DisplayService.GetPrimaryDisplay();
                        long now = Environment.TickCount64;
                        var space = new KeyEventItem("Space", now);
                        var group = new KeyGroup { Id = 7, CreatedAtMs = now, Keys = new List<KeyEventItem> { new("ControlLeft", now) } };
                        window.Render(new[] { group }, new[] { "ControlLeft" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        var root = (Border)window.GetGroupVisualRoot(group.Id)!;
                        var layers = (Grid)root.Child;
                        var backdrop = (Border)layers.Children[0];
                        var panel = (StackPanel)((Border)layers.Children[1]).Child;
                        static Border Shell(UIElement key) => (Border)((KeycapControl)key).FindName("OuterShell");
                        var rainbowRim = Shell(panel.Children[0]).BorderBrush;
                        Assert(rainbowRim is LinearGradientBrush { HasAnimatedProperties: true } &&
                               backdrop.BorderBrush is LinearGradientBrush { HasAnimatedProperties: false },
                            "Only the keycap rim should animate over the aurora backdrop");

                        group.Keys.Add(space);
                        window.Render(new[] { group }, new[] { "ControlLeft", "Space" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        Assert(ReferenceEquals(window.GetGroupVisualRoot(group.Id), root), "Adding Space must preserve the group visual");
                        Assert(panel.Children.Count == 2 && ReferenceEquals(rainbowRim, Shell(panel.Children[0]).BorderBrush) &&
                               ReferenceEquals(rainbowRim, Shell(panel.Children[1]).BorderBrush),
                            "Adding Space must keep both keys on the same running rainbow animation");

                        cfg.Keycap.TransparentFill = true;
                        window.Render(new[] { group }, new[] { "ControlLeft", "Space" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        layers = (Grid)((Border)window.GetGroupVisualRoot(group.Id)!).Child;
                        backdrop = (Border)layers.Children[0];
                        Assert(backdrop.Background == Brushes.Transparent && backdrop.Child == null &&
                               backdrop.BorderThickness == new Thickness(0) && backdrop.BorderBrush == Brushes.Transparent,
                            "Transparent fill must remove all backdrop layers and the group outline");
                        panel = (StackPanel)((Border)layers.Children[1]).Child;
                        foreach (KeycapControl cap in panel.Children)
                        {
                            Assert(Shell(cap).BorderBrush is LinearGradientBrush { HasAnimatedProperties: true } &&
                                   Shell(cap).Background == Brushes.Transparent &&
                                   ((Border)cap.FindName("InnerFace")).Background == Brushes.Transparent,
                                   "All keycaps must have transparent fill");
                        }

                        cfg.Keycap.TransparentMaterial = "liquid-glass";
                        window.Render(new[] { group }, new[] { "ControlLeft", "Space" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        layers = (Grid)((Border)window.GetGroupVisualRoot(group.Id)!).Child;
                        backdrop = (Border)layers.Children[0];
                        Assert(backdrop.Background == Brushes.Transparent &&
                               backdrop.BorderThickness == new Thickness(0) && backdrop.BorderBrush == Brushes.Transparent,
                            "Liquid glass must not draw a group outline");
                        panel = (StackPanel)((Border)layers.Children[1]).Child;
                        foreach (KeycapControl cap in panel.Children)
                        {
                            var shell = (Border)cap.FindName("OuterShell");
                            var face = (Border)cap.FindName("InnerFace");
                            Assert(shell.Background is LinearGradientBrush body &&
                                   body.GradientStops.All(stop => stop.Color.A < 100) &&
                                   face.Background is RadialGradientBrush caustic &&
                                   caustic.GradientStops.All(stop => stop.Color.A < 100) &&
                                   shell.BorderBrush is LinearGradientBrush { HasAnimatedProperties: true } &&
                                   shell.BorderThickness.Left > 0 && face.BorderBrush == Brushes.Transparent,
                                   "Liquid glass must have a single animated rim around each clear keycap");
                            Assert(cap.FindName("LiquidReflection") == null && !((Border)cap.FindName("ShimmerSurface")).HasAnimatedProperties,
                                "Liquid glass must not add a diagonal sweep to the rainbow effect");
                        }

                        foreach (var (effect, layer) in new[]
                        {
                            ("shimmer", "ShimmerSurface"), ("double-ripple", "RippleEcho"), ("impact", "ImpactFlash"), ("sparks", "SparkRays")
                        })
                        {
                            cfg.Appearance.KeycapEffect = effect;
                            window.Render(new[] { group }, new[] { "ControlLeft", "Space" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                            layers = (Grid)((Border)window.GetGroupVisualRoot(group.Id)!).Child;
                            panel = (StackPanel)((Border)layers.Children[1]).Child;
                            foreach (KeycapControl cap in panel.Children)
                                Assert(((UIElement)cap.FindName(layer)).HasAnimatedProperties,
                                    $"{effect} must animate both ordinary keys and Space");
                        }

                        cfg.Appearance.KeycapEffect = "none";
                        window.Render(new[] { group }, new[] { "ControlLeft", "Space" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        layers = (Grid)((Border)window.GetGroupVisualRoot(group.Id)!).Child;
                        panel = (StackPanel)((Border)layers.Children[1]).Child;
                        var spaceCap = (KeycapControl)panel.Children[1];
                        Assert(!((Border)spaceCap.FindName("RippleRing")).HasAnimatedProperties &&
                               !((Border)spaceCap.FindName("ShimmerSurface")).HasAnimatedProperties &&
                               Shell(spaceCap).BorderBrush is LinearGradientBrush { IsFrozen: true },
                            "Glass must remain static when no key effect is selected");
                    }
                    finally
                    {
                        window.Close();
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestDisplayServiceWin32Enum()
        {
            var displays = DisplayService.GetDisplays();
            Assert(displays.Count >= 1, $"Expected >=1 Win32 display, got {displays.Count}");
            foreach (var d in displays)
            {
                Assert(d.Bounds.Width > 0 && d.Bounds.Height > 0, $"Invalid display bounds: {d.Bounds}");
                Assert(d.WorkingArea.Width > 0 && d.WorkingArea.Height > 0, $"Invalid working area: {d.WorkingArea}");
            }
            var primary = DisplayService.GetPrimaryDisplay();
            Assert(primary.Bounds.Width > 0 && primary.Bounds.Height > 0, "Primary display must be valid");
        }

        private static void TestTelemetryLazyReleaseCache()
        {
            string tempDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_tel_lazy_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempDir);
            try
            {
                string dbPath = System.IO.Path.Combine(tempDir, "telemetry.jsonl");
                var cfgSvc = new ConfigService(System.IO.Path.Combine(tempDir, "config.json"));
                long ticks = 0;
                long freq = 1000;
                DateTime nowUtc = new DateTime(2026, 12, 25, 4, 0, 0, DateTimeKind.Utc);
                using var tel = new InputTelemetryService(cfgSvc, dbPath, () => ("TestApp", "Title"), () => ticks, freq, () => nowUtc);
                tel.RecordPress("Keyboard", "KeyA");
                ticks = 80;
                tel.RecordRelease("Keyboard", "KeyA");
                Assert(tel.CachedRecordCount == 0, "Background recording must not pin records in RAM when read cache is cold");
                tel.Flush();
                tel.LoadAndPrune();
                Assert(tel.CachedRecordCount == 0, "LoadAndPrune must release records cache after pruning");

                var (sum, recent) = tel.Query("__ALL__", null, 50);
                Assert(sum.Count == 1 && recent.Count == 1, $"Query must lazily reload from disk, got {sum.Count}");
                Assert(tel.CachedRecordCount == 1, "Read cache should hold queried records while open");

                tel.ReleaseReadCache();
                Assert(tel.CachedRecordCount == 0, "ReleaseReadCache must free all cached records");
            }
            finally
            {
                try { System.IO.Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }

        private static void TestKeycapNoDropShadowEffect()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var cfg = new AppConfig();
                    cfg.Keycap.TransparentFill = true;
                    cfg.Keycap.TextColor = "#FFFFFF";
                    var kc = new KeycapControl();
                    kc.Bind(new KeyEventItem("KeyW", Environment.TickCount64), cfg, isPressed: false, GamepadLayoutKind.Xbox);
                    var contentGrid = (Grid)kc.FindName("ContentGrid");
                    var labelShadow = (TextBlock)kc.FindName("LabelShadow");
                    Assert(contentGrid.Effect == null, "KeycapControl must NOT attach CPU-expensive DropShadowEffect");
                    Assert(labelShadow.Visibility == Visibility.Visible && labelShadow.Text == "W",
                        "Transparent fill must render lightweight LabelShadow text layer");

                    cfg.Keycap.TransparentFill = false;
                    kc.Bind(new KeyEventItem("KeyW", Environment.TickCount64), cfg, isPressed: false, GamepadLayoutKind.Xbox);
                    Assert(labelShadow.Visibility == Visibility.Collapsed, "Opaque keycap must hide LabelShadow");
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestUpdateCheckVersionAndParsing()
        {
            Assert(UpdateCheckService.CompareVersions("2.2.6", "v2.2.7") < 0, "2.2.6 < v2.2.7");
            Assert(UpdateCheckService.CompareVersions("v2.2.6", "2.2.6") == 0, "v2.2.6 == 2.2.6");
            Assert(UpdateCheckService.CompareVersions("2.2.10", "2.2.9") > 0, "2.2.10 > 2.2.9");
            Assert(UpdateCheckService.CompareVersions("2.3.0-beta.1", "2.2.6") > 0, "2.3.0-beta.1 > 2.2.6");

            Assert(UpdateCheckService.IsValidRepoSlug("strangelion/keyviz"), "Valid repo slug accepted");
            Assert(!UpdateCheckService.IsValidRepoSlug("https://evil.com/a/b"), "URL rejected as repo slug");
            Assert(!UpdateCheckService.IsValidRepoSlug("../secret"), "Path traversal rejected");

            string releaseNewJson = "{\"tag_name\":\"v2.3.0\",\"name\":\"Keyviz 2.3.0\",\"html_url\":\"https://github.com/strangelion/keyviz/releases/tag/v2.3.0\"}";
            var resNew = UpdateCheckService.ParseGitHubReleaseJson(releaseNewJson, "2.2.6", "strangelion/keyviz");
            Assert(resNew.Success && resNew.HasUpdate && resNew.LatestVersion == "v2.3.0", "Release JSON detects update");

            string releaseSameJson = "{\"tag_name\":\"v2.2.6\",\"name\":\"Keyviz 2.2.6\",\"html_url\":\"https://github.com/strangelion/keyviz/releases/tag/v2.2.6\"}";
            var resSame = UpdateCheckService.ParseGitHubReleaseJson(releaseSameJson, "2.2.6", "strangelion/keyviz");
            Assert(resSame.Success && !resSame.HasUpdate, "Release JSON detects up-to-date");

            string tagsJson = "[{\"name\":\"v2.4.0\"}]";
            var resTag = UpdateCheckService.ParseGitHubTagsJson(tagsJson, "2.2.6", "strangelion/keyviz");
            Assert(resTag.Success && resTag.HasUpdate && resTag.LatestVersion == "v2.4.0", "Tags JSON fallback detects update");

            var cfg = new AppConfig();
            var now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
            Assert(!UpdateCheckService.ShouldRunAutoCheck(cfg.General, now), "Disabled by default");
            cfg.General.AutoCheckUpdates = true;
            Assert(UpdateCheckService.ShouldRunAutoCheck(cfg.General, now), "Enabled with no previous check runs");
            cfg.General.LastUpdateCheckUtc = now.AddHours(-2).ToString("O");
            Assert(!UpdateCheckService.ShouldRunAutoCheck(cfg.General, now), "Within 6h interval throttled");
            cfg.General.LastUpdateCheckUtc = now.AddHours(-7).ToString("O");
            Assert(UpdateCheckService.ShouldRunAutoCheck(cfg.General, now), "After 6h interval runs again");

            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
            Assert(restored != null && restored.General.AutoCheckUpdates &&
                   restored.General.UpdateRepo == "strangelion/keyviz" &&
                   !string.IsNullOrEmpty(restored.General.LastUpdateCheckUtc),
                "Update settings roundtrip cleanly through JSON");
        }

        private static void TestLiquidGlassRefractorOpticalOutput()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var backdrop = LiquidGlassRefractor.RenderPreviewBackdrop(240, 120);
                    Assert(backdrop.Width == 240 && backdrop.Height == 120 && backdrop.Pixels.Length == 240 * 120 * 4,
                        "Preview backdrop dimensions must match");

                    var bmp = LiquidGlassRefractor.RenderRefractedGlass(
                        backdrop, 40, 20, 96, 56,
                        new LiquidGlassOptions(CornerRadius: 14, Refraction: 1.2, Dispersion: 0.5, BlurRadius: 4));
                    Assert(bmp != null && bmp.PixelWidth == 96 && bmp.PixelHeight == 56,
                        "Refracted liquid glass bitmap must be created with requested dimensions");

                    byte[] pixels = new byte[96 * 56 * 4];
                    bmp!.CopyPixels(pixels, 96 * 4, 0);
                    // Top-left corner (0,0) must be transparent outside rounded rect SDF
                    Assert(pixels[3] == 0, $"Corner outside rounded rect must be transparent, got alpha={pixels[3]}");
                    // Center pixel must be visible and luminous
                    int centerIdx = (28 * 96 + 48) * 4;
                    Assert(pixels[centerIdx + 3] > 200, $"Center pixel must be opaque glass, got alpha={pixels[centerIdx + 3]}");

                    var cfg = new AppConfig();
                    cfg.Keycap.TransparentFill = true;
                    cfg.Keycap.TransparentMaterial = "liquid-glass";
                    cfg.Keycap.LiquidRealBackdrop = true;
                    cfg.Keycap.LiquidRefraction = 1.25;
                    cfg.Keycap.LiquidDispersion = 0.5;
                    cfg.Keycap.LiquidBlurRadius = 5;

                    var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg))!;
                    Assert(restored.Keycap.LiquidRealBackdrop &&
                           Math.Abs(restored.Keycap.LiquidRefraction - 1.25) < 0.001 &&
                           Math.Abs(restored.Keycap.LiquidDispersion - 0.5) < 0.001 &&
                           restored.Keycap.LiquidBlurRadius == 5,
                        "Liquid glass optical settings must roundtrip through JSON");

                    var kc = new KeycapControl();
                    kc.Bind(new KeyEventItem("KeyA", Environment.TickCount64), cfg, isPressed: false, GamepadLayoutKind.Xbox);
                    kc.ApplyLiquidBackdrop(backdrop, 40, 20, 80, 50, cfg);
                    Assert(kc.HasRefractedBackdrop, "KeycapControl must display refracted backdrop bitmap in liquid-glass mode");

                    cfg.Keycap.LiquidRealBackdrop = false;
                    kc.Bind(new KeyEventItem("KeyA", Environment.TickCount64), cfg, isPressed: false, GamepadLayoutKind.Xbox);
                    Assert(!kc.HasRefractedBackdrop, "Disabling LiquidRealBackdrop must clear refracted backdrop");

                    // Edge-case safety: corrupt/undersized snapshot and NaN options must never crash or throw
                    var corruptSnap = new BackdropSnapshot(new byte[8], 100, 100, 0, 0, 0);
                    Assert(LiquidGlassRefractor.RenderRefractedGlass(corruptSnap, 0, 0, 40, 40,
                        new LiquidGlassOptions(double.NaN, double.PositiveInfinity, double.NaN, 99)) == null,
                        "Undersized BackdropSnapshot must fail safely without IndexOutOfRangeException");
                    var nanSafe = LiquidGlassRefractor.RenderRefractedGlass(backdrop, 0, 0, 32, 32,
                        new LiquidGlassOptions(double.NaN, double.NaN, double.NaN, 2, double.NaN, Colors.Cyan, double.NaN));
                    Assert(nanSafe != null, "NaN LiquidGlassOptions must fall back cleanly");
                    Assert(LiquidGlassRefractor.CaptureDesktopRegion(0, 0, 4000, 2000) == null,
                        "Oversized desktop capture must be rejected by MaxCapturePixels guard");
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestNewPhysicsEffectsNormalizationAndPlay()
        {
            Assert(EffectPicker.Normalize("droplet,jelly") == "droplet,jelly", "Droplet and jelly should compose");
            Assert(EffectPicker.Normalize("pulse,jelly") == "jelly", "Jelly must replace conflicting pulse");
            Assert(EffectPicker.Normalize("jelly,impact") == "impact", "Impact must replace conflicting jelly");
            Assert(EffectPicker.Normalize("prism-glow,neon-scan,liquid-splash,glitch") == "prism-glow,neon-scan,liquid-splash,glitch",
                "All new effect IDs must normalize cleanly");

            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var cfg = new AppConfig();
                    var kc = new KeycapControl();
                    kc.Bind(new KeyEventItem("Space", Environment.TickCount64), cfg, isPressed: true, GamepadLayoutKind.Xbox);
                    kc.Measure(new Size(300, 120));
                    kc.Arrange(new Rect(0, 0, 120, 52));

                    kc.PlayEffect("droplet,jelly", Color.FromRgb(0x38, 0xBD, 0xF8), 220);
                    var dropletLayer = (DropletTensionLayer)kc.FindName("DropletLayer");
                    var pulseScale = (ScaleTransform)kc.FindName("PulseScale");
                    var jellySkew = (SkewTransform)kc.FindName("JellySkew");
                    Assert(dropletLayer.IsAnimating, "Droplet effect must activate DropletTensionLayer");
                    Assert(pulseScale.HasAnimatedProperties && jellySkew.HasAnimatedProperties,
                        "Jelly effect must animate both PulseScale and JellySkew");

                    dropletLayer.StopAll();
                    Assert(!dropletLayer.IsAnimating, "StopAll must cleanly stop DropletTensionLayer");

                    kc.PlayEffect("liquid-splash,glitch", Color.FromRgb(0x22, 0xD3, 0xEE), 220);
                    Assert(dropletLayer.IsAnimating, "Liquid-splash/glitch must activate DropletTensionLayer");
                    dropletLayer.StopAll();
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestCustomCssEngineAndKeycapApply()
        {
            Assert(KeycapCssEngine.Presets.Length >= 5, "Expected at least 5 built-in CSS presets");
            foreach (var preset in KeycapCssEngine.Presets)
            {
                var parsed = KeycapCssEngine.Parse(preset.Css);
                Assert(parsed.HasAnyRules && parsed.Warnings.Count == 0,
                    $"Built-in preset '{preset.Id}' must parse cleanly with zero warnings, got: {string.Join("; ", parsed.Warnings)}");
            }

            string css = """
                :root { --glow: #22d3ee; }
                keycap {
                  background: linear-gradient(135deg, #0f172a, #1e293b);
                  color: var(--glow);
                  border: 2px solid var(--glow);
                  border-radius: 18px;
                  box-shadow: 0 0 14px rgba(34, 211, 238, 0.7);
                  backdrop-filter: blur(6px) saturate(1.25);
                  --refraction: 1.15;
                  animation: jelly 500ms;
                }
                keycap:active { transform: scale(0.94) translateY(2px); }
                group { background: transparent; border: none; }
                """;
            var sheet = KeycapCssEngine.Parse(css);
            Assert(sheet.RuleCount == 3 && sheet.Warnings.Count == 0, $"Expected 3 clean CSS rules, got {sheet.RuleCount}");
            var activeProps = sheet.ResolveKeycap(isPressed: true, isModifier: false, isGamepad: false);
            Assert(activeProps.Background is LinearGradientBrush, "CSS linear-gradient must resolve to LinearGradientBrush");
            Assert(activeProps.TextColor == Color.FromRgb(0x22, 0xD3, 0xEE), "CSS :root variable must resolve");
            Assert(activeProps.Transform != null, "CSS :active transform must resolve");
            Assert(activeProps.AnimationEffect == "jelly" && activeProps.AnimationDurationMs == 500, "CSS animation must resolve");
            Assert(activeProps.BackdropBlur == 6 && Math.Abs((activeProps.Refraction ?? 0) - 1.15) < 0.001, "CSS backdrop-filter and --refraction must resolve");

            // Edge-case safety: malformed rgba with multiple dots, NaN/Infinity, and >32KB oversized CSS must never throw
            var badCss = KeycapCssEngine.Parse("keycap { background: rgba(1..2, 0, 0, 1..0); border-radius: NaN; opacity: Infinity; }");
            Assert(badCss.RuleCount == 1, "Malformed CSS values must be ignored cleanly without throwing");
            var hugeCss = KeycapCssEngine.Parse(new string(' ', 40000) + "keycap { color: #fff; }");
            Assert(hugeCss.Warnings.Any(w => w.Contains("截断")), "Oversized CSS must be truncated safely");

            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var cfg = new AppConfig();
                    cfg.Keycap.CustomCssEnabled = true;
                    cfg.Keycap.CustomCss = css;
                    var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg))!;
                    Assert(restored.Keycap.CustomCssEnabled && restored.Keycap.CustomCss == css,
                        "Custom CSS settings must roundtrip through JSON");

                    var kc = new KeycapControl();
                    kc.Bind(new KeyEventItem("KeyE", Environment.TickCount64), cfg, isPressed: true, GamepadLayoutKind.Xbox);
                    var shell = (Border)kc.FindName("OuterShell");
                    var halo = (Border)kc.FindName("CssShadowHalo");
                    var contentGrid = (Grid)kc.FindName("ContentGrid");
                    Assert(shell.Background is LinearGradientBrush, "Custom CSS background must apply to OuterShell");
                    Assert(shell.CornerRadius.TopLeft == 18, "Custom CSS border-radius must apply");
                    Assert(halo.Visibility == Visibility.Visible && shell.Effect == null && contentGrid.Effect == null,
                        "CSS box-shadow must render via lightweight CssShadowHalo with zero DropShadowEffect");
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestColorMathHsvAndColorWheel()
        {
            Color[] samples =
            {
                Color.FromRgb(0x3A, 0x86, 0xFF),
                Color.FromRgb(0xFF, 0x00, 0x00),
                Color.FromRgb(0x00, 0xFF, 0x80),
                Color.FromRgb(0xFF, 0xFF, 0xFF),
                Color.FromRgb(0x00, 0x00, 0x00),
                Color.FromArgb(0x88, 0xA8, 0x55, 0xF7)
            };
            foreach (var c in samples)
            {
                var (h, s, v) = ColorMath.RgbToHsv(c);
                var back = ColorMath.HsvToRgb(h, s, v, c.A);
                Assert(Math.Abs(back.R - c.R) <= 1 && Math.Abs(back.G - c.G) <= 1 &&
                       Math.Abs(back.B - c.B) <= 1 && back.A == c.A,
                    $"HSV roundtrip mismatch for {c}: got {back}");
            }

            Assert(ColorMath.TryParseHex("#CC18181B", out var bg) && bg.A == 0xCC && bg.B == 0x1B, "8-digit hex must parse alpha");
            Assert(ColorMath.FormatHex(Color.FromArgb(0xCC, 0x18, 0x18, 0x1B), includeAlpha: true) == "#CC18181B", "Hex format with alpha");

            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var picker = new ColorWheelPicker();
                    picker.SetColor(Color.FromArgb(0xCC, 0x3A, 0x86, 0xFF), allowAlpha: true);
                    Assert(((Grid)picker.FindName("AlphaRow")).Visibility == Visibility.Visible, "Alpha row must show when allowAlpha=true");
                    picker.SetColor(Color.FromRgb(0x22, 0xC5, 0x5E), allowAlpha: false);
                    Assert(((Grid)picker.FindName("AlphaRow")).Visibility == Visibility.Collapsed, "Alpha row must hide when allowAlpha=false");
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestGamepadKeycapStreamRenderingAndLiquidTint()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var cfg = new AppConfig();
                    cfg.Gamepad.Enabled = true;
                    cfg.Gamepad.ShowInKeycapStream = true;
                    cfg.General.ShowKeycapStream = false; // Even when keyboard stream is off, gamepad stream must show!
                    cfg.Keycap.TransparentFill = true;
                    cfg.Keycap.TransparentMaterial = "liquid-glass";

                    var mgr = new InputStateManager(cfg);
                    mgr.OnGamepadButton(GamepadButton.South, true, 1000);
                    Assert(mgr.Groups.Count == 1 && mgr.Groups[0].Keys[0].IsGamepad,
                        "Gamepad button must enter KeycapStream groups when ShowInKeycapStream=true");

                    using var keeper = new OverlayTopmostKeeper();
                    var win = new KeycapStreamWindow(keeper);
                    try
                    {
                        var screen = DisplayService.GetPrimaryDisplay();
                        win.Render(mgr.Groups, mgr.PressedKeys, cfg, GamepadLayoutKind.PlayStation, screen, listening: true);
                        Assert(win.ActiveGroupVisualCount == 1, "KeycapStreamWindow must render gamepad group");
                        var root = (Border)win.GetGroupVisualRoot(mgr.Groups[0].Id)!;
                        var panel = (StackPanel)((Border)((Grid)root.Child).Children[1]).Child;
                        var gpCap = (KeycapControl)panel.Children[0];
                        Assert(((TextBlock)gpCap.FindName("LabelText")).Text == "×",
                            "PlayStation South button must render as × in keycap stream");

                        var backdrop = LiquidGlassRefractor.RenderPreviewBackdrop(160, 80);
                        gpCap.ApplyLiquidBackdrop(backdrop, 10, 10, 56, 50, cfg);
                        Assert(gpCap.HasRefractedBackdrop, "Gamepad button must support real optical liquid glass refraction");
                    }
                    finally
                    {
                        win.Close();
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestInterKeycapLiquidBridge()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using var keeper = new OverlayTopmostKeeper();
                    var win = new KeycapStreamWindow(keeper);
                    try
                    {
                        var cfg = new AppConfig();
                        cfg.Appearance.Animation = "none";
                        cfg.Appearance.KeycapEffect = "droplet";
                        cfg.Keycap.TransparentFill = true;
                        cfg.Keycap.TransparentMaterial = "liquid-glass";

                        long now = Environment.TickCount64;
                        var group = new KeyGroup
                        {
                            Id = 42,
                            CreatedAtMs = now,
                            Keys = new List<KeyEventItem>
                            {
                                new("ControlLeft", now),
                                new("KeyC", now)
                            }
                        };
                        var screen = DisplayService.GetPrimaryDisplay();
                        win.Show();
                        win.Render(new[] { group }, new[] { "ControlLeft", "KeyC" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);

                        var root = (Border)win.GetGroupVisualRoot(group.Id)!;
                        var layers = (Grid)root.Child;
                        var bridge = layers.Children.OfType<LiquidBridgeLayer>().FirstOrDefault();
                        Assert(bridge != null && bridge.IsBridgeEnabled, "Droplet effect must attach LiquidBridgeLayer to group");
                        Assert(Panel.GetZIndex(bridge!) == 1, "LiquidBridgeLayer must sit behind keycaps (ZIndex=1) so labels stay crisp");

                        var dv = new DrawingVisual();
                        using (var dc = dv.RenderOpen())
                        {
                            var method = typeof(LiquidBridgeLayer).GetMethod("OnRender", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                            method.Invoke(bridge, new object[] { dc });
                        }
                        Assert(bridge!.ConnectedPairCount == 1, $"Expected 1 liquid bridge connecting 2 adjacent keys, got {bridge.ConnectedPairCount}");

                        // Adding a 3rd key should expand to 2 bridges and trigger merge animation
                        group.Keys.Add(new KeyEventItem("Space", now));
                        win.Render(new[] { group }, new[] { "ControlLeft", "KeyC", "Space" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        using (var dc = dv.RenderOpen())
                        {
                            var method = typeof(LiquidBridgeLayer).GetMethod("OnRender", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                            method.Invoke(bridge, new object[] { dc });
                        }
                        Assert(bridge.ConnectedPairCount == 2, $"Expected 2 liquid bridges connecting 3 adjacent keys, got {bridge.ConnectedPairCount}");
                        Assert(bridge.HasRenderedSurface, "LiquidBridgeLayer must render unified smooth-min metaball bitmap");

                        var panel = (StackPanel)((Border)layers.Children[1]).Child;
                        foreach (KeycapControl kc in panel.Children)
                        {
                            Assert(kc.IsMetaballFused, "Each keycap in droplet group must be metaball-fused (no internal vertical borders)");
                            Assert(((Border)kc.FindName("OuterShell")).BorderBrush == Brushes.Transparent,
                                "Fused keycaps must not draw individual vertical border walls across the liquid neck");
                        }

                        // Verify unified metaball SDF fuses the gap center smoothly while pinching top/bottom corners
                        var previewBd = LiquidGlassRefractor.RenderPreviewBackdrop(260, 80);
                        var metaballKeys = new[]
                        {
                            new MetaballKeyRect(10, 12, 70, 52, 12, Colors.White, Colors.Cyan),
                            new MetaballKeyRect(91, 12, 54, 52, 12, Colors.White, Colors.Cyan) // 11px gap
                        };
                        var fusedBmp = LiquidGlassRefractor.RenderMetaballGroup(
                            previewBd, 0, 0, 160, 76, metaballKeys,
                            new MetaballRenderOptions(
                                IsLiquidGlass: true, IsTransparentClear: false, UseRealBackdrop: true,
                                RainbowRim: true, RainbowPhase: 0.2, Refraction: 1.0, Dispersion: 0.45,
                                BlurRadius: 4, Saturation: 1.18, BorderWidth: 2.0, SmoothK: 34.0,
                                AccentColor: Colors.Cyan));
                        Assert(fusedBmp != null, "RenderMetaballGroup must produce unified fused bitmap");
                        byte[] px = new byte[160 * 76 * 4];
                        fusedBmp!.CopyPixels(px, 160 * 4, 0);
                        int gapCenterAlpha = px[(38 * 160 + 85) * 4 + 3];
                        int gapTopCornerAlpha = px[(12 * 160 + 85) * 4 + 3];
                        Assert(gapCenterAlpha > 200, $"Center of 11px gap must be smoothly fused liquid, got alpha={gapCenterAlpha}");
                        Assert(gapTopCornerAlpha < 30, $"Top of 11px gap must pinch inward as concave liquid waist, got alpha={gapTopCornerAlpha}");

                        // Verify saddle center has zero X-crease singularity (smooth gradient across vertical center of neck)
                        int neckAboveLuma = px[(35 * 160 + 85) * 4 + 2] + px[(35 * 160 + 85) * 4 + 1] + px[(35 * 160 + 85) * 4];
                        int neckBelowLuma = px[(41 * 160 + 85) * 4 + 2] + px[(41 * 160 + 85) * 4 + 1] + px[(41 * 160 + 85) * 4];
                        Assert(Math.Abs(neckAboveLuma - neckBelowLuma) < 90,
                            $"Neck saddle center must transition smoothly without X-pinch crease (diff={Math.Abs(neckAboveLuma - neckBelowLuma)})");

                        // Verify Clear mode inner rim has smooth anti-aliasing (intermediate alpha values, not hard binary step)
                        var clearBmp = LiquidGlassRefractor.RenderMetaballGroup(
                            null, 0, 0, 320, 152,
                            new[]
                            {
                                new MetaballKeyRect(20, 24, 140, 104, 24, Colors.White, Colors.Cyan),
                                new MetaballKeyRect(182, 24, 108, 104, 24, Colors.White, Colors.Cyan)
                            },
                            new MetaballRenderOptions(
                                IsLiquidGlass: false, IsTransparentClear: true, UseRealBackdrop: false,
                                RainbowRim: true, RainbowPhase: 0.1, Refraction: 1.0, Dispersion: 0.45,
                                BlurRadius: 4, Saturation: 1.18, BorderWidth: 4.0, SmoothK: 68.0,
                                AccentColor: Colors.Cyan));
                        Assert(clearBmp != null, "Clear metaball rim must render");
                        byte[] cpx = new byte[320 * 152 * 4];
                        clearBmp!.CopyPixels(cpx, 320 * 4, 0);
                        int midAlphaCount = 0;
                        for (int i = 3; i < cpx.Length; i += 4)
                        {
                            if (cpx[i] > 20 && cpx[i] < 210) midAlphaCount++;
                        }
                        Assert(midAlphaCount > 80, $"Clear metaball rim must have smooth anti-aliased transition pixels, got {midAlphaCount}");

                        // Verify vector metaball contour + pre-blurred backdrop (60fps zero-pixel-loop path)
                        var blurred = LiquidGlassRefractor.CreateBlurredBackdropImage(previewBd, 4, 1.18);
                        Assert(blurred != null && blurred.PixelWidth == 260 && blurred.PixelHeight == 80,
                            "CreateBlurredBackdropImage must produce frozen blurred backdrop matching dimensions");

                        // Verify opacity=0 fading-in keycap does NOT produce a ghost lobe
                        var ghostKey = new KeycapControl { Opacity = 0.0 };
                        ghostKey.Bind(new KeyEventItem("KeyZ", now), cfg, false, GamepadLayoutKind.Xbox);
                        panel.Children.Add(ghostKey);
                        using (var dc = dv.RenderOpen())
                        {
                            var method = typeof(LiquidBridgeLayer).GetMethod("OnRender", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                            method.Invoke(bridge, new object[] { dc });
                        }
                        Assert(bridge.ConnectedPairCount == 2,
                            $"Invisible (Opacity=0) keycap must not create ghost droplet lobe; expected 2 pairs, got {bridge.ConnectedPairCount}");

                        bridge.Detach();
                        Assert(!bridge.IsAnimating && !bridge.IsBridgeEnabled, "Detach must cleanly stop animation and disable bridge");
                    }
                    finally
                    {
                        win.Close();
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestSpecialEntryAndExitAnimations()
        {
            var cfg = new AppConfig();
            cfg.Appearance.Animation = "liquid-bud";
            cfg.Appearance.ExitAnimation = "auto";
            Assert(KeycapStreamWindow.ResolveExitAnimation(cfg.Appearance) == "liquid-bud",
                "Auto exit animation must follow entry animation");

            cfg.Appearance.ExitAnimation = "vortex";
            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg))!;
            Assert(restored.Appearance.Animation == "liquid-bud" && restored.Appearance.ExitAnimation == "vortex",
                "Animation and ExitAnimation must roundtrip cleanly through JSON");
            Assert(KeycapStreamWindow.ResolveExitAnimation(restored.Appearance) == "vortex",
                "Explicit exit animation must override auto");

            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    string[] newEntries = { "liquid-bud", "jelly-pop", "flip-3d", "bloom", "vortex", "elastic-curtain" };
                    foreach (var kind in newEntries)
                    {
                        var el = new Border { Width = 60, Height = 40, Background = Brushes.White };
                        KeycapStreamWindow.PlayEntryAnimation(el, kind, 140);
                        Assert(el.HasAnimatedProperties, $"Entry animation '{kind}' must animate Opacity");
                        Assert(el.RenderTransform != Transform.Identity, $"Entry animation '{kind}' must configure RenderTransform");
                    }

                    var hostWin = new Window
                    {
                        Width = 200,
                        Height = 120,
                        ShowInTaskbar = false,
                        WindowStyle = WindowStyle.None,
                        AllowsTransparency = true,
                        Background = Brushes.Transparent,
                        Left = -3000,
                        Top = -3000
                    };
                    var exitEl = new Border { Width = 60, Height = 40, Background = Brushes.White, Opacity = 1.0 };
                    hostWin.Content = exitEl;
                    hostWin.Show();
                    try
                    {
                        string[] exits = { "liquid-bud", "jelly-pop", "flip-3d", "vortex" };
                        foreach (var kind in exits)
                        {
                            exitEl.BeginAnimation(UIElement.OpacityProperty, null);
                            exitEl.Opacity = 1.0;
                            exitEl.RenderTransform = Transform.Identity;
                            bool completed = false;
                            var frame = new System.Windows.Threading.DispatcherFrame();
                            var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                            timeout.Tick += (_, _) => { timeout.Stop(); frame.Continue = false; };
                            timeout.Start();

                            KeycapStreamWindow.PlayExitAnimation(exitEl, kind, 120, () =>
                            {
                                completed = true;
                                timeout.Stop();
                                frame.Continue = false;
                            });
                            System.Windows.Threading.Dispatcher.PushFrame(frame);

                            Assert(completed, $"Exit animation '{kind}' must invoke completion callback");
                            Assert(exitEl.Opacity < 0.05, $"Exit animation '{kind}' must end at Opacity ~0, got {exitEl.Opacity}");
                        }
                    }
                    finally
                    {
                        hostWin.Close();
                    }

                    var noneEl = new Border { Opacity = 1.0 };
                    bool noneCompleted = false;
                    KeycapStreamWindow.PlayExitAnimation(noneEl, "none", 120, () => noneCompleted = true);
                    Assert(noneCompleted && noneEl.Opacity == 0.0, "Exit animation 'none' must hide and complete immediately");
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestExitingLayerNoStackAndBalancedKeycap()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    // 1) Verify narrow letter 'I' and 'K' with IconAlignment="center" stay balanced (Width >= Height)
                    var cfg = new AppConfig();
                    cfg.Keycap.FontSize = 30;
                    cfg.Keycap.ShowIcon = true;
                    cfg.Keycap.IconAlignment = "center";
                    cfg.Appearance.KeycapEffect = "droplet,rainbow-rim";
                    cfg.Appearance.Animation = "liquid-bud";
                    cfg.Appearance.ExitAnimation = "liquid-bud";
                    cfg.General.ShowEventHistory = false;

                    foreach (var name in new[] { "KeyI", "KeyK", "Num1" })
                    {
                        var kc = new KeycapControl();
                        kc.Bind(new KeyEventItem(name, Environment.TickCount64), cfg, isPressed: true, GamepadLayoutKind.Xbox);
                        kc.Measure(new Size(400, 200));
                        kc.Arrange(new Rect(0, 0, kc.DesiredSize.Width, kc.DesiredSize.Height));
                        Assert(kc.DesiredSize.Width >= kc.DesiredSize.Height - 1.0,
                            $"Keycap '{name}' must stay balanced (Width >= Height), got {kc.DesiredSize.Width:F1}x{kc.DesiredSize.Height:F1}");
                    }

                    // 2) Verify replacing an active group in single-group mode moves old group into ExitingLayer Canvas
                    //    instead of stacking vertically inside KeycapStreamHost
                    using var keeper = new OverlayTopmostKeeper();
                    var win = new KeycapStreamWindow(keeper);
                    try
                    {
                        var screen = DisplayService.GetPrimaryDisplay();
                        long now = Environment.TickCount64;
                        win.Show();
                        var g1 = new KeyGroup
                        {
                            Id = 1,
                            CreatedAtMs = now,
                            Keys = new List<KeyEventItem> { new("KeyD", now), new("KeyG", now), new("KeyE", now) }
                        };
                        win.Render(new[] { g1 }, new[] { "KeyD", "KeyG", "KeyE" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        var host = (StackPanel)win.FindName("KeycapStreamHost");
                        var exitingCanvas = (Canvas)win.FindName("ExitingLayer");
                        Assert(host.Children.Count == 1 && exitingCanvas.Children.Count == 0,
                            "Initial group must be only in KeycapStreamHost");

                        var g2 = new KeyGroup
                        {
                            Id = 2,
                            CreatedAtMs = now + 50,
                            Keys = new List<KeyEventItem> { new("KeyX", now + 50) }
                        };
                        win.Render(new[] { g2 }, new[] { "KeyX" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        Assert(host.Children.Count == 1,
                            $"Exiting group must NOT stack inside KeycapStreamHost, got {host.Children.Count} children");
                        Assert(exitingCanvas.Children.Count == 1,
                            $"Replaced group should animate out inside ExitingLayer Canvas, got {exitingCanvas.Children.Count}");

                        // Third rapid replacement in single-group mode must replace old ghost (max 1)
                        var g3 = new KeyGroup
                        {
                            Id = 3,
                            CreatedAtMs = now + 80,
                            Keys = new List<KeyEventItem> { new("KeyI", now + 80) }
                        };
                        win.Render(new[] { g3 }, new[] { "KeyI" }, cfg, GamepadLayoutKind.Xbox, screen, listening: true);
                        Assert(host.Children.Count == 1 && exitingCanvas.Children.Count == 1,
                            $"Rapid replacement in single-group mode must keep at most 1 exiting ghost (host={host.Children.Count}, exiting={exitingCanvas.Children.Count})");
                    }
                    finally
                    {
                        win.Close();
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestLiquidGlassVariantsSpacingAndLiveBackdrop()
        {
            // 1. JSON roundtrip of new config fields
            var cfg = new AppConfig();
            cfg.Keycap.TransparentFill = true;
            cfg.Keycap.TransparentMaterial = "liquid-glass";
            cfg.Keycap.LiquidGlassVariant = "obsidian";
            cfg.Keycap.LiquidLiveBackdrop = false;
            cfg.Keycap.KeySpacing = 12.0;

            var restored = ConfigService.Deserialize(ConfigService.Serialize(cfg));
            Assert(restored != null, "Restored config must not be null");
            Assert(restored!.Keycap.LiquidGlassVariant == "obsidian", "LiquidGlassVariant roundtrip failed");
            Assert(!restored.Keycap.LiquidLiveBackdrop, "LiquidLiveBackdrop roundtrip failed");
            Assert(Math.Abs(restored.Keycap.KeySpacing - 12.0) < 0.01, "KeySpacing roundtrip failed");

            // 2. ResolveKeySpacing clamping
            Assert(KeycapStreamWindow.ResolveKeySpacing(new KeycapSettings { KeySpacing = 0.5 }, false) == 2.0, "Normal spacing min clamp = 2");
            Assert(KeycapStreamWindow.ResolveKeySpacing(new KeycapSettings { KeySpacing = 50.0 }, false) == 24.0, "Normal spacing max clamp = 24");
            Assert(KeycapStreamWindow.ResolveKeySpacing(new KeycapSettings { KeySpacing = 1.0 }, true) == 3.0, "Droplet spacing min clamp = 3");
            Assert(KeycapStreamWindow.ResolveKeySpacing(new KeycapSettings { KeySpacing = 30.0 }, true) == 18.0, "Droplet spacing max clamp = 18");
            Assert(KeycapStreamWindow.ResolveKeySpacing(new KeycapSettings { KeySpacing = 7.0 }, true) == 7.0, "Default spacing = 7");

            // 3. LiveBackdropCapturer edge cases & fast hash
            Assert(LiveBackdropCapturer.CaptureBehindOverlay(IntPtr.Zero, 0, 0, 0, 100, null) == null, "Zero width must return null");
            Assert(LiveBackdropCapturer.CaptureBehindOverlay(IntPtr.Zero, 0, 0, 5000, 100, null) == null, "Oversized width must return null");
            Assert(LiveBackdropCapturer.ComputeFastContentHash(null) == 0UL, "Null hash must be 0");

            var baseSnap = LiquidGlassRefractor.RenderPreviewBackdrop(200, 80);
            ulong h1 = LiveBackdropCapturer.ComputeFastContentHash(baseSnap);
            ulong h2 = LiveBackdropCapturer.ComputeFastContentHash(baseSnap);
            Assert(h1 != 0UL && h1 == h2, "Content hash must be deterministic and non-zero");

            var liveSnap = LiveBackdropCapturer.CaptureBehindOverlay(IntPtr.Zero, 0, 0, 200, 80, baseSnap);
            Assert(liveSnap != null && liveSnap.Pixels.Length == 200 * 80 * 4, "Live capture with baseSnap must succeed");

            // 4. All 6 Liquid Glass variants + squircle contour check (STA)
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    string[] variants = { "regular", "clear", "frosted", "tinted", "obsidian", "prism" };
                    var accent = Color.FromRgb(0x3A, 0x86, 0xFF);
                    var backdrop = LiquidGlassRefractor.RenderPreviewBackdrop(320, 120);

                    foreach (var v in variants)
                    {
                        var profile = KeycapLighting.GetLiquidGlassProfile(v, accent);
                        Assert(profile.Variant == v, $"Expected variant '{v}', got '{profile.Variant}'");
                        Assert(profile.BodyBrush.IsFrozen && profile.RimBrush.IsFrozen && profile.CausticBrush.IsFrozen,
                            $"Profile '{v}' brushes must be frozen");
                        Assert(profile.InnerHighlightPen.IsFrozen && profile.ChromaticCyanPen.IsFrozen,
                            $"Profile '{v}' pens must be frozen");

                        var blurred = LiquidGlassRefractor.CreateBlurredBackdropImage(
                            backdrop, 4, profile.SaturationBoost, profile.TintColor, profile.TintStrength);
                        Assert(blurred != null && blurred.IsFrozen, $"Blurred tinted backdrop for '{v}' must succeed and be frozen");

                        var vCfg = new AppConfig();
                        vCfg.Keycap.TransparentFill = true;
                        vCfg.Keycap.TransparentMaterial = "liquid-glass";
                        vCfg.Keycap.LiquidGlassVariant = v;
                        vCfg.Keycap.BorderRadius = 10;

                        var kc = new KeycapControl();
                        kc.Bind(new KeyEventItem("KeyA", Environment.TickCount64), vCfg, isPressed: false, GamepadLayoutKind.Xbox);
                        kc.Measure(new Size(200, 120));
                        kc.Arrange(new Rect(0, 0, kc.DesiredSize.Width, kc.DesiredSize.Height));
                        kc.ApplyLiquidBackdrop(backdrop, 20, 20, (int)Math.Ceiling(kc.DesiredSize.Width), (int)Math.Ceiling(kc.DesiredSize.Height), vCfg);
                        Assert(kc.HasRefractedBackdrop, $"KeycapControl should apply refracted backdrop for variant '{v}'");

                        // Check frosted grain activates ONLY on frosted variant
                        var grain = (Border)kc.FindName("GlassGrainLayer");
                        Assert((grain.Visibility == Visibility.Visible) == (v == "frosted"),
                            $"GlassGrainLayer visibility mismatch on variant '{v}'");

                        // Check metaball squircle contour respects non-ball radius & connects pairs
                        var panel = new StackPanel { Orientation = Orientation.Horizontal };
                        var k1 = new KeycapControl { Margin = new Thickness(0) };
                        var k2 = new KeycapControl { Margin = new Thickness(7, 0, 0, 0) };
                        var k3 = new KeycapControl { Margin = new Thickness(7, 0, 0, 0) };
                        foreach (var k in new[] { k1, k2, k3 })
                        {
                            k.SetMetaballFused(true);
                            k.Bind(new KeyEventItem("KeyD", Environment.TickCount64), vCfg, isPressed: false, GamepadLayoutKind.Xbox);
                            panel.Children.Add(k);
                        }
                        panel.Measure(new Size(600, 200));
                        panel.Arrange(new Rect(0, 0, panel.DesiredSize.Width, panel.DesiredSize.Height));
                        Assert(k1.SurfaceCornerRadius < k1.ShellElement.ActualHeight * 0.40,
                            $"Squircle radius ({k1.SurfaceCornerRadius:F1}) must stay sleek instead of forcing round balls (H={k1.ShellElement.ActualHeight:F1})");

                        var chain = new List<(KeycapControl, Rect, double)>
                        {
                            (k1, new Rect(0, 0, k1.ShellElement.ActualWidth, k1.ShellElement.ActualHeight), 1.0),
                            (k2, new Rect(k1.ShellElement.ActualWidth + 7, 0, k2.ShellElement.ActualWidth, k2.ShellElement.ActualHeight), 1.0),
                            (k3, new Rect(k1.ShellElement.ActualWidth + k2.ShellElement.ActualWidth + 14, 0, k3.ShellElement.ActualWidth, k3.ShellElement.ActualHeight), 1.0)
                        };
                        var geo = LiquidBridgeLayer.BuildChainContourGeometry(chain, 0.41, out int pairs, out Rect uBounds);
                        Assert(geo != null && pairs == 2 && uBounds.Width > k1.ShellElement.ActualWidth * 2,
                            $"Expected 2 connected pairs in squircle chain for '{v}', got {pairs}");
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw error;
        }

        private static void TestKeyMapsReverseVirtualKeyMapping()
        {
            int checkedCount = 0;
            for (uint vk = 0; vk <= 255; vk++)
            {
                foreach (bool ext in new[] { false, true })
                {
                    var name = KeyMaps.VirtualKeyToName(vk, ext);
                    if (name == null) continue;
                    checkedCount++;
                    Assert(KeyMaps.TryGetVirtualKey(name, out int resolved), $"TryGetVirtualKey failed for '{name}' (vk=0x{vk:X2}, ext={ext})");
                    if (name == "ShiftLeft") Assert(resolved == 0xA0, "ShiftLeft -> VK_LSHIFT");
                    else if (name == "ShiftRight") Assert(resolved == 0xA1, "ShiftRight -> VK_RSHIFT");
                    else if (name == "ControlLeft") Assert(resolved == 0xA2, "ControlLeft -> VK_LCONTROL");
                    else if (name == "ControlRight") Assert(resolved == 0xA3, "ControlRight -> VK_RCONTROL");
                    else if (name == "Alt") Assert(resolved == 0xA4, "Alt -> VK_LMENU");
                    else if (name == "AltGr") Assert(resolved == 0xA5, "AltGr -> VK_RMENU");
                    else if (name is "Return" or "KpReturn") Assert(resolved == 0x0D, $"{name} -> VK_RETURN");
                    else Assert(resolved == (int)vk, $"Roundtrip mismatch for '{name}': expected 0x{vk:X2}, got 0x{resolved:X2}");
                }
            }
            Assert(checkedCount >= 100, $"Expected >= 100 mapped VK entries, checked {checkedCount}");

            Assert(!KeyMaps.TryGetVirtualKey("Left", out _), "Mouse Left must return false");
            Assert(!KeyMaps.TryGetVirtualKey("Drag", out _), "Mouse Drag must return false");
            Assert(!KeyMaps.TryGetVirtualKey("ScrollUp", out _), "ScrollUp must return false");
            Assert(!KeyMaps.TryGetVirtualKey("Gamepad_South", out _), "Gamepad key must return false");
            Assert(!KeyMaps.TryGetVirtualKey("", out _), "Empty key must return false");
            Assert(!KeyMaps.TryGetVirtualKey("UnknownCustomKey", out _), "Unknown key must return false");
        }

        private static void TestKeyboardAndHookReconciliation()
        {
            var cfg = new AppConfig();
            cfg.General.ShowKeycapStream = true;
            cfg.General.ShowMouseEvents = true;
            cfg.General.Filter = "none";
            cfg.Gamepad.Enabled = true;
            cfg.Gamepad.ShowInKeycapStream = true;
            var mgr = new InputStateManager(cfg);

            mgr.OnKeyPress("ControlLeft", 100);
            mgr.OnKeyPress("KeyG", 110);
            mgr.OnMouseButtonPress(MouseButtonKind.Left, 120);
            mgr.OnGamepadButton(GamepadButton.South, true, 130);
            Assert(mgr.HasActiveKeyboardKeys, "Should report active keyboard keys");

            // Keep ControlLeft held, mark KeyG released (simulate missed WM_KEYUP on VM grab)
            var stale = mgr.ReconcileKeyboardKeys(k => k == "ControlLeft", 200);
            Assert(stale != null && stale.Count == 1 && stale[0] == "KeyG", "Only KeyG should be reconciled");
            Assert(mgr.PressedKeys.Contains("ControlLeft"), "Held ControlLeft remains pressed");
            Assert(!mgr.PressedKeys.Contains("KeyG"), "Stale KeyG released");
            Assert(mgr.PressedKeys.Contains("Left") && mgr.PressedMouseButtons.Contains(MouseButtonKind.Left), "Mouse button untouched by keyboard reconcile");
            Assert(mgr.PressedKeys.Contains("Gamepad_South"), "Gamepad key untouched by keyboard reconcile");

            // Release all remaining keyboard keys
            var releasedKb = mgr.ReleaseKeyboardKeys(250);
            Assert(releasedKb != null && releasedKb.Count == 1 && releasedKb[0] == "ControlLeft", "ControlLeft released");
            Assert(!mgr.HasActiveKeyboardKeys, "No keyboard keys left");

            // Disconnecting gamepad clears stuck Gamepad_* key
            mgr.NotifyGamepadDisconnected();
            Assert(!mgr.PressedKeys.Contains("Gamepad_South"), "Disconnected gamepad releases Gamepad_South");

            // Disabling gamepad in config also clears stuck Gamepad_* key during RefreshStreamFilter
            mgr.OnGamepadButton(GamepadButton.East, true, 300);
            Assert(mgr.PressedKeys.Contains("Gamepad_East"), "Gamepad_East pressed");
            cfg.Gamepad.ShowInKeycapStream = false;
            mgr.RefreshStreamFilter(cfg);
            Assert(!mgr.PressedKeys.Contains("Gamepad_East"), "Disabling ShowInKeycapStream clears Gamepad_East");

            // Orphaned Drag key without active mouse buttons gets cleaned by ReconcileMouseButtons and Tick
            mgr.OnMouseButtonRelease(MouseButtonKind.Left, 310);
            mgr.OnKeyPress("Drag", 320);
            Assert(mgr.PressedKeys.Contains("Drag"), "Orphaned Drag simulated");
            Assert(mgr.ReconcileMouseButtons(_ => true, 330), "ReconcileMouseButtons clears orphaned Drag");
            Assert(!mgr.PressedKeys.Contains("Drag"), "Orphaned Drag removed by reconcile");

            mgr.OnKeyPress("Drag", 340);
            Assert(mgr.Tick(350), "Tick clears orphaned Drag when no mouse button is pressed");
            Assert(!mgr.PressedKeys.Contains("Drag"), "Orphaned Drag removed by Tick");

            // Verify GlobalInputHookService reconciliation helpers via internal _physicalPressedKeys
            using var hook = new GlobalInputHookService();
            var field = typeof(GlobalInputHookService).GetField("_physicalPressedKeys", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert(field != null, "_physicalPressedKeys field exists");
            var pressedSet = (HashSet<string>)field!.GetValue(hook)!;
            pressedSet.Add("ShiftLeft");
            pressedSet.Add("KeyA");
            pressedSet.Add("KeyB");
            Assert(hook.HasPressedKeys, "Hook reports pressed keys");
            Assert(hook.ReconcilePressedKeys(k => k == "ShiftLeft"), "Hook reconciles stale keys");
            Assert(pressedSet.Count == 1 && pressedSet.Contains("ShiftLeft"), "Only ShiftLeft remains in hook");
            hook.ReleaseKeys(new[] { "ShiftLeft" });
            Assert(!hook.HasPressedKeys, "ReleaseKeys clears ShiftLeft");
            pressedSet.Add("KeyC");
            hook.ClearPressedKeys();
            Assert(!hook.HasPressedKeys, "ClearPressedKeys clears hook");
        }

        private static void TestVmGrabProtectionAndTelemetryCancel()
        {
            // VM / remote-control process detection
            Assert(OverlayWindow.IsInputGrabbingVmProcess("vmware"), "vmware matched");
            Assert(OverlayWindow.IsInputGrabbingVmProcess("vmware.exe"), "vmware.exe matched");
            Assert(OverlayWindow.IsInputGrabbingVmProcess("VMware-VMX.EXE"), "VMware-VMX.EXE matched");
            Assert(OverlayWindow.IsInputGrabbingVmProcess("vmplayer"), "vmplayer matched");
            Assert(OverlayWindow.IsInputGrabbingVmProcess("VirtualBoxVM"), "VirtualBoxVM matched");
            Assert(OverlayWindow.IsInputGrabbingVmProcess("mstsc"), "mstsc matched");
            Assert(OverlayWindow.IsInputGrabbingVmProcess("Parsec"), "Parsec matched");
            Assert(!OverlayWindow.IsInputGrabbingVmProcess("chrome"), "chrome excluded");
            Assert(!OverlayWindow.IsInputGrabbingVmProcess("code"), "code excluded");
            Assert(!OverlayWindow.IsInputGrabbingVmProcess(""), "empty excluded");
            Assert(!OverlayWindow.IsInputGrabbingVmProcess(null), "null excluded");

            // Silence timeout guard
            Assert(!OverlayWindow.ShouldReleaseVmGrabbedKeys(false, true, 5000, 1000), "Non-VM must not auto-release");
            Assert(!OverlayWindow.ShouldReleaseVmGrabbedKeys(true, false, 5000, 1000), "No active keys must not trigger");
            Assert(!OverlayWindow.ShouldReleaseVmGrabbedKeys(true, true, 5000, 0), "Zero lastActivityMs must not trigger");
            Assert(!OverlayWindow.ShouldReleaseVmGrabbedKeys(true, true, 2400, 1000), "Below 1500ms timeout must not trigger");
            Assert(OverlayWindow.ShouldReleaseVmGrabbedKeys(true, true, 2500, 1000), "At 1500ms timeout should trigger");

            // Targeted telemetry cancellation avoids bogus hold records without dropping other devices
            string tempDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_tel_cancel_test_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempDir);
            string dbPath = System.IO.Path.Combine(tempDir, "telemetry.jsonl");
            string cfgPath = System.IO.Path.Combine(tempDir, "config.json");
            try
            {
                var cfgService = new ConfigService(cfgPath);
                cfgService.Current.Telemetry.Enabled = true;
                cfgService.Current.Telemetry.RecordKeyboard = true;
                cfgService.Current.Telemetry.RecordMouse = true;
                cfgService.Current.Telemetry.RecordGamepad = true;

                long nowTicks = 1000;
                using var tel = new InputTelemetryService(
                    cfgService,
                    dbPath,
                    foregroundResolver: () => ("vmware", "VM"),
                    clockTicksProvider: () => nowTicks,
                    clockFrequency: 1000,
                    utcNowProvider: () => DateTime.UtcNow);

                tel.RecordPress("Keyboard", "KeyA");
                tel.RecordPress("Keyboard", "KeyB");
                tel.RecordPress("Mouse", "Left");
                nowTicks = 1500;

                tel.CancelActivePress("Keyboard", "KeyA");
                tel.RecordRelease("Keyboard", "KeyA"); // cancelled -> must produce no record
                tel.RecordRelease("Keyboard", "KeyB"); // active -> must record 500ms
                tel.CancelActiveDevicePresses("Mouse");
                tel.RecordRelease("Mouse", "Left");    // cancelled -> must produce no record

                var (summary, recent) = tel.Query(null, null);
                Assert(summary.Count == 1, $"Expected exactly 1 telemetry record, got {summary.Count}");
                Assert(recent[0].Device == "Keyboard" && recent[0].KeyName == "KeyB", "Only KeyB should be recorded");
                Assert(Math.Abs(recent[0].HoldMs - 500.0) < 0.1, $"Expected 500ms hold, got {recent[0].HoldMs}");
            }
            finally
            {
                try { if (System.IO.Directory.Exists(tempDir)) System.IO.Directory.Delete(tempDir, true); } catch { }
            }
        }
    }
}
