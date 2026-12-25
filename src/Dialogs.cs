using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace AccountVault
{
    /// <summary>四段式密码强度条，输入变化时刷新。</summary>
    public sealed class StrengthMeter : StackPanel
    {
        private readonly Border[] _bars = new Border[4];
        private readonly TextBlock _label;
        private readonly TextBlock _hint;

        public StrengthMeter()
        {
            Orientation = Orientation.Vertical;
            Grid grid = new Grid();
            for (int i = 0; i < 4; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                Border bar = new Border();
                bar.Height = 4;
                bar.CornerRadius = new CornerRadius(2);
                bar.Background = Theme.Border;
                bar.Margin = new Thickness(i == 0 ? 0 : 3, 0, i == 3 ? 0 : 3, 0);
                Grid.SetColumn(bar, i);
                grid.Children.Add(bar);
                _bars[i] = bar;
            }
            _label = Ui.Text("强度：未设置", 11, Theme.Secondary);
            _label.Margin = new Thickness(0, 7, 0, 0);
            _hint = Ui.Text("", 11, Theme.Muted);
            _hint.Margin = new Thickness(0, 3, 0, 0);
            Children.Add(grid);
            Children.Add(_label);
            Children.Add(_hint);
        }

        public void Update(string password)
        {
            StrengthInfo info = PasswordTools.AssessStrength(password ?? "");
            Brush color = Theme.Border;
            if (info.Score == 1) color = Theme.Danger;
            else if (info.Score == 2) color = Theme.Warning;
            else if (info.Score == 3) color = Theme.Info;
            else if (info.Score >= 4) color = Theme.Accent;
            for (int i = 0; i < 4; i++) _bars[i].Background = i < info.Score ? color : Theme.Border;
            _label.Text = string.IsNullOrEmpty(password)
                ? "强度：未设置"
                : "强度：" + info.Label + " · 约 " + info.Bits + " bit";
            _label.Foreground = string.IsNullOrEmpty(password) ? Theme.Secondary : color;
            _hint.Text = info.Hint ?? "";
        }
    }

    internal static class DialogParts
    {
        public static Border Banner(out TextBlock text)
        {
            Border border = new Border();
            border.Background = Theme.DangerDim;
            border.CornerRadius = new CornerRadius(8);
            border.Padding = new Thickness(12, 9, 12, 9);
            border.Margin = new Thickness(0, 0, 0, 12);
            border.Visibility = Visibility.Collapsed;
            text = Ui.Text("", 12, Theme.Danger);
            border.Child = text;
            return border;
        }

        public static void SetBanner(Border banner, TextBlock text, string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                banner.Visibility = Visibility.Collapsed;
                text.Text = "";
            }
            else
            {
                text.Text = message;
                banner.Visibility = Visibility.Visible;
            }
        }

        public static Grid ButtonRow(params Button[] buttons)
        {
            StackPanel stack = new StackPanel();
            stack.Orientation = Orientation.Horizontal;
            stack.HorizontalAlignment = HorizontalAlignment.Right;
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].MinWidth = 86;
                buttons[i].Margin = new Thickness(10, 0, 0, 0);
                stack.Children.Add(buttons[i]);
            }
            Grid grid = new Grid();
            grid.Children.Add(stack);
            return grid;
        }

        public static Grid Footer(UIElement left, params Button[] buttons)
        {
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            FrameworkElement leftElement = left as FrameworkElement;
            if (leftElement != null) leftElement.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(left);
            Grid right = ButtonRow(buttons);
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            return grid;
        }
    }

    /// <summary>所有对话框共享的深色无边框外壳；支持标题栏拖动、Esc 关闭与忙碌期阻止关闭。</summary>
    public abstract class VaultDialog : Window
    {
        private readonly Grid _body = new Grid();
        private readonly Button _closeButton;
        private bool _busy;

        protected VaultDialog(string title, double width, double height)
        {
            Title = title;
            Width = width;
            MinWidth = width;
            if (height > 0)
            {
                Height = height;
                MinHeight = height;
            }
            else
            {
                SizeToContent = SizeToContent.Height;
                MinHeight = 180;
                MaxHeight = 760;
            }
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            WindowStyle = WindowStyle.None;
            Background = Theme.Panel;
            Foreground = Theme.Text;
            FontFamily = Theme.Font;
            FontSize = 13;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 44;
            chrome.ResizeBorderThickness = new Thickness(0);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(0);
            chrome.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(this, chrome);

            Border frame = new Border();
            frame.Background = Theme.Panel;
            frame.BorderBrush = Theme.BorderLight;
            frame.BorderThickness = new Thickness(1);

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border bar = new Border();
            bar.Background = Theme.Bg;
            bar.Padding = new Thickness(22, 0, 10, 0);
            Grid titleGrid = new Grid();
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition());
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock titleText = Ui.Text(title, 15, Theme.Text, true);
            titleText.TextWrapping = TextWrapping.NoWrap;
            titleText.TextTrimming = TextTrimming.CharacterEllipsis;
            titleGrid.Children.Add(titleText);
            _closeButton = Ui.Button("✕", "ghost", 44, 13, delegate { Close(); });
            _closeButton.Width = 38;
            _closeButton.Padding = new Thickness(0);
            _closeButton.ToolTip = "关闭";
            WindowChrome.SetIsHitTestVisibleInChrome(_closeButton, true);
            Grid.SetColumn(_closeButton, 1);
            _closeButton.VerticalAlignment = VerticalAlignment.Center;
            titleGrid.Children.Add(_closeButton);
            bar.Child = titleGrid;
            layout.Children.Add(bar);

            _body.Margin = new Thickness(24, 14, 24, 22);
            Grid.SetRow(_body, 1);
            layout.Children.Add(_body);
            frame.Child = layout;
            Content = frame;

            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && !_busy)
                {
                    e.Handled = true;
                    Close();
                }
            };
        }

        protected Grid BodyHost { get { return _body; } }
        protected bool IsBusy { get { return _busy; } }

        protected void SetBusy(bool busy)
        {
            _busy = busy;
            _closeButton.IsEnabled = !busy;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                return;
            }
            base.OnClosing(e);
        }
    }

    /// <summary>通用信息或确认对话框。通过 ShowDialog()==true 表示确认。</summary>
    public sealed class MessageDialog : VaultDialog
    {
        public MessageDialog(string title, string message, string confirmText, bool showCancel,
            bool danger, string cancelText) : base(title, 480, 0)
        {
            TextBlock text = Ui.Text(message ?? "", 14, Theme.Text);
            text.LineHeight = 23;
            text.Margin = new Thickness(0, 0, 0, 24);
            Button ok = Ui.Button(string.IsNullOrEmpty(confirmText) ? "知道了" : confirmText,
                danger ? "danger" : "primary", 38, 13, delegate { DialogResult = true; });
            Button cancel = Ui.Button(string.IsNullOrEmpty(cancelText) ? "取消" : cancelText, "ghost", 38, 13,
                delegate { Close(); });
            Button[] buttons = showCancel ? new Button[] { cancel, ok } : new Button[] { ok };
            BodyHost.Children.Add(Ui.VStack(0, text, DialogParts.ButtonRow(buttons)));
        }
    }

    /// <summary>供主窗口调用的小型模态对话框便捷方法。</summary>
    public static class Dialogs
    {
        private static void Own(Window dialog, Window owner)
        {
            if (owner != null && owner.IsVisible && !ReferenceEquals(owner, dialog)) dialog.Owner = owner;
        }

        public static void Info(Window owner, string title, string message)
        {
            MessageDialog dialog = new MessageDialog(title, message, "知道了", false, false, "");
            Own(dialog, owner);
            dialog.ShowDialog();
        }

        public static bool Confirm(Window owner, string title, string message, string confirmText,
            bool danger, string cancelText)
        {
            MessageDialog dialog = new MessageDialog(title, message, confirmText, true, danger, cancelText);
            Own(dialog, owner);
            return dialog.ShowDialog() == true;
        }

        public static string AskPassword(Window owner, string title, string message, string confirmText)
        {
            PasswordPromptDialog dialog = new PasswordPromptDialog(title, message, confirmText);
            Own(dialog, owner);
            return dialog.ShowDialog() == true ? dialog.EnteredPassword : null;
        }
    }

    /// <summary>输入既有主密码或备份密码的提示框。</summary>
    public sealed class PasswordPromptDialog : VaultDialog
    {
        private readonly PasswordBox _box;
        private readonly Border _errorBanner;
        private readonly TextBlock _errorText;

        public string EnteredPassword { get; private set; }

        public PasswordPromptDialog(string title, string message, string confirmText) : base(title, 480, 0)
        {
            TextBlock intro = Ui.Text(message ?? "", 13, Theme.Secondary);
            intro.LineHeight = 22;
            intro.Margin = new Thickness(0, 0, 0, 14);
            StackPanel field = Ui.PasswordField("密码", "输入密码", out _box);
            _errorBanner = DialogParts.Banner(out _errorText);
            _errorBanner.Margin = new Thickness(0, 10, 0, 10);
            Button cancel = Ui.Button("取消", "ghost", delegate { Close(); });
            Button ok = Ui.Button(string.IsNullOrEmpty(confirmText) ? "继续" : confirmText, "primary",
                delegate { Submit(); });
            BodyHost.Children.Add(Ui.VStack(0, intro, field, _errorBanner, DialogParts.ButtonRow(cancel, ok)));
            Loaded += delegate {
                try { _box.Focus(); } catch { }
            };
        }

        private void Submit()
        {
            if (_box.Password.Length == 0)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "请输入密码。");
                return;
            }
            EnteredPassword = _box.Password;
            DialogResult = true;
        }
    }

    /// <summary>创建保险库后只显示一次的恢复密钥；未勾选已保存确认前禁止关闭。</summary>
    public sealed class RecoveryKeyDialog : VaultDialog
    {
        private readonly TextBox _codeBox;
        private readonly Button _confirm;
        private readonly Border _mustAck;
        private readonly TextBlock _feedback;
        private readonly Action<string> _copySecret;
        private bool _acknowledged;

        public RecoveryKeyDialog(string formattedCode, Action<string> copySecret) : base("保存恢复密钥", 660, 0)
        {
            _copySecret = copySecret;
            Border warn = new Border();
            warn.Background = Theme.WarningDim;
            warn.CornerRadius = new CornerRadius(10);
            warn.Padding = new Thickness(14, 10, 14, 10);
            TextBlock warnText = Ui.Text("只显示这一次。如果忘记主密码，只能凭恢复密钥重设主密码。AccountVault 不保存、不上传它，请现在抄写或保管到安全的地方。",
                13, Theme.Warning);
            warnText.LineHeight = 21;
            warn.Child = warnText;

            TextBlock intro = Ui.Text("恢复密钥", 12, Theme.Secondary);
            _codeBox = new TextBox();
            _codeBox.Style = Theme.TextBoxStyle;
            _codeBox.Text = formattedCode ?? "";
            _codeBox.IsReadOnly = true;
            _codeBox.IsReadOnlyCaretVisible = true;
            _codeBox.FontFamily = Theme.Mono;
            _codeBox.FontSize = 21;
            _codeBox.FontWeight = FontWeights.SemiBold;
            _codeBox.Height = 66;
            _codeBox.TextAlignment = TextAlignment.Center;
            _codeBox.VerticalContentAlignment = VerticalAlignment.Center;
            _codeBox.Padding = new Thickness(12, 0, 12, 0);
            _codeBox.Margin = new Thickness(0, 6, 0, 8);

            Button copy = Ui.Button("复制恢复密钥", "secondary", delegate { CopyCode(); });
            _feedback = Ui.Text("", 12, Theme.Accent);
            _feedback.Margin = new Thickness(12, 0, 0, 0);
            _feedback.VerticalAlignment = VerticalAlignment.Center;
            StackPanel copyRow = new StackPanel();
            copyRow.Orientation = Orientation.Horizontal;
            copyRow.Children.Add(copy);
            copyRow.Children.Add(_feedback);

            CheckBox ack = new CheckBox();
            ack.Style = Theme.CheckBoxStyle;
            ack.Content = "我已妥善保存恢复密钥（离开后无法再次查看）";
            ack.Margin = new Thickness(0, 18, 0, 0);
            ack.Checked += delegate { _confirm.IsEnabled = true; _mustAck.Visibility = Visibility.Collapsed; };
            ack.Unchecked += delegate { _confirm.IsEnabled = false; };

            _mustAck = new Border();
            _mustAck.Background = Theme.DangerDim;
            _mustAck.CornerRadius = new CornerRadius(8);
            _mustAck.Padding = new Thickness(12, 8, 12, 8);
            _mustAck.Margin = new Thickness(0, 12, 0, 0);
            _mustAck.Visibility = Visibility.Collapsed;
            _mustAck.Child = Ui.Text("请先勾选“我已妥善保存恢复密钥”，再离开此页面。", 12, Theme.Danger);

            Button cancel = Ui.Button("返回", "ghost", delegate { Close(); });
            _confirm = Ui.Button("完成，进入保险库", "primary", delegate
            {
                _acknowledged = true;
                DialogResult = true;
            });
            _confirm.IsEnabled = false;
            Grid footer = DialogParts.ButtonRow(cancel, _confirm);
            footer.Margin = new Thickness(0, 20, 0, 0);

            BodyHost.Children.Add(Ui.VStack(0, warn, intro, _codeBox, copyRow, ack, _mustAck, footer));
        }

        private void CopyCode()
        {
            try
            {
                if (_copySecret != null) _copySecret(_codeBox.Text);
                else Clipboard.SetText(_codeBox.Text);
                _feedback.Text = "已复制，将按设置自动清除";
            }
            catch (Exception ex)
            {
                AppLog.Error("复制恢复密钥失败", ex);
                _feedback.Foreground = Theme.Danger;
                _feedback.Text = "无法访问剪贴板，请手动选择并复制";
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_acknowledged)
            {
                e.Cancel = true;
                _mustAck.Visibility = Visibility.Visible;
                return;
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _codeBox.Text = "";
            base.OnClosed(e);
        }
    }

    /// <summary>使用恢复密钥重设主密码，KDF 在后台线程执行。</summary>
    public sealed class RecoveryResetDialog : VaultDialog
    {
        private readonly VaultService _service;
        private readonly TextBox _recoveryBox;
        private readonly PasswordBox _newBox;
        private readonly PasswordBox _confirmBox;
        private readonly Button _submit;
        private readonly Border _errorBanner;
        private readonly TextBlock _errorText;
        private readonly StrengthMeter _meter;

        public bool Succeeded { get; private set; }

        public RecoveryResetDialog(VaultService service) : base("用恢复密钥重设主密码", 600, 0)
        {
            _service = service;
            TextBlock intro = Ui.Text("输入创建保险库时保存的恢复密钥，然后设置新的主密码。恢复密钥和账号数据都不会离开本机。",
                13, Theme.Secondary);
            intro.LineHeight = 21;
            intro.Margin = new Thickness(0, 0, 0, 12);

            StackPanel recoveryField = Ui.MultilineField("恢复密钥", "XXXX-XXXX-XXXX-XXXX-XXXX-XXXX-XXXX-XXXX", out _recoveryBox, 64);
            _recoveryBox.FontFamily = Theme.Mono;
            _recoveryBox.FontSize = 13;
            _recoveryBox.TextWrapping = TextWrapping.Wrap;
            _recoveryBox.VerticalContentAlignment = VerticalAlignment.Center;
            _recoveryBox.Padding = new Thickness(11, 8, 11, 8);

            StackPanel newField = Ui.PasswordField("新主密码（至少 8 个字符）", "输入新的主密码", out _newBox);
            _newBox.PasswordChanged += delegate { _meter.Update(_newBox.Password); };
            _meter = new StrengthMeter();
            _meter.Margin = new Thickness(0, 8, 0, 0);
            StackPanel confirmField = Ui.PasswordField("确认新主密码", "再次输入新主密码", out _confirmBox);
            confirmField.Margin = new Thickness(0, 14, 0, 0);

            _errorBanner = DialogParts.Banner(out _errorText);
            _errorBanner.Margin = new Thickness(0, 14, 0, 0);
            Button cancel = Ui.Button("取消", "ghost", delegate { Close(); });
            _submit = Ui.Button("重设主密码", "primary", delegate { Submit(); });
            Grid footer = DialogParts.ButtonRow(cancel, _submit);
            footer.Margin = new Thickness(0, 20, 0, 0);
            BodyHost.Children.Add(Ui.VStack(0, intro, recoveryField, newField, _meter, confirmField, _errorBanner, footer));
        }

        private async void Submit()
        {
            if (IsBusy) return;
            string code = _recoveryBox.Text ?? "";
            if (PasswordTools.NormalizeRecoveryCode(code) == null)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "恢复密钥格式不正确：应为 8 组共 32 位字符。");
                return;
            }
            string password = _newBox.Password ?? "";
            if (password.Length < 8)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "新主密码至少需要 8 个字符。");
                return;
            }
            if (password != _confirmBox.Password)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "两次输入的新主密码不一致。");
                return;
            }
            DialogParts.SetBanner(_errorBanner, _errorText, "");
            SetBusy(true);
            _recoveryBox.IsEnabled = false;
            _newBox.IsEnabled = false;
            _confirmBox.IsEnabled = false;
            _submit.IsEnabled = false;
            _submit.Content = "正在验证并重设…";
            bool ok = false;
            try
            {
                ok = await Task.Run(new Func<bool>(delegate
                {
                    return _service.ResetPasswordWithRecovery(code, password);
                }));
                if (!ok)
                    DialogParts.SetBanner(_errorBanner, _errorText, "恢复密钥不正确，主密码未更改。");
            }
            catch (VaultException ex)
            {
                AppLog.Error("使用恢复密钥重设主密码失败", ex);
                DialogParts.SetBanner(_errorBanner, _errorText, "重设失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                AppLog.Error("使用恢复密钥重设主密码时出现意外错误", ex);
                DialogParts.SetBanner(_errorBanner, _errorText, "重设失败，请稍后重试。");
            }
            finally
            {
                SetBusy(false);
                _recoveryBox.IsEnabled = true;
                _newBox.IsEnabled = true;
                _confirmBox.IsEnabled = true;
                _submit.IsEnabled = true;
                _submit.Content = "重设主密码";
            }
            if (ok)
            {
                Succeeded = true;
                DialogResult = true;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _recoveryBox.Text = "";
            _newBox.Password = "";
            _confirmBox.Password = "";
            base.OnClosed(e);
        }
    }

    /// <summary>在已解锁状态下更改主密码；KDF 不阻塞界面。</summary>
    public sealed class ChangePasswordDialog : VaultDialog
    {
        private readonly VaultService _service;
        private readonly PasswordBox _currentBox;
        private readonly PasswordBox _newBox;
        private readonly PasswordBox _confirmBox;
        private readonly Button _submit;
        private readonly Border _errorBanner;
        private readonly TextBlock _errorText;
        private readonly StrengthMeter _meter;

        public ChangePasswordDialog(VaultService service) : base("更改主密码", 560, 0)
        {
            _service = service;
            TextBlock intro = Ui.Text("更改主密码只会重新保护数据密钥，不会重新加密账号内容；之前的加密备份仍需使用备份当时的主密码解锁。",
                12, Theme.Secondary);
            intro.LineHeight = 20;
            intro.Margin = new Thickness(0, 0, 0, 12);
            StackPanel current = Ui.PasswordField("当前主密码", "输入当前主密码", out _currentBox);
            StackPanel fresh = Ui.PasswordField("新主密码（至少 8 个字符）", "输入新的主密码", out _newBox);
            fresh.Margin = new Thickness(0, 14, 0, 0);
            _newBox.PasswordChanged += delegate { _meter.Update(_newBox.Password); };
            _meter = new StrengthMeter();
            _meter.Margin = new Thickness(0, 8, 0, 0);
            StackPanel confirm = Ui.PasswordField("确认新主密码", "再次输入新主密码", out _confirmBox);
            confirm.Margin = new Thickness(0, 14, 0, 0);
            _errorBanner = DialogParts.Banner(out _errorText);
            _errorBanner.Margin = new Thickness(0, 14, 0, 0);
            Button cancel = Ui.Button("取消", "ghost", delegate { Close(); });
            _submit = Ui.Button("更新主密码", "primary", delegate { Submit(); });
            Grid footer = DialogParts.ButtonRow(cancel, _submit);
            footer.Margin = new Thickness(0, 20, 0, 0);
            BodyHost.Children.Add(Ui.VStack(0, intro, current, fresh, _meter, confirm, _errorBanner, footer));
        }

        private async void Submit()
        {
            if (IsBusy) return;
            string current = _currentBox.Password ?? "";
            string fresh = _newBox.Password ?? "";
            if (current.Length == 0)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "请输入当前主密码。");
                return;
            }
            if (fresh.Length < 8)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "新主密码至少需要 8 个字符。");
                return;
            }
            if (fresh != _confirmBox.Password)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "两次输入的新主密码不一致。");
                return;
            }
            if (fresh == current)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "新主密码不能与当前主密码相同。");
                return;
            }
            DialogParts.SetBanner(_errorBanner, _errorText, "");
            SetBusy(true);
            _currentBox.IsEnabled = false;
            _newBox.IsEnabled = false;
            _confirmBox.IsEnabled = false;
            _submit.IsEnabled = false;
            _submit.Content = "正在更新…";
            bool ok = false;
            try
            {
                ok = await Task.Run(new Func<bool>(delegate
                {
                    return _service.ChangePassword(current, fresh);
                }));
                if (!ok)
                    DialogParts.SetBanner(_errorBanner, _errorText, "当前主密码不正确，主密码未更改。");
            }
            catch (VaultException ex)
            {
                AppLog.Error("更改主密码失败", ex);
                DialogParts.SetBanner(_errorBanner, _errorText, "更改失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                AppLog.Error("更改主密码时出现意外错误", ex);
                DialogParts.SetBanner(_errorBanner, _errorText, "更改失败，请稍后重试。");
            }
            finally
            {
                SetBusy(false);
                _currentBox.IsEnabled = true;
                _newBox.IsEnabled = true;
                _confirmBox.IsEnabled = true;
                _submit.IsEnabled = true;
                _submit.Content = "更新主密码";
            }
            if (ok) DialogResult = true;
        }

        protected override void OnClosed(EventArgs e)
        {
            _currentBox.Password = "";
            _newBox.Password = "";
            _confirmBox.Password = "";
            base.OnClosed(e);
        }
    }

    /// <summary>自动锁定、剪贴板清除和关闭行为等非敏感偏好。</summary>
    public sealed class SettingsDialog : VaultDialog
    {
        private string _autoLockKey;
        private string _clipboardKey;
        private string _closeKey;
        private readonly bool _closeHintShown;
        private readonly Border _errorBanner;
        private readonly TextBlock _errorText;

        public AppSettings ResultSettings { get; private set; }

        public SettingsDialog(AppSettings current) : base("设置", 640, 0)
        {
            current = (current ?? new AppSettings()).Normalized();
            _autoLockKey = current.AutoLockMinutes.ToString();
            _clipboardKey = current.ClipboardClearSeconds.ToString();
            _closeKey = current.CloseToTray ? "tray" : "exit";
            _closeHintShown = current.CloseToTrayHintShown;
            _errorBanner = DialogParts.Banner(out _errorText);

            Choice[] lockChoices = new Choice[]
            {
                new Choice { Key = "1", Label = "1 分钟" }, new Choice { Key = "3", Label = "3 分钟" },
                new Choice { Key = "5", Label = "5 分钟" }, new Choice { Key = "10", Label = "10 分钟" },
                new Choice { Key = "15", Label = "15 分钟" }, new Choice { Key = "30", Label = "30 分钟" }
            };
            Button lockButton = Ui.ChoiceButton("自动锁定：", lockChoices,
                delegate { return _autoLockKey; },
                delegate(string key) { _autoLockKey = key; });
            lockButton.MinWidth = 170;

            Choice[] clipChoices = new Choice[]
            {
                new Choice { Key = "0", Label = "不自动清除" },
                new Choice { Key = "15", Label = "15 秒" },
                new Choice { Key = "30", Label = "30 秒" },
                new Choice { Key = "60", Label = "1 分钟" },
                new Choice { Key = "90", Label = "90 秒" }
            };
            Button clipButton = Ui.ChoiceButton("清除时间：", clipChoices,
                delegate { return _clipboardKey; },
                delegate(string key) { _clipboardKey = key; });
            clipButton.MinWidth = 170;

            Choice[] closeChoices = new Choice[]
            {
                new Choice { Key = "tray", Label = "锁定并最小化到托盘" },
                new Choice { Key = "exit", Label = "直接退出" }
            };
            Button closeButton = Ui.ChoiceButton("关闭主窗口：", closeChoices,
                delegate { return _closeKey; },
                delegate(string key) { _closeKey = key; });
            closeButton.MinWidth = 208;

            TextBox dirBox = new TextBox();
            dirBox.Style = Theme.TextBoxStyle;
            dirBox.Text = AppPaths.DataDir;
            dirBox.IsReadOnly = true;
            dirBox.IsReadOnlyCaretVisible = true;
            dirBox.Height = 44;
            dirBox.Padding = new Thickness(11, 8, 11, 8);
            dirBox.FontSize = 12;
            dirBox.Foreground = Theme.Secondary;
            dirBox.TextWrapping = TextWrapping.NoWrap;
            dirBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            dirBox.ToolTip = AppPaths.DataDir;
            Button openDir = Ui.Button("打开数据目录", "secondary", 34, 12, delegate
            {
                try
                {
                    AppPaths.EnsureDataDir();
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppPaths.DataDir + "\""));
                }
                catch (Exception ex)
                {
                    AppLog.Error("打开数据目录失败", ex);
                    DialogParts.SetBanner(_errorBanner, _errorText, "无法打开数据目录：" + ex.Message);
                }
            });
            openDir.Margin = new Thickness(0, 0, 0, 0);
            StackPanel dirStack = Ui.VStack(6, dirBox,
                Ui.HStack(0, openDir, new TextBlock { Width = 1 }));

            StackPanel rows = new StackPanel();
            rows.Children.Add(SettingRow("自动锁定",
                "在这段时间内没有鼠标或键盘操作，就自动锁定保险库。", lockButton));
            rows.Children.Add(Ui.Divider());
            rows.Children.Add(SettingRow("剪贴板自动清除",
                "复制密码或恢复密钥后，倒计时结束且剪贴板仍保存同一内容时清空。", clipButton));
            rows.Children.Add(Ui.Divider());
            rows.Children.Add(SettingRow("关闭主窗口时",
                "锁定并最小化到系统托盘（仍可重新打开），或退出程序。右键托盘图标可完全退出。", closeButton));
            rows.Children.Add(Ui.Divider());
            rows.Children.Add(SettingRow("数据目录",
                "加密库、设置和备份只保存在这台电脑上的这个目录。", dirStack));

            Button cancel = Ui.Button("取消", "ghost", delegate { Close(); });
            Button save = Ui.Button("保存设置", "primary", delegate
            {
                int minutes;
                int seconds;
                if (!int.TryParse(_autoLockKey, out minutes) || !AppSettings.IsValidAutoLock(minutes) ||
                    !int.TryParse(_clipboardKey, out seconds) || !AppSettings.IsValidClipboardSeconds(seconds))
                {
                    DialogParts.SetBanner(_errorBanner, _errorText, "部分设置值无效，请重新选择。");
                    return;
                }
                AppSettings result = new AppSettings();
                result.AutoLockMinutes = minutes;
                result.ClipboardClearSeconds = seconds;
                result.CloseToTray = _closeKey == "tray";
                result.CloseToTrayHintShown = _closeHintShown;
                ResultSettings = result.Normalized();
                DialogResult = true;
            });
            Grid footer = DialogParts.ButtonRow(cancel, save);
            footer.Margin = new Thickness(0, 20, 0, 0);
            BodyHost.Children.Add(Ui.VStack(0, rows, _errorBanner, footer));
            MinWidth = 640;
        }

        private static Grid SettingRow(string title, string description, UIElement control)
        {
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Margin = new Thickness(0, 12, 0, 12);
            StackPanel texts = Ui.VStack(4, Ui.Text(title, 13, Theme.Text, true), Ui.Text(description, 11, Theme.Muted));
            texts.Margin = new Thickness(0, 0, 18, 0);
            row.Children.Add(texts);
            Grid.SetColumn(control, 1);
            FrameworkElement element = control as FrameworkElement;
            if (element != null) element.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(control);
            return row;
        }
    }

    /// <summary>用系统安全随机数生成密码，可选择长度、字符类型和排除易混淆字符。</summary>
    public sealed class PasswordGeneratorDialog : VaultDialog
    {
        private readonly TextBox _passwordBox;
        private readonly TextBox _lengthBox;
        private readonly StrengthMeter _meter;
        private readonly CheckBox _lower;
        private readonly CheckBox _upper;
        private readonly CheckBox _digits;
        private readonly CheckBox _symbols;
        private readonly CheckBox _excludeAmbiguous;
        private readonly Border _errorBanner;
        private readonly TextBlock _errorText;
        private readonly TextBlock _feedback;
        private readonly Action<string> _copySecret;
        private bool _initializing;

        public string ResultPassword { get; private set; }

        public PasswordGeneratorDialog(Action<string> copySecret) : base("密码生成器", 660, 0)
        {
            _copySecret = copySecret;
            _initializing = true;
            TextBlock intro = Ui.Text("使用 Windows 系统安全随机数在本机生成，不会上传或写入日志。", 12, Theme.Secondary);
            intro.Margin = new Thickness(0, 0, 0, 10);

            _passwordBox = new TextBox();
            _passwordBox.Style = Theme.TextBoxStyle;
            _passwordBox.IsReadOnly = true;
            _passwordBox.FontFamily = Theme.Mono;
            _passwordBox.FontSize = 18;
            _passwordBox.FontWeight = FontWeights.SemiBold;
            _passwordBox.Height = 76;
            _passwordBox.TextWrapping = TextWrapping.Wrap;
            _passwordBox.VerticalContentAlignment = VerticalAlignment.Center;
            _passwordBox.Padding = new Thickness(14, 10, 14, 10);
            _passwordBox.Foreground = Theme.Accent;

            _meter = new StrengthMeter();
            _meter.Margin = new Thickness(0, 8, 0, 0);

            Grid lengthRow = new Grid();
            lengthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            lengthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            lengthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            lengthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            lengthRow.ColumnDefinitions.Add(new ColumnDefinition());
            TextBlock lengthLabel = Ui.Text("密码长度", 12, Theme.Secondary);
            lengthLabel.Margin = new Thickness(0, 0, 12, 0);
            lengthRow.Children.Add(lengthLabel);
            Button minus = Ui.Button("−", "secondary", 32, 16, delegate { ChangeLength(-1); });
            minus.Width = 34;
            minus.Padding = new Thickness(0);
            minus.Tag = "lengthMinus";
            Grid.SetColumn(minus, 1);
            lengthRow.Children.Add(minus);
            _lengthBox = new TextBox();
            _lengthBox.Style = Theme.TextBoxStyle;
            _lengthBox.Width = 54;
            _lengthBox.Height = 44;
            _lengthBox.Padding = new Thickness(4, 8, 4, 8);
            _lengthBox.Text = "20";
            _lengthBox.HorizontalContentAlignment = HorizontalAlignment.Center;
            _lengthBox.VerticalContentAlignment = VerticalAlignment.Center;
            _lengthBox.TextAlignment = TextAlignment.Center;
            _lengthBox.FontSize = 13;
            _lengthBox.MaxLength = 2;
            _lengthBox.Margin = new Thickness(8, 0, 8, 0);
            _lengthBox.Tag = "length";
            Grid.SetColumn(_lengthBox, 2);
            lengthRow.Children.Add(_lengthBox);
            Button plus = Ui.Button("+", "secondary", 32, 15, delegate { ChangeLength(1); });
            plus.Width = 34;
            plus.Padding = new Thickness(0);
            plus.Tag = "lengthPlus";
            Grid.SetColumn(plus, 3);
            lengthRow.Children.Add(plus);
            TextBlock range = Ui.Text("8 – 64 位", 11, Theme.Muted);
            range.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(range, 4);
            lengthRow.Children.Add(range);
            lengthRow.Margin = new Thickness(0, 16, 0, 10);

            _lower = GeneratorCheck("小写字母 a-z", true, "optLower");
            _upper = GeneratorCheck("大写字母 A-Z", true, "optUpper");
            _digits = GeneratorCheck("数字 0-9", true, "optDigits");
            _symbols = GeneratorCheck("符号 !@#$…", true, "optSymbols");
            _excludeAmbiguous = GeneratorCheck("排除易混淆字符（0 O 1 l I）", true, "optAmbiguous");
            _upper.HorizontalAlignment = HorizontalAlignment.Left;
            _lower.HorizontalAlignment = HorizontalAlignment.Left;
            _digits.HorizontalAlignment = HorizontalAlignment.Left;
            Grid opts = new Grid();
            opts.ColumnDefinitions.Add(new ColumnDefinition());
            opts.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel leftCol = Ui.VStack(5, _lower, _upper);
            Grid.SetColumn(leftCol, 0);
            _symbols.HorizontalAlignment = HorizontalAlignment.Left;
            _symbols.Margin = new Thickness(0, 0, 0, 0);
            StackPanel rightCol = Ui.VStack(5, _digits, _symbols, _excludeAmbiguous);
            Grid.SetColumn(rightCol, 1);
            opts.Children.Add(leftCol);
            opts.Children.Add(rightCol);

            _errorBanner = DialogParts.Banner(out _errorText);
            _errorBanner.Margin = new Thickness(0, 12, 0, 0);
            _feedback = Ui.Text("", 12, Theme.Accent);
            _feedback.VerticalAlignment = VerticalAlignment.Center;

            Button copy = Ui.Button("复制密码", "ghost", delegate { CopyPassword(); });
            Button regenerate = Ui.Button("重新生成", "secondary", delegate { Regenerate(); });
            Button use = Ui.Button("使用此密码", "primary", delegate
            {
                if (string.IsNullOrEmpty(_passwordBox.Text))
                {
                    DialogParts.SetBanner(_errorBanner, _errorText, "还没有可用的密码，请先修正设置。");
                    return;
                }
                ResultPassword = _passwordBox.Text;
                DialogResult = true;
            });
            Button cancel = Ui.Button("取消", "ghost", delegate { Close(); });
            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.Children.Add(copy);
            _feedback.Margin = new Thickness(10, 0, 0, 0);
            left.Children.Add(_feedback);
            Grid footer = DialogParts.Footer(left, regenerate, cancel, use);
            footer.Margin = new Thickness(0, 18, 0, 0);

            BodyHost.Children.Add(Ui.VStack(0, intro, _passwordBox, _meter, lengthRow, opts, _errorBanner, footer));

            _lengthBox.TextChanged += delegate { if (!_initializing) Regenerate(); };
            _lower.Checked += OptionChanged;
            _lower.Unchecked += OptionChanged;
            _upper.Checked += OptionChanged;
            _upper.Unchecked += OptionChanged;
            _digits.Checked += OptionChanged;
            _digits.Unchecked += OptionChanged;
            _symbols.Checked += OptionChanged;
            _symbols.Unchecked += OptionChanged;
            _excludeAmbiguous.Checked += OptionChanged;
            _excludeAmbiguous.Unchecked += OptionChanged;
            _initializing = false;
            Regenerate();
        }

        private CheckBox GeneratorCheck(string label, bool isChecked, string tag)
        {
            CheckBox box = new CheckBox();
            box.Style = Theme.CheckBoxStyle;
            box.Content = label;
            box.IsChecked = isChecked;
            box.Tag = tag;
            return box;
        }

        private void OptionChanged(object sender, RoutedEventArgs e)
        {
            if (!_initializing) Regenerate();
        }

        private void ChangeLength(int delta)
        {
            int current;
            if (!int.TryParse((_lengthBox.Text ?? "").Trim(), out current)) current = 20;
            int next = current + delta;
            if (next < 8) next = 8;
            if (next > 64) next = 64;
            string text = next.ToString();
            if (_lengthBox.Text == text) Regenerate();
            else _lengthBox.Text = text;
        }

        private void Regenerate()
        {
            if (_initializing) return;
            _feedback.Text = "";
            int length;
            if (!int.TryParse((_lengthBox.Text ?? "").Trim(), out length) || length < 8 || length > 64)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "密码长度需为 8 到 64 的整数。");
                return;
            }
            try
            {
                string generated = PasswordTools.GeneratePassword(length, _lower.IsChecked == true,
                    _upper.IsChecked == true, _digits.IsChecked == true, _symbols.IsChecked == true,
                    _excludeAmbiguous.IsChecked == true);
                _passwordBox.Text = generated;
                _meter.Update(generated);
                DialogParts.SetBanner(_errorBanner, _errorText, "");
            }
            catch (Exception ex)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, ex.Message);
            }
        }

        private void CopyPassword()
        {
            string value = _passwordBox.Text ?? "";
            if (value.Length == 0)
            {
                DialogParts.SetBanner(_errorBanner, _errorText, "没有可复制的密码。");
                return;
            }
            try
            {
                if (_copySecret != null) _copySecret(value);
                else Clipboard.SetText(value);
                _feedback.Text = "已复制，将按设置自动清除";
            }
            catch (Exception ex)
            {
                AppLog.Error("复制生成的密码失败", ex);
                DialogParts.SetBanner(_errorBanner, _errorText, "无法访问剪贴板，请先选中密码再手动复制。");
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _passwordBox.Text = "";
            base.OnClosed(e);
        }
    }
}

