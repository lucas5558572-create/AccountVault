using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AccountVault
{
    /// <summary>新增与编辑账号的模态表单。只负责收集和校验输入，实际加密保存由 MainWindow 调用 VaultService 完成。</summary>
    public sealed class AccountDialog : VaultDialog
    {
        private readonly AccountRecord _draft;
        private readonly bool _isNew;
        private readonly Action<string> _copySecret;

        private readonly TextBox _platformBox;
        private readonly TextBox _usernameBox;
        private readonly PasswordBox _passwordBox;
        private readonly TextBox _passwordPlain;
        private readonly TextBlock _passwordPlaceholder;
        private readonly Button _revealButton;
        private readonly TextBlock _passwordHint;
        private readonly StrengthMeter _strength;
        private readonly TextBox _emailBox;
        private readonly TextBox _phoneBox;
        private readonly TextBox _websiteBox;
        private readonly TextBox _categoryBox;
        private readonly TextBox _tagsBox;
        private readonly TextBox _statusBox;
        private readonly TextBox _balanceBox;
        private readonly TextBox _registeredBox;
        private readonly TextBox _expiryBox;
        private readonly TextBox _reminderBox;
        private readonly TextBox _notesBox;
        private readonly CheckBox _favoriteBox;
        private readonly Border _errorBanner;
        private readonly TextBlock _errorText;
        private readonly Button _saveButton;

        private bool _revealed;
        private bool _syncing;

        public AccountRecord ResultRecord { get; private set; }

        public AccountDialog(AccountRecord record, bool isNew, Action<string> copySecret)
            : base(isNew ? "添加账号" : "编辑账号", 920, 850)
        {
            _draft = (record ?? new AccountRecord()).Clone();
            _isNew = isNew;
            _copySecret = copySecret;

            _errorBanner = DialogParts.Banner(out _errorText);
            BodyHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BodyHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            BodyHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BodyHost.Children.Add(_errorBanner);

            StackPanel form = new StackPanel();

            // 登录凭据
            StackPanel platformField = Ui.InputField("平台名称 *", "例如：GitHub、Steam、工商银行", out _platformBox);
            StackPanel usernameField = Ui.InputField("用户名 / 账号", "登录名、手机号或邮箱", out _usernameBox);

            _passwordBox = new PasswordBox();
            _passwordBox.Style = Theme.PasswordStyle;
            _passwordBox.MinHeight = 52;
            _passwordPlain = new TextBox();
            _passwordPlain.Style = Theme.TextBoxStyle;
            _passwordPlain.MinHeight = 52;
            _passwordPlain.Visibility = Visibility.Collapsed;
            _passwordPlaceholder = Ui.Text("登录密码（可选）", 12, Theme.Muted);
            _passwordPlaceholder.Margin = new Thickness(12, 0, 10, 0);
            _passwordPlaceholder.IsHitTestVisible = false;
            _passwordPlaceholder.TextWrapping = TextWrapping.NoWrap;
            _passwordPlaceholder.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid passwordInput = new Grid();
            passwordInput.Children.Add(_passwordBox);
            passwordInput.Children.Add(_passwordPlain);
            passwordInput.Children.Add(_passwordPlaceholder);

            _revealButton = Ui.Button("显示", "secondary", 38, 12, delegate { ToggleReveal(); });
            _revealButton.MinWidth = 54;
            _revealButton.Padding = new Thickness(10, 0, 10, 0);
            Button generateButton = Ui.Button("生成", "secondary", 38, 12, delegate { OpenGenerator(); });
            generateButton.MinWidth = 54;
            generateButton.Padding = new Thickness(10, 0, 10, 0);
            Button copyButton = Ui.Button("复制", "secondary", 38, 12, delegate { CopyPassword(); });
            copyButton.MinWidth = 54;
            copyButton.Padding = new Thickness(10, 0, 10, 0);
            StackPanel passwordActions = new StackPanel();
            passwordActions.Orientation = Orientation.Horizontal;
            _revealButton.Margin = new Thickness(8, 0, 0, 0);
            generateButton.Margin = new Thickness(8, 0, 0, 0);
            copyButton.Margin = new Thickness(8, 0, 0, 0);
            passwordActions.Children.Add(_revealButton);
            passwordActions.Children.Add(generateButton);
            passwordActions.Children.Add(copyButton);
            Grid passwordRow = new Grid();
            passwordRow.ColumnDefinitions.Add(new ColumnDefinition());
            passwordRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            passwordRow.Children.Add(passwordInput);
            Grid.SetColumn(passwordActions, 1);
            passwordRow.Children.Add(passwordActions);

            _strength = new StrengthMeter();
            _passwordHint = Ui.Text("", 11, Theme.Accent);
            _passwordHint.Visibility = Visibility.Collapsed;
            StackPanel passwordBlock = Ui.VStack(6, Ui.Text("登录密码", 12, Theme.Secondary),
                passwordRow, _strength, _passwordHint);

            Border credentials = MakeSection("登录凭据",
                Ui.Columns(platformField, usernameField), passwordBlock);
            form.Children.Add(credentials);

            // 账号资料
            StackPanel emailField = Ui.InputField("邮箱", "name@example.com", out _emailBox);
            StackPanel phoneField = Ui.InputField("绑定手机", "例如：138 0000 0000", out _phoneBox);
            StackPanel websiteField = Ui.InputField("网址", "https://…", out _websiteBox);
            StackPanel categoryField = Ui.InputField("分类", "例如：工作、金融、游戏", out _categoryBox);
            StackPanel tagsField = Ui.InputField("标签", "多个标签用逗号分隔，例如：主账号, 双重验证", out _tagsBox);
            StackPanel statusField = Ui.InputField("账号状态", "正常 / 已停用 / 待验证", out _statusBox);
            StackPanel balanceField = Ui.InputField("余额", "可选，例如：128.50", out _balanceBox);
            _favoriteBox = new CheckBox();
            _favoriteBox.Style = Theme.CheckBoxStyle;
            _favoriteBox.Content = "收藏此账号";
            StackPanel favoriteField = Ui.VStack(6, Ui.Text("快速标记", 12, Theme.Secondary), _favoriteBox);
            Border profile = MakeSection("账号资料",
                Ui.Columns(emailField, phoneField),
                Ui.Columns(websiteField, categoryField),
                Ui.Columns(tagsField, statusField),
                Ui.Columns(balanceField, favoriteField));
            profile.Margin = new Thickness(0, 12, 0, 0);
            form.Children.Add(profile);

            // 日期与提醒
            StackPanel registeredField = Ui.InputField("注册日期", "YYYY-MM-DD", out _registeredBox);
            StackPanel expiryField = Ui.InputField("到期日", "YYYY-MM-DD（可留空）", out _expiryBox);
            StackPanel reminderField = Ui.InputField("到期提醒（天）", "0 – 365，默认 30", out _reminderBox);
            TextBlock reminderNote = Ui.Text("到期前多少天开始提醒；设为 0 表示仅在到期当天或之后提醒。", 11, Theme.Muted);
            reminderNote.Margin = new Thickness(0, 0, 0, 0);
            Border dates = MakeSection("日期与提醒",
                Ui.Columns(registeredField, expiryField), reminderField, reminderNote);
            dates.Margin = new Thickness(0, 12, 0, 0);
            form.Children.Add(dates);

            StackPanel notesField = Ui.MultilineField("备注", "安全提示、密保问题存放位置等（不要在这里保存明文恢复密钥）", out _notesBox, 88);
            Border notes = MakeSection("备注", notesField);
            notes.Margin = new Thickness(0, 12, 0, 0);
            form.Children.Add(notes);

            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.Content = form;
            scroll.Margin = new Thickness(0, 0, 4, 0);
            scroll.Padding = new Thickness(0, 0, 8, 0);
            Grid.SetRow(scroll, 1);
            BodyHost.Children.Add(scroll);

            Button cancel = Ui.Button("取消", "ghost", delegate { Close(); });
            _saveButton = Ui.Button(isNew ? "添加账号" : "保存修改", "primary", delegate { SaveClicked(); });
            _saveButton.Tag = "saveAccount";
            Grid footer = DialogParts.ButtonRow(cancel, _saveButton);
            footer.Margin = new Thickness(0, 14, 0, 0);
            Grid.SetRow(footer, 2);
            BodyHost.Children.Add(footer);

            LoadFields();

            _passwordBox.PasswordChanged += delegate
            {
                if (_syncing) return;
                _syncing = true;
                _passwordPlain.Text = _passwordBox.Password ?? "";
                _syncing = false;
                UpdatePasswordState();
            };
            _passwordPlain.TextChanged += delegate
            {
                if (_syncing) return;
                _syncing = true;
                _passwordBox.Password = _passwordPlain.Text ?? "";
                _syncing = false;
                UpdatePasswordState();
            };
            Loaded += delegate
            {
                try { _platformBox.Focus(); } catch { }
            };
        }

        private static Border MakeSection(string title, params UIElement[] children)
        {
            StackPanel content = new StackPanel();
            content.Children.Add(Ui.Text(title, 13, Theme.Accent, true));
            for (int i = 0; i < children.Length; i++)
            {
                FrameworkElement element = children[i] as FrameworkElement;
                if (element != null)
                {
                    Thickness old = element.Margin;
                    element.Margin = new Thickness(old.Left, 12, old.Right, old.Bottom);
                }
                content.Children.Add(children[i]);
            }
            return Ui.Card(content, 16, "alt");
        }

        private void LoadFields()
        {
            Ui.SetText(_platformBox, _draft.Platform);
            Ui.SetText(_usernameBox, _draft.Username);
            _syncing = true;
            _passwordBox.Password = _draft.Password ?? "";
            _passwordPlain.Text = _draft.Password ?? "";
            _syncing = false;
            Ui.SetText(_emailBox, _draft.Email);
            Ui.SetText(_phoneBox, _draft.Phone);
            Ui.SetText(_websiteBox, _draft.Website);
            Ui.SetText(_categoryBox, _draft.Category);
            Ui.SetText(_tagsBox, _draft.Tags);
            Ui.SetText(_statusBox, string.IsNullOrEmpty(_draft.Status) ? "正常" : _draft.Status);
            Ui.SetText(_balanceBox, _draft.Balance);
            Ui.SetText(_registeredBox, _draft.RegisteredDate);
            Ui.SetText(_expiryBox, _draft.ExpiryDate);
            Ui.SetText(_reminderBox, _draft.ExpiryReminderDays.ToString());
            Ui.SetText(_notesBox, _draft.Notes);
            _favoriteBox.IsChecked = _draft.Favorite;
            UpdatePasswordState();
        }

        private string CurrentPassword()
        {
            return (_revealed ? (_passwordPlain.Text ?? "") : (_passwordBox.Password ?? ""));
        }

        private void UpdatePasswordState()
        {
            string password = CurrentPassword();
            _passwordPlaceholder.Visibility = password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _strength.Update(password);
        }

        private void ToggleReveal()
        {
            if (!_revealed)
            {
                _syncing = true;
                _passwordPlain.Text = _passwordBox.Password ?? "";
                _syncing = false;
                _passwordPlain.Visibility = Visibility.Visible;
                _passwordBox.Visibility = Visibility.Collapsed;
                _revealed = true;
                _revealButton.Content = "隐藏";
            }
            else
            {
                _syncing = true;
                _passwordBox.Password = _passwordPlain.Text ?? "";
                _syncing = false;
                _passwordPlain.Visibility = Visibility.Collapsed;
                _passwordBox.Visibility = Visibility.Visible;
                _revealed = false;
                _revealButton.Content = "显示";
            }
            UpdatePasswordState();
        }

        private void SetPassword(string password)
        {
            _syncing = true;
            _passwordPlain.Text = password ?? "";
            _passwordBox.Password = password ?? "";
            _syncing = false;
            UpdatePasswordState();
        }

        private void SetPasswordHint(string text, bool error)
        {
            _passwordHint.Text = text ?? "";
            _passwordHint.Foreground = error ? Theme.Danger : Theme.Accent;
            _passwordHint.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void OpenGenerator()
        {
            PasswordGeneratorDialog dialog = new PasswordGeneratorDialog(_copySecret);
            dialog.Owner = this;
            if (dialog.ShowDialog() == true)
            {
                SetPassword(dialog.ResultPassword);
                SetPasswordHint("已生成新密码，点击“显示”可查看。", false);
                DialogParts.SetBanner(_errorBanner, _errorText, "");
            }
        }

        private void CopyPassword()
        {
            string value = CurrentPassword();
            if (value.Length == 0)
            {
                SetPasswordHint("尚未填写密码，无法复制。", true);
                return;
            }
            try
            {
                if (_copySecret != null) _copySecret(value);
                else Clipboard.SetText(value);
                SetPasswordHint("密码已复制，将按设置自动清除剪贴板。", false);
            }
            catch (Exception ex)
            {
                AppLog.Error("复制账号密码失败", ex);
                SetPasswordHint("无法访问剪贴板，请点击“显示”后手动复制。", true);
            }
        }

        private static string TrimText(TextBox box)
        {
            return box == null || box.Text == null ? "" : box.Text.Trim();
        }

        private void ShowFieldError(string message, Control focus)
        {
            DialogParts.SetBanner(_errorBanner, _errorText, message);
            if (focus != null)
            {
                try
                {
                    focus.Focus();
                    _errorBanner.BringIntoView();
                }
                catch { }
            }
        }

        private void SaveClicked()
        {
            string platform = TrimText(_platformBox);
            if (platform.Length == 0)
            {
                ShowFieldError("请填写平台名称，例如 GitHub、Steam 或银行名称。", _platformBox);
                return;
            }
            if (platform.Length > 120)
            {
                ShowFieldError("平台名称不能超过 120 个字符。", _platformBox);
                return;
            }
            string registered = TrimText(_registeredBox);
            DateTime parsedDate;
            if (registered.Length > 0 && !IsoTime.TryParseDateOnly(registered, out parsedDate))
            {
                ShowFieldError("注册日期格式应为 YYYY-MM-DD，例如 2024-06-01。", _registeredBox);
                return;
            }
            string expiry = TrimText(_expiryBox);
            if (expiry.Length > 0 && !IsoTime.TryParseDateOnly(expiry, out parsedDate))
            {
                ShowFieldError("到期日格式应为 YYYY-MM-DD，例如 2027-01-01。", _expiryBox);
                return;
            }
            int reminder;
            if (!int.TryParse(TrimText(_reminderBox), out reminder) || reminder < 0 || reminder > 365)
            {
                ShowFieldError("到期提醒天数需为 0 到 365 之间的整数。", _reminderBox);
                return;
            }

            AccountRecord record = _draft.Clone();
            record.Platform = platform;
            record.Username = TrimText(_usernameBox);
            record.Password = CurrentPassword();
            record.Email = TrimText(_emailBox);
            record.Phone = TrimText(_phoneBox);
            record.Website = TrimText(_websiteBox);
            record.Category = TrimText(_categoryBox);
            record.Tags = TrimText(_tagsBox);
            record.Status = TrimText(_statusBox);
            record.Balance = TrimText(_balanceBox);
            record.RegisteredDate = registered;
            record.ExpiryDate = expiry;
            record.ExpiryReminderDays = reminder;
            record.Notes = TrimText(_notesBox);
            record.Favorite = _favoriteBox.IsChecked == true;
            DialogParts.SetBanner(_errorBanner, _errorText, "");
            ResultRecord = record;
            DialogResult = true;
        }

        protected override void OnClosed(EventArgs e)
        {
            _passwordBox.Password = "";
            _passwordPlain.Text = "";
            base.OnClosed(e);
        }
    }
}

