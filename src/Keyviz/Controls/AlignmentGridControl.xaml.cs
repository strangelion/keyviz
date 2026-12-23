using System;
using System.Windows;
using System.Windows.Controls;

namespace Keyviz.Controls
{
    public partial class AlignmentGridControl : UserControl
    {
        private string _selectedAlignment = "bottom-right";
        private bool _allowCenter = true;
        private Button[] _buttons = Array.Empty<Button>();

        public event Action<string>? AlignmentChanged;

        public string SelectedAlignment
        {
            get => _selectedAlignment;
            set
            {
                _selectedAlignment = string.IsNullOrWhiteSpace(value) ? "bottom-right" : value.Trim().ToLowerInvariant();
                UpdateVisuals();
            }
        }

        public bool AllowCenter
        {
            get => _allowCenter;
            set
            {
                _allowCenter = value;
                if (BtnCenter != null)
                {
                    BtnCenter.IsEnabled = value;
                }
                UpdateVisuals();
            }
        }

        public AlignmentGridControl()
        {
            InitializeComponent();
            _buttons = new[]
            {
                BtnTopLeft, BtnTopCenter, BtnTopRight,
                BtnCenterLeft, BtnCenter, BtnCenterRight,
                BtnBottomLeft, BtnBottomCenter, BtnBottomRight
            };
            BtnCenter.IsEnabled = _allowCenter;
            UpdateVisuals();
        }

        private void Tile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || !btn.IsEnabled) return;
            string align = btn.Uid;
            if (string.IsNullOrEmpty(align)) return;
            _selectedAlignment = align;
            UpdateVisuals();
            AlignmentChanged?.Invoke(align);
        }

        private void UpdateVisuals()
        {
            if (_buttons.Length == 0) return;
            foreach (var btn in _buttons)
            {
                bool isSel = string.Equals(btn.Uid, _selectedAlignment, StringComparison.OrdinalIgnoreCase);
                btn.Tag = isSel ? "Selected" : null;
            }
        }
    }
}
