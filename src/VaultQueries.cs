using System;
using System.Collections.Generic;

namespace AccountVault
{
    public class SecurityWarning
    {
        public string Kind { get; set; }
        public string Severity { get; set; }
        public string AccountId { get; set; }
        public string Platform { get; set; }
        public string Username { get; set; }
        public string Message { get; set; }
    }

    public class SecurityReport
    {
        public List<SecurityWarning> Items { get; set; }

        public SecurityReport()
        {
            Items = new List<SecurityWarning>();
        }

        public int Count(string kind)
        {
            int count = 0;
            for (int i = 0; i < Items.Count; i++) if (Items[i].Kind == kind) count++;
            return count;
        }

        public int WeakCount { get { return Count("weak"); } }
        public int ReusedCount { get { return Count("reused"); } }
        public int StaleCount { get { return Count("stale"); } }
        public int ExpiringCount { get { return Count("expiring"); } }
        public int ExpiredCount { get { return Count("expired"); } }
    }

    /// <summary>纯本地查询：搜索、筛选、排序和规则型安全提醒。无网络、无遥测。</summary>
    public static class VaultQueries
    {
        public const int StalePasswordDays = 180;

        public static List<AccountRecord> FilterAndSort(IEnumerable<AccountRecord> accounts, bool deleted,
            string query, bool favoritesOnly, string category, string sort)
        {
            List<AccountRecord> result = new List<AccountRecord>();
            if (accounts == null) return result;
            string normalizedQuery = (query ?? "").Trim().ToLowerInvariant();
            string[] tokens = normalizedQuery.Length == 0
                ? new string[0]
                : normalizedQuery.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (AccountRecord account in accounts)
            {
                if (account == null || account.IsDeleted != deleted) continue;
                if (favoritesOnly && !account.Favorite) continue;
                if (category != null && !string.Equals(EffectiveCategory(account), category, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (tokens.Length > 0)
                {
                    string haystack = BuildHaystack(account);
                    bool allMatch = true;
                    for (int i = 0; i < tokens.Length; i++)
                    {
                        if (haystack.IndexOf(tokens[i], StringComparison.Ordinal) < 0) { allMatch = false; break; }
                    }
                    if (!allMatch) continue;
                }
                result.Add(account);
            }
            string mode = sort ?? "updated_desc";
            result.Sort(delegate(AccountRecord a, AccountRecord b)
            {
                int comparison;
                if (mode == "platform_asc")
                {
                    comparison = string.Compare(a.Platform, b.Platform, StringComparison.OrdinalIgnoreCase);
                    if (comparison != 0) return comparison;
                    return string.Compare(a.Username, b.Username, StringComparison.OrdinalIgnoreCase);
                }
                if (mode == "password_oldest")
                {
                    comparison = CompareDatesAscendingForMissingLast(a.PasswordUpdatedAt, b.PasswordUpdatedAt);
                    if (comparison != 0) return comparison;
                }
                else if (mode == "expiry_asc")
                {
                    comparison = CompareExpiryAscendingForMissingLast(a.ExpiryDate, b.ExpiryDate);
                    if (comparison != 0) return comparison;
                }
                else
                {
                    comparison = CompareDatesDescending(a.UpdatedAt, b.UpdatedAt);
                    if (comparison != 0) return comparison;
                }
                comparison = string.Compare(a.Platform, b.Platform, StringComparison.OrdinalIgnoreCase);
                if (comparison != 0) return comparison;
                return string.Compare(a.Id, b.Id, StringComparison.Ordinal);
            });
            return result;
        }

        public static string EffectiveCategory(AccountRecord account)
        {
            if (account == null) return "未分类";
            string value = (account.Category ?? "").Trim();
            return value.Length == 0 ? "未分类" : value;
        }

        private static string BuildHaystack(AccountRecord a)
        {
            string[] fields = new string[] {
                a.Platform, a.Username, a.Email, a.Phone, a.Website, a.Category, a.Tags,
                a.Notes, a.Status, a.Balance, a.RegisteredDate, a.ExpiryDate
            };
            return string.Join("\n", fields).ToLowerInvariant();
        }

        private static int CompareDatesDescending(string left, string right)
        {
            DateTime a, b;
            bool hasA = IsoTime.TryParse(left, out a);
            bool hasB = IsoTime.TryParse(right, out b);
            if (hasA && hasB) return b.ToUniversalTime().CompareTo(a.ToUniversalTime());
            if (hasA) return -1;
            if (hasB) return 1;
            return 0;
        }

        private static int CompareDatesAscendingForMissingLast(string left, string right)
        {
            DateTime a, b;
            bool hasA = IsoTime.TryParse(left, out a);
            bool hasB = IsoTime.TryParse(right, out b);
            if (hasA && hasB) return a.ToUniversalTime().CompareTo(b.ToUniversalTime());
            if (hasA) return -1;
            if (hasB) return 1;
            return 0;
        }

        private static int CompareExpiryAscendingForMissingLast(string left, string right)
        {
            DateTime a, b;
            bool hasA = IsoTime.TryParseDateOnly(left, out a);
            bool hasB = IsoTime.TryParseDateOnly(right, out b);
            if (hasA && hasB) return a.CompareTo(b);
            if (hasA) return -1;
            if (hasB) return 1;
            return 0;
        }

        public static int? DaysUntilExpiry(string expiryDate, DateTime nowLocal)
        {
            DateTime expiry;
            if (!IsoTime.TryParseDateOnly(expiryDate, out expiry)) return null;
            return (int)(expiry.Date - nowLocal.Date).TotalDays;
        }

        public static SecurityReport Analyze(IEnumerable<AccountRecord> accounts, DateTime nowLocal)
        {
            SecurityReport report = new SecurityReport();
            if (accounts == null) return report;
            List<AccountRecord> active = new List<AccountRecord>();
            foreach (AccountRecord account in accounts)
                if (account != null && !account.IsDeleted) active.Add(account);
            Dictionary<string, int> passwordCounts = CountPasswordUsage(active);
            for (int i = 0; i < active.Count; i++)
                report.Items.AddRange(BuildWarnings(active[i], active, nowLocal, passwordCounts));
            return report;
        }

        public static List<SecurityWarning> GetWarnings(AccountRecord account, IEnumerable<AccountRecord> allAccounts,
            DateTime nowLocal)
        {
            List<SecurityWarning> result = new List<SecurityWarning>();
            if (account == null || account.IsDeleted) return result;
            List<AccountRecord> active = new List<AccountRecord>();
            if (allAccounts != null)
                foreach (AccountRecord a in allAccounts)
                    if (a != null && !a.IsDeleted) active.Add(a);
            bool found = false;
            for (int i = 0; i < active.Count; i++)
                if (active[i].Id == account.Id) { found = true; break; }
            if (!found) active.Add(account);
            return BuildWarnings(account, active, nowLocal, CountPasswordUsage(active));
        }

        private static Dictionary<string, int> CountPasswordUsage(List<AccountRecord> active)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < active.Count; i++)
            {
                string pw = active[i].Password ?? "";
                if (pw.Length == 0) continue;
                int count;
                counts.TryGetValue(pw, out count);
                counts[pw] = count + 1;
            }
            return counts;
        }

        private static List<SecurityWarning> BuildWarnings(AccountRecord account, List<AccountRecord> active,
            DateTime nowLocal, Dictionary<string, int> passwordCounts)
        {
            List<SecurityWarning> warnings = new List<SecurityWarning>();
            string password = account.Password ?? "";
            if (password.Length > 0)
            {
                StrengthInfo strength = PasswordTools.AssessStrength(password);
                if (strength.Score <= 1)
                    warnings.Add(Warning(account, "weak", "warning", "密码强度弱，建议改用更长的随机密码。"));
                int reuseCount;
                passwordCounts.TryGetValue(password, out reuseCount);
                if (reuseCount > 1)
                    warnings.Add(Warning(account, "reused", "warning",
                        "与另外 " + (reuseCount - 1) + " 个账号共用同一密码，建议每个账号使用独立密码。"));
                DateTime passwordChanged;
                bool hasTime = IsoTime.TryParse(account.PasswordUpdatedAt, out passwordChanged);
                if (!hasTime) hasTime = IsoTime.TryParse(account.UpdatedAt, out passwordChanged);
                if (hasTime)
                {
                    TimeSpan age = nowLocal.ToUniversalTime() - passwordChanged.ToUniversalTime();
                    if (age.TotalDays > StalePasswordDays)
                        warnings.Add(Warning(account, "stale", "warning",
                            "密码已 " + (int)age.TotalDays + " 天未更新（超过 " + StalePasswordDays + " 天）。"));
                }
            }
            int? days = DaysUntilExpiry(account.ExpiryDate, nowLocal);
            if (days.HasValue)
            {
                int reminder = account.ExpiryReminderDays < 0 ? 0 : account.ExpiryReminderDays;
                if (days.Value < 0)
                    warnings.Add(Warning(account, "expired", "danger", "账号已过期 " + (-days.Value) + " 天。"));
                else if (days.Value <= reminder)
                    warnings.Add(Warning(account, "expiring", "warning",
                        days.Value == 0 ? "账号今天到期。" : "账号将在 " + days.Value + " 天后到期。"));
            }
            return warnings;
        }

        private static SecurityWarning Warning(AccountRecord account, string kind, string severity, string message)
        {
            SecurityWarning warning = new SecurityWarning();
            warning.Kind = kind;
            warning.Severity = severity;
            warning.AccountId = account.Id;
            warning.Platform = account.Platform;
            warning.Username = account.Username;
            warning.Message = message;
            return warning;
        }
    }
}
