using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Resources;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;
using IOPath = System.IO.Path;

namespace AccountVault
{
    /// <summary>
    /// AccountVault 的主窗口：三态（创建 / 解锁 / 保险库），托盘常驻，
    /// 解锁后的列表与详情界面位于 VaultView.cs 的 partial 类中。
    /// </summary>
    public sealed partial class MainWindow : Window
    {
        private static readonly FontFamily IconFont = new FontFamily("Segoe MDL2 Assets");

        private readonly VaultService _service;
        private AppSettings _settings;
        private readonly ClipboardGuard _clipboard;

        private WinForms.NotifyIcon _tray;
        private Drawing.Icon _trayIcon;
        private WinForms.ContextMenuStrip _trayMenu;
        private WinForms.ToolStripMenuItem _trayOpenItem;
        private WinForms.ToolStripMenuItem _trayLockItem;
        private WinForms.ToolStripMenuItem _trayExitItem;
        private bool _trayHintShown;
        private bool _reallyExit;

        private DispatcherTimer _autoLockTimer;
        private DispatcherTimer _toastTimer;
        private DateTime _lastActivityUtc;
        private int _modalDepth;
        private bool _busy;

        private string _mode = "setup";
        private string _viewKind = "all";
        private string _filterCategory = "";
        private string _searchQuery = "";
        private string _tagFilter = "";
        private string _sort = "updated_desc";
        private string _selectedId;
        private bool _suppressSearch;

        private Grid _bodyHost;
        private Grid _busyOverlay;
        private Border _toast;
        private TextBlock _toastText;
        private TextBlock _busyLabel;
        private Border _headerStatePill;
        private TextBlock _headerStateText;
        private TextBlock _statusLeftText;
        private TextBlock _statusRightText;
        private Button _quickLockButton;
        private Button _maximizeButton;

        private Border _sidebarHost;
        private Grid _listActionsHost;
        private TextBlock _listTitleText;
        private TextBlock _listCountText;
        private TextBox _searchBox;
        private StackPanel _listHost;
        private StackPanel _detailHost;

        private Border _setupError;
        private TextBlock _setupErrorText;
        private PasswordBox _setupPasswordBox;
        private PasswordBox _setupConfirmBox;
        private TextBox _setupPlainBox;
        private StrengthMeter _setupStrength;
        private Button _setupCreateButton;

        private Border _unlockError;
        private TextBlock _unlockErrorText;
        private PasswordBox _unlockPasswordBox;
        private TextBox _unlockPlainBox;
        private Button _unlockButton;

        public MainWindow() : this(0) { }

        internal MainWindow(int iterationsForNewVault) : this(iterationsForNewVault, true) { }

        internal MainWindow(int iterationsForNewVault, bool showShellOnLoad)
        {
            _service = iterationsForNewVault > 0
                ? new VaultService(AppPaths.VaultFile, iterationsForNewVault)
                : new VaultService();
            _settings = SettingsStore.Load();
            _clipboard = new ClipboardGuard(_settings.ClipboardClearSeconds);
            _lastActivityUtc = DateTime.UtcNow;
            _clipboard.AutoCleared += delegate { ShowToast("剪贴板中的敏感内容已自动清除", "info"); };

            Ui.ApplyWindowBase(this);
            Title = "AccountVault · 本地账号保险库";
            Width = 1240;
            Height = 800;
            MinWidth = 1080;
            MinHeight = 680;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            try
            {
                WindowChrome.SetWindowChrome(this, new WindowChrome
                {
                    CaptionHeight = 0,
                    ResizeBorderThickness = new Thickness(6),
                    GlassFrameThickness = new Thickness(0),
                    CornerRadius = new CornerRadius(0),
                    UseAeroCaptionButtons = false
                });
            }
            catch (Exception ex) { AppLog.Warn("无法启用窗口边框：" + ex.Message); }
            LoadWindowIcon();

            BuildRoot();
            BuildTray();

            PreviewMouseMove += delegate { MarkActivity(); };
            PreviewMouseDown += delegate { MarkActivity(); };
            PreviewKeyDown += delegate { MarkActivity(); };
            PreviewMouseWheel += delegate { MarkActivity(); };
            StateChanged += delegate { UpdateMaximizeButton(); };

            _autoLockTimer = new DispatcherTimer();
            _autoLockTimer.Interval = TimeSpan.FromSeconds(10);
            _autoLockTimer.Tick += delegate { CheckAutoLock(); };
            _autoLockTimer.Start();

            Loaded += delegate
            {
                if (_mode == "setup" && _setupPasswordBox != null) FocusLater(_setupPasswordBox);
                if (_mode == "unlock" && _unlockPasswordBox != null) FocusLater(_unlockPasswordBox);
            };

            if (_service.VaultExists) ShowUnlockScreen();
            else ShowSetupScreen();
            if (!showShellOnLoad)
            {
                Loaded += delegate { Hide(); };
            }
        }

        // ---------------------------------------------------------------------
        // Root window, title bar, status bar, overlay helpers
        // ---------------------------------------------------------------------

        private void LoadWindowIcon()
        {
            try
            {
                using (Stream stream = OpenAppIconStream())
                {
                    if (stream != null)
                        Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                }
            }
            catch (Exception ex) { AppLog.Warn("加载窗口图标失败：" + ex.Message); }
        }

        private static Stream OpenAppIconStream()
        {
            try
            {
                StreamResourceInfo info = Application.GetResourceStream(new Uri("AccountVault.app.ico", UriKind.Relative));
                if (info != null) return info.Stream;
            }
            catch { }
            try
            {
                StreamResourceInfo info = Application.GetResourceStream(new Uri("pack://application:,,,/AccountVault.app.ico", UriKind.Absolute));
                if (info != null) return info.Stream;
            }
            catch { }
            return null;
        }

        private void BuildRoot()
        {
            Grid root = new Grid();
            root.Background = Theme.Bg;
            root.UseLayoutRounding = true;
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });

            Border title = BuildTitleBar();
            Grid.SetRow(title, 0);
            root.Children.Add(title);

            _bodyHost = new Grid();
            Grid.SetRow(_bodyHost, 1);
            root.Children.Add(_bodyHost);

            Border status = BuildStatusBar();
            Grid.SetRow(status, 2);
            root.Children.Add(status);

            _busyOverlay = BuildBusyOverlay();
            Grid.SetRow(_busyOverlay, 1);
            root.Children.Add(_busyOverlay);

            _toastText = Ui.Text("", 12.5, Theme.Text);
            _toastText.TextWrapping = TextWrapping.Wrap;
            _toast = new Border();
            _toast.Background = Theme.PanelAlt;
            _toast.BorderBrush = Theme.Accent;
            _toast.BorderThickness = new Thickness(1);
            _toast.CornerRadius = new CornerRadius(10);
            _toast.Padding = new Thickness(14, 10, 14, 10);
            _toast.MaxWidth = 440;
            _toast.Child = _toastText;
            _toast.HorizontalAlignment = HorizontalAlignment.Right;
            _toast.VerticalAlignment = VerticalAlignment.Bottom;
            _toast.Margin = new Thickness(0, 0, 24, 44);
            _toast.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_toast, 200);
            Grid.SetRow(_toast, 0);
            Grid.SetRowSpan(_toast, 3);
            root.Children.Add(_toast);

            _toastTimer = new DispatcherTimer();
            _toastTimer.Interval = TimeSpan.FromSeconds(3.2);
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                if (_toast != null) _toast.Visibility = Visibility.Collapsed;
            };

            Content = new Border
            {
                Background = Theme.Bg,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                Child = root
            };
        }

        private Border BuildTitleBar()
        {
            Border bar = new Border();
            bar.Height = 52;
            bar.Background = Theme.Sidebar;
            bar.BorderBrush = Theme.Border;
            bar.BorderThickness = new Thickness(0, 0, 0, 1);
            bar.MouseLeftButtonDown += TitleBarMouseDown;

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border mark = new Border();
            mark.Width = 30;
            mark.Height = 30;
            mark.CornerRadius = new CornerRadius(8);
            mark.Background = Theme.AccentDim;
            mark.BorderBrush = Theme.AccentDark;
            mark.BorderThickness = new Thickness(1);
            TextBlock markText = Ui.Text("A", 16, Theme.Accent, true);
            markText.HorizontalAlignment = HorizontalAlignment.Center;
            markText.VerticalAlignment = VerticalAlignment.Center;
            mark.Child = markText;

            StackPanel brand = Ui.HStack(10, mark,
                Ui.VStack(0, Ui.Text("AccountVault", 14.5, Theme.Text, true),
                    Ui.Text("本地账号保险库", 10.5, Theme.Muted)));
            brand.VerticalAlignment = VerticalAlignment.Center;
            brand.Margin = new Thickness(20, 0, 0, 0);
            Grid.SetColumn(brand, 0);
            grid.Children.Add(brand);

            _headerStateText = Ui.Text("", 11, Theme.Warning);
            _headerStatePill = new Border();
            _headerStatePill.CornerRadius = new CornerRadius(12);
            _headerStatePill.Padding = new Thickness(10, 4, 10, 4);
            _headerStatePill.VerticalAlignment = VerticalAlignment.Center;
            _headerStatePill.Child = _headerStateText;

            _quickLockButton = GlyphButton("\uE72E", "立即锁定保险库",
                delegate { LockFromQuickAction(); }, "quickLock");
            _quickLockButton.Margin = new Thickness(0, 0, 2, 0);

            Button minimize = GlyphButton("\uE921", "最小化", delegate { WindowState = WindowState.Minimized; }, "winMinimize");
            _maximizeButton = GlyphButton("\uE922", "最大化", delegate { ToggleMaximize(); }, "winMaximize");
            Button close = GlyphButton("\uE8BB", "关闭", delegate { Close(); }, "winClose");
            StackPanel tools = Ui.HStack(4, _headerStatePill, _quickLockButton, minimize, _maximizeButton, close);
            tools.VerticalAlignment = VerticalAlignment.Center;
            tools.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(tools, 2);
            grid.Children.Add(tools);
            bar.Child = grid;
            return bar;
        }

        private Border BuildStatusBar()
        {
            Border bar = new Border();
            bar.Height = 34;
            bar.Background = Theme.Sidebar;
            bar.BorderBrush = Theme.Border;
            bar.BorderThickness = new Thickness(0, 1, 0, 0);
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _statusLeftText = Ui.Text("", 11, Theme.Secondary);
            _statusLeftText.Margin = new Thickness(20, 0, 0, 0);
            _statusLeftText.VerticalAlignment = VerticalAlignment.Center;
            _statusRightText = Ui.Text("", 11, Theme.Muted);
            _statusRightText.Margin = new Thickness(0, 0, 20, 0);
            _statusRightText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_statusLeftText, 0);
            Grid.SetColumn(_statusRightText, 1);
            grid.Children.Add(_statusLeftText);
            grid.Children.Add(_statusRightText);
            bar.Child = grid;
            return bar;
        }

        private Grid BuildBusyOverlay()
        {
            Grid overlay = new Grid();
            overlay.Background = Theme.Alpha("#0A1122", 228);
            overlay.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(overlay, 100);

            Border card = new Border();
            card.Width = 470;
            card.Background = Theme.Panel;
            card.BorderBrush = Theme.BorderLight;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(28, 24, 28, 24);
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;

            TextBlock icon = Ui.Text("\uE72E", 24, Theme.Accent);
            icon.FontFamily = IconFont;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            _busyLabel = Ui.Text("", 13.5, Theme.Text);
            _busyLabel.TextAlignment = TextAlignment.Center;
            _busyLabel.LineHeight = 22;
            _busyLabel.Margin = new Thickness(0, 12, 0, 0);

            ProgressBar progress = new ProgressBar();
            progress.IsIndeterminate = true;
            progress.Height = 4;
            progress.Margin = new Thickness(0, 18, 0, 0);
            progress.Background = Theme.PanelAlt;
            progress.Foreground = Theme.Accent;
            progress.BorderThickness = new Thickness(0);

            card.Child = Ui.VStack(0, icon, _busyLabel, progress);
            overlay.Children.Add(card);
            return overlay;
        }

        private void TitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void UpdateMaximizeButton()
        {
            if (_maximizeButton == null) return;
            bool maximized = WindowState == WindowState.Maximized;
            TextBlock glyph = _maximizeButton.Content as TextBlock;
            if (glyph != null) glyph.Text = maximized ? "\uE923" : "\uE922";
            _maximizeButton.ToolTip = maximized ? "还原" : "最大化";
            AutomationProperties.SetName(_maximizeButton, maximized ? "还原" : "最大化");
        }

        private Button GlyphButton(string glyph, string tooltip, RoutedEventHandler click, string tag)
        {
            Button button = Ui.IconButton(glyph, tooltip, click);
            TextBlock text = new TextBlock();
            text.Text = glyph;
            text.FontFamily = IconFont;
            text.FontSize = 13;
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Center;
            button.Content = text;
            button.Tag = tag;
            AutomationProperties.SetName(button, tooltip);
            return button;
        }

        private static void FocusLater(UIElement element)
        {
            if (element == null) return;
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                try { element.Focus(); } catch { }
            }));
        }

        // ---------------------------------------------------------------------
        // Activity, auto-lock, toast, busy state, screen chrome
        // ---------------------------------------------------------------------

        private void MarkActivity()
        {
            if (_mode == "vault" && !_busy) _lastActivityUtc = DateTime.UtcNow;
        }

        /// <summary>供自动锁定计时器和 UI 测试调用的检查点。</summary>
        public void CheckAutoLock()
        {
            if (_mode != "vault" || _busy || _modalDepth > 0 || !_service.IsUnlocked) return;
            if ((DateTime.UtcNow - _lastActivityUtc).TotalMinutes >= _settings.AutoLockMinutes)
            {
                bool hadSecret = _clipboard.HasPendingSecret;
                LockVault("空闲超时，已自动锁定保险库。" +
                    (hadSecret ? " 剪贴板中的敏感内容已清除。" : ""));
            }
        }

        private void LockFromQuickAction()
        {
            if (_mode != "vault" || _busy) return;
            LockVault("保险库已锁定。");
        }

        private void LockVault(string message)
        {
            if (_mode != "vault" || _busy) return;
            bool hadSecret = _clipboard.HasPendingSecret;
            _clipboard.ClearNowIfOwned();
            try { _service.Lock(); } catch (Exception ex) { AppLog.Warn("锁定保险库时出现异常：" + ex.Message); }
            ShowUnlockScreen();
            if (!string.IsNullOrEmpty(message)) ShowToast(message, "info");
            else if (hadSecret) ShowToast("保险库已锁定，剪贴板中的敏感内容已清除。", "info");
        }

        private void ShowToast(string message, string kind)
        {
            if (_toast == null || _toastText == null) return;
            _toastText.Text = message ?? "";
            _toastText.Foreground = Theme.Text;
            if (kind == "error") _toast.BorderBrush = Theme.Danger;
            else if (kind == "info") _toast.BorderBrush = Theme.Info;
            else _toast.BorderBrush = Theme.Accent;
            _toast.Visibility = Visibility.Visible;
            if (_toastTimer != null)
            {
                _toastTimer.Stop();
                _toastTimer.Interval = TimeSpan.FromSeconds(kind == "error" ? 5.5 : 3.2);
                _toastTimer.Start();
            }
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            if (_busyOverlay != null)
            {
                _busyOverlay.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
                if (busy) Panel.SetZIndex(_busyOverlay, 100);
            }
            if (_busyLabel != null) _busyLabel.Text = message ?? "";
            if (_bodyHost != null) _bodyHost.IsEnabled = !busy;
            if (_quickLockButton != null) _quickLockButton.IsEnabled = !busy;
        }

        private void SetBusy(bool busy)
        {
            SetBusy(busy, busy ? "正在处理…" : "");
        }

        private void UpdateChrome()
        {
            string stateLabel;
            if (_mode == "vault")
            {
                stateLabel = "已解锁";
                SetPill("● 已解锁", Theme.Accent, Theme.AccentDim);
                _statusLeftText.Text = "● 保险库已解锁 · 仅保存在本机";
                _statusLeftText.Foreground = Theme.Accent;
                _statusRightText.Text = "自动锁定 · " + _settings.AutoLockMinutes + " 分钟无操作";
            }
            else if (_mode == "unlock")
            {
                stateLabel = "已锁定";
                SetPill("● 已锁定", Theme.Warning, Theme.WarningDim);
                _statusLeftText.Text = "● 保险库已锁定 · 主密码未保存在本机";
                _statusLeftText.Foreground = Theme.Warning;
                _statusRightText.Text = "恢复密钥仅用于找回访问权";
            }
            else
            {
                stateLabel = "尚未建库";
                SetPill("● 尚未建库", Theme.Warning, Theme.WarningDim);
                _statusLeftText.Text = "● 尚未创建保险库";
                _statusLeftText.Foreground = Theme.Secondary;
                _statusRightText.Text = "AES-256 · PBKDF2-SHA256";
            }
            if (_quickLockButton != null)
                _quickLockButton.Visibility = _mode == "vault" ? Visibility.Visible : Visibility.Collapsed;
            if (_tray != null)
            {
                try { _tray.Text = "AccountVault · " + stateLabel; } catch { }
            }
        }

        private void SetPill(string text, Brush foreground, Brush background)
        {
            if (_headerStateText == null || _headerStatePill == null) return;
            _headerStateText.Text = text;
            _headerStateText.Foreground = foreground;
            _headerStatePill.Background = background;
        }

        private void ClearSensitiveScreenFields()
        {
            if (_setupPasswordBox != null) { try { _setupPasswordBox.Clear(); } catch { } }
            if (_setupPlainBox != null) { try { _setupPlainBox.Clear(); } catch { } }
            if (_setupConfirmBox != null) { try { _setupConfirmBox.Clear(); } catch { } }
            if (_unlockPasswordBox != null) { try { _unlockPasswordBox.Clear(); } catch { } }
            if (_unlockPlainBox != null) { try { _unlockPlainBox.Clear(); } catch { } }
            _setupPasswordBox = null;
            _setupPlainBox = null;
            _setupConfirmBox = null;
            _setupError = null;
            _setupErrorText = null;
            _setupStrength = null;
            _setupCreateButton = null;
            _unlockPasswordBox = null;
            _unlockPlainBox = null;
            _unlockError = null;
            _unlockErrorText = null;
            _unlockButton = null;
            _searchBox = null;
            _listActionsHost = null;
            _listTitleText = null;
            _listCountText = null;
            _listHost = null;
            _detailHost = null;
            _sidebarHost = null;
        }

        // ---------------------------------------------------------------------
        // Setup / first-run screen
        // ---------------------------------------------------------------------

        private void ShowSetupScreen()
        {
            ClearSensitiveScreenFields();
            _mode = "setup";
            _lastActivityUtc = DateTime.UtcNow;
            _bodyHost.Children.Clear();

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroller.Focusable = false;

            StackPanel page = new StackPanel();
            page.MaxWidth = 760;
            page.HorizontalAlignment = HorizontalAlignment.Center;
            page.Margin = new Thickness(28, 30, 28, 34);

            WrapPanel chips = new WrapPanel();
            Border eyebrow = Ui.Chip("ACCOUNTAULT · 本地保险库", Theme.Accent, Theme.AccentDim);
            eyebrow.Margin = new Thickness(0, 0, 8, 6);
            Border chip1 = Ui.Chip("AES-256 加密", Theme.Info, Theme.PurpleDim);
            chip1.Margin = new Thickness(0, 0, 8, 6);
            Border chip2 = Ui.Chip("PBKDF2 · 600,000 次", Theme.Purple, Theme.PurpleDim);
            chip2.Margin = new Thickness(0, 0, 8, 6);
            Border chip3 = Ui.Chip("完全离线", Theme.Accent, Theme.SuccessDim);
            chip3.Margin = new Thickness(0, 0, 8, 6);
            chips.Children.Add(eyebrow); chips.Children.Add(chip1); chips.Children.Add(chip2); chips.Children.Add(chip3);
            chips.Margin = new Thickness(0, 0, 0, 12);

            TextBlock hero = Ui.Text("创建你的本地账号保险库", 30, Theme.Text, true);
            TextBlock lead = Ui.Text("把账号、密码和重要的账号资料集中保管。所有数据先加密再写入磁盘，只留在你自己的电脑上。", 13.5, Theme.Secondary);
            lead.LineHeight = 23;
            lead.Margin = new Thickness(0, 8, 0, 20);

            _setupPasswordBox = null;
            _setupPlainBox = null;
            Action<FrameworkElement> setupReveal;
            StackPanel passwordField = Ui.PasswordField("主密码", "至少 8 个字符，建议一句只有你记得的长口令", out _setupPasswordBox, out _setupPlainBox, out setupReveal);
            _setupPasswordBox.Tag = "setupPasswordBox";
            _setupPlainBox.Tag = "setupPlainBox";
            _setupPlainBox.FontSize = _setupPasswordBox.FontSize;
            _setupPlainBox.Padding = _setupPasswordBox.Padding;
            _setupPlainBox.TextChanged += delegate
            {
                if (_setupStrength != null) _setupStrength.Update(_setupPlainBox.Text);
                if (_setupError != null) DialogParts.SetBanner(_setupError, _setupErrorText, "");
            };
            setupReveal(passwordField);
            AutomationProperties.SetName(_setupPasswordBox, "主密码");
            _setupStrength = new StrengthMeter();
            _setupStrength.Margin = new Thickness(0, -2, 0, 0);
            _setupPasswordBox.PasswordChanged += delegate
            {
                _setupStrength.Update(_setupPasswordBox.Password);
                DialogParts.SetBanner(_setupError, _setupErrorText, "");
            };
            StackPanel confirmField = Ui.PasswordField("确认主密码", "再次输入主密码", out _setupConfirmBox);
            AutomationProperties.SetName(_setupConfirmBox, "确认主密码");
            _setupConfirmBox.PasswordChanged += delegate { DialogParts.SetBanner(_setupError, _setupErrorText, ""); };

            _setupError = DialogParts.Banner(out _setupErrorText);
            _setupError.Margin = new Thickness(0, 2, 0, 10);

            _setupCreateButton = Ui.Button("创建加密保险库 →", "primary", 44, 14,
                delegate { CreateVaultAsync(); });
            _setupCreateButton.Tag = "createVault";
            _setupCreateButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            _setupCreateButton.IsDefault = true;

            Border warning = new Border();
            warning.Background = Theme.WarningDim;
            warning.CornerRadius = new CornerRadius(10);
            warning.Padding = new Thickness(13, 11, 13, 11);
            TextBlock warnText = Ui.Text("请记住：没有主密码或恢复密钥，任何人都无法找回保险库。AccountVault 不会保存你的主密码。", 12, Theme.Warning);
            warnText.LineHeight = 20;
            warning.Child = warnText;

            StackPanel form = Ui.VStack(15,
                Ui.Text("开始之前", 11.5, Theme.Muted, true),
                Ui.Text("设置一个只有你知道的主密码", 18, Theme.Text, true),
                passwordField, _setupStrength, confirmField, warning, _setupError, _setupCreateButton);
            Border card = Ui.Card(form, 24, "panel");
            card.Margin = new Thickness(0, 0, 0, 16);

            TextBlock footnote = Ui.Text("创建后会展示一次恢复密钥。它不依赖主密码，请离线保存；如果忘记主密码，只能用恢复密钥重设。", 12, Theme.Muted);
            footnote.LineHeight = 20;
            footnote.TextAlignment = TextAlignment.Center;
            footnote.Margin = new Thickness(18, 0, 18, 0);

            page.Children.Add(chips);
            page.Children.Add(hero);
            page.Children.Add(lead);
            page.Children.Add(card);
            page.Children.Add(footnote);
            scroller.Content = page;
            _bodyHost.Children.Add(scroller);
            UpdateChrome();
        }

        private void ShowSetupError(string message)
        {
            if (_setupError == null) return;
            DialogParts.SetBanner(_setupError, _setupErrorText, message);
        }

        private static string ActivePassword(PasswordBox masked, TextBox plain)
        {
            if (plain != null && plain.IsVisible) return plain.Text ?? "";
            return masked != null ? masked.Password : "";
        }

        private void FocusPrimaryPassword()
        {
            if (_setupPlainBox != null && _setupPlainBox.IsVisible)
            {
                _setupPlainBox.SelectAll();
                FocusLater(_setupPlainBox);
            }
            else if (_setupPasswordBox != null)
            {
                _setupPasswordBox.SelectAll();
                FocusLater(_setupPasswordBox);
            }
            else if (_unlockPlainBox != null && _unlockPlainBox.IsVisible)
            {
                _unlockPlainBox.SelectAll();
                FocusLater(_unlockPlainBox);
            }
            else if (_unlockPasswordBox != null)
            {
                _unlockPasswordBox.SelectAll();
                FocusLater(_unlockPasswordBox);
            }
        }

        private async void CreateVaultAsync()
        {
            if (_busy || _mode != "setup") return;
            string password = ActivePassword(_setupPasswordBox, _setupPlainBox);
            string confirm = _setupConfirmBox != null ? _setupConfirmBox.Password : "";
            if (password.Length < 8)
            {
                ShowSetupError("主密码至少需要 8 个字符。");
                FocusPrimaryPassword();
                return;
            }
            if (!string.Equals(password, confirm, StringComparison.Ordinal))
            {
                ShowSetupError("两次输入的主密码不一致，请重新确认。");
                if (_setupConfirmBox != null) FocusLater(_setupConfirmBox);
                return;
            }
            StrengthInfo strength = PasswordTools.AssessStrength(password);
            if (strength.Score <= 1)
            {
                ShowSetupError("这个主密码太弱，容易被猜到。请增加长度，或使用一句只有你记得的长口令。");
                if (_setupPasswordBox != null) FocusLater(_setupPasswordBox);
                return;
            }

            SetBusy(true, "正在创建加密保险库…\n正在用 PBKDF2 派生加密密钥。首次创建需要几秒钟，请稍候。");
            string recoveryCode = null;
            string error = null;
            try
            {
                recoveryCode = await Task.Run(delegate
                {
                    string code;
                    _service.CreateNewVault(password, out code);
                    return code;
                });
            }
            catch (Exception ex)
            {
                AppLog.Error("创建保险库失败", ex);
                error = FriendlyError(ex, "创建保险库失败");
            }
            SetBusy(false);
            if (!string.IsNullOrEmpty(error))
            {
                if (_mode == "setup") ShowSetupError(error);
                return;
            }
            if (string.IsNullOrEmpty(recoveryCode))
            {
                if (_mode == "setup") ShowSetupError("创建保险库失败：没有生成恢复密钥。请重试。");
                return;
            }
            ClearSensitiveScreenFields();
            ShowVault();
            RecoveryKeyDialog recovery = new RecoveryKeyDialog(recoveryCode, CopySecret);
            ShowOwnedDialog(recovery);
            ShowToast("保险库已创建 · 请妥善保存恢复密钥", "ok");
            if (_searchBox != null) FocusLater(_searchBox);
        }

        // ---------------------------------------------------------------------
        // Unlock screen
        // ---------------------------------------------------------------------

        private void ShowUnlockScreen()
        {
            ClearSensitiveScreenFields();
            _mode = "unlock";
            _lastActivityUtc = DateTime.UtcNow;
            _bodyHost.Children.Clear();

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroller.Focusable = false;

            StackPanel page = new StackPanel();
            page.MaxWidth = 500;
            page.HorizontalAlignment = HorizontalAlignment.Center;
            page.Margin = new Thickness(24, 50, 24, 34);

            Border lockBadge = new Border();
            lockBadge.Width = 62;
            lockBadge.Height = 62;
            lockBadge.CornerRadius = new CornerRadius(18);
            lockBadge.Background = Theme.AccentDim;
            lockBadge.BorderBrush = Theme.AccentDark;
            lockBadge.BorderThickness = new Thickness(1);
            lockBadge.HorizontalAlignment = HorizontalAlignment.Left;
            TextBlock lockGlyph = Ui.Text("\uE72E", 25, Theme.Accent);
            lockGlyph.FontFamily = IconFont;
            lockGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            lockGlyph.VerticalAlignment = VerticalAlignment.Center;
            lockBadge.Child = lockGlyph;

            StackPanel heading = Ui.VStack(3,
                Ui.Text("欢迎回来", 28, Theme.Text, true),
                Ui.Text("AccountVault 已锁定。输入主密码以解锁你保存在本机的账号保险库。", 13, Theme.Secondary));
            heading.Margin = new Thickness(0, 16, 0, 20);
            TextBlock sub = (TextBlock)heading.Children[1];
            sub.TextWrapping = TextWrapping.Wrap;
            sub.LineHeight = 22;

            _unlockPlainBox = null;
            Action<FrameworkElement> unlockReveal;
            StackPanel passwordField = Ui.PasswordField("主密码", "输入主密码", out _unlockPasswordBox, out _unlockPlainBox, out unlockReveal);
            _unlockPasswordBox.Tag = "unlockPasswordBox";
            _unlockPlainBox.Tag = "unlockPlainBox";
            _unlockPlainBox.FontSize = _unlockPasswordBox.FontSize;
            _unlockPlainBox.Padding = _unlockPasswordBox.Padding;
            unlockReveal(passwordField);
            AutomationProperties.SetName(_unlockPasswordBox, "主密码");
            _unlockPasswordBox.PasswordChanged += delegate
            {
                DialogParts.SetBanner(_unlockError, _unlockErrorText, "");
            };
            _unlockPasswordBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    UnlockVaultAsync();
                }
            };
            _unlockPlainBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { e.Handled = true; UnlockVaultAsync(); }
            };
            _unlockError = DialogParts.Banner(out _unlockErrorText);
            _unlockError.Margin = new Thickness(0, 10, 0, 4);
            _unlockErrorText.Tag = "unlockErrorText";
            _unlockButton = Ui.Button("解锁保险库", "primary", 44, 14, delegate { UnlockVaultAsync(); });
            _unlockButton.Tag = "unlockVault";
            _unlockButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            _unlockButton.IsDefault = true;

            StackPanel fields = Ui.VStack(14, passwordField, _unlockError, _unlockButton);
            Border card = Ui.Card(fields, 24, "panel");

            Button forgot = Ui.Button("用恢复密钥重设主密码", "link", 32, 12.5,
                delegate { OpenRecoveryReset(); });
            forgot.Tag = "recoveryReset";
            Button dataDir = Ui.Button("打开数据目录", "link", 32, 12.5,
                delegate { OpenDataDirectory(); });
            dataDir.Tag = "unlockOpenDataDir";
            StackPanel links = Ui.HStack(12, forgot, dataDir);
            links.HorizontalAlignment = HorizontalAlignment.Center;
            links.Margin = new Thickness(0, 14, 0, 0);

            TextBlock hint = Ui.Text("主密码不会保存在本机，也不会离开这台电脑。\n恢复密钥和主密码都可以解锁保险库。", 11.5, Theme.Muted);
            hint.TextAlignment = TextAlignment.Center;
            hint.LineHeight = 20;
            hint.Margin = new Thickness(0, 18, 0, 0);

            page.Children.Add(lockBadge);
            page.Children.Add(heading);
            page.Children.Add(card);
            page.Children.Add(links);
            page.Children.Add(hint);
            scroller.Content = page;
            _bodyHost.Children.Add(scroller);
            UpdateChrome();
            FocusPrimaryPassword();
        }

        private void ShowUnlockError(string message)
        {
            if (_unlockError == null) return;
            DialogParts.SetBanner(_unlockError, _unlockErrorText, message);
        }

        private async void UnlockVaultAsync()
        {
            if (_busy || _mode != "unlock") return;
            string password = ActivePassword(_unlockPasswordBox, _unlockPlainBox);
            if (string.IsNullOrEmpty(password))
            {
                ShowUnlockError("请输入主密码。");
                FocusPrimaryPassword();
                return;
            }
            SetBusy(true, "正在验证主密码…\n正在用 PBKDF2 派生密钥，大约需要几秒钟，请稍候。");
            bool unlocked = false;
            string error = null;
            try { unlocked = await Task.Run(delegate { return _service.Unlock(password); }); }
            catch (Exception ex)
            {
                AppLog.Error("解锁保险库失败", ex);
                error = FriendlyError(ex, "解锁保险库失败");
            }
            SetBusy(false);
            if (!string.IsNullOrEmpty(error))
            {
                if (_mode == "unlock") ShowUnlockError(error);
                return;
            }
            if (!unlocked)
            {
                if (_mode == "unlock") ShowUnlockError("主密码不正确，请再试一次。（每次验证都会重新派生密钥，请稍候。）");
                FocusPrimaryPassword();
                return;
            }
            ClearSensitiveScreenFields();
            ShowVault();
            ShowToast("保险库已解锁", "ok");
            if (_searchBox != null) FocusLater(_searchBox);
        }

        private void OpenRecoveryReset()
        {
            if (_mode != "unlock" || _busy) return;
            RecoveryResetDialog dialog = new RecoveryResetDialog(_service);
            bool? result = ShowOwnedDialog(dialog);
            if (result == true && dialog.Succeeded)
            {
                ClearSensitiveScreenFields();
                ShowVault();
                ShowToast("主密码已重设 · 保险库已解锁", "ok");
            }
        }

        // ---------------------------------------------------------------------
        // Dialog wrappers (auto-lock pauses while a modal dialog is open)
        // ---------------------------------------------------------------------

        private bool? ShowOwnedDialog(Window dialog)
        {
            _modalDepth++;
            _lastActivityUtc = DateTime.UtcNow;
            try
            {
                if (dialog != null && !ReferenceEquals(dialog, this) && IsVisible) dialog.Owner = this;
                return dialog != null ? dialog.ShowDialog() : null;
            }
            finally
            {
                _modalDepth = Math.Max(0, _modalDepth - 1);
                _lastActivityUtc = DateTime.UtcNow;
            }
        }

        private void InfoDialog(string title, string message)
        {
            _modalDepth++;
            _lastActivityUtc = DateTime.UtcNow;
            try { Dialogs.Info(this, title, message); }
            finally { _modalDepth = Math.Max(0, _modalDepth - 1); _lastActivityUtc = DateTime.UtcNow; }
        }

        private bool ConfirmDialog(string title, string message, string confirmText, bool danger, string cancelText)
        {
            _modalDepth++;
            _lastActivityUtc = DateTime.UtcNow;
            try { return Dialogs.Confirm(this, title, message, confirmText, danger, cancelText); }
            finally { _modalDepth = Math.Max(0, _modalDepth - 1); _lastActivityUtc = DateTime.UtcNow; }
        }

        private string AskPasswordDialog(string title, string message, string confirmText)
        {
            _modalDepth++;
            _lastActivityUtc = DateTime.UtcNow;
            try { return Dialogs.AskPassword(this, title, message, confirmText); }
            finally { _modalDepth = Math.Max(0, _modalDepth - 1); _lastActivityUtc = DateTime.UtcNow; }
        }

        // ---------------------------------------------------------------------
        // Tray
        // ---------------------------------------------------------------------

        private void BuildTray()
        {
            try
            {
                _trayIcon = LoadTrayIcon();
                _trayMenu = new WinForms.ContextMenuStrip();
                _trayMenu.Renderer = new WinForms.ToolStripProfessionalRenderer(new TrayColorTable());
                try { _trayMenu.Font = new Drawing.Font("Microsoft YaHei UI", 9.25f); } catch { }
                _trayMenu.BackColor = Drawing.Color.FromArgb(17, 28, 51);
                _trayMenu.ForeColor = Drawing.Color.FromArgb(242, 247, 255);

                _trayOpenItem = new WinForms.ToolStripMenuItem("打开 AccountVault");
                _trayOpenItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ShowFromTray)); };
                _trayLockItem = new WinForms.ToolStripMenuItem("立即锁定");
                _trayLockItem.Click += delegate { Dispatcher.BeginInvoke(new Action(LockFromTray)); };
                _trayExitItem = new WinForms.ToolStripMenuItem("退出 AccountVault");
                _trayExitItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ExitFromTray)); };

                _trayMenu.Items.Add(_trayOpenItem);
                _trayMenu.Items.Add(new WinForms.ToolStripSeparator());
                _trayMenu.Items.Add(_trayLockItem);
                _trayMenu.Items.Add(new WinForms.ToolStripSeparator());
                _trayMenu.Items.Add(_trayExitItem);
                _trayMenu.Opening += delegate
                {
                    _trayLockItem.Enabled = _service.IsUnlocked && !_busy;
                    _trayOpenItem.Enabled = !_busy;
                    _trayExitItem.Enabled = !_busy && _modalDepth == 0;
                };

                _tray = new WinForms.NotifyIcon();
                _tray.Icon = _trayIcon;
                _tray.Text = "AccountVault · 尚未建库";
                _tray.ContextMenuStrip = _trayMenu;
                _tray.Visible = true;
                _tray.MouseClick += delegate(object sender, WinForms.MouseEventArgs e)
                {
                    if (e.Button == WinForms.MouseButtons.Left) Dispatcher.BeginInvoke(new Action(ShowFromTray));
                };
                _tray.BalloonTipClicked += delegate { Dispatcher.BeginInvoke(new Action(ShowFromTray)); };
            }
            catch (Exception ex)
            {
                AppLog.Warn("无法初始化系统托盘图标：" + ex.Message);
                _tray = null;
            }
        }

        private static Drawing.Icon LoadTrayIcon()
        {
            try
            {
                using (Stream stream = OpenAppIconStream())
                {
                    if (stream != null) return new Drawing.Icon(stream);
                }
            }
            catch { }
            return (Drawing.Icon)Drawing.SystemIcons.Shield.Clone();
        }

        private void DisposeTray()
        {
            try
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.ContextMenuStrip = null;
                    _tray.Dispose();
                    _tray = null;
                }
            }
            catch { }
            try { if (_trayMenu != null) { _trayMenu.Dispose(); _trayMenu = null; } } catch { }
            try { if (_trayIcon != null) { _trayIcon.Dispose(); _trayIcon = null; } } catch { }
        }

        /// <summary>第二实例或托盘点击时唤出已有窗口。</summary>
        public void ShowFromTray()
        {
            try
            {
                if (!IsVisible) Show();
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Activate();
                Topmost = true;
                Topmost = false;
                Focus();
                _lastActivityUtc = DateTime.UtcNow;
            if (_mode == "unlock" || _mode == "setup") FocusPrimaryPassword();
            }
            catch { }
        }

        private void LockFromTray()
        {
            if (_busy || _modalDepth > 0) return;
            if (_service.IsUnlocked) LockVault("已从系统托盘锁定保险库。");
        }

        private void ExitFromTray()
        {
            if (_busy || _modalDepth > 0) return;
            _reallyExit = true;
            Close();
        }

        private void RequestExit()
        {
            if (_busy) { ShowToast("正在处理，请稍候…", "info"); return; }
            if (_modalDepth > 0) return;
            if (_service.IsUnlocked)
            {
                bool confirmed = ConfirmDialog("退出 AccountVault",
                    "退出后将立即锁定保险库，并清除剪贴板中尚未过期的敏感内容。",
                    "锁定并退出", false, "取消");
                if (!confirmed) return;
            }
            _reallyExit = true;
            Close();
        }

        // ---------------------------------------------------------------------
        // Closing and cleanup
        // ---------------------------------------------------------------------

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            // 若程序从任务栏最小化后恢复，也清除此前显示过的同一份输入；密码内容本身不落盘。
            if (WindowState == WindowState.Normal) FocusPrimaryPassword();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel) return;
            if (_busy)
            {
                e.Cancel = true;
                ShowToast("正在处理，请稍候…", "info");
                return;
            }
            if (_reallyExit) return;
            if (_settings.CloseToTray)
            {
                e.Cancel = true;
                if (_mode == "vault" || _service.IsUnlocked) LockVault(null);
                WindowState = WindowState.Minimized;
                Hide();
                if (!_settings.CloseToTrayHintShown && _tray != null)
                {
                    _trayHintShown = true;
                    _settings.CloseToTrayHintShown = true;
                    try { SettingsStore.Save(_settings); } catch { }
                    try
                    {
                        ShowToast("已锁定并隐藏到托盘。单击托盘图标重新打开，右键托盘图标可退出。", "info");
                        _tray.ShowBalloonTip(5000, "AccountVault 仍在运行",
                            "已锁定并最小化到系统托盘。单击托盘图标可重新打开；需要完全退出请右键托盘图标。", WinForms.ToolTipIcon.Info);
                    }
                    catch { }
                }
                return;
            }
            _reallyExit = true;
            if (_service.IsUnlocked)
            {
                _clipboard.ClearNowIfOwned();
                try { _service.Lock(); } catch { }
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_autoLockTimer != null) _autoLockTimer.Stop();
            if (_toastTimer != null) _toastTimer.Stop();
            DisposeTray();
            if (_clipboard != null) { try { _clipboard.ClearNowIfOwned(); } catch { } }
            if (_service != null)
            {
                try { _service.Lock(); } catch { }
                try { _service.Dispose(); } catch { }
            }
            AppLog.Info("应用退出");
            base.OnClosed(e);
        }

        // ---------------------------------------------------------------------
        // Clipboard, settings, password change, data folder
        // ---------------------------------------------------------------------

        private void CopySecret(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                ShowToast("没有可复制的内容", "info");
                return;
            }
            bool ok = _clipboard.CopySecret(text);
            if (!ok) { ShowToast("复制失败：剪贴板正被其他程序占用", "error"); return; }
            if (_settings.ClipboardClearSeconds > 0)
                ShowToast("已复制敏感内容 · " + _settings.ClipboardClearSeconds + " 秒后自动清除剪贴板", "ok");
            else
                ShowToast("已复制敏感内容 · 自动清除已关闭", "info");
        }

        private void CopyPlainText(string text)
        {
            if (string.IsNullOrEmpty(text)) { ShowToast("没有可复制的内容", "info"); return; }
            bool ok = _clipboard.CopyPlain(text);
            ShowToast(ok ? "已复制到剪贴板" : "复制失败：剪贴板正被其他程序占用", ok ? "ok" : "error");
        }

        private void ShowSettingsDialog()
        {
            if (_mode != "vault" || _busy) return;
            SettingsDialog dialog = new SettingsDialog(_settings.Clone());
            if (ShowOwnedDialog(dialog) != true || dialog.ResultSettings == null) return;
            AppSettings next = dialog.ResultSettings.Normalized();
            try { SettingsStore.Save(next); }
            catch (Exception ex)
            {
                AppLog.Error("保存设置失败", ex);
                InfoDialog("无法保存设置", ex.Message);
                return;
            }
            _settings = next;
            _clipboard.Configure(_settings.ClipboardClearSeconds);
            _lastActivityUtc = DateTime.UtcNow;
            UpdateChrome();
            ShowToast("设置已保存", "ok");
        }

        private void OpenChangePasswordDialog()
        {
            if (_mode != "vault" || _busy) return;
            ChangePasswordDialog dialog = new ChangePasswordDialog(_service);
            if (ShowOwnedDialog(dialog) == true)
            {
                ShowToast("主密码已更改 · 恢复密钥保持不变", "ok");
            }
        }

        private void OpenDataDirectory()
        {
            try
            {
                AppPaths.EnsureDataDir();
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = "explorer.exe";
                info.Arguments = "\"" + AppPaths.DataDir + "\"";
                info.UseShellExecute = true;
                Process.Start(info);
                ShowToast("已打开数据目录", "info");
            }
            catch (Exception ex)
            {
                AppLog.Warn("打开数据目录失败：" + ex.Message);
                ShowToast("无法打开数据目录，请手动查看：" + AppPaths.DataDir, "error");
            }
        }

        private static string FriendlyError(Exception ex, string fallback)
        {
            if (ex is VaultException) return string.IsNullOrEmpty(ex.Message) ? fallback : ex.Message;
            return fallback + "（" + ex.Message + "）";
        }
    }

    /// <summary>托盘右键菜单的深色配色，保持与 WPF 界面一致的视觉语言。</summary>
    internal sealed class TrayColorTable : WinForms.ProfessionalColorTable
    {
        public override Drawing.Color ToolStripDropDownBackground { get { return Drawing.Color.FromArgb(17, 28, 51); } }
        public override Drawing.Color MenuBorder { get { return Drawing.Color.FromArgb(52, 74, 111); } }
        public override Drawing.Color MenuItemBorder { get { return Drawing.Color.FromArgb(52, 74, 111); } }
        public override Drawing.Color MenuItemSelected { get { return Drawing.Color.FromArgb(33, 50, 83); } }
        public override Drawing.Color MenuItemSelectedGradientBegin { get { return Drawing.Color.FromArgb(33, 50, 83); } }
        public override Drawing.Color MenuItemSelectedGradientEnd { get { return Drawing.Color.FromArgb(33, 50, 83); } }
        public override Drawing.Color ImageMarginGradientBegin { get { return Drawing.Color.FromArgb(17, 28, 51); } }
        public override Drawing.Color ImageMarginGradientMiddle { get { return Drawing.Color.FromArgb(17, 28, 51); } }
        public override Drawing.Color ImageMarginGradientEnd { get { return Drawing.Color.FromArgb(17, 28, 51); } }
        public override Drawing.Color SeparatorDark { get { return Drawing.Color.FromArgb(52, 74, 111); } }
        public override Drawing.Color SeparatorLight { get { return Drawing.Color.FromArgb(17, 28, 51); } }
    }
}
