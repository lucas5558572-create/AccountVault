using System;
using System.Collections.Generic;
using System.Globalization;

namespace AccountVault
{
    /// <summary>一条账号台账记录。所有日期均为可排序的 ISO 字符串或 yyyy-MM-dd。</summary>
    public class AccountRecord
    {
        public string Id { get; set; }
        public string Platform { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
        public string Phone { get; set; }
        public string Email { get; set; }
        public string Website { get; set; }
        public string Category { get; set; }
        public string Tags { get; set; }
        public string Notes { get; set; }
        public string RegisteredDate { get; set; }
        public string ExpiryDate { get; set; }
        public int ExpiryReminderDays { get; set; }
        public string Status { get; set; }
        public string Balance { get; set; }
        public bool Favorite { get; set; }
        public bool IsDeleted { get; set; }
        public string DeletedAt { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }
        public string PasswordUpdatedAt { get; set; }

        public AccountRecord()
        {
            Id = "";
            Platform = "";
            Username = "";
            Password = "";
            Phone = "";
            Email = "";
            Website = "";
            Category = "";
            Tags = "";
            Notes = "";
            RegisteredDate = "";
            ExpiryDate = "";
            ExpiryReminderDays = 30;
            Status = "正常";
            Balance = "";
            DeletedAt = "";
            CreatedAt = "";
            UpdatedAt = "";
            PasswordUpdatedAt = "";
        }

        public AccountRecord Clone()
        {
            return (AccountRecord)MemberwiseClone();
        }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(Platform) && !string.IsNullOrEmpty(Username))
                    return Platform + " · " + Username;
                if (!string.IsNullOrEmpty(Platform)) return Platform;
                return "未命名账号";
            }
        }
    }

    /// <summary>最终以加密载荷保存的内容。以后增加元数据时可扩展 Note。</summary>
    public class VaultPayload
    {
        public List<AccountRecord> Accounts { get; set; }
        public string Note { get; set; }

        public VaultPayload()
        {
            Accounts = new List<AccountRecord>();
            Note = "";
        }
    }

    /// <summary>明文应用设置，只保存非敏感偏好，位于数据目录 settings.json。</summary>
    public class AppSettings
    {
        public int AutoLockMinutes { get; set; }
        public int ClipboardClearSeconds { get; set; }
        public bool CloseToTray { get; set; }
        /// <summary>已说明关闭时锁定并最小化到托盘；旧设置缺省 false，首次关闭时展示。</summary>
        public bool CloseToTrayHintShown { get; set; }

        public AppSettings()
        {
            AutoLockMinutes = 5;
            ClipboardClearSeconds = 30;
            CloseToTray = true;
            CloseToTrayHintShown = false;
        }

        public AppSettings Clone()
        {
            return (AppSettings)MemberwiseClone();
        }

        public AppSettings Normalized()
        {
            AppSettings copy = Clone();
            if (copy.AutoLockMinutes != 1 && copy.AutoLockMinutes != 3 && copy.AutoLockMinutes != 5 &&
                copy.AutoLockMinutes != 10 && copy.AutoLockMinutes != 15 && copy.AutoLockMinutes != 30)
                copy.AutoLockMinutes = 5;
            if (copy.ClipboardClearSeconds != 0 && copy.ClipboardClearSeconds != 15 &&
                copy.ClipboardClearSeconds != 30 && copy.ClipboardClearSeconds != 60 &&
                copy.ClipboardClearSeconds != 90)
                copy.ClipboardClearSeconds = 30;
            return copy;
        }

        public static bool IsValidAutoLock(int minutes)
        {
            return minutes == 1 || minutes == 3 || minutes == 5 || minutes == 10 ||
                   minutes == 15 || minutes == 30;
        }

        public static bool IsValidClipboardSeconds(int seconds)
        {
            return seconds == 0 || seconds == 15 || seconds == 30 || seconds == 60 || seconds == 90;
        }
    }

    /// <summary>用主密码或恢复密钥包裹数据密钥的槽位。</summary>
    public class KeySlot
    {
        public string Salt { get; set; }
        public string IV { get; set; }
        public string Ciphertext { get; set; }
        public string Mac { get; set; }

        public KeySlot()
        {
            Salt = "";
            IV = "";
            Ciphertext = "";
            Mac = "";
        }
    }

    /// <summary>AES-256-CBC + HMAC-SHA256 加密的载荷容器。</summary>
    public class EncryptedBlob
    {
        public string IV { get; set; }
        public string Ciphertext { get; set; }
        public string Mac { get; set; }

        public EncryptedBlob()
        {
            IV = "";
            Ciphertext = "";
            Mac = "";
        }
    }

    /// <summary>vault.avault 的 JSON 外层格式。密钥槽的盐/IV/密文/MAC 均为 Base64。</summary>
    public class VaultEnvelope
    {
        public int Version { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }
        public int Iterations { get; set; }
        public KeySlot PasswordSlot { get; set; }
        public KeySlot RecoverySlot { get; set; }
        public EncryptedBlob Payload { get; set; }

        public VaultEnvelope()
        {
            Version = 1;
            CreatedAt = "";
            UpdatedAt = "";
            Iterations = 600000;
            PasswordSlot = new KeySlot();
            RecoverySlot = new KeySlot();
            Payload = new EncryptedBlob();
        }
    }

    public class VaultException : Exception
    {
        public VaultException(string message) : base(message) { }
        public VaultException(string message, Exception inner) : base(message, inner) { }
    }

    public class VaultAuthenticationException : VaultException
    {
        public VaultAuthenticationException(string message) : base(message) { }
    }

    public class VaultFormatException : VaultException
    {
        public VaultFormatException(string message) : base(message) { }
    }

    public static class IsoTime
    {
        public static string Now()
        {
            return DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        }

        public static string FromUtc(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
        }

        public static bool TryParse(string text, out DateTime value)
        {
            value = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(text)) return false;
            return DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out value);
        }

        public static string LocalDisplay(string iso, string fallback)
        {
            DateTime value;
            if (!TryParse(iso, out value)) return fallback;
            return value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static bool TryParseDateOnly(string text, out DateTime value)
        {
            value = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(text)) return false;
            return DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out value);
        }
    }
}
