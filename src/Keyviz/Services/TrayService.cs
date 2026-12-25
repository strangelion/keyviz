using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Keyviz.Native;

namespace Keyviz.Services
{
    public sealed class TrayService : IDisposable
    {
        private const uint TrayIconId = 1001;
        private const uint WmTrayCallback = Win32Native.WM_APP + 1;

        private readonly LocalizationService _loc;
        private HwndSource? _hwndSource;
        private IntPtr _hwnd;
        private uint _taskbarCreatedMsg;

        private IntPtr _activeIconHandle;
        private IntPtr _disabledIconHandle;
        private bool _ownsActiveIcon;
        private bool _ownsDisabledIcon;
        private bool _iconAdded;
        private bool _listening = true;

        public bool IsRegistered => _iconAdded;

        private ContextMenu? _contextMenu;
        private MenuItem? _toggleItem;
        private MenuItem? _editPosItem;
        private MenuItem? _gameKeysItem;
        private MenuItem? _gamepadItem;
        private MenuItem? _mascotItem;
        private MenuItem? _settingsItem;
        private MenuItem? _quitItem;

        private TextBlock? _toggleIcon;
        private TextBlock? _toggleLabel;
        private TextBlock? _editLabel;
        private TextBlock? _gkCheck;
        private TextBlock? _gpCheck;
        private TextBlock? _mascotCheck;

        public event Action? ToggleListeningRequested;
        public event Action? ToggleEditPositionRequested;
        public event Action? ToggleGameKeysRequested;
        public event Action? ToggleGamepadRequested;
        public event Action? ToggleMascotRequested;
        public event Action? OpenSettingsRequested;
        public event Action? QuitRequested;

        public TrayService(LocalizationService loc)
        {
            _loc = loc;
        }

        public void Initialize()
        {
            if (_hwndSource != null) return;

            try
            {
                _taskbarCreatedMsg = Win32Native.RegisterWindowMessageW("TaskbarCreated");

                // Real hidden top-level window so we receive TaskbarCreated broadcasts
                var parameters = new HwndSourceParameters("KeyvizTrayCallbackWindow")
                {
                    Width = 0,
                    Height = 0,
                    PositionX = -32000,
                    PositionY = -32000,
                    WindowStyle = 0
                };
                _hwndSource = new HwndSource(parameters);
                _hwndSource.AddHook(WndProc);
                _hwnd = _hwndSource.Handle;

                LoadIcons();
                BuildContextMenu();
                AddNotifyIcon();
            }
            catch (Exception ex)
            {
                DiagLog.Write($"TrayService.Initialize FAILED: {ex}");
            }
        }

        private void LoadIcons()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string icoPath = Path.Combine(baseDir, "Assets", "icon.ico");
            string trayPng = Path.Combine(baseDir, "Assets", "tray.png");
            string trayDisabledPng = Path.Combine(baseDir, "Assets", "tray-disabled.png");

            if (File.Exists(icoPath))
            {
                _activeIconHandle = Win32Native.LoadImageW(
                    IntPtr.Zero, icoPath, Win32Native.IMAGE_ICON, 32, 32, Win32Native.LR_LOADFROMFILE);
                if (_activeIconHandle != IntPtr.Zero) _ownsActiveIcon = true;
            }

            if (_activeIconHandle == IntPtr.Zero && File.Exists(trayPng))
            {
                _activeIconHandle = CreateIconFromPng(trayPng);
                if (_activeIconHandle != IntPtr.Zero) _ownsActiveIcon = true;
            }

            if (_activeIconHandle == IntPtr.Zero)
            {
                _activeIconHandle = Win32Native.LoadIconW(IntPtr.Zero, Win32Native.IDI_APPLICATION);
                _ownsActiveIcon = false;
            }

            if (File.Exists(trayDisabledPng))
            {
                _disabledIconHandle = CreateIconFromPng(trayDisabledPng);
                if (_disabledIconHandle != IntPtr.Zero) _ownsDisabledIcon = true;
            }

            if (_disabledIconHandle == IntPtr.Zero)
            {
                _disabledIconHandle = _activeIconHandle;
                _ownsDisabledIcon = false;
            }
        }

        private static IntPtr CreateIconFromPng(string pngPath)
        {
            const int size = 32;
            IntPtr hColor = IntPtr.Zero;
            IntPtr hMask = IntPtr.Zero;
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(pngPath, UriKind.Absolute);
                bi.DecodePixelWidth = size;
                bi.DecodePixelHeight = size;
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.EndInit();
                bi.Freeze();

                BitmapSource src = bi.Format == PixelFormats.Bgra32
                    ? bi
                    : new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);

                int stride = size * 4;
                var pixels = new byte[stride * size];
                src.CopyPixels(pixels, stride, 0);

                hColor = Win32Native.CreateBitmap(size, size, 1, 32, pixels);
                if (hColor == IntPtr.Zero) return IntPtr.Zero;

                var maskBits = new byte[(size / 8) * size];
                hMask = Win32Native.CreateBitmap(size, size, 1, 1, maskBits);
                if (hMask == IntPtr.Zero) return IntPtr.Zero;

                var iconInfo = new Win32Native.ICONINFO
                {
                    fIcon = true,
                    xHotspot = 0,
                    yHotspot = 0,
                    hbmColor = hColor,
                    hbmMask = hMask
                };
                return Win32Native.CreateIconIndirect(ref iconInfo);
            }
            catch
            {
                return IntPtr.Zero;
            }
            finally
            {
                if (hColor != IntPtr.Zero) Win32Native.DeleteObject(hColor);
                if (hMask != IntPtr.Zero) Win32Native.DeleteObject(hMask);
            }
        }

        private void BuildContextMenu()
        {
            const string menuTemplateXaml = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'>
    <Border Background='#F2141822'
            BorderBrush='#2EFFFFFF'
            BorderThickness='1'
            CornerRadius='11'
            Padding='5'
            MinWidth='228'>
        <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
    </Border>
</ControlTemplate>";

            const string itemTemplateXaml = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='MenuItem'>
    <Border x:Name='Bd' Background='Transparent' CornerRadius='7' Padding='10,7' Margin='0,1'>
        <ContentPresenter ContentSource='Header' VerticalAlignment='Center'/>
    </Border>
    <ControlTemplate.Triggers>
        <Trigger Property='IsHighlighted' Value='True'>
            <Setter TargetName='Bd' Property='Background' Value='#2B3B82F6'/>
        </Trigger>
    </ControlTemplate.Triggers>
</ControlTemplate>";

            const string dangerTemplateXaml = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='MenuItem'>
    <Border x:Name='Bd' Background='Transparent' CornerRadius='7' Padding='10,7' Margin='0,1'>
        <ContentPresenter ContentSource='Header' VerticalAlignment='Center'/>
    </Border>
    <ControlTemplate.Triggers>
        <Trigger Property='IsHighlighted' Value='True'>
            <Setter TargetName='Bd' Property='Background' Value='#38EF4444'/>
        </Trigger>
    </ControlTemplate.Triggers>
</ControlTemplate>";

            var menuTemplate = (ControlTemplate)XamlReader.Parse(menuTemplateXaml);
            var itemTemplate = (ControlTemplate)XamlReader.Parse(itemTemplateXaml);
            var dangerTemplate = (ControlTemplate)XamlReader.Parse(dangerTemplateXaml);

            _contextMenu = new ContextMenu
            {
                Template = menuTemplate,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HasDropShadow = false,
                StaysOpen = false,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI")
            };

            // Header brand strip
            var brandStrip = new Border
            {
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 2),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "Keyviz Native",
                            FontSize = 12,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9))
                        },
                        new TextBlock
                        {
                            Text = "  v2.2",
                            FontSize = 10.5,
                            Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                }
            };
            _contextMenu.Items.Add(brandStrip);
            _contextMenu.Items.Add(CreateDivider());

            (_toggleItem, _toggleIcon, _toggleLabel) = CreateMenuItem("⏸", _loc["TrayStop"], "Shift+F10", false, itemTemplate, () => ToggleListeningRequested?.Invoke());
            (_editPosItem, _, _editLabel) = CreateMenuItem("✥", _loc["TrayEditPosition"], "Shift+F9", false, itemTemplate, () => ToggleEditPositionRequested?.Invoke());
            (_gameKeysItem, _gkCheck, _) = CreateMenuItem("✓", _loc["TrayGameKeysOverlay"], null, false, itemTemplate, () => ToggleGameKeysRequested?.Invoke());
            (_gamepadItem, _gpCheck, _) = CreateMenuItem("✓", _loc["TrayGamepadOverlay"], null, false, itemTemplate, () => ToggleGamepadRequested?.Invoke());
            (_mascotItem, _mascotCheck, _) = CreateMenuItem("✓", _loc["TrayMascotOverlay"], null, false, itemTemplate, () => ToggleMascotRequested?.Invoke());
            (_settingsItem, _, _) = CreateMenuItem("⚙", _loc["TraySettings"], "Shift+F8", false, itemTemplate, () => OpenSettingsRequested?.Invoke());
            (_quitItem, _, _) = CreateMenuItem("⏻", _loc["TrayQuit"], null, true, dangerTemplate, () => QuitRequested?.Invoke());

            _contextMenu.Items.Add(_toggleItem);
            _contextMenu.Items.Add(_editPosItem);
            _contextMenu.Items.Add(CreateDivider());
            _contextMenu.Items.Add(_gameKeysItem);
            _contextMenu.Items.Add(_gamepadItem);
            _contextMenu.Items.Add(_mascotItem);
            _contextMenu.Items.Add(CreateDivider());
            _contextMenu.Items.Add(_settingsItem);
            _contextMenu.Items.Add(_quitItem);
        }

        private static (MenuItem Item, TextBlock Icon, TextBlock Label) CreateMenuItem(
            string iconGlyph,
            string text,
            string? shortcut,
            bool isDanger,
            ControlTemplate template,
            Action onClick)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconTb = new TextBlock
            {
                Text = iconGlyph,
                FontSize = 12,
                Foreground = new SolidColorBrush(isDanger ? Color.FromRgb(0xF8, 0x71, 0x71) : Color.FromRgb(0x60, 0xA5, 0xFA)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(iconTb, 0);

            var labelTb = new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                Foreground = new SolidColorBrush(isDanger ? Color.FromRgb(0xFC, 0xA5, 0xA5) : Color.FromRgb(0xF1, 0xF5, 0xF9)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(labelTb, 1);

            grid.Children.Add(iconTb);
            grid.Children.Add(labelTb);

            if (!string.IsNullOrEmpty(shortcut))
            {
                var hintTb = new TextBlock
                {
                    Text = shortcut,
                    FontSize = 10.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                    Margin = new Thickness(16, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(hintTb, 2);
                grid.Children.Add(hintTb);
            }

            var item = new MenuItem
            {
                Header = grid,
                Template = template,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            item.Click += (_, _) => onClick();
            return (item, iconTb, labelTb);
        }

        private static Border CreateDivider() => new Border
        {
            Height = 1,
            Margin = new Thickness(8, 4, 8, 4),
            Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255))
        };

        private Win32Native.NOTIFYICONDATAW BuildNotifyIconData(IntPtr hIcon)
        {
            return new Win32Native.NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.NOTIFYICONDATAW>(),
                hWnd = _hwnd,
                uID = TrayIconId,
                uFlags = Win32Native.NIF_MESSAGE | Win32Native.NIF_ICON | Win32Native.NIF_TIP,
                uCallbackMessage = WmTrayCallback,
                hIcon = hIcon,
                szTip = "Keyviz Native",
                szInfo = string.Empty,
                szInfoTitle = string.Empty
            };
        }

        private void AddNotifyIcon()
        {
            if (_hwnd == IntPtr.Zero) return;
            var nid = BuildNotifyIconData(_listening ? _activeIconHandle : _disabledIconHandle);
            bool ok = Win32Native.Shell_NotifyIconW(Win32Native.NIM_ADD, ref nid);
            int err = ok ? 0 : Marshal.GetLastWin32Error();
            _iconAdded = ok;
            DiagLog.Write($"Shell_NotifyIcon(NIM_ADD) = {ok} (err={err}, cbSize={nid.cbSize}, hwnd=0x{_hwnd.ToInt64():X}, hIcon=0x{nid.hIcon.ToInt64():X})");
        }

        public void UpdateState(bool listening, bool editMode, bool gameKeysEnabled, bool gamepadEnabled, bool mascotEnabled = false)
        {
            _listening = listening;
            if (_toggleIcon != null) _toggleIcon.Text = listening ? "⏸" : "▶";
            if (_toggleLabel != null) _toggleLabel.Text = listening ? _loc["TrayStop"] : _loc["TrayStart"];
            if (_editLabel != null) _editLabel.Text = editMode ? _loc["TrayLockPosition"] : _loc["TrayEditPosition"];
            if (_gkCheck != null)
            {
                _gkCheck.Text = gameKeysEnabled ? "✓" : "";
                _gkCheck.Foreground = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
            }
            if (_gpCheck != null)
            {
                _gpCheck.Text = gamepadEnabled ? "✓" : "";
                _gpCheck.Foreground = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
            }
            if (_mascotCheck != null)
            {
                _mascotCheck.Text = mascotEnabled ? "✓" : "";
                _mascotCheck.Foreground = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
            }

            if (_iconAdded && _hwnd != IntPtr.Zero)
            {
                var nid = BuildNotifyIconData(listening ? _activeIconHandle : _disabledIconHandle);
                Win32Native.Shell_NotifyIconW(Win32Native.NIM_MODIFY, ref nid);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmTrayCallback)
            {
                int mouseMsg = lParam.ToInt32() & 0xFFFF;
                if (mouseMsg == Win32Native.WM_LBUTTONUP || mouseMsg == Win32Native.WM_LBUTTONDBLCLK)
                {
                    OpenSettingsRequested?.Invoke();
                    handled = true;
                }
                else if (mouseMsg == Win32Native.WM_RBUTTONUP || mouseMsg == Win32Native.WM_CONTEXTMENU)
                {
                    ShowContextMenu();
                    handled = true;
                }
            }
            else if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                DiagLog.Write("TaskbarCreated received; re-adding tray icon");
                AddNotifyIcon();
            }

            return IntPtr.Zero;
        }

        private void ShowContextMenu()
        {
            if (_contextMenu == null || _hwnd == IntPtr.Zero) return;
            Win32Native.SetForegroundWindow(_hwnd);
            _contextMenu.Placement = PlacementMode.MousePoint;
            _contextMenu.IsOpen = true;
        }

        public void Dispose()
        {
            if (_iconAdded && _hwnd != IntPtr.Zero)
            {
                var nid = BuildNotifyIconData(IntPtr.Zero);
                Win32Native.Shell_NotifyIconW(Win32Native.NIM_DELETE, ref nid);
                _iconAdded = false;
            }

            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource.Dispose();
                _hwndSource = null;
                _hwnd = IntPtr.Zero;
            }

            if (_ownsActiveIcon && _activeIconHandle != IntPtr.Zero)
            {
                Win32Native.DestroyIcon(_activeIconHandle);
            }
            if (_ownsDisabledIcon && _disabledIconHandle != IntPtr.Zero && _disabledIconHandle != _activeIconHandle)
            {
                Win32Native.DestroyIcon(_disabledIconHandle);
            }
            _activeIconHandle = IntPtr.Zero;
            _disabledIconHandle = IntPtr.Zero;
        }
    }
}
