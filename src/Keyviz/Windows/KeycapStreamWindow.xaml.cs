using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Keyviz.Controls;
using Keyviz.Helpers;
using Keyviz.Models;
using Keyviz.Native;
using Keyviz.Services;

namespace Keyviz.Windows
{
    public partial class KeycapStreamWindow : Window
    {
        private const double LiveAnimBleedDip = 32;

        private sealed class GroupVisualEntry
        {
            public long GroupId { get; init; }
            public Brush? RainbowRim { get; init; }
            public LiquidBridgeLayer? LiquidBridge { get; init; }
            public Border RootBorder { get; init; } = null!;
            public StackPanel Panel { get; init; } = null!;
            public List<(string KeyName, int LastCount, KeycapControl Control)> Keys { get; } = new();
        }

        private readonly OverlayTopmostKeeper _topmostKeeper;
        private IntPtr _hwnd;
        private bool _isShown;
        private bool _editMode;
        private bool _suppressNextReposition;
        private DisplayInfo _lastDisplay = DisplayService.GetPrimaryDisplay();
        private readonly Dictionary<long, GroupVisualEntry> _activeVisuals = new();
        private readonly List<GroupVisualEntry> _exitingVisuals = new();
        private string _lastStyleSignature = string.Empty;
        private string _lastRenderSignature = string.Empty;
        private int _fadeOutGen;
        private bool _isFadingOut;
        private BackdropSnapshot? _cachedBackdrop;
        private BackdropSnapshot? _desktopBaseBackdrop;
        private ulong _lastBackdropHash;
        private readonly DispatcherTimer _liveBackdropTimer;
        private int _liveCaptureInFlight;
        private AppConfig? _lastConfig;
        private double _lastDpiX = 1.0;
        private double _lastDpiY = 1.0;
        private int _lastWinWidthPx;
        private int _lastWinHeightPx;
        private int _lastWindowScreenX;
        private int _lastWindowScreenY;

        public int ActiveGroupVisualCount => _activeVisuals.Count;
        public UIElement? GetGroupVisualRoot(long groupId) =>
            _activeVisuals.TryGetValue(groupId, out var entry) ? entry.RootBorder : null;

        public event Action<double, double>? CustomPositionChanged;
        public event Action? ResetPositionRequested;
        public event Action? ExitEditModeRequested;

        public KeycapStreamWindow(OverlayTopmostKeeper topmostKeeper)
        {
            InitializeComponent();
            _topmostKeeper = topmostKeeper;
            _liveBackdropTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(140)
            };
            _liveBackdropTimer.Tick += OnLiveBackdropTick;
            SourceInitialized += OnSourceInitialized;
            Closed += (_, _) =>
            {
                StopLiveBackdropTimer();
                ClearActiveVisuals();
                _cachedBackdrop = null;
                _desktopBaseBackdrop = null;
                _lastConfig = null;
                _topmostKeeper.RemoveWindow(_hwnd);
            };
            PreviewKeyDown += (_, e) =>
            {
                if (_editMode && e.Key == Key.Escape)
                {
                    ExitEditModeRequested?.Invoke();
                }
            };
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyExStyles(clickThrough: !_editMode);
            // NEVER set WDA_EXCLUDEFROMCAPTURE so Sunshine captures us cleanly
            _topmostKeeper.AddWindow(_hwnd);
            HideNative();
        }

        private void ApplyExStyles(bool clickThrough)
        {
            if (_hwnd == IntPtr.Zero) return;
            long exStyle = Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE);
            exStyle |= Win32Native.WS_EX_LAYERED | Win32Native.WS_EX_TOOLWINDOW;
            if (clickThrough)
            {
                exStyle |= Win32Native.WS_EX_TRANSPARENT | Win32Native.WS_EX_NOACTIVATE;
            }
            else
            {
                exStyle &= ~(Win32Native.WS_EX_TRANSPARENT | Win32Native.WS_EX_NOACTIVATE);
            }
            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, exStyle);
            Win32Native.SetWindowPos(
                _hwnd,
                Win32Native.HWND_TOPMOST,
                0, 0, 0, 0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_FRAMECHANGED);
        }

        private void CancelFadeOut()
        {
            _fadeOutGen++;
            _isFadingOut = false;
            KeycapStreamHost.BeginAnimation(OpacityProperty, null);
            KeycapStreamHost.Opacity = 1.0;
            KeycapStreamHost.RenderTransform = Transform.Identity;
        }

        private static void DisposeGroupVisualEntry(GroupVisualEntry entry)
        {
            GlassBrushes.StopRainbowRimAnimation(entry.RainbowRim);
            GlassBrushes.StopRainbowRimAnimation(entry.RootBorder.BorderBrush);
            entry.LiquidBridge?.Detach();
            foreach (var (_, _, ctrl) in entry.Keys)
            {
                ctrl.StopAllEffects();
            }
        }

        private void ClearActiveVisuals()
        {
            foreach (var entry in _activeVisuals.Values)
            {
                DisposeGroupVisualEntry(entry);
            }
            _activeVisuals.Clear();
            foreach (var exiting in _exitingVisuals)
            {
                DisposeGroupVisualEntry(exiting);
            }
            _exitingVisuals.Clear();
            KeycapStreamHost.Children.Clear();
            ExitingLayer.Children.Clear();
            _lastStyleSignature = string.Empty;
        }

        public void SetEditMode(bool enabled, AppConfig cfg, DisplayInfo display, bool forceShow = false)
        {
            StopLiveBackdropTimer();
            CancelFadeOut();
            ClearActiveVisuals();
            _editMode = enabled;
            _lastDisplay = display;
            _suppressNextReposition = false;
            EditBorder.Margin = new Thickness(0);
            Focusable = enabled;
            ApplyExStyles(clickThrough: !enabled);

            if (!enabled)
            {
                EditBar.Visibility = Visibility.Collapsed;
                EditBorder.BorderThickness = new Thickness(0);
                EditBorder.BorderBrush = Brushes.Transparent;
                EditBorder.Background = Brushes.Transparent;
                EditBorder.Cursor = Cursors.Arrow;
                HideNative();
                return;
            }

            if (!forceShow && !cfg.General.ShowKeycapStream)
            {
                HideNative();
                return;
            }

            EditBar.Visibility = Visibility.Visible;
            EditBorder.BorderThickness = new Thickness(1.5);
            EditBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(210, 0x3A, 0x86, 0xFF));
            EditBorder.Background = new SolidColorBrush(Color.FromArgb(30, 0x3A, 0x86, 0xFF));
            EditBorder.Cursor = Cursors.SizeAll;

            long now = Environment.TickCount64;
            var sample = new[]
            {
                new KeyGroup
                {
                    Id = -999,
                    CreatedAtMs = now,
                    Keys = new List<KeyEventItem>
                    {
                        new KeyEventItem("ControlLeft", now),
                        new KeyEventItem("ShiftLeft", now),
                        new KeyEventItem("KeyA", now)
                    }
                }
            };
            _lastRenderSignature = string.Empty;
            RenderInternal(sample, new[] { "ControlLeft", "ShiftLeft", "KeyA" }, cfg, GamepadLayoutKind.Xbox, display, listening: true, includeEditBarHeight: true);
        }

        public void Render(
            IReadOnlyList<KeyGroup> groups,
            IReadOnlyCollection<string> pressedKeys,
            AppConfig cfg,
            GamepadLayoutKind activeGamepadLayout,
            DisplayInfo display,
            bool listening)
        {
            _lastDisplay = display;
            if (_editMode) return;

            bool shouldShow = listening &&
                              groups.Count > 0 &&
                              (cfg.General.ShowKeycapStream || groups.Any(g => g.Keys.Any(k => k.IsGamepad)));

            if (!shouldShow)
            {
                string exitAnim = ResolveExitAnimation(cfg.Appearance);
                if (_isShown && !string.Equals(exitAnim, "none", StringComparison.OrdinalIgnoreCase))
                {
                    if (_isFadingOut) return;
                    _isFadingOut = true;
                    int gen = ++_fadeOutGen;
                    int exitDur = Math.Clamp((int)Math.Round(cfg.Appearance.AnimationDurationMs * 0.92), 140, 620);
                    PlayExitAnimation(KeycapStreamHost, exitAnim, exitDur, () =>
                    {
                        if (gen == _fadeOutGen && !_editMode)
                        {
                            _isFadingOut = false;
                            KeycapStreamHost.BeginAnimation(OpacityProperty, null);
                            KeycapStreamHost.Opacity = 1.0;
                            KeycapStreamHost.RenderTransform = Transform.Identity;
                            ClearActiveVisuals();
                            HideNative();
                        }
                    });
                    return;
                }

                CancelFadeOut();
                ClearActiveVisuals();
                HideNative();
                return;
            }

            RenderInternal(groups, pressedKeys, cfg, activeGamepadLayout, display, listening, includeEditBarHeight: false);
        }

        private void RenderInternal(
            IReadOnlyList<KeyGroup> groups,
            IReadOnlyCollection<string> pressedKeys,
            AppConfig cfg,
            GamepadLayoutKind activeGamepadLayout,
            DisplayInfo display,
            bool listening,
            bool includeEditBarHeight)
        {
            CancelFadeOut();

            string styleSig = BuildStyleSignature(cfg, activeGamepadLayout, includeEditBarHeight);
            string sig = styleSig + "#" + BuildGroupsSignature(groups, pressedKeys);
            if (_isShown && string.Equals(sig, _lastRenderSignature, StringComparison.Ordinal))
            {
                return;
            }
            _lastRenderSignature = sig;

            if (!string.Equals(styleSig, _lastStyleSignature, StringComparison.Ordinal))
            {
                ClearActiveVisuals();
                _lastStyleSignature = styleSig;
            }

            bool isRow = string.Equals(cfg.Appearance.FlexDirection, "row", StringComparison.OrdinalIgnoreCase);
            string animKind = cfg.Appearance.Animation?.ToLowerInvariant() ?? "fade";
            string effectKind = cfg.Appearance.KeycapEffect?.ToLowerInvariant() ?? "none";
            bool animateEnabled = !includeEditBarHeight && animKind != "none";
            bool hasCssAnim = cfg.Keycap.CustomCssEnabled && !string.IsNullOrWhiteSpace(cfg.Keycap.CustomCss) &&
                              !string.IsNullOrWhiteSpace(KeycapCssEngine.GetCached(cfg.Keycap.CustomCss).Keycap.AnimationEffect);
            bool dropletBridge = !includeEditBarHeight && IsDropletBridgeEnabled(cfg);
            double keyGap = ResolveKeySpacing(cfg.Keycap, dropletBridge);
            bool playKeyEffect = !includeEditBarHeight && (effectKind is not ("none" or "rainbow-rim") || hasCssAnim);
            var accentColor = GlassBrushes.KeycapAccent(cfg.Keycap);

            var (hAlign, vAlign) = UiHelpers.ParseAlignment(cfg.Appearance.Alignment);
            KeycapStreamHost.Orientation = isRow ? Orientation.Horizontal : Orientation.Vertical;

            double bleed = includeEditBarHeight ? 0 : LiveAnimBleedDip;
            EditBorder.Margin = new Thickness(bleed);

            // Remove expired groups no longer in state list.
            // Move exiting groups into the zero-layout-impact ExitingLayer Canvas so they animate out
            // in place WITHOUT inflating KeycapStreamHost's height, stacking vertically, or making active keys jump.
            string exitAnimKind = ResolveExitAnimation(cfg.Appearance);
            bool animateExit = !includeEditBarHeight && !string.Equals(exitAnimKind, "none", StringComparison.OrdinalIgnoreCase);
            bool singleGroupMode = !cfg.General.ShowEventHistory;
            var liveIds = new HashSet<long>();
            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].Keys.Count > 0) liveIds.Add(groups[i].Id);
            }
            foreach (var staleId in _activeVisuals.Keys.Where(id => !liveIds.Contains(id)).ToList())
            {
                if (_activeVisuals.TryGetValue(staleId, out var stale))
                {
                    _activeVisuals.Remove(staleId);

                    // Capture visual offset relative to ExitingLayer BEFORE removing from KeycapStreamHost
                    Point relPos = new Point(0, 0);
                    bool hadLayout = stale.RootBorder.ActualWidth >= 1 && stale.RootBorder.ActualHeight >= 1;
                    if (hadLayout)
                    {
                        try
                        {
                            relPos = stale.RootBorder.TranslatePoint(new Point(0, 0), ExitingLayer);
                        }
                        catch
                        {
                            hadLayout = false;
                        }
                    }

                    KeycapStreamHost.Children.Remove(stale.RootBorder);

                    if (animateExit && _isShown && hadLayout)
                    {
                        // In single-group mode, allow at most 1 exiting group so rapid typing never piles up ghosts
                        if (singleGroupMode)
                        {
                            for (int ei = _exitingVisuals.Count - 1; ei >= 0; ei--)
                            {
                                var oldExit = _exitingVisuals[ei];
                                _exitingVisuals.RemoveAt(ei);
                                DisposeGroupVisualEntry(oldExit);
                                ExitingLayer.Children.Remove(oldExit.RootBorder);
                            }
                        }

                        // Stop internal animations on the exiting group's liquid bridge/keycaps to save CPU
                        stale.LiquidBridge?.StopAnimation();

                        stale.RootBorder.Margin = new Thickness(0);
                        Canvas.SetLeft(stale.RootBorder, relPos.X);
                        Canvas.SetTop(stale.RootBorder, relPos.Y);
                        ExitingLayer.Children.Add(stale.RootBorder);
                        _exitingVisuals.Add(stale);

                        int exitDur = singleGroupMode
                            ? Math.Clamp((int)Math.Round(cfg.Appearance.AnimationDurationMs * 0.65), 110, 220)
                            : Math.Clamp((int)Math.Round(cfg.Appearance.AnimationDurationMs * 0.85), 130, 480);
                        var captured = stale;
                        PlayExitAnimation(captured.RootBorder, exitAnimKind, exitDur, () =>
                        {
                            if (_exitingVisuals.Remove(captured))
                            {
                                DisposeGroupVisualEntry(captured);
                                ExitingLayer.Children.Remove(captured.RootBorder);
                            }
                        });
                    }
                    else
                    {
                        DisposeGroupVisualEntry(stale);
                    }
                }
            }

            var pendingStarts = new List<Action>();
            int visibleIdx = 0;

            for (int gi = 0; gi < groups.Count; gi++)
            {
                var group = groups[gi];
                if (group.Keys.Count == 0) continue;

                bool isLatestGroup = gi == groups.Count - 1;
                var groupMargin = new Thickness(isRow && visibleIdx > 0 ? 10 : 0, !isRow && visibleIdx > 0 ? 8 : 0, 0, 0);
                visibleIdx++;

                if (_activeVisuals.TryGetValue(group.Id, out var existing))
                {
                    // Reuse existing visual tree so in-flight entry animations are NEVER killed on KeyUp/repeat!
                    existing.RootBorder.Margin = groupMargin;
                    existing.RootBorder.HorizontalAlignment = hAlign;
                    existing.Panel.HorizontalAlignment = hAlign;

                    while (existing.Keys.Count > group.Keys.Count)
                    {
                        int lastIdx = existing.Keys.Count - 1;
                        existing.Keys[lastIdx].Control.StopAllEffects();
                        existing.Panel.Children.Remove(existing.Keys[lastIdx].Control);
                        existing.Keys.RemoveAt(lastIdx);
                    }

                    existing.LiquidBridge?.Configure(cfg, dropletBridge, animateRainbow: !includeEditBarHeight);
                    bool anyNewKeyJoined = false;
                    bool anyKeyPulsed = false;

                    for (int ki = 0; ki < group.Keys.Count; ki++)
                    {
                        var keyItem = group.Keys[ki];
                        bool isPressed = isLatestGroup && !keyItem.IsReleased && pressedKeys.Contains(keyItem.Name);

                        if (ki < existing.Keys.Count)
                        {
                            var prev = existing.Keys[ki];
                            bool countIncreased = isLatestGroup && keyItem.PressedCount > prev.LastCount;
                            bool sameKey = string.Equals(prev.KeyName, keyItem.Name, StringComparison.Ordinal);

                            prev.Control.Visibility = Visibility.Visible;
                            prev.Control.Margin = new Thickness(ki > 0 ? keyGap : 0, 0, 0, 0);
                            prev.Control.SetMetaballFused(dropletBridge);
                            prev.Control.Bind(keyItem, cfg, isPressed, activeGamepadLayout, dropletBridge ? null : existing.RainbowRim);
                            existing.Keys[ki] = (keyItem.Name, keyItem.PressedCount, prev.Control);

                            if (playKeyEffect && isLatestGroup && (countIncreased || !sameKey))
                            {
                                anyKeyPulsed = true;
                                var ctrl = prev.Control;
                                pendingStarts.Add(() => ctrl.PlayEffect(effectKind, accentColor, cfg.Appearance.AnimationDurationMs));
                            }
                        }
                        else
                        {
                            anyNewKeyJoined = true;
                            var keycap = new KeycapControl
                            {
                                Margin = new Thickness(ki > 0 ? keyGap : 0, 0, 0, 0)
                            };
                            keycap.SetMetaballFused(dropletBridge);
                            keycap.Bind(keyItem, cfg, isPressed, activeGamepadLayout, dropletBridge ? null : existing.RainbowRim);
                            existing.Panel.Children.Add(keycap);
                            existing.Keys.Add((keyItem.Name, keyItem.PressedCount, keycap));

                            if (animateEnabled && isLatestGroup)
                            {
                                string joinAnim = dropletBridge && animKind is "fade" or "liquid-bud" ? "liquid-bud" : animKind;
                                PrepareEntryAnimation(keycap, joinAnim, isJoiningGroup: true);
                                var target = keycap;
                                int dur = cfg.Appearance.AnimationDurationMs;
                                pendingStarts.Add(() => StartEntryAnimation(target, joinAnim, dur, 0, isJoiningGroup: true));
                            }
                            if (playKeyEffect && isLatestGroup)
                                pendingStarts.Add(() => keycap.PlayEffect(effectKind, accentColor, cfg.Appearance.AnimationDurationMs));
                        }
                    }

                    if (dropletBridge && existing.LiquidBridge != null && isLatestGroup && (anyNewKeyJoined || anyKeyPulsed))
                    {
                        var br = existing.LiquidBridge;
                        bool joined = anyNewKeyJoined;
                        int dur = cfg.Appearance.AnimationDurationMs;
                        bool hasShimmer = EffectPicker.Normalize(effectKind).Split(',').Contains("shimmer");
                        pendingStarts.Add(() =>
                        {
                            br.TriggerSurfaceTension(dur, isNewJoin: joined);
                            if (hasShimmer) br.TriggerShimmer(dur);
                        });
                    }
                }
                else
                {
                    var panel = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = hAlign
                    };
                    var rainbowRim = !dropletBridge && effectKind.Split(',').Contains("rainbow-rim")
                        ? GlassBrushes.CreateAnimatedRainbowRimBrush(animate: !includeEditBarHeight)
                        : null;
                    var keyEntries = new List<(string KeyName, int LastCount, KeycapControl Control)>(group.Keys.Count);

                    for (int ki = 0; ki < group.Keys.Count; ki++)
                    {
                        var keyItem = group.Keys[ki];
                        bool isPressed = isLatestGroup && !keyItem.IsReleased && pressedKeys.Contains(keyItem.Name);
                        var keycap = new KeycapControl
                        {
                            Margin = new Thickness(ki > 0 ? keyGap : 0, 0, 0, 0)
                        };
                        keycap.SetMetaballFused(dropletBridge);
                        keycap.Bind(keyItem, cfg, isPressed, activeGamepadLayout, rainbowRim);
                        panel.Children.Add(keycap);
                        keyEntries.Add((keyItem.Name, keyItem.PressedCount, keycap));

                        if (animateEnabled && isLatestGroup && animKind == "wave")
                        {
                            PrepareEntryAnimation(keycap, "wave");
                            var target = keycap;
                            int stagger = ki;
                            int dur = cfg.Appearance.AnimationDurationMs;
                            pendingStarts.Add(() => StartEntryAnimation(target, "wave", dur, stagger));
                        }
                        if (playKeyEffect && isLatestGroup)
                            pendingStarts.Add(() => keycap.PlayEffect(effectKind, accentColor, cfg.Appearance.AnimationDurationMs));
                    }

                    var groupBorder = GlassBrushes.BuildGroupContainer(
                        panel,
                        cfg.Keycap,
                        accentColor,
                        new Thickness(10, 7, 10, 7));
                    ApplyCustomCssToGroup(groupBorder, cfg);
                    LiquidBridgeLayer? liquidBridge = null;
                    if (dropletBridge)
                    {
                        liquidBridge = AttachLiquidBridge(groupBorder, panel, cfg, animateRainbow: !includeEditBarHeight);
                        if (isLatestGroup)
                        {
                            var br = liquidBridge;
                            int dur = cfg.Appearance.AnimationDurationMs;
                            bool hasShimmer = EffectPicker.Normalize(effectKind).Split(',').Contains("shimmer");
                            bool multi = group.Keys.Count >= 2;
                            if (multi || hasShimmer)
                            {
                                pendingStarts.Add(() =>
                                {
                                    if (multi) br.TriggerSurfaceTension(dur, isNewJoin: true);
                                    if (hasShimmer) br.TriggerShimmer(dur);
                                });
                            }
                        }
                    }
                    groupBorder.Margin = groupMargin;
                    groupBorder.HorizontalAlignment = hAlign;

                    var entry = new GroupVisualEntry
                    {
                        GroupId = group.Id,
                        RainbowRim = rainbowRim,
                        LiquidBridge = liquidBridge,
                        RootBorder = groupBorder,
                        Panel = panel
                    };
                    entry.Keys.AddRange(keyEntries);

                    _activeVisuals[group.Id] = entry;
                    KeycapStreamHost.Children.Add(groupBorder);

                    if (animateEnabled && isLatestGroup && animKind != "wave")
                    {
                        PrepareEntryAnimation(groupBorder, animKind);
                        var target = groupBorder;
                        int dur = cfg.Appearance.AnimationDurationMs;
                        pendingStarts.Add(() => StartEntryAnimation(target, animKind, dur, 0));
                    }
                }
            }

            // Reserve a stable horizontal surface so common chords never resize the layered HWND.
            var anchor = cfg.Appearance.UseCustomPosition ? HorizontalAlignment.Center : hAlign;
            KeycapStreamHost.HorizontalAlignment = includeEditBarHeight ? hAlign : anchor;
            KeycapStreamHost.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var area = display.WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(this);
            double sx = dpi.DpiScaleX;
            double sy = dpi.DpiScaleY;
            if (!cfg.Keycap.ShowPressCount && !includeEditBarHeight)
            {
                // Make room for the newest repeat without shrinking the keyboard or hiding a held modifier.
                double available = area.Width / sx - 20 - bleed * 2;
                double rowWidth = KeycapStreamHost.DesiredSize.Width;
                foreach (var group in groups)
                {
                    if (!_activeVisuals.TryGetValue(group.Id, out var visual)) continue;
                    double width = isRow ? rowWidth : visual.RootBorder.DesiredSize.Width;
                    for (int i = 0; i < group.Keys.Count - 1 && width > available; i++)
                    {
                        if (!group.Keys[i].IsReleased && !group.ArchivedAtMs.HasValue) continue;
                        var key = visual.Keys[i].Control;
                        width -= key.DesiredSize.Width;
                        rowWidth -= key.DesiredSize.Width;
                        key.Visibility = Visibility.Collapsed;
                    }
                }
                KeycapStreamHost.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }
            double extraH = includeEditBarHeight ? 30 : 0;
            double extraW = includeEditBarHeight ? 18 : 0;
            double dipW = Math.Max(includeEditBarHeight ? 160 : 32, Math.Ceiling(KeycapStreamHost.DesiredSize.Width + 20 + extraW + bleed * 2));
            double dipH = Math.Max(32, Math.Ceiling(KeycapStreamHost.DesiredSize.Height + 20 + extraH + bleed * 2));
            double reservedWidth = includeEditBarHeight ? dipW : Math.Min(area.Width / sx, cfg.Keycap.FontSize * 20 + 20 + bleed * 2);
            double windowWidth = Math.Max(dipW, reservedWidth);

            if (_hwnd == IntPtr.Zero)
            {
                Width = windowWidth;
                Height = dipH;
            }
            else
            {
                int contentW = Math.Max(1, (int)Math.Ceiling(dipW * sx));
                int winW = Math.Max(1, (int)Math.Ceiling(windowWidth * sx));
                int winH = Math.Max(1, (int)Math.Ceiling(dipH * sy));
                int bleedPx = (int)Math.Round(bleed * sx);
                int bleedPy = (int)Math.Round(bleed * sy);
                int reserveOffset = anchor switch
                {
                    HorizontalAlignment.Center => (winW - contentW) / 2,
                    HorizontalAlignment.Right => winW - contentW,
                    _ => 0
                };

                if (!_suppressNextReposition)
                {
                    int x, y;
                    if (cfg.Appearance.UseCustomPosition)
                    {
                        x = area.Left + (int)Math.Round(cfg.Appearance.CustomX * sx) - contentW / 2;
                        y = area.Top + (int)Math.Round(cfg.Appearance.CustomY * sy) - (winH - bleedPy);
                    }
                    else
                    {
                        int padX = (int)Math.Round(cfg.Appearance.MarginX * sx);
                        int padY = (int)Math.Round(cfg.Appearance.MarginY * sy);
                        x = hAlign switch
                        {
                            HorizontalAlignment.Left => area.Left + padX - bleedPx,
                            HorizontalAlignment.Center => area.Left + (area.Width - contentW) / 2,
                            _ => area.Right - contentW - padX + bleedPx
                        };
                        y = vAlign switch
                        {
                            VerticalAlignment.Top => area.Top + padY - bleedPy,
                            VerticalAlignment.Center => area.Top + (area.Height - winH) / 2,
                            _ => area.Bottom - winH - padY + bleedPy
                        };
                    }

                    // Clamp the keycaps, then position the transparent space around them.
                    x = Math.Clamp(x, area.Left - bleedPx, Math.Max(area.Left - bleedPx, area.Right - contentW + bleedPx));
                    y = Math.Clamp(y, area.Top - bleedPy, Math.Max(area.Top - bleedPy, area.Bottom - winH + bleedPy));
                    _lastWindowScreenX = x - reserveOffset;
                    _lastWindowScreenY = y;
                    Win32Native.SetWindowPos(_hwnd, Win32Native.HWND_TOPMOST, _lastWindowScreenX, _lastWindowScreenY, winW, winH,
                        Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
                }
                else
                {
                    _suppressNextReposition = false;
                    Win32Native.SetWindowPos(_hwnd, Win32Native.HWND_TOPMOST, 0, 0, winW, winH,
                        Win32Native.SWP_NOMOVE | Win32Native.SWP_NOACTIVATE | Win32Native.SWP_NOOWNERZORDER);
                }

                // Arrange after the native client area has been resized, before starting any animation.
                UpdateLayout();

                _lastConfig = cfg;
                _lastDpiX = sx;
                _lastDpiY = sy;
                _lastWinWidthPx = winW;
                _lastWinHeightPx = winH;

                // Real optical Liquid Glass backdrop capture:
                // Capture full horizontal monitor strip BEFORE ShowWindow so even a 10+ key growing chord
                // NEVER exceeds the captured backdrop bounds (eliminating horizontal edge-clamp streaks!).
                bool wantsBackdrop = !includeEditBarHeight && WantsRealBackdrop(cfg);
                if (wantsBackdrop)
                {
                    int stripX = area.Left;
                    int stripW = Math.Max(winW, area.Width);
                    int stripY = Math.Max(area.Top, _lastWindowScreenY - 16);
                    int stripH = Math.Min(area.Height, winH + 48);

                    bool outsideCached = _cachedBackdrop == null ||
                                         _lastWindowScreenX < _cachedBackdrop.ScreenLeft ||
                                         _lastWindowScreenX + winW > _cachedBackdrop.ScreenLeft + _cachedBackdrop.Width ||
                                         _lastWindowScreenY < _cachedBackdrop.ScreenTop ||
                                         _lastWindowScreenY + winH > _cachedBackdrop.ScreenTop + _cachedBackdrop.Height;

                    bool needFresh = _cachedBackdrop == null ||
                                     (!_isShown && (Environment.TickCount64 - _cachedBackdrop.CapturedAtMs > 120 || outsideCached));
                    if (needFresh && !_isShown)
                    {
                        var captured = LiquidGlassRefractor.CaptureDesktopRegion(stripX, stripY, stripW, stripH)
                                       ?? LiquidGlassRefractor.CaptureDesktopRegion(_lastWindowScreenX, _lastWindowScreenY, winW, winH);
                        _cachedBackdrop = captured;
                        _desktopBaseBackdrop = captured;
                        _lastBackdropHash = LiveBackdropCapturer.ComputeFastContentHash(captured);
                    }
                    ApplyBackdropToActiveKeycaps(cfg, sx, sy);
                }
                else
                {
                    StopLiveBackdropTimer();
                    _cachedBackdrop = null;
                    _desktopBaseBackdrop = null;
                    _lastBackdropHash = 0;
                }

                if (!_isShown)
                {
                    Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
                    _isShown = true;
                    _topmostKeeper.NotifyVisibilityChanged();
                }

                if (wantsBackdrop && cfg.Keycap.LiquidLiveBackdrop && !_editMode)
                {
                    EnsureLiveBackdropTimer();
                }
                else
                {
                    StopLiveBackdropTimer();
                }
            }

            // Start queued animations cleanly AFTER window show & layout so t=0 is the exact first visible frame
            for (int i = 0; i < pendingStarts.Count; i++)
            {
                pendingStarts[i]();
            }
        }

        private void Draggable_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!_editMode) return;
            if (e.OriginalSource is DependencyObject dep && FindParentButton(dep) != null) return;

            try
            {
                DragMove();
                if (_hwnd != IntPtr.Zero && Win32Native.GetWindowRect(_hwnd, out var rect))
                {
                    var dpi = VisualTreeHelper.GetDpi(this);
                    double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                    double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
                    var area = _lastDisplay.WorkingArea;
                    double centerX = Math.Round(((rect.Left + rect.Right) * 0.5 - area.Left) / sx);
                    double bottomY = Math.Round((rect.Bottom - area.Top) / sy);
                    _suppressNextReposition = true;
                    CustomPositionChanged?.Invoke(centerX, bottomY);
                }
            }
            catch { }
            e.Handled = true;
        }

        private void LockBtn_Click(object sender, RoutedEventArgs e)
        {
            ExitEditModeRequested?.Invoke();
        }

        private void ResetPosBtn_Click(object sender, RoutedEventArgs e)
        {
            ResetPositionRequested?.Invoke();
        }

        private static Button? FindParentButton(DependencyObject obj)
        {
            while (obj != null)
            {
                if (obj is Button b) return b;
                obj = VisualTreeHelper.GetParent(obj);
            }
            return null;
        }

        private static string BuildStyleSignature(AppConfig cfg, GamepadLayoutKind activeGamepadLayout, bool includeEditBarHeight)
        {
            var sb = new StringBuilder(180);
            sb.Append(cfg.Appearance.KeycapStyle).Append('|')
              .Append(cfg.Appearance.Animation).Append('|')
              .Append(cfg.Appearance.ExitAnimation).Append('|')
              .Append(cfg.Appearance.KeycapEffect).Append('|')
              .Append(cfg.Appearance.Alignment).Append('|')
              .Append(cfg.Appearance.FlexDirection).Append('|')
              .Append(cfg.Appearance.MarginX).Append(',').Append(cfg.Appearance.MarginY).Append('|')
              .Append(cfg.Appearance.UseCustomPosition).Append(',').Append(cfg.Appearance.CustomX).Append(',').Append(cfg.Appearance.CustomY).Append('|')
              .Append(cfg.Keycap.FontSize).Append('|')
              .Append(cfg.Keycap.Color).Append('|').Append(cfg.Keycap.SecondaryColor).Append('|')
              .Append(cfg.Keycap.UseGradient).Append('|')
              .Append(cfg.Keycap.TextColor).Append('|')
              .Append(cfg.Keycap.BorderEnabled).Append('|').Append(cfg.Keycap.BorderWidth).Append('|').Append(cfg.Keycap.BorderColor).Append('|')
              .Append(cfg.Keycap.BackgroundEnabled).Append('|').Append(cfg.Keycap.BackgroundStyle).Append('|').Append(cfg.Keycap.BackgroundColor).Append('|')
              .Append(cfg.Keycap.BorderRadius).Append('|')
              .Append(cfg.Keycap.HighlightModifier).Append('|').Append(cfg.Keycap.ModifierColor).Append('|')
              .Append(cfg.Keycap.ShowIcon).Append('|').Append(cfg.Keycap.ShowSymbol).Append('|')
              .Append(cfg.Keycap.ShowPressCount).Append('|').Append(cfg.Keycap.TransparentFill).Append('|')
              .Append(cfg.Keycap.TransparentMaterial).Append('|')
              .Append(cfg.Keycap.LiquidGlassVariant).Append('|')
              .Append(cfg.Keycap.LiquidRealBackdrop).Append('|')
              .Append(cfg.Keycap.LiquidLiveBackdrop).Append('|')
              .Append(cfg.Keycap.LiquidRefraction).Append('|')
              .Append(cfg.Keycap.LiquidDispersion).Append('|')
              .Append(cfg.Keycap.LiquidBlurRadius).Append('|')
              .Append(cfg.Keycap.KeySpacing).Append('|')
              .Append(cfg.Keycap.CustomCssEnabled).Append('|')
              .Append(cfg.Keycap.CustomCssEnabled ? cfg.Keycap.CustomCss : string.Empty).Append('|')
              .Append(cfg.Keycap.ModifierSecondaryColor).Append('|').Append(cfg.Keycap.ModifierTextColor).Append('|').Append(cfg.Keycap.ModifierBorderColor).Append('|')
              .Append(cfg.Gamepad.Layout).Append('|').Append(cfg.Gamepad.UseFaceButtonColors).Append('|').Append(cfg.Gamepad.AccentColor).Append('|')
              .Append(cfg.Keycap.Caps).Append('|').Append(cfg.Keycap.Variant).Append('|')
              .Append(cfg.Keycap.TextAlignment).Append('|').Append(cfg.Keycap.IconAlignment).Append('|')
              .Append(activeGamepadLayout).Append('|')
              .Append(includeEditBarHeight ? "EDIT" : "LIVE");
            return sb.ToString();
        }

        private static string BuildGroupsSignature(IReadOnlyList<KeyGroup> groups, IReadOnlyCollection<string> pressedKeys)
        {
            var sb = new StringBuilder(96);
            for (int gi = 0; gi < groups.Count; gi++)
            {
                var g = groups[gi];
                sb.Append(g.Id).Append(':');
                bool isLatest = gi == groups.Count - 1;
                for (int ki = 0; ki < g.Keys.Count; ki++)
                {
                    var k = g.Keys[ki];
                    sb.Append(k.Name).Append(',').Append(k.PressedCount).Append(',')
                      .Append(isLatest && !k.IsReleased && pressedKeys.Contains(k.Name) ? '1' : '0').Append(';');
                }
                sb.Append('|');
            }
            return sb.ToString();
        }

        public void HideNative()
        {
            StopLiveBackdropTimer();
            CancelFadeOut();
            ClearActiveVisuals();
            _cachedBackdrop = null;
            _desktopBaseBackdrop = null;
            _lastBackdropHash = 0;
            _lastRenderSignature = string.Empty;
            if (_hwnd == IntPtr.Zero) return;
            bool wasShown = _isShown;
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
            _isShown = false;
            if (wasShown)
            {
                _topmostKeeper.NotifyVisibilityChanged();
            }
        }

        private void EnsureLiveBackdropTimer()
        {
            if (!_liveBackdropTimer.IsEnabled)
            {
                _liveBackdropTimer.Start();
            }
        }

        private void StopLiveBackdropTimer()
        {
            if (_liveBackdropTimer.IsEnabled)
            {
                _liveBackdropTimer.Stop();
            }
        }

        private void OnLiveBackdropTick(object? sender, EventArgs e)
        {
            if (!_isShown || _editMode || _hwnd == IntPtr.Zero || _lastConfig == null ||
                !WantsRealBackdrop(_lastConfig) || !_lastConfig.Keycap.LiquidLiveBackdrop)
            {
                StopLiveBackdropTimer();
                return;
            }
            if (Interlocked.CompareExchange(ref _liveCaptureInFlight, 1, 0) != 0)
            {
                return;
            }

            var cfg = _lastConfig;
            var hwnd = _hwnd;
            var area = _lastDisplay.WorkingArea;
            double sx = _lastDpiX;
            double sy = _lastDpiY;
            int winW = Math.Max(64, _lastWinWidthPx);
            int winH = Math.Max(48, _lastWinHeightPx);
            int stripX = area.Left;
            int stripW = Math.Max(winW, area.Width);
            int stripY = Math.Max(area.Top, _lastWindowScreenY - 16);
            int stripH = Math.Min(area.Height, winH + 48);
            var baseSnap = _desktopBaseBackdrop;
            ulong prevHash = _lastBackdropHash;

            var cssProps = cfg.Keycap.CustomCssEnabled && !string.IsNullOrWhiteSpace(cfg.Keycap.CustomCss)
                ? KeycapCssEngine.GetCached(cfg.Keycap.CustomCss).Keycap
                : null;
            int blurRadius = cssProps?.BackdropBlur ?? cfg.Keycap.LiquidBlurRadius;
            var accent = GlassBrushes.KeycapAccent(cfg.Keycap);
            var profile = KeycapLighting.GetLiquidGlassProfile(cfg.Keycap.LiquidGlassVariant, accent);
            double sat = cssProps?.BackdropSaturate ?? profile.SaturationBoost;

            Task.Run(() =>
            {
                try
                {
                    var snap = LiveBackdropCapturer.CaptureBehindOverlay(hwnd, stripX, stripY, stripW, stripH, baseSnap);
                    if (snap == null) return;
                    ulong newHash = LiveBackdropCapturer.ComputeFastContentHash(snap);
                    if (newHash != 0 && newHash == prevHash) return;

                    var preBlurred = LiquidGlassRefractor.CreateBlurredBackdropImage(
                        snap, blurRadius, sat, profile.TintColor, profile.TintStrength);

                    Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                    {
                        if (!_isShown || _editMode || _lastConfig == null) return;
                        _cachedBackdrop = snap;
                        _lastBackdropHash = newHash;
                        ApplyBackdropToActiveKeycaps(cfg, sx, sy, preBlurred, blurRadius, profile.Variant);
                    });
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _liveCaptureInFlight, 0);
                }
            });
        }

        public static double ResolveKeySpacing(KeycapSettings kc, bool dropletBridge)
        {
            double s = double.IsFinite(kc.KeySpacing) ? Math.Clamp(kc.KeySpacing, 2.0, 24.0) : 7.0;
            return dropletBridge ? Math.Clamp(s, 3.0, 18.0) : s;
        }

        private static bool WantsRealBackdrop(AppConfig cfg)
        {
            if (cfg.Keycap.HasLiquidGlass && cfg.Keycap.LiquidRealBackdrop) return true;
            if (cfg.Keycap.CustomCssEnabled && !string.IsNullOrWhiteSpace(cfg.Keycap.CustomCss))
            {
                var k = KeycapCssEngine.GetCached(cfg.Keycap.CustomCss).Keycap;
                return k.BackdropBlur.HasValue || k.Refraction.HasValue;
            }
            return false;
        }

        private void ApplyBackdropToActiveKeycaps(
            AppConfig cfg,
            double dpiX,
            double dpiY,
            BitmapSource? preBlurred = null,
            int preBlurredRadius = -1,
            string? preBlurredVariant = null)
        {
            if (_cachedBackdrop == null || !double.IsFinite(dpiX) || dpiX <= 0 || !double.IsFinite(dpiY) || dpiY <= 0) return;
            foreach (var entry in _activeVisuals.Values)
            {
                if (entry.LiquidBridge != null && entry.LiquidBridge.IsBridgeEnabled)
                {
                    try
                    {
                        var pos = entry.LiquidBridge.TranslatePoint(new Point(0, 0), this);
                        int ox = (int)Math.Round(pos.X * dpiX) + (_lastWindowScreenX - _cachedBackdrop.ScreenLeft);
                        int oy = (int)Math.Round(pos.Y * dpiY) + (_lastWindowScreenY - _cachedBackdrop.ScreenTop);
                        entry.LiquidBridge.SetBackdrop(_cachedBackdrop, ox, oy, dpiX, dpiY, preBlurred, preBlurredRadius, preBlurredVariant);
                    }
                    catch { }
                    continue;
                }

                foreach (var (_, _, ctrl) in entry.Keys)
                {
                    if (ctrl.Visibility != Visibility.Visible || ctrl.ActualWidth < 4 || ctrl.ActualHeight < 4) continue;
                    try
                    {
                        var pos = ctrl.TranslatePoint(new Point(0, 0), this);
                        int ox = (int)Math.Round(pos.X * dpiX) + (_lastWindowScreenX - _cachedBackdrop.ScreenLeft);
                        int oy = (int)Math.Round(pos.Y * dpiY) + (_lastWindowScreenY - _cachedBackdrop.ScreenTop);
                        int pw = Math.Max(4, (int)Math.Round(ctrl.ActualWidth * dpiX));
                        int ph = Math.Max(4, (int)Math.Round(ctrl.ActualHeight * dpiY));
                        ctrl.ApplyLiquidBackdrop(_cachedBackdrop, ox, oy, pw, ph, cfg);
                    }
                    catch { }
                }
            }
        }

        internal static bool IsDropletBridgeEnabled(AppConfig cfg)
        {
            string effects = EffectPicker.Normalize(cfg.Appearance.KeycapEffect);
            if (effects.Split(',').Contains("droplet")) return true;
            if (cfg.Keycap.CustomCssEnabled && !string.IsNullOrWhiteSpace(cfg.Keycap.CustomCss))
            {
                string? cssAnim = KeycapCssEngine.GetCached(cfg.Keycap.CustomCss).Keycap.AnimationEffect;
                if (!string.IsNullOrWhiteSpace(cssAnim) && cssAnim.Split(',').Contains("droplet")) return true;
            }
            return false;
        }

        internal static LiquidBridgeLayer AttachLiquidBridge(Border groupRoot, StackPanel keysPanel, AppConfig cfg, bool animateRainbow = true)
        {
            var bridge = new LiquidBridgeLayer();
            bridge.Attach(keysPanel);
            bridge.Configure(cfg, enabled: true, animateRainbow: animateRainbow);
            if (groupRoot.Child is Grid layers)
            {
                Panel.SetZIndex(bridge, 1);
                layers.Children.Add(bridge);
            }
            return bridge;
        }

        internal static void ApplyCustomCssToGroup(Border groupRoot, AppConfig cfg)
        {
            if (!cfg.Keycap.CustomCssEnabled || string.IsNullOrWhiteSpace(cfg.Keycap.CustomCss)) return;
            var gp = KeycapCssEngine.GetCached(cfg.Keycap.CustomCss).Group;
            if (groupRoot.Child is not Grid layers || layers.Children.Count < 1 || layers.Children[0] is not Border backdrop) return;

            if (gp.Background != null)
            {
                backdrop.Background = gp.Background;
                backdrop.Child = null;
            }
            if (gp.BorderBrush != null) backdrop.BorderBrush = gp.BorderBrush;
            if (gp.BorderWidth.HasValue) backdrop.BorderThickness = new Thickness(gp.BorderWidth.Value);
            if (gp.BorderRadius.HasValue) backdrop.CornerRadius = gp.BorderRadius.Value;
            if (gp.Opacity.HasValue) backdrop.Opacity = gp.Opacity.Value;
            if (gp.Padding.HasValue && layers.Children.Count >= 2 && layers.Children[1] is Border contentWrap)
            {
                contentWrap.Padding = gp.Padding.Value;
            }
        }

        public static string ResolveExitAnimation(AppearanceSettings appearance)
        {
            string? exit = appearance.ExitAnimation?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(exit) || exit == "auto")
            {
                return appearance.Animation?.Trim().ToLowerInvariant() ?? "fade";
            }
            return exit;
        }

        internal static void PrepareEntryAnimation(UIElement el, string? animation, bool isJoiningGroup = false)
        {
            el.BeginAnimation(OpacityProperty, null);
            switch (animation?.ToLowerInvariant())
            {
                case "fade":
                    el.Opacity = 0.0;
                    break;

                case "zoom":
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = new ScaleTransform(0.82, 0.82);
                    el.Opacity = 0.0;
                    break;

                case "spring":
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = new ScaleTransform(0.60, 0.60);
                    el.Opacity = 0.0;
                    break;

                case "float":
                    el.RenderTransform = new TranslateTransform(0, 18);
                    el.Opacity = 0.0;
                    break;

                case "drop":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(1.06, 1.06));
                    tg.Children.Add(new TranslateTransform(0, -18));
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.0;
                    break;
                }

                case "slide":
                    el.RenderTransform = new TranslateTransform(24, 0);
                    el.Opacity = 0.0;
                    break;

                case "pop-tilt":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(0.74, 0.74));
                    tg.Children.Add(new RotateTransform(-6.5));
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.0;
                    break;
                }

                case "typewriter":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(1.18, 1.18));
                    tg.Children.Add(new TranslateTransform(0, -5));
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.1;
                    break;
                }

                case "wave":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(0.84, 0.84));
                    tg.Children.Add(new TranslateTransform(0, 15));
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.0;
                    break;
                }

                case "liquid-bud":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(isJoiningGroup ? 0.42 : 0.34, isJoiningGroup ? 0.72 : 0.34));
                    tg.Children.Add(new TranslateTransform(isJoiningGroup ? -24 : 0, isJoiningGroup ? 0 : 8));
                    el.RenderTransformOrigin = new Point(isJoiningGroup ? 0.15 : 0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.0;
                    break;
                }

                case "jelly-pop":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(0.35, 0.35));
                    tg.Children.Add(new SkewTransform(0, 0));
                    tg.Children.Add(new TranslateTransform(0, 14));
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.0;
                    break;
                }

                case "flip-3d":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(0.96, 0.12));
                    tg.Children.Add(new SkewTransform(-14, 0));
                    tg.Children.Add(new TranslateTransform(0, -12));
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.0;
                    break;
                }

                case "bloom":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(0.48, 0.48));
                    tg.Children.Add(new RotateTransform(-11));
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.0;
                    break;
                }

                case "vortex":
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(0.38, 0.38));
                    tg.Children.Add(new RotateTransform(-26));
                    tg.Children.Add(new TranslateTransform(-20, 4));
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = tg;
                    el.Opacity = 0.0;
                    break;
                }

                case "elastic-curtain":
                {
                    el.RenderTransformOrigin = new Point(0.5, 0.5);
                    el.RenderTransform = new ScaleTransform(0.16, 0.86);
                    el.Opacity = 0.0;
                    break;
                }

                default:
                    el.Opacity = 1.0;
                    el.RenderTransform = Transform.Identity;
                    break;
            }
        }

        public static void PlayEntryAnimation(UIElement el, string? animation, int durationMs, int staggerIndex = 0)
        {
            PrepareEntryAnimation(el, animation);
            StartEntryAnimation(el, animation, durationMs, staggerIndex);
        }

        private static DoubleAnimation MakeAnim(double from, double to, TimeSpan dur, TimeSpan delay, IEasingFunction ease)
        {
            var anim = new DoubleAnimation(from, to, dur)
            {
                BeginTime = delay,
                EasingFunction = ease
            };
            Timeline.SetDesiredFrameRate(anim, 60);
            return anim;
        }

        private static DoubleAnimationUsingKeyFrames MakeKeyFrames(TimeSpan dur, TimeSpan delay, params (double Pct, double Val)[] pts)
        {
            var anim = new DoubleAnimationUsingKeyFrames { Duration = dur, BeginTime = delay };
            foreach (var (pct, val) in pts)
            {
                anim.KeyFrames.Add(new SplineDoubleKeyFrame(val, KeyTime.FromPercent(pct), new KeySpline(0.22, 0.8, 0.32, 1.0)));
            }
            Timeline.SetDesiredFrameRate(anim, 60);
            return anim;
        }

        private static void StartEntryAnimation(UIElement el, string? animation, int durationMs, int staggerIndex, bool isJoiningGroup = false)
        {
            var dur = TimeSpan.FromMilliseconds(Math.Max(90, durationMs));
            var opDur = TimeSpan.FromMilliseconds(Math.Max(80, durationMs * 0.72));
            var delay = TimeSpan.FromMilliseconds(Math.Max(0, staggerIndex) * 32);
            var expEase = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 4.5 };
            var cubicEase = new CubicEase { EasingMode = EasingMode.EaseOut };

            switch (animation?.ToLowerInvariant())
            {
                case "fade":
                    el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, dur, delay, cubicEase));
                    break;

                case "zoom":
                    if (el.RenderTransform is ScaleTransform zsc)
                    {
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        zsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(0.82, 1.0, dur, delay, expEase));
                        zsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(0.82, 1.0, dur, delay, expEase));
                    }
                    break;

                case "spring":
                    if (el.RenderTransform is ScaleTransform ssc)
                    {
                        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.38 };
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        ssc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(0.60, 1.0, dur, delay, back));
                        ssc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(0.60, 1.0, dur, delay, back));
                    }
                    break;

                case "float":
                    if (el.RenderTransform is TranslateTransform ftr)
                    {
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        ftr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(18, 0, dur, delay, expEase));
                    }
                    break;

                case "drop":
                    if (el.RenderTransform is TransformGroup dtg && dtg.Children.Count >= 2 &&
                        dtg.Children[0] is ScaleTransform dsc && dtg.Children[1] is TranslateTransform dtr)
                    {
                        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.30 };
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        dsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.06, 1.0, dur, delay, back));
                        dsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.06, 1.0, dur, delay, back));
                        dtr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(-18, 0, dur, delay, back));
                    }
                    break;

                case "slide":
                    if (el.RenderTransform is TranslateTransform str)
                    {
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        str.BeginAnimation(TranslateTransform.XProperty, MakeAnim(24, 0, dur, delay, expEase));
                    }
                    break;

                case "pop-tilt":
                    if (el.RenderTransform is TransformGroup ptg && ptg.Children.Count >= 2 &&
                        ptg.Children[0] is ScaleTransform psc && ptg.Children[1] is RotateTransform prot)
                    {
                        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.38 };
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        psc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(0.74, 1.0, dur, delay, back));
                        psc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(0.74, 1.0, dur, delay, back));
                        prot.BeginAnimation(RotateTransform.AngleProperty, MakeAnim(-6.5, 0, dur, delay, back));
                    }
                    break;

                case "typewriter":
                    if (el.RenderTransform is TransformGroup ttg && ttg.Children.Count >= 2 &&
                        ttg.Children[0] is ScaleTransform tsc && ttg.Children[1] is TranslateTransform ttr)
                    {
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.1, 1.0, opDur, delay, cubicEase));
                        tsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.18, 1.0, dur, delay, expEase));
                        tsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.18, 1.0, dur, delay, expEase));
                        ttr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(-5, 0, dur, delay, expEase));
                    }
                    break;

                case "wave":
                    if (el.RenderTransform is TransformGroup wtg && wtg.Children.Count >= 2 &&
                        wtg.Children[0] is ScaleTransform wsc && wtg.Children[1] is TranslateTransform wtr)
                    {
                        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.32 };
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, dur, delay, cubicEase));
                        wsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(0.84, 1.0, dur, delay, back));
                        wsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(0.84, 1.0, dur, delay, back));
                        wtr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(15, 0, dur, delay, back));
                    }
                    break;

                case "liquid-bud":
                    if (el.RenderTransform is TransformGroup ltg && ltg.Children.Count >= 2 &&
                        ltg.Children[0] is ScaleTransform lsc && ltg.Children[1] is TranslateTransform ltr)
                    {
                        var lDur = TimeSpan.FromMilliseconds(Math.Max(180, durationMs + 120));
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        if (isJoiningGroup)
                        {
                            lsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeKeyFrames(lDur, delay, (0.0, 0.42), (0.48, 1.08), (0.76, 0.97), (1.0, 1.0)));
                            lsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeKeyFrames(lDur, delay, (0.0, 0.72), (0.48, 0.94), (0.76, 1.03), (1.0, 1.0)));
                            ltr.BeginAnimation(TranslateTransform.XProperty, MakeAnim(-24, 0, lDur, delay, expEase));
                        }
                        else
                        {
                            lsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeKeyFrames(lDur, delay, (0.0, 0.34), (0.42, 1.12), (0.72, 0.96), (1.0, 1.0)));
                            lsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeKeyFrames(lDur, delay, (0.0, 0.34), (0.42, 0.89), (0.72, 1.04), (1.0, 1.0)));
                            ltr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(8, 0, lDur, delay, expEase));
                        }
                    }
                    break;

                case "jelly-pop":
                    if (el.RenderTransform is TransformGroup jtg && jtg.Children.Count >= 3 &&
                        jtg.Children[0] is ScaleTransform jsc && jtg.Children[1] is SkewTransform jsk && jtg.Children[2] is TranslateTransform jtr)
                    {
                        var jDur = TimeSpan.FromMilliseconds(Math.Max(260, durationMs + 180));
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        jsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeKeyFrames(jDur, delay, (0.0, 0.35), (0.34, 1.22), (0.58, 0.90), (0.80, 1.04), (1.0, 1.0)));
                        jsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeKeyFrames(jDur, delay, (0.0, 0.35), (0.34, 0.78), (0.58, 1.12), (0.80, 0.96), (1.0, 1.0)));
                        jsk.BeginAnimation(SkewTransform.AngleXProperty, MakeKeyFrames(jDur, delay, (0.0, 0.0), (0.35, -5.0), (0.62, 2.5), (1.0, 0.0)));
                        jtr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(14, 0, jDur, delay, expEase));
                    }
                    break;

                case "flip-3d":
                    if (el.RenderTransform is TransformGroup fltg && fltg.Children.Count >= 3 &&
                        fltg.Children[0] is ScaleTransform flsc && fltg.Children[1] is SkewTransform flsk && fltg.Children[2] is TranslateTransform fltr)
                    {
                        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.28 };
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        flsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(0.96, 1.0, dur, delay, cubicEase));
                        flsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(0.12, 1.0, dur, delay, back));
                        flsk.BeginAnimation(SkewTransform.AngleXProperty, MakeAnim(-14, 0, dur, delay, expEase));
                        fltr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(-12, 0, dur, delay, expEase));
                    }
                    break;

                case "bloom":
                    if (el.RenderTransform is TransformGroup btg && btg.Children.Count >= 2 &&
                        btg.Children[0] is ScaleTransform bsc && btg.Children[1] is RotateTransform brot)
                    {
                        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.36 };
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        bsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(0.48, 1.0, dur, delay, back));
                        bsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(0.48, 1.0, dur, delay, back));
                        brot.BeginAnimation(RotateTransform.AngleProperty, MakeAnim(-11, 0, dur, delay, back));
                    }
                    break;

                case "vortex":
                    if (el.RenderTransform is TransformGroup vtg && vtg.Children.Count >= 3 &&
                        vtg.Children[0] is ScaleTransform vsc && vtg.Children[1] is RotateTransform vrot && vtg.Children[2] is TranslateTransform vtr)
                    {
                        var vDur = TimeSpan.FromMilliseconds(Math.Max(160, durationMs + 70));
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        vsc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(0.38, 1.0, vDur, delay, expEase));
                        vsc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(0.38, 1.0, vDur, delay, expEase));
                        vrot.BeginAnimation(RotateTransform.AngleProperty, MakeAnim(-26, 0, vDur, delay, expEase));
                        vtr.BeginAnimation(TranslateTransform.XProperty, MakeAnim(-20, 0, vDur, delay, expEase));
                        vtr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(4, 0, vDur, delay, expEase));
                    }
                    break;

                case "elastic-curtain":
                    if (el.RenderTransform is ScaleTransform esc)
                    {
                        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.36 };
                        el.BeginAnimation(OpacityProperty, MakeAnim(0.0, 1.0, opDur, delay, cubicEase));
                        esc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(0.16, 1.0, dur, delay, back));
                        esc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(0.86, 1.0, dur, delay, cubicEase));
                    }
                    break;
            }
        }

        public static void PlayExitAnimation(UIElement el, string? animation, int durationMs, Action? onCompleted = null)
        {
            string kind = animation?.Trim().ToLowerInvariant() ?? "fade";
            if (kind == "none")
            {
                el.BeginAnimation(OpacityProperty, null);
                el.Opacity = 0.0;
                onCompleted?.Invoke();
                return;
            }

            var dur = TimeSpan.FromMilliseconds(Math.Clamp(durationMs, 110, 620));
            var delay = TimeSpan.Zero;
            var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
            var backIn = new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.32 };

            double curOp = double.IsFinite(el.Opacity) ? Math.Clamp(el.Opacity, 0.05, 1.0) : 1.0;
            var opAnim = MakeAnim(curOp, 0.0, dur, delay, easeIn);
            if (onCompleted != null)
            {
                opAnim.Completed += (_, _) => onCompleted();
            }

            el.RenderTransformOrigin = new Point(0.5, 0.5);

            switch (kind)
            {
                case "zoom":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    el.RenderTransform = sc;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.78, dur, delay, easeIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.78, dur, delay, easeIn));
                    break;
                }

                case "spring":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    el.RenderTransform = sc;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.58, dur, delay, backIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.58, dur, delay, backIn));
                    break;
                }

                case "float":
                {
                    var tr = new TranslateTransform(0, 0);
                    el.RenderTransform = tr;
                    tr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(0, -18, dur, delay, easeIn));
                    break;
                }

                case "drop":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    var tr = new TranslateTransform(0, 0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(tr);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.92, dur, delay, easeIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.92, dur, delay, easeIn));
                    tr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(0, 20, dur, delay, easeIn));
                    break;
                }

                case "slide":
                {
                    var tr = new TranslateTransform(0, 0);
                    el.RenderTransform = tr;
                    tr.BeginAnimation(TranslateTransform.XProperty, MakeAnim(0, -24, dur, delay, easeIn));
                    break;
                }

                case "pop-tilt":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    var rot = new RotateTransform(0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(rot);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.72, dur, delay, backIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.72, dur, delay, backIn));
                    rot.BeginAnimation(RotateTransform.AngleProperty, MakeAnim(0, 6.5, dur, delay, easeIn));
                    break;
                }

                case "typewriter":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    var tr = new TranslateTransform(0, 0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(tr);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.88, dur, delay, easeIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.88, dur, delay, easeIn));
                    tr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(0, -10, dur, delay, easeIn));
                    break;
                }

                case "wave":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    var tr = new TranslateTransform(0, 0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(tr);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.82, dur, delay, easeIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.82, dur, delay, easeIn));
                    tr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(0, 16, dur, delay, easeIn));
                    break;
                }

                case "liquid-bud":
                {
                    // Surface-tension liquid contraction back into a droplet before vanishing
                    var sc = new ScaleTransform(1.0, 1.0);
                    var tr = new TranslateTransform(0, 0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(tr);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeKeyFrames(dur, delay, (0.0, 1.0), (0.28, 1.05), (1.0, 0.46)));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeKeyFrames(dur, delay, (0.0, 1.0), (0.28, 0.92), (1.0, 0.56)));
                    tr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(0, 6, dur, delay, easeIn));
                    break;
                }

                case "jelly-pop":
                {
                    // Quick gelatin squash anticipation before snapping out
                    var sc = new ScaleTransform(1.0, 1.0);
                    var sk = new SkewTransform(0, 0);
                    var tr = new TranslateTransform(0, 0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(sk);
                    tg.Children.Add(tr);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeKeyFrames(dur, delay, (0.0, 1.0), (0.30, 1.15), (1.0, 0.40)));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeKeyFrames(dur, delay, (0.0, 1.0), (0.30, 0.82), (1.0, 0.40)));
                    sk.BeginAnimation(SkewTransform.AngleXProperty, MakeKeyFrames(dur, delay, (0.0, 0.0), (0.32, 4.0), (1.0, -3.0)));
                    tr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(0, 12, dur, delay, easeIn));
                    break;
                }

                case "flip-3d":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    var sk = new SkewTransform(0, 0);
                    var tr = new TranslateTransform(0, 0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(sk);
                    tg.Children.Add(tr);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.10, dur, delay, easeIn));
                    sk.BeginAnimation(SkewTransform.AngleXProperty, MakeAnim(0, 14, dur, delay, easeIn));
                    tr.BeginAnimation(TranslateTransform.YProperty, MakeAnim(0, -10, dur, delay, easeIn));
                    break;
                }

                case "bloom":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    var rot = new RotateTransform(0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(rot);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.50, dur, delay, easeIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.50, dur, delay, easeIn));
                    rot.BeginAnimation(RotateTransform.AngleProperty, MakeAnim(0, 11, dur, delay, easeIn));
                    break;
                }

                case "vortex":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    var rot = new RotateTransform(0);
                    var tr = new TranslateTransform(0, 0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(rot);
                    tg.Children.Add(tr);
                    el.RenderTransform = tg;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.34, dur, delay, easeIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.34, dur, delay, easeIn));
                    rot.BeginAnimation(RotateTransform.AngleProperty, MakeAnim(0, 26, dur, delay, easeIn));
                    tr.BeginAnimation(TranslateTransform.XProperty, MakeAnim(0, 22, dur, delay, easeIn));
                    break;
                }

                case "elastic-curtain":
                {
                    var sc = new ScaleTransform(1.0, 1.0);
                    el.RenderTransform = sc;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, MakeAnim(1.0, 0.14, dur, delay, easeIn));
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, MakeAnim(1.0, 0.88, dur, delay, easeIn));
                    break;
                }

                default: // "fade"
                    el.RenderTransform = Transform.Identity;
                    break;
            }

            el.BeginAnimation(OpacityProperty, opAnim);
        }
    }
}
