using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace AccountVault
{
    /// <summary>
    /// 主窗口的“保险库”视图：左侧导航、中间账号列表、右侧详情。
    /// 所有界面都由代码构建，与 MainWindow.cs 一起组成 MainWindow。
    /// </summary>
    public sealed partial class MainWindow
    {
        private WrapPanel _tagRow;
        private bool _revealPassword;
        private string _revealPasswordFor;

        // ---------------------------------------------------------------------
        // 构建三栏布局
        // ---------------------------------------------------------------------

        private void ShowVault()
        {
            if (!_service.IsUnlocked)
            {
                ShowUnlockScreen();
                return;
            }
            ClearSensitiveScreenFields();
            _mode = "vault";
            _viewKind = "all";
            _filterCategory = "";
            _searchQuery = "";
            _tagFilter = "";
            _sort = "updated_desc";
            _selectedId = null;
            _suppressSearch = false;
            _revealPassword = false;
            _revealPasswordFor = null;
            _tagRow = null;
            _lastActivityUtc = DateTime.UtcNow;
            _bodyHost.Children.Clear();
            BuildVaultShell();
            RefreshAllVault();
            UpdateChrome();
        }

        private void BuildVaultShell()
        {
            Grid root = new Grid();
            root.Background = Theme.Bg;
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });

            _sidebarHost = new Border();
            _sidebarHost.Background = Theme.Sidebar;
            _sidebarHost.BorderBrush = Theme.Border;
            _sidebarHost.BorderThickness = new Thickness(0, 0, 1, 0);
            Grid.SetColumn(_sidebarHost, 0);
            root.Children.Add(_sidebarHost);

            // ----------------------------- 中间：搜索 + 列表 -----------------------------
            Grid middle = new Grid();
            middle.Background = Theme.Bg;
            middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            middle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(middle, 1);

            StackPanel top = new StackPanel();
            top.Margin = new Thickness(18, 18, 18, 8);

            Grid searchWrap = new Grid();
            _searchBox = new TextBox();
            _searchBox.Style = Theme.TextBoxStyle;
            _searchBox.MinHeight = 52;
            _searchBox.FontSize = 13;
            _searchBox.Padding = new Thickness(13, 10, 13, 10);
            AutomationProperties.SetName(_searchBox, "搜索账号");
            TextBlock placeholder = Ui.Text("搜索平台、用户名、邮箱、标签、备注…", 12.5, Theme.Muted);
            placeholder.Margin = new Thickness(15, 0, 14, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            placeholder.IsHitTestVisible = false;
            placeholder.TextWrapping = TextWrapping.NoWrap;
            placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
            _searchBox.Tag = placeholder;
            searchWrap.Children.Add(_searchBox);
            searchWrap.Children.Add(placeholder);
            TextBox localSearch = _searchBox;
            _searchBox.TextChanged += delegate
            {
                placeholder.Visibility = string.IsNullOrEmpty(localSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
                SearchChanged();
            };
            top.Children.Add(searchWrap);

            Grid header = new Grid();
            header.Margin = new Thickness(0, 16, 0, 0);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _listTitleText = Ui.Text("全部账号", 19, Theme.Text, true);
            _listCountText = Ui.Text("", 11.5, Theme.Muted);
            _listCountText.Margin = new Thickness(0, 2, 0, 0);
            StackPanel titleBlock = Ui.VStack(1, _listTitleText, _listCountText);
            titleBlock.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(titleBlock, 0);
            header.Children.Add(titleBlock);
            _listActionsHost = new Grid();
            _listActionsHost.VerticalAlignment = VerticalAlignment.Center;
            _listActionsHost.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(_listActionsHost, 1);
            header.Children.Add(_listActionsHost);
            top.Children.Add(header);

            _tagRow = new WrapPanel();
            _tagRow.Margin = new Thickness(0, 9, 0, 0);
            _tagRow.Visibility = Visibility.Collapsed;
            top.Children.Add(_tagRow);

            Grid.SetRow(top, 0);
            middle.Children.Add(top);

            ScrollViewer listScroller = new ScrollViewer();
            listScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            listScroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            listScroller.Focusable = false;
            listScroller.Padding = new Thickness(0);
            _listHost = new StackPanel();
            _listHost.Margin = new Thickness(18, 4, 18, 18);
            listScroller.Content = _listHost;
            Grid.SetRow(listScroller, 1);
            middle.Children.Add(listScroller);
            root.Children.Add(middle);

            // ----------------------------- 右侧：详情 -----------------------------
            Border right = new Border();
            right.Background = Theme.Sidebar;
            right.BorderBrush = Theme.Border;
            right.BorderThickness = new Thickness(1, 0, 0, 0);
            Grid.SetColumn(right, 2);
            ScrollViewer detailScroller = new ScrollViewer();
            detailScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            detailScroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            detailScroller.Focusable = false;
            _detailHost = new StackPanel();
            _detailHost.Margin = new Thickness(20, 20, 20, 24);
            detailScroller.Content = _detailHost;
            right.Child = detailScroller;
            root.Children.Add(right);

            _bodyHost.Children.Add(root);
        }

        private static List<AccountRecord> ActiveOnly(List<AccountRecord> all)
        {
            List<AccountRecord> active = new List<AccountRecord>();
            if (all == null) return active;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && !all[i].IsDeleted) active.Add(all[i]);
            return active;
        }

        // ---------------------------------------------------------------------
        // 左侧导航
        // ---------------------------------------------------------------------

        private void RefreshSidebar()
        {
            if (_mode != "vault" || _sidebarHost == null || !_service.IsUnlocked) return;
            List<AccountRecord> all = _service.GetAccounts();
            List<AccountRecord> active = ActiveOnly(all);
            int favorites = 0;
            int trashCount = 0;
            Dictionary<string, int> categoryCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < all.Count; i++)
            {
                AccountRecord a = all[i];
                if (a.IsDeleted) { trashCount++; continue; }
                if (a.Favorite) favorites++;
                string cat = VaultQueries.EffectiveCategory(a);
                int n;
                categoryCounts.TryGetValue(cat, out n);
                categoryCounts[cat] = n + 1;
            }
            SecurityReport report = VaultQueries.Analyze(active, DateTime.Now);
            int warningCount = report.Items.Count;
            bool danger = report.ExpiredCount > 0;

            StackPanel side = new StackPanel();
            side.Margin = new Thickness(12, 14, 12, 18);

            Border summary = new Border();
            summary.Background = Theme.Panel;
            summary.BorderBrush = Theme.Border;
            summary.BorderThickness = new Thickness(1);
            summary.CornerRadius = new CornerRadius(10);
            summary.Padding = new Thickness(12, 10, 12, 10);
            summary.Margin = new Thickness(0, 0, 0, 12);
            StackPanel sum = new StackPanel();
            sum.Children.Add(Ui.Text("本地保险库", 10.5, Theme.Muted, true));
            StackPanel sumCount = Ui.HStack(6, Ui.Text(active.Count.ToString(), 22, Theme.Text, true),
                Ui.Text("个账号", 11.5, Theme.Secondary));
            sumCount.Margin = new Thickness(0, 4, 0, 2);
            sum.Children.Add(sumCount);
            sum.Children.Add(Ui.Text("● 仅保存在本机", 10.5, Theme.Accent));
            summary.Child = sum;
            side.Children.Add(summary);

            TextBlock workLabel = Ui.Text("工作台", 10.5, Theme.Muted, true);
            workLabel.Margin = new Thickness(8, 0, 0, 6);
            side.Children.Add(workLabel);
            side.Children.Add(NavRow("\uE77B", "全部账号", active.Count.ToString(), Theme.Muted,
                _viewKind == "all", "navAll", delegate { SetView("all", ""); }));
            side.Children.Add(NavRow("\uE734", "收藏", favorites.ToString(), Theme.Muted,
                _viewKind == "favorites", "navFavorites", delegate { SetView("favorites", ""); }));
            side.Children.Add(NavRow("\uE7BA", "安全提醒", warningCount.ToString(),
                warningCount > 0 ? (danger ? Theme.Danger : Theme.Warning) : Theme.Muted,
                _viewKind == "security", "navSecurity", delegate { SetView("security", ""); }));
            side.Children.Add(NavRow("\uE74D", "回收站", trashCount.ToString(), Theme.Muted,
                _viewKind == "trash", "navTrash", delegate { SetView("trash", ""); }));

            if (categoryCounts.Count > 0)
            {
                side.Children.Add(SidebarDivider());
                TextBlock catLabel = Ui.Text("分类", 10.5, Theme.Muted, true);
                catLabel.Margin = new Thickness(8, 0, 0, 6);
                side.Children.Add(catLabel);
                List<string> cats = new List<string>(categoryCounts.Keys);
                cats.Sort(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < cats.Count; i++)
                {
                    string cat = cats[i];
                    side.Children.Add(CategoryRow(cat, categoryCounts[cat],
                        _viewKind == "category" && string.Equals(_filterCategory, cat, StringComparison.OrdinalIgnoreCase)));
                }
            }

            side.Children.Add(SidebarDivider());
            TextBlock moreLabel = Ui.Text("工具与备份", 10.5, Theme.Muted, true);
            moreLabel.Margin = new Thickness(8, 0, 0, 6);
            side.Children.Add(moreLabel);
            side.Children.Add(NavRow("\uE74E", "导出加密备份", "", Theme.Muted, false, "navExportBackup",
                delegate { ExportBackup(); }));
            side.Children.Add(NavRow("\uE777", "从备份恢复", "", Theme.Muted, false, "navRestoreBackup",
                delegate { RestoreBackupAsync(); }));
            side.Children.Add(NavRow("\uE713", "设置", "", Theme.Muted, false, "navSettings",
                delegate { ShowSettingsDialog(); }));
            side.Children.Add(NavRow("\uE72E", "修改主密码", "", Theme.Muted, false, "navChangePassword",
                delegate { OpenChangePasswordDialog(); }));
            side.Children.Add(NavRow("\uE838", "打开数据目录", "", Theme.Muted, false, "navDataDir",
                delegate { OpenDataDirectory(); }));
            side.Children.Add(NavRow("\uE72E", "锁定保险库", "", Theme.Accent, false, "navLock",
                delegate { LockFromQuickAction(); }));
            side.Children.Add(NavRow("\uE8BB", "退出 AccountVault", "", Theme.Muted, false, "navExit",
                delegate { RequestExit(); }));

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroller.Focusable = false;
            scroller.Content = side;
            _sidebarHost.Child = scroller;
        }

        private static Border SidebarDivider()
        {
            Border sep = new Border();
            sep.Height = 1;
            sep.Background = Theme.Border;
            sep.Margin = new Thickness(6, 10, 6, 10);
            return sep;
        }

        private Border NavRow(string glyph, string title, string count, Brush countBrush,
            bool active, string tag, Action onClick)
        {
            Border row = new Border();
            row.Height = 34;
            row.CornerRadius = new CornerRadius(8);
            row.Padding = new Thickness(10, 0, 10, 0);
            row.Margin = new Thickness(0, 0, 0, 3);
            row.Background = active ? Theme.AccentDim : Brushes.Transparent;
            row.Cursor = Cursors.Hand;
            row.Tag = tag;
            row.Focusable = true;

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock icon = new TextBlock();
            icon.Text = glyph;
            icon.FontFamily = IconFont;
            icon.FontSize = 13;
            icon.Foreground = active ? Theme.Accent : Theme.Muted;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            TextBlock label = Ui.Text(title, 12.5, active ? Theme.Accent : Theme.Text, active);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.Margin = new Thickness(5, 0, 0, 0);
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);

            if (!string.IsNullOrEmpty(count))
            {
                TextBlock countText = Ui.Text(count, 11.5, countBrush ?? Theme.Muted);
                countText.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(countText, 2);
                grid.Children.Add(countText);
            }
            row.Child = grid;

            row.MouseEnter += delegate { if (!active) row.Background = Theme.Hover; };
            row.MouseLeave += delegate { if (!active) row.Background = Brushes.Transparent; };
            row.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (_busy) return;
                e.Handled = true;
                if (onClick != null) onClick();
            };
            row.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if ((e.Key == Key.Enter || e.Key == Key.Space) && !_busy)
                {
                    e.Handled = true;
                    if (onClick != null) onClick();
                }
            };
            return row;
        }

        private Border CategoryRow(string category, int count, bool active)
        {
            Border row = new Border();
            row.Height = 32;
            row.CornerRadius = new CornerRadius(8);
            row.Padding = new Thickness(10, 0, 10, 0);
            row.Margin = new Thickness(0, 0, 0, 2);
            row.Background = active ? Theme.AccentDim : Brushes.Transparent;
            row.Cursor = Cursors.Hand;
            row.Tag = "navCategory:" + category;
            row.Focusable = true;

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Brush fg, bg;
            PalettePair(HashText(category, 11), out fg, out bg);
            Border dot = Ui.Dot(fg, 7);
            dot.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);

            TextBlock label = Ui.Text(category, 12, active ? Theme.Accent : Theme.Secondary, active);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.Margin = new Thickness(5, 0, 0, 0);
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);
            TextBlock countText = Ui.Text(count.ToString(), 11.5, Theme.Muted);
            countText.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(countText, 2);
            grid.Children.Add(countText);
            row.Child = grid;

            row.MouseEnter += delegate { if (!active) row.Background = Theme.Hover; };
            row.MouseLeave += delegate { if (!active) row.Background = Brushes.Transparent; };
            row.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (_busy) return;
                e.Handled = true;
                SetView("category", category);
            };
            row.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if ((e.Key == Key.Enter || e.Key == Key.Space) && !_busy)
                {
                    e.Handled = true;
                    SetView("category", category);
                }
            };
            return row;
        }

        private void SetView(string kind, string category)
        {
            if (_busy || _mode != "vault") return;
            _viewKind = kind ?? "all";
            _filterCategory = _viewKind == "category" ? (category ?? "") : "";
            _tagFilter = "";
            _selectedId = null;
            _revealPasswordFor = null;
            _revealPassword = false;
            ClearSearchText();
            RefreshAllVault();
        }

        private void ClearSearchText()
        {
            _searchQuery = "";
            if (_searchBox != null)
            {
                _suppressSearch = true;
                _searchBox.Text = "";
                _suppressSearch = false;
            }
        }

        private void SearchChanged()
        {
            if (_suppressSearch || _mode != "vault" || _searchBox == null) return;
            string query = (_searchBox.Text ?? "").Trim();
            if (query == _searchQuery) return;
            _searchQuery = query;
            _selectedId = null;
            _revealPasswordFor = null;
            _revealPassword = false;
            RefreshList();
        }

        private void ClearFilters()
        {
            _tagFilter = "";
            ClearSearchText();
            _selectedId = null;
            RefreshList();
        }

        private void RefreshAllVault()
        {
            if (_mode != "vault") return;
            RefreshSidebar();
            RefreshList();
        }

        // ---------------------------------------------------------------------
        // 中间列表
        // ---------------------------------------------------------------------

        private static Choice[] SortChoices()
        {
            return new Choice[]
            {
                new Choice { Key = "updated_desc", Label = "最近更新" },
                new Choice { Key = "platform_asc", Label = "平台名称" },
                new Choice { Key = "password_oldest", Label = "最久未换密码" },
                new Choice { Key = "expiry_asc", Label = "到期日从近到远" }
            };
        }

        private void RefreshList()
        {
            if (_mode != "vault" || _listHost == null || _listTitleText == null || !_service.IsUnlocked) return;
            List<AccountRecord> all = _service.GetAccounts();
            List<AccountRecord> active = ActiveOnly(all);
            DateTime now = DateTime.Now;

            if (_listActionsHost != null) _listActionsHost.Children.Clear();
            StackPanel tools = new StackPanel();
            tools.Orientation = Orientation.Horizontal;
            tools.HorizontalAlignment = HorizontalAlignment.Right;
            tools.VerticalAlignment = VerticalAlignment.Center;

            if (_viewKind == "security")
            {
                _listTitleText.Text = "安全提醒";
                SecurityReport report = VaultQueries.Analyze(active, now);
                List<SecurityWarning> warnings = new List<SecurityWarning>(report.Items);
                warnings.Sort(delegate(SecurityWarning x, SecurityWarning y)
                {
                    int sx = x.Severity == "danger" ? 0 : 1;
                    int sy = y.Severity == "danger" ? 0 : 1;
                    if (sx != sy) return sx.CompareTo(sy);
                    int k = string.CompareOrdinal(x.Kind, y.Kind);
                    if (k != 0) return k;
                    k = string.Compare(x.Platform, y.Platform, StringComparison.OrdinalIgnoreCase);
                    if (k != 0) return k;
                    return string.Compare(x.Username, y.Username, StringComparison.OrdinalIgnoreCase);
                });
                _listCountText.Text = warnings.Count + " 条提醒 · 涉及 " + CountWarnedAccounts(warnings) + " 个账号";
                if (_listActionsHost != null) _listActionsHost.Visibility = Visibility.Collapsed;
                if (_tagRow != null) { _tagRow.Children.Clear(); _tagRow.Visibility = Visibility.Collapsed; }
                _listHost.Children.Clear();
                if (warnings.Count == 0)
                {
                    _selectedId = null;
                    AddEmptyState("\uE73E", "没有发现安全提醒",
                        "当前账号的密码强度、密码复用、密码年龄与到期情况看起来良好。", null, null, null);
                    RefreshDetail();
                    return;
                }
                bool selectedWarningStillPresent = false;
                for (int i = 0; i < warnings.Count; i++)
                    if (warnings[i].AccountId == _selectedId) { selectedWarningStillPresent = true; break; }
                if (!selectedWarningStillPresent) _selectedId = warnings[0].AccountId;
                for (int i = 0; i < warnings.Count; i++)
                    _listHost.Children.Add(BuildWarningCard(warnings[i]));
                RefreshDetail();
                return;
            }

            string title = "全部账号";
            List<AccountRecord> source;
            int deletedCount = 0;
            for (int i = 0; i < all.Count; i++) if (all[i].IsDeleted) deletedCount++;

            if (_viewKind == "trash")
            {
                title = "回收站";
                source = VaultQueries.FilterAndSort(all, true, _searchQuery, false, null, _sort);
                if (deletedCount > 0)
                {
                    Button emptyButton = Ui.SmallButton("清空回收站", "danger", delegate { EmptyTrash(); });
                    emptyButton.Tag = "emptyTrash";
                    emptyButton.Margin = new Thickness(0, 0, 8, 0);
                    tools.Children.Add(emptyButton);
                }
            }
            else if (_viewKind == "favorites")
            {
                title = "我的收藏";
                source = VaultQueries.FilterAndSort(active, false, _searchQuery, true, null, _sort);
                Button newButton = Ui.SmallButton("＋ 新建账号", "primary", delegate { AddAccount(); });
                newButton.Tag = "newAccount";
                newButton.Margin = new Thickness(0, 0, 8, 0);
                tools.Children.Add(newButton);
            }
            else if (_viewKind == "category")
            {
                title = string.IsNullOrEmpty(_filterCategory) ? "分类" : _filterCategory;
                source = VaultQueries.FilterAndSort(active, false, _searchQuery, false, _filterCategory, _sort);
                Button newButton = Ui.SmallButton("＋ 新建账号", "primary", delegate { AddAccount(); });
                newButton.Tag = "newAccount";
                newButton.Margin = new Thickness(0, 0, 8, 0);
                tools.Children.Add(newButton);
            }
            else
            {
                source = VaultQueries.FilterAndSort(active, false, _searchQuery, false, null, _sort);
                Button newButton = Ui.SmallButton("＋ 新建账号", "primary", delegate { AddAccount(); });
                newButton.Tag = "newAccount";
                newButton.Margin = new Thickness(0, 0, 8, 0);
                tools.Children.Add(newButton);
            }
            _listTitleText.Text = title;

            Button sortButton = Ui.ChoiceButton("排序：", SortChoices(), delegate { return _sort; },
                delegate(string key)
                {
                    if (_busy) return;
                    _sort = key;
                    _selectedId = null;
                    _revealPasswordFor = null;
                    _revealPassword = false;
                    RefreshList();
                });
            sortButton.Tag = "sortChoice";
            tools.Children.Add(sortButton);
            if (_listActionsHost != null)
            {
                _listActionsHost.Children.Add(tools);
                _listActionsHost.Visibility = Visibility.Visible;
            }

            // 标签筛选：根据当前视图、搜索和分类先收集候选，再叠加标签
            List<string> tagOptions = new List<string>();
            HashSet<string> seenTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < source.Count; i++)
            {
                List<string> tags = ParseTags(source[i].Tags);
                for (int t = 0; t < tags.Count; t++)
                    if (seenTags.Add(tags[t])) tagOptions.Add(tags[t]);
            }
            if (!string.IsNullOrEmpty(_tagFilter))
            {
                bool stillExists = false;
                for (int i = 0; i < tagOptions.Count; i++)
                    if (string.Equals(tagOptions[i], _tagFilter, StringComparison.OrdinalIgnoreCase)) { stillExists = true; break; }
                if (!stillExists) _tagFilter = "";
            }
            List<AccountRecord> filtered = new List<AccountRecord>();
            for (int i = 0; i < source.Count; i++)
            {
                if (string.IsNullOrEmpty(_tagFilter) || HasTag(source[i], _tagFilter)) filtered.Add(source[i]);
            }

            if (_tagRow != null)
            {
                _tagRow.Children.Clear();
                if (tagOptions.Count > 0)
                {
                    TextBlock tagLabel = Ui.Text("标签", 11, Theme.Muted);
                    tagLabel.Margin = new Thickness(0, 0, 7, 5);
                    _tagRow.Children.Add(tagLabel);
                    _tagRow.Children.Add(BuildTagChip("全部", string.IsNullOrEmpty(_tagFilter),
                        delegate { _tagFilter = ""; _selectedId = null; RefreshList(); }));
                    for (int i = 0; i < tagOptions.Count; i++)
                    {
                        string tag = tagOptions[i];
                        _tagRow.Children.Add(BuildTagChip(tag,
                            string.Equals(_tagFilter, tag, StringComparison.OrdinalIgnoreCase),
                            delegate { _tagFilter = tag; _selectedId = null; _revealPasswordFor = null; _revealPassword = false; RefreshList(); }));
                    }
                    _tagRow.Visibility = Visibility.Visible;
                }
                else _tagRow.Visibility = Visibility.Collapsed;
            }

            _listCountText.Text = filtered.Count + " 个账号";
            _listHost.Children.Clear();
            bool hasFilter = !string.IsNullOrEmpty(_searchQuery) || !string.IsNullOrEmpty(_tagFilter);

            if (filtered.Count == 0)
            {
                _selectedId = null;
                if (_viewKind == "trash")
                {
                    if (deletedCount == 0)
                        AddEmptyState("\uE74D", "回收站是空的", "移入回收站的账号会出现在这里，可以恢复或彻底删除。", null, null, null);
                    else
                        AddEmptyState("\uE74D", "没有找到匹配的账号", "换个关键词，或清除搜索与标签筛选后再试。", "清除筛选", "ghost", ClearFilters);
                }
                else if (_viewKind == "favorites")
                {
                    if (active.Count == 0)
                        AddEmptyState("\uE734", "还没有账号", "先创建第一个账号，并在详情中点亮星标，它就会出现在收藏里。", "＋ 新建账号", "primary", AddAccount);
                    else if (hasFilter)
                        AddEmptyState("\uE721", "没有找到匹配的账号", "换个关键词，或清除搜索与标签筛选后再试。", "清除筛选", "ghost", ClearFilters);
                    else
                        AddEmptyState("\uE734", "还没有收藏的账号", "在账号详情里点亮星标，就能在这里快速找到它。", "浏览全部账号", "secondary", delegate { SetView("all", ""); });
                }
                else if (_viewKind == "category")
                {
                    if (hasFilter)
                        AddEmptyState("\uE721", "没有找到匹配的账号", "换个关键词，或清除搜索与标签筛选后再试。", "清除筛选", "ghost", ClearFilters);
                    else
                        AddEmptyState("\uE8B7", "这个分类还没有账号", "新建账号时填写分类“" + _filterCategory + "”，它就会出现在这里。", "＋ 新建账号", "primary", AddAccount);
                }
                else if (active.Count == 0)
                {
                    AddEmptyState("\uE77B", "还没有账号", "点击“新建账号”，把第一个账号的平台、用户名和密码安全地保存到本机。", "＋ 新建账号", "primary", AddAccount);
                }
                else
                {
                    AddEmptyState("\uE721", "没有找到匹配的账号", "换个关键词，或清除搜索与标签筛选后再试。", "清除筛选", "ghost", ClearFilters);
                }
                RefreshDetail();
                return;
            }

            bool selectedAccountStillPresent = false;
            if (!string.IsNullOrEmpty(_selectedId))
                for (int i = 0; i < filtered.Count; i++)
                    if (filtered[i].Id == _selectedId) { selectedAccountStillPresent = true; break; }
            if (!selectedAccountStillPresent) _selectedId = filtered[0].Id;

            for (int i = 0; i < filtered.Count; i++)
                _listHost.Children.Add(BuildAccountCard(filtered[i], active, now));
            RefreshDetail();
        }

        private static int CountWarnedAccounts(List<SecurityWarning> warnings)
        {
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < warnings.Count; i++) ids.Add(warnings[i].AccountId ?? "");
            return ids.Count;
        }

        private Border BuildAccountCard(AccountRecord account, List<AccountRecord> active, DateTime now)
        {
            bool selected = account.Id == _selectedId;
            Border card = new Border();
            card.Background = selected ? Theme.PanelAlt : Theme.Panel;
            card.BorderBrush = selected ? Theme.Accent : Theme.Border;
            card.BorderThickness = new Thickness(selected ? 1.4 : 1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(13, 11, 13, 11);
            card.Margin = new Thickness(0, 0, 0, 8);
            card.Cursor = Cursors.Hand;
            card.Tag = "accountCard:" + account.Id;
            AutomationProperties.SetName(card, account.DisplayName);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border avatar = BuildAvatar(account.Platform, 38, 11, 16);
            avatar.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(avatar, 0);
            grid.Children.Add(avatar);

            StackPanel mid = new StackPanel();
            mid.Margin = new Thickness(11, 0, 6, 0);
            mid.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(mid, 1);
            TextBlock platform = Ui.Text(string.IsNullOrEmpty(account.Platform) ? "未命名账号" : account.Platform,
                13.5, Theme.Text, true);
            platform.TextTrimming = TextTrimming.CharacterEllipsis;
            mid.Children.Add(platform);
            string user = string.IsNullOrEmpty(account.Username) ? "（未填写用户名）" : account.Username;
            TextBlock username = Ui.Text(user, 12, string.IsNullOrEmpty(account.Username) ? Theme.Muted : Theme.Secondary);
            username.TextTrimming = TextTrimming.CharacterEllipsis;
            username.Margin = new Thickness(0, 2, 0, 0);
            mid.Children.Add(username);

            WrapPanel chips = new WrapPanel();
            chips.Margin = new Thickness(0, 6, 0, -4);
            AddChip(chips, CategoryChip(VaultQueries.EffectiveCategory(account)));
            List<string> tagList = ParseTags(account.Tags);
            for (int i = 0; i < tagList.Count && i < 2; i++)
                AddChip(chips, Ui.Badge("# " + tagList[i], "info"));
            if (tagList.Count > 2) AddChip(chips, Ui.Chip("+" + (tagList.Count - 2), Theme.Secondary, Theme.PanelAlt));
            if (!account.IsDeleted)
            {
                List<SecurityWarning> warnings = VaultQueries.GetWarnings(account, active, now);
                if (warnings.Count > 0)
                {
                    bool anyDanger = false;
                    for (int i = 0; i < warnings.Count; i++) if (warnings[i].Severity == "danger") { anyDanger = true; break; }
                    Border warnBadge = Ui.Badge(warnings.Count + " 条提醒", anyDanger ? "danger" : "warning");
                    AddChip(chips, warnBadge);
                }
            }
            mid.Children.Add(chips);
            grid.Children.Add(mid);

            if (account.Favorite)
            {
                TextBlock star = Ui.Text("★", 15, Theme.Warning);
                star.VerticalAlignment = VerticalAlignment.Top;
                star.Margin = new Thickness(0, 2, 0, 0);
                star.HorizontalAlignment = HorizontalAlignment.Right;
                star.ToolTip = "已收藏";
                Grid.SetColumn(star, 2);
                grid.Children.Add(star);
            }
            card.Child = grid;

            card.MouseEnter += delegate { if (!selected) card.Background = Theme.Hover; };
            card.MouseLeave += delegate { if (!selected) card.Background = Theme.Panel; };
            card.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (_busy) return;
                e.Handled = true;
                SelectAccount(account.Id);
            };
            return card;
        }

        private static void AddChip(WrapPanel panel, Border chip)
        {
            Thickness old = chip.Margin;
            chip.Margin = new Thickness(old.Left, old.Top, old.Right, old.Bottom + 4);
            panel.Children.Add(chip);
        }

        private Border BuildWarningCard(SecurityWarning warning)
        {
            bool selected = warning.AccountId == _selectedId;
            bool danger = warning.Severity == "danger";
            Border card = new Border();
            card.Background = selected ? Theme.PanelAlt : Theme.Panel;
            card.BorderBrush = selected ? Theme.Accent : Theme.Border;
            card.BorderThickness = new Thickness(selected ? 1.4 : 1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(13, 11, 13, 11);
            card.Margin = new Thickness(0, 0, 0, 8);
            card.Cursor = Cursors.Hand;
            card.Tag = "warningCard:" + warning.AccountId + ":" + warning.Kind;
            AutomationProperties.SetName(card, warning.Platform + " · " + warning.Message);

            StackPanel content = new StackPanel();
            StackPanel top = new StackPanel();
            top.Orientation = Orientation.Horizontal;
            Border badge = Ui.Badge(SecurityKindLabel(warning.Kind), danger ? "danger" : "warning");
            badge.VerticalAlignment = VerticalAlignment.Center;
            top.Children.Add(badge);
            string who = string.IsNullOrEmpty(warning.Platform) ? "未命名账号" :
                (string.IsNullOrEmpty(warning.Username) ? warning.Platform : warning.Platform + " · " + warning.Username);
            TextBlock name = Ui.Text(who, 12.5, Theme.Text, true);
            name.Margin = new Thickness(2, 0, 0, 0);
            name.VerticalAlignment = VerticalAlignment.Center;
            top.Children.Add(name);
            content.Children.Add(top);
            TextBlock message = Ui.Text(warning.Message ?? "", 12.5, danger ? Theme.Danger : Theme.Secondary);
            message.LineHeight = 19;
            message.Margin = new Thickness(0, 6, 0, 0);
            content.Children.Add(message);
            card.Child = content;

            card.MouseEnter += delegate { if (!selected) card.Background = Theme.Hover; };
            card.MouseLeave += delegate { if (!selected) card.Background = Theme.Panel; };
            card.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (_busy) return;
                e.Handled = true;
                _selectedId = warning.AccountId;
                _revealPasswordFor = null;
                _revealPassword = false;
                RefreshList();
            };
            return card;
        }

        private static string SecurityKindLabel(string kind)
        {
            if (kind == "weak") return "弱密码";
            if (kind == "reused") return "重复密码";
            if (kind == "stale") return "长期未更换";
            if (kind == "expiring") return "即将到期";
            if (kind == "expired") return "已过期";
            return "安全提醒";
        }

        private Border BuildTagChip(string text, bool active, Action onClick)
        {
            Border chip = new Border();
            chip.Background = active ? Theme.AccentDim : Theme.PanelAlt;
            chip.BorderBrush = active ? Theme.Accent : Theme.Border;
            chip.BorderThickness = new Thickness(1);
            chip.CornerRadius = new CornerRadius(11);
            chip.Padding = new Thickness(9, 3, 9, 3);
            chip.Margin = new Thickness(0, 0, 6, 5);
            chip.Cursor = Cursors.Hand;
            chip.Tag = "tagChip:" + text;
            TextBlock label = Ui.Text(text, 11.5, active ? Theme.Accent : Theme.Secondary);
            chip.Child = label;
            chip.MouseEnter += delegate { if (!active) chip.Background = Theme.Hover; };
            chip.MouseLeave += delegate { if (!active) chip.Background = Theme.PanelAlt; };
            chip.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (_busy) return;
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return chip;
        }

        private void AddEmptyState(string glyph, string title, string description,
            string actionText, string actionKind, Action action)
        {
            StackPanel box = new StackPanel();
            box.HorizontalAlignment = HorizontalAlignment.Stretch;
            box.Margin = new Thickness(0, 50, 0, 0);
            TextBlock icon = Ui.Text(glyph, 31, Theme.BorderLight);
            icon.FontFamily = IconFont;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            box.Children.Add(icon);
            TextBlock titleText = Ui.Text(title, 16, Theme.Text, true);
            titleText.HorizontalAlignment = HorizontalAlignment.Center;
            titleText.Margin = new Thickness(0, 12, 0, 6);
            box.Children.Add(titleText);
            TextBlock desc = Ui.Text(description ?? "", 12.5, Theme.Secondary);
            desc.TextAlignment = TextAlignment.Center;
            desc.TextWrapping = TextWrapping.Wrap;
            desc.LineHeight = 21;
            desc.MaxWidth = 380;
            desc.HorizontalAlignment = HorizontalAlignment.Center;
            box.Children.Add(desc);
            if (!string.IsNullOrEmpty(actionText) && action != null)
            {
                Button button = Ui.Button(actionText, actionKind, delegate(object sender, RoutedEventArgs e) { action(); });
                button.HorizontalAlignment = HorizontalAlignment.Center;
                button.Margin = new Thickness(0, 15, 0, 0);
                button.Tag = "emptyAction";
                box.Children.Add(button);
            }
            _listHost.Children.Add(box);
        }

        private void SelectAccount(string id)
        {
            if (_busy || string.IsNullOrEmpty(id) || _selectedId == id) return;
            _selectedId = id;
            _revealPasswordFor = null;
            _revealPassword = false;
            RefreshList();
        }

        // ---------------------------------------------------------------------
        // 右侧详情
        // ---------------------------------------------------------------------

        private void RefreshDetail()
        {
            if (_detailHost == null) return;
            _detailHost.Children.Clear();
            if (_mode != "vault" || !_service.IsUnlocked)
            {
                AddDetailPlaceholder();
                return;
            }
            if (string.IsNullOrEmpty(_selectedId))
            {
                AddDetailPlaceholder();
                return;
            }
            AccountRecord account = _service.GetAccount(_selectedId);
            if (account == null)
            {
                _selectedId = null;
                AddDetailPlaceholder();
                return;
            }
            if (_revealPasswordFor != _selectedId)
            {
                _revealPasswordFor = _selectedId;
                _revealPassword = false;
            }
            List<AccountRecord> all = _service.GetAccounts();
            List<AccountRecord> active = ActiveOnly(all);

            // 标题区
            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border avatar = BuildAvatar(account.Platform, 48, 13, 19);
            avatar.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(avatar, 0);
            header.Children.Add(avatar);

            StackPanel head = new StackPanel();
            head.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(head, 1);
            TextBlock platformTitle = Ui.Text(string.IsNullOrEmpty(account.Platform) ? "未命名账号" : account.Platform,
                20, Theme.Text, true);
            platformTitle.TextWrapping = TextWrapping.Wrap;
            head.Children.Add(platformTitle);
            string usernameValue = string.IsNullOrEmpty(account.Username) ? "未填写用户名" : account.Username;
            TextBlock usernameTitle = Ui.Text(usernameValue, 13, string.IsNullOrEmpty(account.Username) ? Theme.Muted : Theme.Secondary);
            usernameTitle.Margin = new Thickness(0, 3, 0, 0);
            usernameTitle.TextWrapping = TextWrapping.Wrap;
            head.Children.Add(usernameTitle);

            WrapPanel titleChips = new WrapPanel();
            titleChips.Margin = new Thickness(0, 6, 0, -3);
            AddChip(titleChips, CategoryChip(VaultQueries.EffectiveCategory(account)));
            string status = string.IsNullOrEmpty(account.Status) ? "正常" : account.Status.Trim();
            AddChip(titleChips, StatusBadge(status));
            if (account.Favorite) AddChip(titleChips, Ui.Badge("已收藏", "warning"));
            if (account.IsDeleted) AddChip(titleChips, Ui.Badge("在回收站", "danger"));
            List<string> headerTags = ParseTags(account.Tags);
            for (int i = 0; i < headerTags.Count; i++)
                AddChip(titleChips, Ui.Badge("# " + headerTags[i], "info"));
            head.Children.Add(titleChips);
            header.Children.Add(head);
            _detailHost.Children.Add(header);

            if (account.IsDeleted)
            {
                Border trashNote = new Border();
                trashNote.Background = Theme.WarningDim;
                trashNote.CornerRadius = new CornerRadius(10);
                trashNote.Padding = new Thickness(11, 9, 11, 9);
                trashNote.Margin = new Thickness(0, 13, 0, 0);
                TextBlock trashText = Ui.Text("此账号在回收站中。恢复后可继续使用；彻底删除将无法找回。", 12, Theme.Warning);
                trashText.LineHeight = 19;
                trashText.TextWrapping = TextWrapping.Wrap;
                trashNote.Child = trashText;
                _detailHost.Children.Add(trashNote);
            }

            // 操作按钮
            WrapPanel actions = new WrapPanel();
            actions.Margin = new Thickness(0, 13, 0, 0);
            if (account.IsDeleted)
            {
                Button restore = Ui.SmallButton("恢复账号", "primary", delegate { RestoreAccount(account); });
                restore.Tag = "restoreAccount";
                restore.Margin = new Thickness(0, 0, 8, 0);
                actions.Children.Add(restore);
                Button delete = Ui.SmallButton("彻底删除", "danger", delegate { DeleteForever(account); });
                delete.Tag = "deleteForever";
                delete.Margin = new Thickness(0, 0, 8, 0);
                actions.Children.Add(delete);
            }
            else
            {
                Button edit = Ui.SmallButton("编辑", "secondary", delegate { EditSelected(account); });
                edit.Tag = "editAccount";
                edit.Margin = new Thickness(0, 0, 8, 0);
                actions.Children.Add(edit);
                Button favorite = Ui.SmallButton(account.Favorite ? "★ 已收藏" : "☆ 收藏", "secondary",
                    delegate { ToggleFavorite(account); });
                favorite.Tag = "toggleFavorite";
                favorite.Margin = new Thickness(0, 0, 8, 0);
                actions.Children.Add(favorite);
                Button trash = Ui.SmallButton("移入回收站", "ghost", delegate { MoveToTrash(account); });
                trash.Tag = "trashAccount";
                trash.Foreground = Theme.Danger;
                actions.Children.Add(trash);
            }
            _detailHost.Children.Add(actions);

            // 安全提醒
            if (!account.IsDeleted)
            {
                List<SecurityWarning> warnings = VaultQueries.GetWarnings(account, active, DateTime.Now);
                if (warnings.Count > 0)
                {
                    TextBlock warnTitle = Ui.Text("安全提醒 · " + warnings.Count, 11.5, Theme.Warning, true);
                    warnTitle.Margin = new Thickness(2, 17, 0, 8);
                    _detailHost.Children.Add(warnTitle);
                    for (int i = 0; i < warnings.Count; i++)
                    {
                        SecurityWarning w = warnings[i];
                        bool danger = w.Severity == "danger";
                        Border wc = new Border();
                        wc.Background = danger ? Theme.DangerDim : Theme.WarningDim;
                        wc.CornerRadius = new CornerRadius(9);
                        wc.Padding = new Thickness(11, 8, 11, 8);
                        wc.Margin = new Thickness(0, 0, 0, 6);
                        Grid wg = new Grid();
                        wg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        wg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        Border dot = Ui.Dot(danger ? Theme.Danger : Theme.Warning, 6);
                        dot.VerticalAlignment = VerticalAlignment.Top;
                        dot.Margin = new Thickness(0, 6, 8, 0);
                        wg.Children.Add(dot);
                        TextBlock wt = Ui.Text(w.Message, 12.5, danger ? Theme.Danger : Theme.Warning);
                        wt.TextWrapping = TextWrapping.Wrap;
                        wt.LineHeight = 19;
                        Grid.SetColumn(wt, 1);
                        wg.Children.Add(wt);
                        wc.Child = wg;
                        _detailHost.Children.Add(wc);
                    }
                }
            }

            // 登录凭据
            StackPanel credentials = new StackPanel();
            AddDetailRow(credentials, "用户名", EmptyOr(account.Username, "—"), account.Username, false, null, null);
            AddPasswordBlock(credentials, account);
            AddDetailRow(credentials, "网址", EmptyOr(account.Website, "—"), account.Website, false,
                string.IsNullOrEmpty(account.Website) ? null : "打开",
                string.IsNullOrEmpty(account.Website) ? (Action)null : delegate { OpenWebsite(account.Website); });
            AddDetailCard("登录凭据", credentials);

            // 联系方式
            StackPanel contact = new StackPanel();
            AddDetailRow(contact, "邮箱", EmptyOr(account.Email, "—"), account.Email, false, null, null);
            AddDetailRow(contact, "手机", EmptyOr(account.Phone, "—"), account.Phone, false, null, null);
            AddDetailCard("联系方式", contact);

            // 账号资料
            StackPanel info = new StackPanel();
            AddDetailRow(info, "分类", VaultQueries.EffectiveCategory(account), null, false, null, null);
            AddDetailRow(info, "标签", string.IsNullOrEmpty(account.Tags) ? "—" : string.Join("、", ParseTags(account.Tags)),
                account.Tags, false, null, null);
            AddDetailRow(info, "状态", status, null, false, null, null);
            AddDetailRow(info, "余额", EmptyOr(account.Balance, "—"), account.Balance, false, null, null);
            AddDetailRow(info, "收藏", account.Favorite ? "是" : "否", null, false, null, null);
            AddDetailCard("账号资料", info);

            // 日期与提醒
            StackPanel dates = new StackPanel();
            AddDetailRow(dates, "注册日期", EmptyOr(account.RegisteredDate, "—"), account.RegisteredDate, false, null, null);
            string expiryText = EmptyOr(account.ExpiryDate, "—");
            if (!string.IsNullOrEmpty(account.ExpiryDate))
            {
                int? days = VaultQueries.DaysUntilExpiry(account.ExpiryDate, DateTime.Now);
                if (days.HasValue)
                {
                    if (days.Value < 0) expiryText = account.ExpiryDate + "（已过期 " + (-days.Value) + " 天）";
                    else if (days.Value == 0) expiryText = account.ExpiryDate + "（今天到期）";
                    else expiryText = account.ExpiryDate + "（还有 " + days.Value + " 天）";
                }
            }
            AddDetailRow(dates, "到期日", expiryText, account.ExpiryDate, false, null, null);
            string reminderText = "—";
            if (!string.IsNullOrEmpty(account.ExpiryDate))
                reminderText = account.ExpiryReminderDays > 0 ? "提前 " + account.ExpiryReminderDays + " 天提醒" : "不提醒";
            AddDetailRow(dates, "到期提醒", reminderText, null, false, null, null);
            AddDetailRow(dates, "密码更新", string.IsNullOrEmpty(account.PasswordUpdatedAt) ? "—" : Ui.FormatDate(account.PasswordUpdatedAt, "—"),
                null, false, null, null);
            AddDetailRow(dates, "最近更新", string.IsNullOrEmpty(account.UpdatedAt) ? "—" : Ui.FormatDate(account.UpdatedAt, "—"),
                null, false, null, null);
            AddDetailCard("日期与提醒", dates);

            // 备注
            StackPanel notePanel = new StackPanel();
            TextBlock note = Ui.Text(string.IsNullOrEmpty(account.Notes) ? "—" : account.Notes, 13,
                string.IsNullOrEmpty(account.Notes) ? Theme.Muted : Theme.Text);
            note.TextWrapping = TextWrapping.Wrap;
            note.LineHeight = 21;
            notePanel.Children.Add(note);
            AddDetailCard("备注", notePanel);
        }

        private void AddDetailPlaceholder()
        {
            if (_detailHost == null) return;
            StackPanel empty = new StackPanel();
            empty.HorizontalAlignment = HorizontalAlignment.Stretch;
            empty.Margin = new Thickness(0, 64, 0, 0);
            TextBlock icon = Ui.Text("\uE72E", 34, Theme.BorderLight);
            icon.FontFamily = IconFont;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(icon);
            TextBlock title = Ui.Text("选择一个账号查看详情", 16, Theme.Text, true);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.TextAlignment = TextAlignment.Center;
            title.Margin = new Thickness(0, 13, 0, 6);
            empty.Children.Add(title);
            TextBlock note = Ui.Text("账号密码、联系方式、到期日和安全提醒会显示在这里。\n保险库锁定后，此面板中的内容会被清空。", 12.5, Theme.Secondary);
            note.HorizontalAlignment = HorizontalAlignment.Center;
            note.TextAlignment = TextAlignment.Center;
            note.TextWrapping = TextWrapping.Wrap;
            note.LineHeight = 21;
            empty.Children.Add(note);
            _detailHost.Children.Add(empty);
        }

        private void AddDetailCard(string title, StackPanel content)
        {
            StackPanel wrap = new StackPanel();
            TextBlock label = Ui.Text(title, 11.5, Theme.Muted, true);
            label.Margin = new Thickness(0, 0, 0, 10);
            wrap.Children.Add(label);
            wrap.Children.Add(content);
            Border card = Ui.Card(wrap, 14, "panel");
            card.Margin = new Thickness(0, 14, 0, 0);
            card.Tag = "detailCard:" + title;
            _detailHost.Children.Add(card);
        }

        private void AddDetailRow(StackPanel parent, string label, string value, string copyValue, bool mono,
            string linkText, Action linkAction)
        {
            StackPanel row = new StackPanel();
            row.Margin = new Thickness(0, 0, 0, 12);

            Grid headerRow = new Grid();
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock labelText = Ui.Text(label, 11.5, Theme.Muted);
            Grid.SetColumn(labelText, 0);
            headerRow.Children.Add(labelText);
            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            if (!string.IsNullOrEmpty(linkText) && linkAction != null)
            {
                Button link = Ui.Button(linkText, "link", 24, 11.5, delegate { if (linkAction != null) linkAction(); });
                link.Padding = new Thickness(5, 0, 5, 0);
                link.Tag = "linkField:" + label;
                buttons.Children.Add(link);
            }
            if (!string.IsNullOrEmpty(copyValue))
            {
                string localCopy = copyValue;
                Button copy = Ui.Button("复制", "link", 24, 11.5, delegate { CopyPlainText(localCopy); });
                copy.Padding = new Thickness(5, 0, 5, 0);
                copy.Tag = "copyField:" + label;
                buttons.Children.Add(copy);
            }
            if (buttons.Children.Count > 0)
            {
                Grid.SetColumn(buttons, 1);
                headerRow.Children.Add(buttons);
            }
            row.Children.Add(headerRow);
            bool empty = string.IsNullOrEmpty(value) || value == "—";
            TextBlock valueText = Ui.Text(empty ? "—" : value, 13, empty ? Theme.Muted : Theme.Text);
            valueText.TextWrapping = TextWrapping.Wrap;
            valueText.LineHeight = 20;
            if (mono) valueText.FontFamily = Theme.Mono;
            valueText.Margin = new Thickness(0, 2, 0, 0);
            row.Children.Add(valueText);
            parent.Children.Add(row);
        }

        private void AddPasswordBlock(StackPanel parent, AccountRecord account)
        {
            StackPanel block = new StackPanel();
            block.Margin = new Thickness(0, 0, 0, 12);
            bool hasPassword = !string.IsNullOrEmpty(account.Password);
            Grid headerRow = new Grid();
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock label = Ui.Text("密码", 11.5, Theme.Muted);
            headerRow.Children.Add(label);
            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            if (hasPassword)
            {
                Button toggle = Ui.Button(_revealPassword ? "隐藏" : "显示", "link", 24, 11.5,
                    delegate { ToggleRevealPassword(); });
                toggle.Padding = new Thickness(5, 0, 5, 0);
                toggle.Tag = "togglePassword";
                buttons.Children.Add(toggle);
                Button copy = Ui.Button("复制", "link", 24, 11.5, delegate { CopySecret(account.Password); });
                copy.Padding = new Thickness(5, 0, 5, 0);
                copy.Tag = "copyPassword";
                buttons.Children.Add(copy);
                Grid.SetColumn(buttons, 1);
                headerRow.Children.Add(buttons);
            }
            block.Children.Add(headerRow);

            Border box = new Border();
            box.Background = Theme.Input;
            box.BorderBrush = Theme.Border;
            box.BorderThickness = new Thickness(1);
            box.CornerRadius = new CornerRadius(8);
            box.Padding = new Thickness(11, 8, 11, 8);
            box.Margin = new Thickness(0, 3, 0, 0);
            TextBlock passwordText;
            if (!hasPassword)
                passwordText = Ui.Text("未填写密码", 12.5, Theme.Muted);
            else if (_revealPassword)
            {
                passwordText = Ui.Text(account.Password, 14, Theme.Text);
                passwordText.FontFamily = Theme.Mono;
            }
            else
            {
                passwordText = Ui.Text("••••••••••", 15, Theme.Secondary);
                passwordText.FontFamily = Theme.Mono;
            }
            passwordText.TextWrapping = TextWrapping.Wrap;
            passwordText.LineHeight = 22;
            passwordText.Tag = "passwordValue";
            AutomationProperties.SetName(passwordText, "密码");
            box.Child = passwordText;
            block.Children.Add(box);
            parent.Children.Add(block);
        }

        private void ToggleRevealPassword()
        {
            if (_busy || _mode != "vault" || string.IsNullOrEmpty(_selectedId)) return;
            _revealPassword = !_revealPassword;
            _revealPasswordFor = _selectedId;
            RefreshDetail();
        }

        // ---------------------------------------------------------------------
        // 账号操作
        // ---------------------------------------------------------------------

        private void AddAccount()
        {
            if (_busy || _mode != "vault" || !_service.IsUnlocked) return;
            AccountRecord draft = new AccountRecord();
            draft.ExpiryReminderDays = 30;
            AccountDialog dialog = new AccountDialog(draft, true, CopySecret);
            if (ShowOwnedDialog(dialog) != true || dialog.ResultRecord == null) return;
            try
            {
                AccountRecord added = _service.AddAccount(dialog.ResultRecord);
                _viewKind = "all";
                _filterCategory = "";
                _tagFilter = "";
                ClearSearchText();
                _selectedId = added != null ? added.Id : null;
                _revealPasswordFor = null;
                _revealPassword = false;
                RefreshAllVault();
                ShowToast("账号已添加", "ok");
            }
            catch (Exception ex)
            {
                AppLog.Error("保存账号失败", ex);
                InfoDialog("无法保存账号", FriendlyError(ex, "保存账号失败"));
            }
        }

        private void EditSelected(AccountRecord account)
        {
            if (_busy || _mode != "vault" || account == null || account.IsDeleted) return;
            AccountDialog dialog = new AccountDialog(account.Clone(), false, CopySecret);
            if (ShowOwnedDialog(dialog) != true || dialog.ResultRecord == null) return;
            try
            {
                AccountRecord updated = _service.UpdateAccount(dialog.ResultRecord);
                _selectedId = updated != null ? updated.Id : account.Id;
                _revealPasswordFor = null;
                _revealPassword = false;
                RefreshAllVault();
                ShowToast("账号已更新", "ok");
            }
            catch (Exception ex)
            {
                AppLog.Error("更新账号失败", ex);
                InfoDialog("无法保存修改", FriendlyError(ex, "保存修改失败"));
            }
        }

        private void ToggleFavorite(AccountRecord account)
        {
            if (_busy || _mode != "vault" || account == null || account.IsDeleted) return;
            try
            {
                _service.SetFavorite(account.Id, !account.Favorite);
                RefreshAllVault();
                ShowToast(account.Favorite ? "已取消收藏" : "已加入收藏", "ok");
            }
            catch (Exception ex)
            {
                AppLog.Error("更新收藏状态失败", ex);
                ShowToast("无法更新收藏状态", "error");
            }
        }

        private void MoveToTrash(AccountRecord account)
        {
            if (_busy || _mode != "vault" || account == null || account.IsDeleted) return;
            bool confirmed = ConfirmDialog("移入回收站",
                "确定将“" + account.DisplayName + "”移入回收站吗？\n你可以在回收站中恢复它。",
                "移入回收站", false, "取消");
            if (!confirmed) return;
            try
            {
                _service.MoveToTrash(account.Id);
                _revealPasswordFor = null;
                _revealPassword = false;
                RefreshAllVault();
                ShowToast("已移入回收站", "ok");
            }
            catch (Exception ex)
            {
                AppLog.Error("移入回收站失败", ex);
                InfoDialog("无法移入回收站", FriendlyError(ex, "移入回收站失败"));
            }
        }

        private void RestoreAccount(AccountRecord account)
        {
            if (_busy || _mode != "vault" || account == null) return;
            try
            {
                _service.RestoreFromTrash(account.Id);
                _selectedId = account.Id;
                RefreshAllVault();
                ShowToast("账号已恢复", "ok");
            }
            catch (Exception ex)
            {
                AppLog.Error("恢复账号失败", ex);
                InfoDialog("无法恢复账号", FriendlyError(ex, "恢复账号失败"));
            }
        }

        private void DeleteForever(AccountRecord account)
        {
            if (_busy || _mode != "vault" || account == null) return;
            bool confirmed = ConfirmDialog("彻底删除账号",
                "确定要彻底删除“" + account.DisplayName + "”吗？\n此操作无法撤销，账号和密码会从保险库中永久移除。",
                "彻底删除", true, "取消");
            if (!confirmed) return;
            try
            {
                _service.DeletePermanently(account.Id);
                _revealPasswordFor = null;
                _revealPassword = false;
                _selectedId = null;
                RefreshAllVault();
                ShowToast("账号已彻底删除", "ok");
            }
            catch (Exception ex)
            {
                AppLog.Error("彻底删除账号失败", ex);
                InfoDialog("无法删除账号", FriendlyError(ex, "彻底删除账号失败"));
            }
        }

        private void EmptyTrash()
        {
            if (_busy || _mode != "vault") return;
            int count = 0;
            List<AccountRecord> all = _service.GetAccounts();
            for (int i = 0; i < all.Count; i++) if (all[i].IsDeleted) count++;
            if (count == 0) return;
            bool confirmed = ConfirmDialog("清空回收站",
                "确定要彻底删除回收站中的 " + count + " 个账号吗？\n此操作无法撤销，删除后无法找回。",
                "清空回收站", true, "取消");
            if (!confirmed) return;
            try
            {
                _service.EmptyTrash();
                _selectedId = null;
                _revealPasswordFor = null;
                _revealPassword = false;
                RefreshAllVault();
                ShowToast("回收站已清空", "ok");
            }
            catch (Exception ex)
            {
                AppLog.Error("清空回收站失败", ex);
                InfoDialog("无法清空回收站", FriendlyError(ex, "清空回收站失败"));
            }
        }

        private void OpenWebsite(string rawUrl)
        {
            string url = (rawUrl ?? "").Trim();
            if (url.Length == 0) return;
            if (url.IndexOf("://", StringComparison.Ordinal) < 0) url = "https://" + url;
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                ShowToast("网址格式无法识别，未打开链接", "error");
                return;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = uri.AbsoluteUri;
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch (Exception ex)
            {
                AppLog.Warn("无法打开网址：" + ex.Message);
                ShowToast("无法打开网址", "error");
            }
        }

        // ---------------------------------------------------------------------
        // 加密备份导出 / 恢复
        // ---------------------------------------------------------------------

        private void ExportBackup()
        {
            if (_busy || _mode != "vault" || !_service.IsUnlocked) return;
            SaveFileDialog dialog = new SaveFileDialog();
            dialog.Title = "导出加密备份";
            dialog.Filter = "AccountVault 加密备份 (*.avault)|*.avault|所有文件 (*.*)|*.*";
            dialog.DefaultExt = ".avault";
            dialog.AddExtension = true;
            dialog.FileName = "AccountVault-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".avault";
            try
            {
                AppPaths.EnsureDataDir();
                dialog.InitialDirectory = Directory.Exists(AppPaths.BackupsDir) ? AppPaths.BackupsDir : AppPaths.DataDir;
            }
            catch { }
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                _service.ExportEncryptedBackup(dialog.FileName);
                ShowToast("加密备份已导出：" + Path.GetFileName(dialog.FileName), "ok");
            }
            catch (Exception ex)
            {
                AppLog.Error("导出加密备份失败", ex);
                InfoDialog("导出备份失败", FriendlyError(ex, "导出备份失败"));
            }
        }

        private async void RestoreBackupAsync()
        {
            if (_busy || _mode != "vault" || !_service.IsUnlocked) return;
            OpenFileDialog open = new OpenFileDialog();
            open.Title = "选择 AccountVault 加密备份";
            open.Filter = "AccountVault 加密备份 (*.avault)|*.avault|所有文件 (*.*)|*.*";
            open.CheckFileExists = true;
            try
            {
                if (Directory.Exists(AppPaths.BackupsDir)) open.InitialDirectory = AppPaths.BackupsDir;
                else open.InitialDirectory = AppPaths.DataDir;
            }
            catch { }
            if (open.ShowDialog(this) != true) return;
            string path = open.FileName;
            string password = AskPasswordDialog("恢复加密备份",
                "备份文件：" + Path.GetFileName(path) + "\n请输入创建这个备份时的主密码。", "继续");
            if (password == null) return;

            bool valid = false;
            string error = null;
            SetBusy(true, "正在验证备份密码…\n正在用 PBKDF2 派生密钥，请稍候。");
            try { valid = await Task.Run(delegate { return VaultService.VerifyBackup(path, password); }); }
            catch (Exception ex)
            {
                AppLog.Error("读取或验证备份失败", ex);
                error = FriendlyError(ex, "无法读取备份文件");
            }
            SetBusy(false);
            if (!string.IsNullOrEmpty(error))
            {
                InfoDialog("无法读取备份", error);
                return;
            }
            if (!valid)
            {
                InfoDialog("备份密码不正确", "无法用这个主密码验证这个备份文件。请确认输入的是创建该备份时的主密码。");
                return;
            }
            bool confirmed = ConfirmDialog("从备份恢复",
                "将用所选备份替换当前保险库，当前内容会保留为 vault.avault.bak。\n\n恢复后立即解锁的是备份中的内容；以后请用这个备份当时的主密码解锁。",
                "恢复并替换当前库", true, "取消");
            if (!confirmed) return;

            bool restored = false;
            error = null;
            SetBusy(true, "正在恢复加密备份…\n正在验证并解密备份文件，请稍候。");
            try { restored = await Task.Run(delegate { return _service.RestoreBackup(path, password); }); }
            catch (Exception ex)
            {
                AppLog.Error("从备份恢复失败", ex);
                error = FriendlyError(ex, "恢复备份失败");
            }
            SetBusy(false);
            if (!string.IsNullOrEmpty(error))
            {
                InfoDialog("恢复备份失败", error);
                return;
            }
            if (!restored)
            {
                InfoDialog("备份密码不正确", "无法用这个主密码恢复备份。");
                return;
            }
            ClearSensitiveScreenFields();
            ShowVault();
            ShowToast("已从加密备份恢复", "ok");
            InfoDialog("备份已恢复", "当前窗口现在显示的是备份中的账号。下次启动时，请用这个备份当时的主密码解锁。");
            if (_searchBox != null) FocusLater(_searchBox);
        }

        // ---------------------------------------------------------------------
        // 通用小工具
        // ---------------------------------------------------------------------

        private static string EmptyOr(string value, string fallback)
        {
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        private static List<string> ParseTags(string tags)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrWhiteSpace(tags)) return result;
            string[] pieces = tags.Split(new char[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pieces.Length; i++)
            {
                string value = pieces[i].Trim();
                if (value.Length > 0 && seen.Add(value)) result.Add(value);
            }
            return result;
        }

        private static bool HasTag(AccountRecord account, string wanted)
        {
            if (account == null || string.IsNullOrEmpty(wanted)) return false;
            List<string> tags = ParseTags(account.Tags);
            for (int i = 0; i < tags.Count; i++)
                if (string.Equals(tags[i], wanted, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static int HashText(string value, int seed)
        {
            int hash = 17 + seed * 31;
            if (!string.IsNullOrEmpty(value))
                for (int i = 0; i < value.Length; i++) hash = unchecked(hash * 31 + (int)value[i]);
            return hash & 0x7fffffff;
        }

        private static void PalettePair(int index, out Brush foreground, out Brush background)
        {
            int slot = Math.Abs(index) % 5;
            if (slot == 0) { foreground = Theme.Accent; background = Theme.AccentDim; }
            else if (slot == 1) { foreground = Theme.Purple; background = Theme.PurpleDim; }
            else if (slot == 2) { foreground = Theme.Warning; background = Theme.WarningDim; }
            else if (slot == 3) { foreground = Theme.Info; background = Theme.SuccessDim; }
            else { foreground = Theme.Danger; background = Theme.DangerDim; }
        }

        private static string AvatarInitial(string platform)
        {
            string value = (platform ?? "").Trim();
            if (value.Length == 0) return "?";
            return value.Substring(0, 1).ToUpperInvariant();
        }

        private Border BuildAvatar(string platform, double size, double radius, double fontSize)
        {
            Brush fg, bg;
            PalettePair(HashText(platform ?? "", 7), out fg, out bg);
            Border avatar = new Border();
            avatar.Width = size;
            avatar.Height = size;
            avatar.CornerRadius = new CornerRadius(radius);
            avatar.Background = bg;
            avatar.BorderBrush = fg;
            avatar.BorderThickness = new Thickness(1);
            avatar.VerticalAlignment = VerticalAlignment.Center;
            TextBlock letter = Ui.Text(AvatarInitial(platform), fontSize, fg, true);
            letter.HorizontalAlignment = HorizontalAlignment.Center;
            letter.VerticalAlignment = VerticalAlignment.Center;
            avatar.Child = letter;
            return avatar;
        }

        private Border CategoryChip(string category)
        {
            string value = string.IsNullOrEmpty(category) ? "未分类" : category;
            Brush fg, bg;
            PalettePair(HashText(value, 11), out fg, out bg);
            return Ui.Chip(value, fg, bg);
        }

        private static Border StatusBadge(string status)
        {
            string value = string.IsNullOrEmpty(status) ? "正常" : status.Trim();
            string kind = "info";
            if (value == "正常" || value == "活跃" || value == "可用") kind = "success";
            else if (value == "停用" || value == "注销" || value == "封禁") kind = "danger";
            else if (value == "冻结" || value == "待验证") kind = "warning";
            return Ui.Badge(value, kind);
        }
    }
}


