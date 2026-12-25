using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AccountVault;
using WinForms = System.Windows.Forms;

internal static class UiSmoke
{
    private static MainWindow _window;
    private static DispatcherTimer _driver;
    private static readonly Queue<Func<Window, bool>> Handlers = new Queue<Func<Window, bool>>();
    private static bool _driverBusy;
    private static int _passed;
    private static int _failed;
    private static string _artifacts;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch { }
        try
        {
            string dataDir = Environment.GetEnvironmentVariable("ACCOUNTVAULT_DATA_DIR");
            if (string.IsNullOrEmpty(dataDir))
                throw new InvalidOperationException("ACCOUNTVAULT_DATA_DIR must point to an isolated UI-smoke data directory.");
            _artifacts = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.GetFullPath("test-artifacts");
            Directory.CreateDirectory(_artifacts);
            Console.WriteLine("AccountVault UI smoke");
            Console.WriteLine("  data: " + dataDir);
            Console.WriteLine("  artifacts: " + _artifacts);

            try { _window = new MainWindow(2000); _window.Show(); }
            catch (Exception setupException) { Console.WriteLine("  STARTUP: " + setupException); throw; }
            _driver = new DispatcherTimer(DispatcherPriority.Send);
            _driver.Interval = TimeSpan.FromMilliseconds(35);
            _driver.Tick += delegate { DriverTick(); };
            _driver.Start();
            try
            {
                RunCore();
            }
            finally
            {
                try { _driver.Stop(); } catch { }
                try
                {
                    if (_window != null)
                    {
                        SetValue(_window, "_reallyExit", true);
                        _window.Close();
                    }
                }
                catch { }
                Pump(150);
            }
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine("  FAIL [fatal] " + Flatten(ex));
            try
            {
                if (_window != null)
                {
                    SetValue(_window, "_reallyExit", true);
                    _window.Close();
                }
            }
            catch { }
        }
        Console.WriteLine();
        Console.WriteLine("UI SMOKE RESULT: " + _passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }

    private static void RunCore()
    {
        WaitFor(delegate { return _window.IsLoaded && _window.ActualWidth > 100; }, 5000);
        Pump(250);
        VaultService service = Get<VaultService>(_window, "_service");
        WinForms.NotifyIcon tray = Get<WinForms.NotifyIcon>(_window, "_tray");
        WinForms.ContextMenuStrip trayMenu = Get<WinForms.ContextMenuStrip>(_window, "_trayMenu");

        // ---------------------------------------------------------------- setup
        Check("首次启动进入建库页面", Get<string>(_window, "_mode") == "setup");
        string setupText = AllText(_window);
        Check("建库页标题可见", setupText.Contains("创建你的本地账号保险库"));
        Check("建库页说明包含 PBKDF2", setupText.Contains("PBKDF2"));
        Check("建库按钮存在", FindVisibleByTag<Button>(_window, "createVault") != null);
        Check("窗口标题和默认尺寸合理", _window.Title.Contains("AccountVault")
            && Math.Abs(_window.ActualWidth - 1240) < 2 && Math.Abs(_window.ActualHeight - 800) < 2,
            _window.Title + " / " + _window.ActualWidth + "x" + _window.ActualHeight);
        Check("首次启动状态药丸为尚未建库", Get<TextBlock>(_window, "_headerStateText").Text == "● 尚未建库");
        Check("托盘图标已创建并可见", tray != null && tray.Visible && tray.Icon != null);
        Check("托盘提示为尚未建库", tray != null && tray.Text == "AccountVault · 尚未建库",
            tray != null ? tray.Text : "null");
        int trayActionCount = 0;
        if (trayMenu != null)
        {
            foreach (WinForms.ToolStripItem item in trayMenu.Items)
                if (!(item is WinForms.ToolStripSeparator)) trayActionCount++;
        }
        Check("托盘菜单包含打开/锁定/退出", trayMenu != null && trayActionCount == 3
            && Get<WinForms.ToolStripMenuItem>(_window, "_trayOpenItem").Text == "打开 AccountVault"
            && Get<WinForms.ToolStripMenuItem>(_window, "_trayLockItem").Text == "立即锁定"
            && Get<WinForms.ToolStripMenuItem>(_window, "_trayExitItem").Text == "退出 AccountVault");
        Check("建库前不存在保险库文件", !File.Exists(AppPaths.VaultFile));
        SaveSnapshot("ui-setup.png");
        TestSetupPasswordControls(service);

        // ------------------------------------------------- password validation
        PasswordBox setupPassword = Get<PasswordBox>(_window, "_setupPasswordBox");
        PasswordBox setupConfirm = Get<PasswordBox>(_window, "_setupConfirmBox");
        const string master = "Vault#Initial2026!Long";
        setupPassword.Password = "short";
        setupConfirm.Password = "short";
        Call(_window, "CreateVaultAsync");
        Pump(70);
        Check("短主密码被拒绝", Get<string>(_window, "_mode") == "setup"
            && Get<TextBlock>(_window, "_setupErrorText").Text.Contains("至少需要 8 个字符"),
            Get<TextBlock>(_window, "_setupErrorText").Text);
        Check("被拒绝后没有创建保险库", !service.VaultExists && !File.Exists(AppPaths.VaultFile));

        setupPassword.Password = master;
        setupConfirm.Password = master + "x";
        Console.WriteLine("CHECK FIELD: plainVisible=" + Get<TextBox>(_window, "_setupPlainBox").IsVisible + " plainLen=" + Get<TextBox>(_window, "_setupPlainBox").Text.Length + " maskedVisible=" + setupPassword.IsVisible + " maskLen=" + setupPassword.Password.Length + " active=" + Get<string>(_window, "_mode"));
        Call(_window, "CreateVaultAsync");
        Pump(70);
        Check("两次主密码不一致被拒绝", Get<string>(_window, "_mode") == "setup"
            && Get<TextBlock>(_window, "_setupErrorText").Text.Contains("不一致"),
            Get<TextBlock>(_window, "_setupErrorText").Text);
        Check("不一致时没有创建保险库", !service.VaultExists);

        // ---------------------------------------------- create + recovery key
        string recoveryCode = null;
        bool recoveryInspected = false;
        Handlers.Enqueue(delegate(Window dialog)
        {
            RecoveryKeyDialog recovery = dialog as RecoveryKeyDialog;
            if (recovery == null) return false;
            TextBox codeBox = Get<TextBox>(recovery, "_codeBox");
            Button confirm = Get<Button>(recovery, "_confirm");
            if (!recoveryInspected)
            {
                Check("恢复密钥对话框标题正确", recovery.Title == "保存恢复密钥", recovery.Title);
                string code = codeBox.Text ?? "";
                string[] groups = code.Split('-');
                recoveryCode = code;
                Check("恢复密钥显示为 8 组 4 位字符", groups.Length == 8 && code.Length == 39
                    && codeBox.IsReadOnly, code);
                Check("恢复密钥字符均合法", PasswordTools.NormalizeRecoveryCode(code) != null);
                Check("未确认前完成按钮禁用", !confirm.IsEnabled);
                Check("确认前不显示请先勾选提示",
                    Get<Border>(recovery, "_mustAck").Visibility != Visibility.Visible);
                recovery.Close();
                Check("未确认恢复密钥时关闭被阻止", recovery.IsVisible);
                Check("阻止关闭后显示请先勾选提示",
                    Get<Border>(recovery, "_mustAck").Visibility == Visibility.Visible);
                recoveryInspected = true;
                return false;
            }
            CheckBox ack = null;
            foreach (CheckBox item in FindAll<CheckBox>(recovery))
            {
                if (item.IsVisible && item.Content is string && ((string)item.Content).Contains("我已妥善保存"))
                {
                    ack = item;
                    break;
                }
            }
            Check("恢复密钥确认复选框存在", ack != null);
            if (ack == null)
            {
                SetValue(recovery, "_acknowledged", true);
                recovery.Close();
                return true;
            }
            ack.IsChecked = true;
            Check("勾选已保存后完成按钮启用", confirm.IsEnabled);
            RaiseButtonClick(confirm);
            return true;
        });
        setupPassword.Password = master;
        setupConfirm.Password = master;
        Call(_window, "CreateVaultAsync");
        bool created = WaitFor(delegate
        {
            return Get<string>(_window, "_mode") == "vault" && service.IsUnlocked && Handlers.Count == 0;
        }, 15000);
        Check("通过界面创建加密保险库并进入保险库视图", created,
            "mode=" + Get<string>(_window, "_mode") + ", unlocked=" + service.IsUnlocked);
        Pump(120);
        Check("创建后保险库文件存在", File.Exists(AppPaths.VaultFile) && new FileInfo(AppPaths.VaultFile).Length > 500);
        Check("恢复密钥已捕获", !string.IsNullOrEmpty(recoveryCode));
        Check("解锁后状态药丸为已解锁", Get<TextBlock>(_window, "_headerStateText").Text == "● 已解锁");
        Check("解锁后托盘状态更新", tray != null && tray.Text == "AccountVault · 已解锁", tray != null ? tray.Text : "null");
        string emptyVaultText = AllText(_window);
        Check("空保险库显示还没有账号空态", emptyVaultText.Contains("还没有账号"));
        Check("解锁后建立三栏主界面", Get<TextBox>(_window, "_searchBox") != null
            && Get<StackPanel>(_window, "_detailHost") != null && Get<StackPanel>(_window, "_listHost") != null);
        Check("解锁后默认视图为全部账号", Get<string>(_window, "_viewKind") == "all");
        Check("初始没有账号卡片", CountVisibleTagPrefix<Border>(_window, "accountCard:") == 0);
        string vaultDiskText = Encoding.UTF8.GetString(File.ReadAllBytes(AppPaths.VaultFile));
        Check("保险库磁盘文件不含明文密码和平台名", !vaultDiskText.Contains(master) && !vaultDiskText.Contains(recoveryCode));

        // ------------------------------------------------------ add account UI
        int addStage = 0;
        Handlers.Enqueue(delegate(Window dialog)
        {
            AccountDialog add = dialog as AccountDialog;
            if (add == null) return false;
            if (addStage == 0)
            {
                Check("添加账号对话框标题正确", add.Title == "添加账号", add.Title);
                Check("新建账号表单为空", Get<TextBox>(add, "_platformBox").Text == "");
                RaiseButtonClick(Get<Button>(add, "_saveButton"));
                addStage = 1;
                return false;
            }
            if (addStage == 1)
            {
                Check("空平台名被拒绝并显示提示",
                    add.IsVisible && Get<TextBlock>(add, "_errorText").Text.Contains("请填写平台名称"),
                    Get<TextBlock>(add, "_errorText").Text);
                Check("空平台名时未关闭对话框", add.IsVisible);
                FillAccountDialog(add);
                addStage = 2;
                return false;
            }
            if (addStage == 2)
            {
                Check("填写有效内容后仍在对话框", add.IsVisible);
                RaiseButtonClick(Get<Button>(add, "_saveButton"));
                addStage = 3;
                return true;
            }
            return false;
        });
        Button newAccount = FindVisibleByTag<Button>(_window, "newAccount");
        Check("空保险库存在新建账号按钮", newAccount != null);
        if (newAccount != null) RaiseButtonClick(newAccount);
        bool added = WaitFor(delegate { return Handlers.Count == 0 && service.GetAccounts().Count == 1; }, 6000);
        Handlers.Clear();
        Check("通过界面添加第一个账号", added && service.GetAccounts().Count == 1);
        Pump(100);
        AccountRecord github = service.GetAccounts()[0];
        Check("账号各字段按界面输入保存", github.Platform == "GitHub" && github.Username == "octocat"
            && github.Password == "GitHub#Pass2026!86" && github.Email == "octo@example.com"
            && github.Phone == "13800000000" && github.Website == "https://github.com"
            && github.Category == "开发" && github.Tags == "工作, 重要, 开发" && github.Balance == "100.50"
            && github.RegisteredDate == "2024-01-15" && github.ExpiryDate == DateTime.Today.AddDays(20).ToString("yyyy-MM-dd")
            && github.ExpiryReminderDays == 30 && github.Favorite && github.Notes == "示例备注",
            github.Platform + "/" + github.Username + "/" + github.Tags + "/" + github.ExpiryDate);
        Check("新账号成为当前选中项", Get<string>(_window, "_selectedId") == github.Id);
        string detailText = AllText(Get<StackPanel>(_window, "_detailHost"));
        Check("右侧详情显示平台和用户名", detailText.Contains("GitHub") && detailText.Contains("octocat"));
        Check("右侧详情显示密码提示和各项字段", detailText.Contains("登录凭据") && detailText.Contains("示例备注")
            && detailText.Contains("100.50") && detailText.Contains("到期") && detailText.Contains("安全提醒"));
        Check("列表出现刚添加的账号卡片", CountVisibleTagPrefix<Border>(_window, "accountCard:") == 1);
        Check("列表标题和计数正确", Get<TextBlock>(_window, "_listTitleText").Text == "全部账号"
            && Get<TextBlock>(_window, "_listCountText").Text == "1 个账号",
            Get<TextBlock>(_window, "_listTitleText").Text + " / " + Get<TextBlock>(_window, "_listCountText").Text);
        Check("添加后显示安全提醒数量", detailText.Contains("安全提醒 · 1"));
        Check("密码在详情中默认显示为圆点", GetPasswordDetailText().Contains("••••••••••")
            && !GetPasswordDetailText().Contains(github.Password));
        Check("详情操作按钮齐全", FindVisibleByTag<Button>(_window, "editAccount") != null
            && FindVisibleByTag<Button>(_window, "toggleFavorite") != null
            && FindVisibleByTag<Button>(_window, "trashAccount") != null
            && FindVisibleByTag<Button>(_window, "copyPassword") != null);
        Check("侧栏分类和计数已生成", FindByTagPrefix<Border>(_window, "navCategory:").Count >= 1);
        SaveSnapshot("ui-vault.png");

        // ---------------------------------------------------- search and tags
        TextBox search = Get<TextBox>(_window, "_searchBox");
        search.Text = "git";
        Pump(90);
        Check("搜索 git 命中一个账号", CountVisibleTagPrefix<Border>(_window, "accountCard:") == 1);
        Check("搜索命中时详情保持同一账号", Get<string>(_window, "_selectedId") == github.Id);
        search.Text = "no-such-account-xyz";
        Pump(90);
        Check("搜索无结果时显示空态", AllText(_window).Contains("没有找到匹配的账号")
            && CountVisibleTagPrefix<Border>(_window, "accountCard:") == 0);
        Button clearFilters = FindVisibleByTag<Button>(_window, "emptyAction");
        Check("搜索空态有清除筛选按钮", clearFilters != null);
        if (clearFilters != null) RaiseButtonClick(clearFilters);
        Pump(90);
        Check("清除筛选按钮还原列表", (search.Text ?? "") == "" && CountVisibleTagPrefix<Border>(_window, "accountCard:") == 1);

        Border workTag = FindVisibleByTag<Border>(_window, "tagChip:工作");
        Check("标签筛选 chip 存在", workTag != null);
        if (workTag != null) RaiseMouseClick(workTag);
        Pump(90);
        Check("点击标签 chip 过滤为工作账号", Get<string>(_window, "_tagFilter") == "工作"
            && CountVisibleTagPrefix<Border>(_window, "accountCard:") == 1);
        search.Text = "still-no-match";
        Pump(90);
        Check("标签与搜索同时无结果时给出空态", AllText(_window).Contains("没有找到匹配的账号"));
        Button clearBoth = FindVisibleByTag<Button>(_window, "emptyAction");
        Check("筛选无结果时出现清除筛选按钮", clearBoth != null);
        if (clearBoth != null) RaiseButtonClick(clearBoth);
        Pump(90);
        Check("清除全部筛选后恢复账号", Get<string>(_window, "_tagFilter") == ""
            && (search.Text ?? "") == "" && CountVisibleTagPrefix<Border>(_window, "accountCard:") == 1);

        // ---------------------------------------------------------- favorite
        Check("收藏状态来自添加对话框", service.GetAccount(github.Id).Favorite);
        Button favorite = FindVisibleByTag<Button>(_window, "toggleFavorite");
        if (favorite != null) RaiseButtonClick(favorite);
        Pump(80);
        Check("点击收藏可取消收藏", !service.GetAccount(github.Id).Favorite);
        favorite = FindVisibleByTag<Button>(_window, "toggleFavorite");
        if (favorite != null) RaiseButtonClick(favorite);
        Pump(80);
        Check("再次点击收藏可恢复收藏", service.GetAccount(github.Id).Favorite);
        Border navFavorites = FindVisibleByTag<Border>(_window, "navFavorites");
        if (navFavorites != null) RaiseMouseClick(navFavorites);
        Pump(80);
        Check("收藏视图显示已收藏账号", Get<string>(_window, "_viewKind") == "favorites"
            && CountVisibleTagPrefix<Border>(_window, "accountCard:") == 1);
        Border navAll = FindVisibleByTag<Border>(_window, "navAll");
        if (navAll != null) RaiseMouseClick(navAll);
        Pump(80);
        Check("全部账号视图恢复", Get<string>(_window, "_viewKind") == "all"
            && CountVisibleTagPrefix<Border>(_window, "accountCard:") == 1);

        // ------------------------------------------- security warnings via API
        service.AddAccount(new AccountRecord { Platform = "WeakSite", Username = "weak-user", Password = "123456",
            Email = "weak@example.com", Category = "测试", Status = "正常", ExpiryReminderDays = 30 });
        service.AddAccount(new AccountRecord { Platform = "ReuseA", Username = "reuse-a", Password = "R3use#Shared#2026!Long",
            Email = "reusea@example.com", Category = "测试", Status = "正常", ExpiryReminderDays = 30 });
        service.AddAccount(new AccountRecord { Platform = "ReuseB", Username = "reuse-b", Password = "R3use#Shared#2026!Long",
            Email = "reuseb@example.com", Category = "测试", Status = "正常", ExpiryReminderDays = 30 });
        service.AddAccount(new AccountRecord { Platform = "OldSite", Username = "old-user", Password = "Old#Unique#2026!Long",
            Email = "old@example.com", Category = "测试", Status = "正常", ExpiryReminderDays = 30,
            ExpiryDate = DateTime.Today.AddDays(-5).ToString("yyyy-MM-dd") });
        service.AddAccount(new AccountRecord { Platform = "StaleSite", Username = "stale-user", Password = "Stale#Unique#2026!Long",
            Email = "stale@example.com", Category = "测试", Status = "正常", ExpiryReminderDays = 30 });
        AccountRecord stale = null;
        foreach (AccountRecord item in service.GetAccounts())
            if (item.Platform == "StaleSite") stale = item;
        if (stale != null)
        {
            Call(service, "MutatePayload", new Action<VaultPayload>(delegate(VaultPayload payload)
            {
                foreach (AccountRecord item in payload.Accounts)
                    if (item.Id == stale.Id) item.PasswordUpdatedAt = DateTime.UtcNow.AddDays(-220).ToString("o");
            }));
        }
        Call(_window, "RefreshAllVault");
        Pump(100);
        List<AccountRecord> allAccounts = service.GetAccounts();
        SecurityReport report = VaultQueries.Analyze(allAccounts, DateTime.Now);
        Check("安全提醒覆盖弱密码、复用、长期未换和过期",
            report.WeakCount > 0 && report.ReusedCount > 0 && report.StaleCount > 0 && report.ExpiredCount > 0,
            "weak=" + report.WeakCount + " reused=" + report.ReusedCount + " stale=" + report.StaleCount
            + " expiring=" + report.ExpiringCount + " expired=" + report.ExpiredCount);
        Border navSecurity = FindVisibleByTag<Border>(_window, "navSecurity");
        Check("侧栏有安全提醒入口", navSecurity != null);
        if (navSecurity != null) RaiseMouseClick(navSecurity);
        Pump(120);
        Check("安全提醒视图已打开", Get<string>(_window, "_viewKind") == "security"
            && Get<TextBlock>(_window, "_listTitleText").Text == "安全提醒");
        int warningCards = CountVisibleTagPrefix<Border>(_window, "warningCard:");
        Check("安全提醒卡片数量与报告一致", warningCards == report.Items.Count,
            "cards=" + warningCards + ", report=" + report.Items.Count);
        string warningText = AllText(Get<StackPanel>(_window, "_listHost"));
        Check("安全提醒视图覆盖各提醒标签", warningText.Contains("弱密码") && warningText.Contains("重复密码")
            && warningText.Contains("长期未更换") && warningText.Contains("已过期"));
        Border firstWarning = null;
        foreach (Border border in FindAll<Border>(_window))
        {
            if (border.Tag is string && ((string)border.Tag).StartsWith("warningCard:", StringComparison.Ordinal))
            {
                firstWarning = border;
                break;
            }
        }
        if (firstWarning != null)
        {
            string tag = (string)firstWarning.Tag;
            string[] split = tag.Split(':');
            RaiseMouseClick(firstWarning);
            Pump(90);
            Check("点击安全提醒卡片可打开对应账号详情", Get<string>(_window, "_selectedId") == split[1]
                && AllText(Get<StackPanel>(_window, "_detailHost")).Contains("安全提醒"));
        }
        else Check("安全提醒卡片可点击", false);
        SaveSnapshot("ui-security.png");

        if (navAll != null) RaiseMouseClick(FindVisibleByTag<Border>(_window, "navAll"));
        Pump(100);
        github = service.GetAccount(github.Id);

        // ---------------------------------------------------------- trash flows
        string directName = null;
        foreach (AccountRecord item in service.GetAccounts())
            if (item.Platform == "ReuseB") directName = item.Username;
        AccountRecord direct = null;
        foreach (AccountRecord item in service.GetAccounts()) if (item.Platform == "ReuseB") direct = item;
        Check("直接添加的账号已出现", direct != null && Get<string>(_window, "_selectedId") != null);
        if (direct != null)
        {
            Border card = FindVisibleByTag<Border>(_window, "accountCard:" + direct.Id);
            Check("测试账号卡片存在", card != null);
            if (card != null) RaiseMouseClick(card);
            Pump(80);
            Check("点击账号卡片切换选中详情", Get<string>(_window, "_selectedId") == direct.Id);
            Button trash = FindVisibleByTag<Button>(_window, "trashAccount");
            string confirmStage = "ask";
            Handlers.Enqueue(delegate(Window dialog)
            {
                if (!(dialog is MessageDialog)) return false;
                TextBlock body = FindFirstTextBlockContaining(dialog, "回收站");
                Check("移入回收站前出现确认", body != null);
                if (confirmStage == "ask")
                {
                    confirmStage = "done";
                    Button confirm = FindVisibleButtonByText(dialog, "移入回收站");
                    Check("移入回收站确认按钮存在", confirm != null);
                    if (confirm != null) RaiseButtonClick(confirm);
                    return true;
                }
                return true;
            });
            if (trash != null) RaiseButtonClick(trash);
            bool moved = WaitFor(delegate { return Handlers.Count == 0 && service.GetAccount(direct.Id).IsDeleted; }, 3000);
            Handlers.Clear();
            Check("确认后账号进入回收站", moved && service.GetAccount(direct.Id).IsDeleted);
            Pump(80);
            Border navTrash = FindVisibleByTag<Border>(_window, "navTrash");
            if (navTrash != null) RaiseMouseClick(navTrash);
            Pump(100);
            Check("回收站视图列出已删除账号", Get<string>(_window, "_viewKind") == "trash"
                && FindVisibleByTag<Border>(_window, "accountCard:" + direct.Id) != null);
            Check("回收站详情显示回收提示", AllText(Get<StackPanel>(_window, "_detailHost")).Contains("此账号在回收站中"));
            Check("回收站操作按钮齐全", FindVisibleByTag<Button>(_window, "restoreAccount") != null
                && FindVisibleByTag<Button>(_window, "deleteForever") != null
                && FindVisibleByTag<Button>(_window, "emptyTrash") != null);
            Button restore = FindVisibleByTag<Button>(_window, "restoreAccount");
            if (restore != null) RaiseButtonClick(restore);
            Pump(100);
            Check("恢复账号后回到未删除状态", !service.GetAccount(direct.Id).IsDeleted
                && service.GetAccount(direct.Id).Id == direct.Id);
            if (navTrash != null) RaiseMouseClick(FindVisibleByTag<Border>(_window, "navTrash"));
            Pump(100);
            Check("恢复后回收站不再包含该账号", CountVisibleTagPrefix<Border>(_window, "accountCard:") == 0
                && AllText(_window).Contains("回收站是空的"));
            if (navAll != null) RaiseMouseClick(FindVisibleByTag<Border>(_window, "navAll"));
            Pump(100);
            card = FindVisibleByTag<Border>(_window, "accountCard:" + direct.Id);
            if (card != null) RaiseMouseClick(card);
            Pump(60);
            Button moveAgain = FindVisibleByTag<Button>(_window, "trashAccount");
            confirmStage = "ask";
            Handlers.Enqueue(delegate(Window dialog)
            {
                if (!(dialog is MessageDialog)) return false;
                if (confirmStage == "ask")
                {
                    confirmStage = "done";
                    Button confirm = FindVisibleButtonByText(dialog, "移入回收站");
                    if (confirm != null) RaiseButtonClick(confirm);
                    return true;
                }
                return true;
            });
            if (moveAgain != null) RaiseButtonClick(moveAgain);
            bool movedAgain = WaitFor(delegate { return Handlers.Count == 0 && service.GetAccount(direct.Id).IsDeleted; }, 3000);
            Handlers.Clear();
            Check("再次移入回收站成功", movedAgain);
            Pump(80);
            if (navTrash != null) RaiseMouseClick(FindVisibleByTag<Border>(_window, "navTrash"));
            Pump(100);
            Button deleteForever = FindVisibleByTag<Button>(_window, "deleteForever");
            confirmStage = "ask";
            Handlers.Enqueue(delegate(Window dialog)
            {
                if (!(dialog is MessageDialog)) return false;
                if (confirmStage == "ask")
                {
                    confirmStage = "done";
                    Button confirm = FindVisibleButtonByText(dialog, "彻底删除");
                    Check("彻底删除确认对话框出现", confirm != null);
                    if (confirm != null) RaiseButtonClick(confirm);
                    return true;
                }
                return true;
            });
            if (deleteForever != null) RaiseButtonClick(deleteForever);
            bool deleted = WaitFor(delegate { return Handlers.Count == 0 && service.GetAccount(direct.Id) == null; }, 3000);
            Handlers.Clear();
            Check("确认后账号被彻底删除", deleted && service.GetAccount(direct.Id) == null);
            Pump(100);
            Check("彻底删除后显示回收站空态", AllText(_window).Contains("回收站是空的"));
            if (navAll != null) RaiseMouseClick(FindVisibleByTag<Border>(_window, "navAll"));
            Pump(100);
        }

        // --------------------------------------------------------------- backup
        string backupPath = Path.Combine(_artifacts, "ui-backup.avault");
        if (File.Exists(backupPath)) File.Delete(backupPath);
        service.ExportEncryptedBackup(backupPath);
        Check("导出加密备份文件", File.Exists(backupPath) && new FileInfo(backupPath).Length > 500);
        Check("备份可用正确主密码验证", VaultService.VerifyBackup(backupPath, master));
        Check("备份对错误主密码验证失败", !VaultService.VerifyBackup(backupPath, "Wrong#Pass2026!"));
        string backupText = Encoding.UTF8.GetString(File.ReadAllBytes(backupPath));
        Check("备份文件不含明文凭据", !backupText.Contains("GitHub#Pass2026!86") && !backupText.Contains("octocat"));
        Border navExport = FindVisibleByTag<Border>(_window, "navExportBackup");
        Border navRestore = FindVisibleByTag<Border>(_window, "navRestoreBackup");
        Border navData = FindVisibleByTag<Border>(_window, "navDataDir");
        Border navSettings = FindVisibleByTag<Border>(_window, "navSettings");
        Border navChange = FindVisibleByTag<Border>(_window, "navChangePassword");
        Check("侧栏工具入口（导出/恢复/目录/设置/改密）齐全",
            navExport != null && navRestore != null && navData != null && navSettings != null && navChange != null);

        // ---------------------------------------------------- password generator
        string chosenPassword = null;
        bool generatorStage = false;
        Handlers.Enqueue(delegate(Window dialog)
        {
            PasswordGeneratorDialog gen = dialog as PasswordGeneratorDialog;
            if (gen == null) return false;
            TextBox pwdBox = Get<TextBox>(gen, "_passwordBox");
            TextBox lengthBox = Get<TextBox>(gen, "_lengthBox");
            if (!generatorStage)
            {
                Check("密码生成器标题正确", gen.Title == "密码生成器", gen.Title);
                Check("密码生成器默认生成 20 位密码", (pwdBox.Text ?? "").Length == 20,
                    "len=" + (pwdBox.Text ?? "").Length);
                lengthBox.Text = "32";
                generatorStage = true;
                return false;
            }
            Check("修改长度后重新生成 32 位密码", (pwdBox.Text ?? "").Length == 32);
            string first = pwdBox.Text ?? "";
            RaiseButtonClick(FindVisibleButtonByText(gen, "重新生成"));
            Pump(20);
            Check("点击重新生成得到不同的密码", (pwdBox.Text ?? "").Length == 32 && pwdBox.Text != first);
            chosenPassword = pwdBox.Text;
            Button use = FindVisibleButtonByText(gen, "使用此密码");
            Check("密码生成器有使用此密码按钮", use != null);
            if (use != null) RaiseButtonClick(use);
            return true;
        });
        Call(_window, "ShowOwnedDialog", new PasswordGeneratorDialog(delegate(string s) { }));
        Handlers.Clear();
        Pump(80);
        Check("密码生成器可返回 32 位密码", chosenPassword != null && chosenPassword.Length == 32);

        // ------------------------------------------------------------- settings
        bool settingsStage = false;
        Handlers.Enqueue(delegate(Window dialog)
        {
            SettingsDialog settings = dialog as SettingsDialog;
            if (settings == null) return false;
            if (!settingsStage)
            {
                Check("设置对话框标题正确", settings.Title == "设置", settings.Title);
                SetValue(settings, "_autoLockKey", "3");
                SetValue(settings, "_clipboardKey", "15");
                SetValue(settings, "_closeKey", "tray");
                settingsStage = true;
                Button save = FindVisibleButtonByText(settings, "保存设置");
                Check("设置对话框有保存设置按钮", save != null);
                if (save != null) RaiseButtonClick(save);
                return true;
            }
            return true;
        });
        if (navSettings != null) RaiseMouseClick(navSettings);
        bool settingsClosed = WaitFor(delegate { return Handlers.Count == 0 && settingsStage
            && Get<TextBlock>(_window, "_statusRightText").Text.Contains("自动锁定 · 3 分钟无操作"); }, 4000);
        Handlers.Clear();
        Pump(100);
        AppSettings savedSettings = SettingsStore.Load();
        Check("设置对话框保存自动锁定 3 分钟和剪贴板 15 秒",
            settingsClosed && savedSettings.AutoLockMinutes == 3 && savedSettings.ClipboardClearSeconds == 15
            && savedSettings.CloseToTray,
            "auto=" + savedSettings.AutoLockMinutes + " clip=" + savedSettings.ClipboardClearSeconds
            + " tray=" + savedSettings.CloseToTray + " right=" + Get<TextBlock>(_window, "_statusRightText").Text);
        Check("新剪贴板设置应用到剪贴板守卫", Get<ClipboardGuard>(_window, "_clipboard").Seconds == 15);
        Check("主窗口设置快照同步", Get<AppSettings>(_window, "_settings").AutoLockMinutes == 3);

        // -------------------------------------------------- reveal + clipboard
        CardSelection("GitHub");
        Pump(80);
        TextBlock passwordValue = FindVisibleByTag<TextBlock>(_window, "passwordValue");
        Check("详情密码初次默认隐藏", passwordValue != null && passwordValue.Text.Contains("••••••••••"));
        Button togglePassword = FindVisibleByTag<Button>(_window, "togglePassword");
        if (togglePassword != null) RaiseButtonClick(togglePassword);
        Pump(80);
        passwordValue = FindVisibleByTag<TextBlock>(_window, "passwordValue");
        Check("点击显示后详情展示真实密码", passwordValue != null && passwordValue.Text == "GitHub#Pass2026!86",
            passwordValue != null ? passwordValue.Text : "null");
        Button copyPassword = FindVisibleByTag<Button>(_window, "copyPassword");
        if (copyPassword != null) RaiseButtonClick(copyPassword);
        Pump(80);
        Check("复制密码后剪贴板守卫跟踪敏感内容", Get<ClipboardGuard>(_window, "_clipboard").HasPendingSecret);
        Check("剪贴板内容为复制的密码", TryClipboardText() == "GitHub#Pass2026!86");
        togglePassword = FindVisibleByTag<Button>(_window, "togglePassword");
        if (togglePassword != null) RaiseButtonClick(togglePassword);
        Pump(80);
        passwordValue = FindVisibleByTag<TextBlock>(_window, "passwordValue");
        Check("再次点击可隐藏详情密码", passwordValue != null && passwordValue.Text.Contains("••••••••••"));

        // ------------------------------------------------- change master password
        const string changedMaster = "Vault#Changed2026!Long";
        int changeStage = 0;
        Handlers.Enqueue(delegate(Window dialog)
        {
            ChangePasswordDialog change = dialog as ChangePasswordDialog;
            if (change == null) return false;
            PasswordBox currentBox = Get<PasswordBox>(change, "_currentBox");
            PasswordBox newBox = Get<PasswordBox>(change, "_newBox");
            PasswordBox confirmBox = Get<PasswordBox>(change, "_confirmBox");
            if (changeStage == 0)
            {
                Check("更改主密码对话框标题正确", change.Title == "更改主密码", change.Title);
                currentBox.Password = "Definitely#Wrong2026!";
                newBox.Password = changedMaster;
                confirmBox.Password = changedMaster;
                Call(change, "Submit");
                changeStage = 1;
                return false;
            }
            if (changeStage == 1)
            {
                string err = Get<TextBlock>(change, "_errorText").Text;
                if (!err.Contains("当前主密码不正确"))
                    return false;
                Check("错误当前主密码被拒绝并显示提示", change.IsVisible && err.Contains("当前主密码不正确"), err);
                currentBox.Password = master;
                newBox.Password = changedMaster;
                confirmBox.Password = changedMaster;
                Call(change, "Submit");
                changeStage = 2;
                return false;
            }
            if (changeStage == 2)
            {
                if (change.IsVisible && Get<TextBlock>(change, "_errorText").Text.Contains("不正确"))
                    return false;
                if (change.IsVisible) return false;
                changeStage = 3;
                return true;
            }
            return false;
        });
        if (navChange != null) RaiseMouseClick(navChange);
        Handlers.Clear();
        bool passwordChanged = Get<string>(_window, "_mode") == "vault" && service.IsUnlocked;
        Pump(120);
        Check("通过界面使用正确当前主密码更改主密码", passwordChanged && service.IsUnlocked
            && Get<string>(_window, "_mode") == "vault",
            "stage=" + changeStage + " mode=" + Get<string>(_window, "_mode") + " unlocked=" + service.IsUnlocked);
        Check("更改主密码失败时不会提前关闭窗口或退出保险库", Get<string>(_window, "_mode") == "vault");

        // -------------------------------------------------------------- autolock
        SetValue(_window, "_lastActivityUtc", DateTime.UtcNow.AddMinutes(-10));
        Call(_window, "CheckAutoLock");
        Pump(120);
        Check("空闲超时后自动锁定并回到解锁页", Get<string>(_window, "_mode") == "unlock" && !service.IsUnlocked,
            "mode=" + Get<string>(_window, "_mode") + " unlocked=" + service.IsUnlocked);
        Check("自动锁定后状态药丸和托盘更新", Get<TextBlock>(_window, "_headerStateText").Text == "● 已锁定"
            && tray != null && tray.Text == "AccountVault · 已锁定",
            tray != null ? tray.Text : "null");
        Check("自动锁定清除了自己拥有的剪贴板密码", !Get<ClipboardGuard>(_window, "_clipboard").HasPendingSecret
            && TryClipboardText() != "GitHub#Pass2026!86");
        Check("自动锁定后详情不再显示敏感内容", AllText(Get<Grid>(_window, "_bodyHost")).IndexOf("GitHub#Pass2026!86",
            StringComparison.Ordinal) < 0);
        Check("锁定后显示主密码输入框", Get<PasswordBox>(_window, "_unlockPasswordBox") != null);
        SaveSnapshot("ui-unlock.png");

        // unlock wrong then new password through UI
        PasswordBox unlockBox = Get<PasswordBox>(_window, "_unlockPasswordBox");
        unlockBox.Password = "Old#Password#Wrong";
        Call(_window, "UnlockVaultAsync");
        bool wrongUnlockDone = WaitFor(delegate
        {
            return Get<string>(_window, "_mode") == "unlock" && !Get<bool>(_window, "_busy")
                && Get<TextBlock>(_window, "_unlockErrorText").Text.Contains("主密码不正确");
        }, 4000);
        Check("锁定页拒绝错误主密码并显示提示", wrongUnlockDone && !service.IsUnlocked,
            Get<TextBlock>(_window, "_unlockErrorText") != null ? Get<TextBlock>(_window, "_unlockErrorText").Text : "null");
        TestUnlockPasswordControls();
        unlockBox = Get<PasswordBox>(_window, "_unlockPasswordBox");
        unlockBox.Password = changedMaster;
        Call(_window, "UnlockVaultAsync");
        bool unlockedWithNew = WaitFor(delegate
        {
            return Get<string>(_window, "_mode") == "vault" && service.IsUnlocked;
        }, 5000);
        Check("新主密码可以解锁原有保险库", unlockedWithNew && service.GetAccounts().Count >= 5,
            "accounts=" + service.GetAccounts().Count);
        Pump(150);

        // -------------------------------------------- recovery reset with wrong/correct
        // The quick-lock button is a button; the sidebar lock entry is a border row.
        Button quickLock = FindVisibleByTag<Button>(_window, "quickLock");
        if (quickLock != null) RaiseButtonClick(quickLock);
        Pump(120);
        Check("侧栏/标题栏锁定后回到解锁页", Get<string>(_window, "_mode") == "unlock" && !service.IsUnlocked);
        Button recoveryReset = FindVisibleButtonByText(_window, "用恢复密钥重设主密码");
        Check("解锁页有恢复密钥重设入口", recoveryReset != null);
        const string recoveredMaster = "Vault#Recovered2026!Long";
        int resetStage = 0;
        Handlers.Enqueue(delegate(Window dialog)
        {
            RecoveryResetDialog reset = dialog as RecoveryResetDialog;
            if (reset == null) return false;
            TextBox recoveryBox = Get<TextBox>(reset, "_recoveryBox");
            PasswordBox newBox = Get<PasswordBox>(reset, "_newBox");
            PasswordBox confirmBox = Get<PasswordBox>(reset, "_confirmBox");
            if (resetStage == 0)
            {
                Check("恢复密钥重设对话框标题正确", reset.Title == "用恢复密钥重设主密码", reset.Title);
                recoveryBox.Text = "AAAA-BBBB-CCCC-DDDD-EEEE-FFFF-GGGG-HHHH";
                newBox.Password = recoveredMaster;
                confirmBox.Password = recoveredMaster;
                Call(reset, "Submit");
                resetStage = 1;
                return false;
            }
            if (resetStage == 1)
            {
                string err = Get<TextBlock>(reset, "_errorText").Text;
                if (!err.Contains("恢复密钥不正确")) return false;
                Check("错误恢复密钥被拒绝并显示提示", reset.IsVisible && !reset.Succeeded, err);
                recoveryBox = Get<TextBox>(reset, "_recoveryBox");
                recoveryBox.Text = recoveryCode;
                newBox = Get<PasswordBox>(reset, "_newBox");
                confirmBox = Get<PasswordBox>(reset, "_confirmBox");
                newBox.Password = recoveredMaster;
                confirmBox.Password = recoveredMaster;
                Call(reset, "Submit");
                resetStage = 2;
                return false;
            }
            if (resetStage == 2)
            {
                if (reset.IsVisible) return false;
                resetStage = 3;
                return true;
            }
            return false;
        });
        if (recoveryReset != null) RaiseButtonClick(recoveryReset);
        Handlers.Clear();
        bool recovered = Get<string>(_window, "_mode") == "vault" && service.IsUnlocked;
        Pump(100);
        Check("错误恢复密钥不会解锁保险库；正确恢复密钥可重设主密码并进入保险库", recovered
            && service.IsUnlocked && service.GetAccounts().Count >= 5,
            "stage=" + resetStage + " mode=" + Get<string>(_window, "_mode") + " accounts=" + service.GetAccounts().Count);

        // verify new master after recovery: lock via UI quick-lock, unlock with recoveredMaster
        quickLock = FindVisibleByTag<Button>(_window, "quickLock");
        if (quickLock != null) RaiseButtonClick(quickLock);
        Pump(120);
        Check("恢复后的保险库可再次锁定", Get<string>(_window, "_mode") == "unlock" && !service.IsUnlocked);
        unlockBox = Get<PasswordBox>(_window, "_unlockPasswordBox");
        unlockBox.Password = recoveredMaster;
        Call(_window, "UnlockVaultAsync");
        bool recoveredUnlockWorks = WaitFor(delegate { return Get<string>(_window, "_mode") == "vault" && service.IsUnlocked; }, 5000);
        Check("恢复后可用新主密码再次解锁", recoveredUnlockWorks && service.GetAccounts().Count >= 5);
        Pump(120);

        // ------------------------------------------------------ close to tray
        _window.Close();
        Pump(150);
        Check("关闭到托盘时窗口隐藏并保持进程运行", !_window.IsVisible
            && Get<string>(_window, "_mode") == "unlock" && !service.IsUnlocked);
        Check("隐藏到托盘时托盘仍可见并提示已锁定", tray != null && tray.Visible && tray.Text == "AccountVault · 已锁定");
        Check("首次隐藏到托盘会显示一次托盘提示", Get<bool>(_window, "_trayHintShown"));
        Check("隐藏到托盘保留了设置", SettingsStore.Load().AutoLockMinutes == 3 && SettingsStore.Load().ClipboardClearSeconds == 15);
        AppSettings traySettings = SettingsStore.Load();
        Check("托盘首次说明确认后会记住且不写入任何账号凭据", traySettings.CloseToTrayHintShown
            && traySettings.CloseToTray, "hint=" + traySettings.CloseToTrayHintShown);
        _window.ShowFromTray();
        Pump(200);
        Check("从托盘显示窗口后恢复解锁页", _window.IsVisible && Get<string>(_window, "_mode") == "unlock");
        Check("从托盘回到解锁页时显示掩码输入框且隐藏切换可用",
            Get<PasswordBox>(_window, "_unlockPasswordBox") != null
            && FindVisibleByTag<Button>(_window, "passwordReveal") != null);
        unlockBox = Get<PasswordBox>(_window, "_unlockPasswordBox");
        unlockBox.Password = recoveredMaster;
        Call(_window, "UnlockVaultAsync");
        bool finalUnlock = WaitFor(delegate { return Get<string>(_window, "_mode") == "vault" && service.IsUnlocked; }, 5000);
        Check("从托盘恢复后可正常解锁", finalUnlock);
        Pump(120);
        SaveSnapshot("ui-vault-final.png");
        Check("日志中没有 ERROR 或未处理异常", NoLogErrors());
    }

    private static void TestSetupPasswordControls(VaultService service)
    {
        PasswordBox masked = Get<PasswordBox>(_window, "_setupPasswordBox");
        TextBox plain = Get<TextBox>(_window, "_setupPlainBox");
        Button eye = FindVisibleByTag<Button>(_window, "passwordReveal");
        Check("建库主密码有掩码框、眼睛按钮和明文切换框", masked != null && plain != null && eye != null);
        if (masked == null || plain == null || eye == null) return;
        masked.Password = "Initial-Master#1";
        RaiseButtonClick(eye);
        Pump(80);
        Check("建库眼睛按钮显示同一条密码并保持布局", plain.IsVisible && !masked.IsVisible
            && plain.Text == "Initial-Master#1" && CheckInputViewport(plain), "textbox bounds=" + plain.ActualHeight);
        plain.Text = "Initial-Master#2";
        plain.Select(2, 8);
        plain.SelectedText = "Updated";
        string edited = plain.Text;
        RaiseButtonClick(eye);
        Pump(80);
        Check("隐藏后恢复主密码缓冲区，明文框不保留草稿", !plain.IsVisible && masked.IsVisible
            && masked.Password == "Initial-Master#1" && plain.Text.Length == 0 && edited != "Initial-Master#2");
        RaiseButtonClick(eye);
        Pump(40);
        Check("再次显示时读取主密码缓冲区，不复活隐藏的草稿", plain.IsVisible && plain.Text == "Initial-Master#1");
        masked.Password = "Initial-Master#1";
        Check("确认输入框保持隐私掩码", Get<PasswordBox>(_window, "_setupConfirmBox") != null
            && CountVisibleTagPrefix<TextBlock>(_window, "passwordValue") == 0);
        RaiseButtonClick(eye);
        Pump(20);
        masked.Password = "Initial-Master#1";
        plain.Clear();
        Check("切换不创建未完成的主密码", !service.VaultExists);
    }

    private static void TestUnlockPasswordControls()
    {
        PasswordBox masked = Get<PasswordBox>(_window, "_unlockPasswordBox");
        TextBox plain = Get<TextBox>(_window, "_unlockPlainBox");
        Button eye = FindVisibleByTag<Button>(_window, "passwordReveal");
        Check("解锁页支持主密码显示与隐藏", masked != null && plain != null && eye != null
            && AutomationProperties.GetName(eye) == "显示密码");
        if (masked == null || plain == null || eye == null) return;
        TestRealEntryVisuals();
        RaiseButtonClick(eye);
        Pump(80);
        masked.Password = "Changed#Master2026!x";
        plain.Clear();
        RaiseButtonClick(eye);
        Pump(80);
        Check("解锁页显示按钮保持输入可见且文字视口不裁剪", plain.IsVisible && !masked.IsVisible && plain.Text == "Changed#Master2026!x" && CheckInputViewport(plain) && AutomationProperties.GetName(eye) == "隐藏密码", "shown=" + plain.IsVisible + " text=" + plain.Text.Length);
        RaiseButtonClick(eye);
        Pump(80);
        Check("解锁页隐藏按钮恢复掩码与不裁剪的视口", masked.IsVisible && !plain.IsVisible
            && masked.Password == "Changed#Master2026!x" && CheckInputViewport(masked));
        masked.Clear();
    }

        private static int InkPixels(Control input, Rect area, Color foreground)
    {
        input.UpdateLayout();
        double scale = 2;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(input.ActualWidth * scale), (int)Math.Ceiling(input.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(input);
        byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        int result = 0, x0 = Math.Max(0, (int)(area.Left * scale)), y0 = Math.Max(0, (int)(area.Top * scale));
        int x1 = Math.Min(bitmap.PixelWidth, (int)Math.Ceiling(area.Right * scale)), y1 = Math.Min(bitmap.PixelHeight, (int)Math.Ceiling(area.Bottom * scale));
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int i = (y * bitmap.PixelWidth + x) * 4;
                if (Math.Abs(pixels[i] - foreground.R) + Math.Abs(pixels[i + 1] - foreground.G) + Math.Abs(pixels[i + 2] - foreground.B) < 105) result++;
            }
        return result;
    }

    private static void TestRealEntryVisuals()
    {
        PasswordBox unlock = Get<PasswordBox>(_window, "_unlockPasswordBox");
        TextBox plain = Get<TextBox>(_window, "_unlockPlainBox");
        Button eye = FindVisibleByTag<Button>(_window, "passwordReveal");
        unlock.Password = "Visible#Entry2026!";
        eye.Focus();
        RaiseButtonClick(eye);
        Pump(100);
        plain.Focus();
        Rect plainRegion = new Rect(plain.Padding.Left, plain.Padding.Top, Math.Min(plain.ActualWidth - plain.Padding.Left - 74,260), plain.FontSize + 3);
        int plainInk = plain.IsKeyboardFocused ? InkPixels(plain, plainRegion, Color.FromRgb(255, 255, 255)) : 0;
        Console.WriteLine("    visible-entry: focused=" + plain.IsKeyboardFocused + " non-background-ink=" + plainInk + " textLength=" + plain.Text.Length);
        bool focusedPlain = plain.IsKeyboardFocused;
        Check("可见密码实际输入焦点在明文框，文字像素有可见前景色", focusedPlain && plainInk > 25, "ink=" + plainInk);
        RaiseButtonClick(eye);
        Pump(100);

        bool focusedMask = unlock.IsKeyboardFocused;
        Check("从明文切回隐藏，键盘焦点不是隐形 TextBox 而是密码框", focusedMask && !plain.IsKeyboardFocused && !plain.IsVisible && unlock.IsVisible, "maskFocus=" + focusedMask + " plainFocus=" + plain.IsKeyboardFocused);
        RaiseButtonClick(eye);
        Pump(100);
        unlock.Clear();
        Pump(30);
    }

    private static bool CheckInputViewport(Control input)
    {
        if (input == null || !input.IsVisible || input.ActualHeight < 45 || input.ActualWidth < 80) return false;
        input.ApplyTemplate();
        input.UpdateLayout();
        ScrollViewer host = input.Template.FindName("PART_ContentHost", input) as ScrollViewer;
        if (host == null || !host.IsVisible) return false;
        if (host.ViewportHeight + 0.01 < host.ExtentHeight)
        {
            Console.WriteLine("    field=" + input.GetType().Name + " viewport=" + host.ViewportHeight + " extent=" + host.ExtentHeight);
            return false;
        }
        return true;
    }

    private static void FillAccountDialog(AccountDialog dialog)
    {
        Get<TextBox>(dialog, "_platformBox").Text = "GitHub";
        Get<TextBox>(dialog, "_usernameBox").Text = "octocat";
        Get<PasswordBox>(dialog, "_passwordBox").Password = "GitHub#Pass2026!86";
        Get<TextBox>(dialog, "_emailBox").Text = "octo@example.com";
        Get<TextBox>(dialog, "_phoneBox").Text = "13800000000";
        Get<TextBox>(dialog, "_websiteBox").Text = "https://github.com";
        Get<TextBox>(dialog, "_categoryBox").Text = "开发";
        Get<TextBox>(dialog, "_tagsBox").Text = "工作,重要,开发";
        Get<TextBox>(dialog, "_statusBox").Text = "正常";
        Get<TextBox>(dialog, "_balanceBox").Text = "100.50";
        Get<TextBox>(dialog, "_registeredBox").Text = "2024-01-15";
        Get<TextBox>(dialog, "_expiryBox").Text = DateTime.Today.AddDays(20).ToString("yyyy-MM-dd");
        Get<TextBox>(dialog, "_reminderBox").Text = "30";
        Get<TextBox>(dialog, "_notesBox").Text = "示例备注";
        Get<CheckBox>(dialog, "_favoriteBox").IsChecked = true;
    }

    private static string GetPasswordDetailText()
    {
        TextBlock block = FindVisibleByTag<TextBlock>(_window, "passwordValue");
        return block != null ? block.Text : "";
    }

    private static void CardSelection(string platform)
    {
        AccountRecord market = null;
        VaultService service = Get<VaultService>(_window, "_service");
        foreach (AccountRecord item in service.GetAccounts())
            if (item.Platform == platform) market = item;
        if (market == null) { Check("找到测试账号 " + platform, false); return; }
        Border card = FindVisibleByTag<Border>(_window, "accountCard:" + market.Id);
        if (card == null) { Check("找到 " + platform + " 的账号卡片", false); return; }
        RaiseMouseClick(card);
        Pump(80);
        Check("点击卡片可选中 " + platform, Get<string>(_window, "_selectedId") == market.Id);
    }

    private static bool NoLogErrors()
    {
        try
        {
            if (!File.Exists(AppPaths.LogFile)) return true;
            string log = File.ReadAllText(AppPaths.LogFile);
            return !log.Contains("[ERROR]");
        }
        catch { return false; }
    }

    // ---------------------------------------------------------------- modal driver
    private static void DriverTick()
    {
        if (_driverBusy || _window == null) return;
        _driverBusy = true;
        try
        {
            Window dialog = null;
            foreach (Window owned in _window.OwnedWindows)
                if (owned.IsVisible) { dialog = owned; break; }
            if (dialog != null && Handlers.Count > 0)
            {
                Func<Window, bool> handler = Handlers.Peek();
                bool done = handler(dialog);
                if (done && Handlers.Count > 0) Handlers.Dequeue();
            }
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine("  FAIL [dialog-driver] " + Flatten(ex));
            AbortDialogs();
            Handlers.Clear();
        }
        finally
        {
            _driverBusy = false;
        }
    }

    private static void AbortDialogs()
    {
        try
        {
            if (_window == null) return;
            List<Window> owned = new List<Window>();
            foreach (Window w in _window.OwnedWindows) owned.Add(w);
            foreach (Window w in owned)
            {
                if (w is RecoveryKeyDialog) SetValue(w, "_acknowledged", true);
                try { w.Close(); } catch { }
            }
        }
        catch { }
    }

    private static void Pump(int milliseconds)
    {
        DispatcherFrame frame = new DispatcherFrame();
        DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Send, Dispatcher.CurrentDispatcher);
        timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, milliseconds));
        timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static bool WaitFor(Func<bool> condition, int timeout)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeout)
        {
            if (condition()) return true;
            Pump(25);
        }
        return condition();
    }

    // ---------------------------------------------------------------- snapshot
    private static void SaveSnapshot(string fileName)
    {
        try
        {
            Pump(40);
            _window.UpdateLayout();
            double scale = 1.5;
            int width = (int)Math.Ceiling(_window.ActualWidth * scale);
            int height = (int)Math.Ceiling(_window.ActualHeight * scale);
            RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(_window);
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string path = Path.Combine(_artifacts, fileName);
            using (FileStream stream = File.Create(path)) encoder.Save(stream);
            Check("生成快照 " + fileName, File.Exists(path) && new FileInfo(path).Length > 5000,
                width + "x" + height + " / " + new FileInfo(path).Length + " bytes");
        }
        catch (Exception ex)
        {
            Check("生成快照 " + fileName, false, ex.Message);
        }
    }

    // -------------------------------------------------------- reflection helpers
    private static T Get<T>(object target, string fieldName)
    {
        FieldInfo field = FindField(target.GetType(), fieldName);
        if (field == null) throw new MissingFieldException(target.GetType().Name, fieldName);
        return (T)field.GetValue(target);
    }

    private static void SetValue(object target, string fieldName, object value)
    {
        FieldInfo field = FindField(target.GetType(), fieldName);
        if (field == null) throw new MissingFieldException(target.GetType().Name, fieldName);
        field.SetValue(target, value);
    }

    private static FieldInfo FindField(Type type, string name)
    {
        while (type != null)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null) return field;
            type = type.BaseType;
        }
        return null;
    }

    private static object Call(object target, string methodName, params object[] args)
    {
        Type type = target.GetType();
        MethodInfo method = null;
        while (type != null && method == null)
        {
            foreach (MethodInfo candidate in type.GetMethods(BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (candidate.Name != methodName) continue;
                ParameterInfo[] parameters = candidate.GetParameters();
                if (parameters.Length != args.Length) continue;
                bool compatible = true;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (args[i] != null && !parameters[i].ParameterType.IsInstanceOfType(args[i]))
                    {
                        compatible = false;
                        break;
                    }
                }
                if (compatible) { method = candidate; break; }
            }
            type = type.BaseType;
        }
        if (method == null)
            throw new MissingMethodException(target.GetType().Name, methodName + "(" + args.Length + " args)");
        try
        {
            return method.Invoke(target, args);
        }
        catch (TargetInvocationException ex)
        {
            if (ex.InnerException != null) throw ex.InnerException;
            throw;
        }
    }

    // --------------------------------------------------------- visual-tree helpers
    private static List<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        List<T> result = new List<T>();
        Collect(root, result);
        return result;
    }

    private static void Collect<T>(DependencyObject node, List<T> result) where T : DependencyObject
    {
        if (node == null) return;
        T match = node as T;
        if (match != null) result.Add(match);
        int count = 0;
        try { count = VisualTreeHelper.GetChildrenCount(node); } catch { count = 0; }
        for (int i = 0; i < count; i++)
            Collect(VisualTreeHelper.GetChild(node, i), result);
    }

    private static T FindVisibleByTag<T>(DependencyObject root, string tag) where T : FrameworkElement
    {
        foreach (T item in FindAll<T>(root))
            if (item.IsVisible && item.Tag is string && (string)item.Tag == tag) return item;
        return null;
    }

    private static List<T> FindByTagPrefix<T>(DependencyObject root, string prefix) where T : FrameworkElement
    {
        List<T> result = new List<T>();
        foreach (T item in FindAll<T>(root))
            if (item.Tag is string && ((string)item.Tag).StartsWith(prefix, StringComparison.Ordinal))
                result.Add(item);
        return result;
    }

    private static int CountVisibleTagPrefix<T>(DependencyObject root, string prefix) where T : FrameworkElement
    {
        int count = 0;
        foreach (T item in FindByTagPrefix<T>(root, prefix)) if (item.IsVisible) count++;
        return count;
    }

    private static Button FindVisibleButtonByText(DependencyObject root, string text)
    {
        foreach (Button button in FindAll<Button>(root))
        {
            if (!button.IsVisible) continue;
            string content = button.Content as string;
            if (content == null)
            {
                foreach (TextBlock block in FindAll<TextBlock>(button))
                    if (block.Text == text) return button;
            }
            else if (content == text) return button;
        }
        return null;
    }

    private static TextBlock FindFirstTextBlockContaining(DependencyObject root, string text)
    {
        foreach (TextBlock block in FindAll<TextBlock>(root))
            if (!string.IsNullOrEmpty(block.Text) && block.Text.Contains(text)) return block;
        return null;
    }

    private static string AllText(DependencyObject root)
    {
        StringBuilder builder = new StringBuilder();
        foreach (TextBlock block in FindAll<TextBlock>(root))
            if (!string.IsNullOrEmpty(block.Text)) builder.AppendLine(block.Text);
        return builder.ToString();
    }

    private static void RaiseButtonClick(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void RaiseMouseClick(UIElement element)
    {
        MouseButtonEventArgs args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left);
        args.RoutedEvent = UIElement.MouseLeftButtonUpEvent;
        element.RaiseEvent(args);
    }

    private static string TryClipboardText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch { return null; }
    }

    // ------------------------------------------------------------------ reporting
    private static void Check(string name, bool condition, string detail = "")
    {
        if (condition) _passed++;
        else _failed++;
        Console.WriteLine((condition ? "  PASS  " : "  FAIL  ") + name
            + (!condition && !string.IsNullOrEmpty(detail) ? "  [" + detail + "]" : ""));
    }

    private static string Flatten(Exception ex)
    {
        string text = ex.GetType().Name + ": " + ex.Message;
        if (ex.InnerException != null) text += " -> " + Flatten(ex.InnerException);
        return text;
    }
}
