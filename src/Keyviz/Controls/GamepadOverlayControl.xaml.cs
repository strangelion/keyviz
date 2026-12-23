using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Keyviz.Helpers;
using Keyviz.Models;

namespace Keyviz.Controls
{
    public partial class GamepadOverlayControl : UserControl
    {
        private readonly List<GamepadSilhouetteControl> _pool = new List<GamepadSilhouetteControl>();
        private GamepadSettings _settings = new GamepadSettings();
        private bool _editMode;
        private bool _forceVisible;
        private long _lastActivityMs;

        public event Action? CloseRequested;
        public event Action? LockRequested;

        public double EditHeaderHeightDip
        {
            get
            {
                if (EditBar.Visibility != Visibility.Visible) return 0;
                double h = EditBar.ActualHeight > 0 ? EditBar.ActualHeight : 22;
                return (h + EditBar.Margin.Top + EditBar.Margin.Bottom) * Math.Max(0.5, OverlayScale.ScaleY);
            }
        }

        public GamepadOverlayControl()
        {
            InitializeComponent();
            EnsurePoolSize(1);
            _pool[0].UpdateSnapshot(GamepadSnapshot.Disconnected);
        }

        public void ApplyConfig(GamepadSettings settings, bool editMode, bool forceVisible)
        {
            _settings = settings;
            _editMode = editMode;
            _forceVisible = forceVisible;

            bool shouldShow = (settings.Enabled && settings.ShowOverlay) || editMode;
            Visibility = shouldShow ? Visibility.Visible : Visibility.Collapsed;

            OverlayScale.ScaleX = settings.Scale;
            OverlayScale.ScaleY = settings.Scale;

            EditBar.Visibility = editMode ? Visibility.Visible : Visibility.Collapsed;
            var accent = UiHelpers.ParseBrush(settings.AccentColor, Color.FromRgb(0x3A, 0x86, 0xFF));
            OuterFrame.BorderBrush = editMode ? accent : Brushes.Transparent;
            OuterFrame.BorderThickness = new Thickness(editMode ? 2 : 0);
            OuterFrame.Background = editMode ? new SolidColorBrush(Color.FromArgb(40, 58, 134, 255)) : Brushes.Transparent;

            foreach (var ctrl in _pool)
            {
                ctrl.ApplySettings(settings);
            }

            UpdateOpacity(Environment.TickCount64);
        }

        public void UpdateControllers(IReadOnlyList<GamepadSnapshot> activeControllers, GamepadSnapshot primarySnapshot)
        {
            if (Visibility != Visibility.Visible) return;

            bool showAll = string.Equals(_settings.MultiControllerMode, "show-all", StringComparison.OrdinalIgnoreCase);

            if (showAll && activeControllers.Count > 0)
            {
                int count = Math.Min(activeControllers.Count, 4);
                EnsurePoolSize(count);
                for (int i = 0; i < count; i++)
                {
                    var ctrl = _pool[i];
                    ctrl.Visibility = Visibility.Visible;
                    ctrl.Margin = new Thickness(0, i > 0 ? 6 : 0, 0, 0);
                    ctrl.UpdateSnapshot(activeControllers[i]);
                    if (activeControllers[i].LastActiveUtcMs > _lastActivityMs)
                    {
                        _lastActivityMs = activeControllers[i].LastActiveUtcMs;
                    }
                }
                for (int i = count; i < _pool.Count; i++)
                {
                    _pool[i].Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                EnsurePoolSize(1);
                var ctrl = _pool[0];
                ctrl.Visibility = Visibility.Visible;
                ctrl.Margin = new Thickness(0);
                ctrl.UpdateSnapshot(primarySnapshot);
                if (primarySnapshot.LastActiveUtcMs > _lastActivityMs)
                {
                    _lastActivityMs = primarySnapshot.LastActiveUtcMs;
                }
                for (int i = 1; i < _pool.Count; i++)
                {
                    _pool[i].Visibility = Visibility.Collapsed;
                }
            }

            UpdateOpacity(Environment.TickCount64);
        }

        public void UpdateOpacity(long nowMs)
        {
            if (_editMode || _forceVisible)
            {
                Opacity = Math.Max(0.85, _settings.Opacity);
                return;
            }

            if (_settings.AutoHideWhenIdle)
            {
                long idleMs = nowMs - _lastActivityMs;
                if (_lastActivityMs == 0 || idleMs > _settings.IdleHideSeconds * 1000L)
                {
                    Opacity = 0.0;
                    return;
                }
            }

            Opacity = _settings.Opacity;
        }

        private void EnsurePoolSize(int count)
        {
            while (_pool.Count < count)
            {
                var ctrl = new GamepadSilhouetteControl();
                ctrl.ApplySettings(_settings);
                _pool.Add(ctrl);
                ControllersPanel.Children.Add(ctrl);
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
