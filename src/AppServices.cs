using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AccountVault
{
    /// <summary>集中管理数据目录。可用 ACCOUNTVAULT_DATA_DIR 覆盖，方便测试与便携使用。</summary>
    public static class AppPaths
    {
        public const string DataDirEnvironmentVariable = "ACCOUNTVAULT_DATA_DIR";
        public const string VaultFileName = "vault.avault";
        public const string SettingsFileName = "settings.json";
        public const string LogFileName = "AccountVault.log";

        private static readonly object ResolutionLock = new object();
        private static string _resolvedDefaultDir;

        public static string DataDir
        {
            get
            {
                string overridden = Environment.GetEnvironmentVariable(DataDirEnvironmentVariable);
                if (!string.IsNullOrWhiteSpace(overridden)) return Path.GetFullPath(overridden.Trim());
                lock (ResolutionLock)
                {
                    if (_resolvedDefaultDir == null) _resolvedDefaultDir = ResolveDefaultDataDir();
                    return _resolvedDefaultDir;
                }
            }
        }

        /// <summary>
        /// 选择默认数据目录。若程序是从低完整性（Low Integrity）的位置启动的，Windows 不允许它
        /// 在普通 %LOCALAPPDATA% 下新建目录；此时退回同为用户专属、但允许低完整性进程写入的
        /// %USERPROFILE%\AppData\LocalLow。已有保险库优先沿用其所在目录，避免不同启动方式看到不同库。
        /// </summary>
        private static string ResolveDefaultDataDir()
        {
            string localBase = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string local = Path.Combine(localBase, "AccountVault");
            string parent = Path.GetDirectoryName(localBase);
            string low = string.IsNullOrEmpty(parent) ? null : Path.Combine(parent, "LocalLow", "AccountVault");

            if (File.Exists(Path.Combine(local, VaultFileName))) return local;
            if (!string.IsNullOrEmpty(low) && File.Exists(Path.Combine(low, VaultFileName))) return low;
            if (CanWriteDirectory(local)) return local;
            if (!string.IsNullOrEmpty(low) && CanWriteDirectory(low)) return low;
            return local;
        }

        private static bool CanWriteDirectory(string directory)
        {
            string probe = null;
            try
            {
                Directory.CreateDirectory(directory);
                probe = Path.Combine(directory, ".write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (FileStream stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.WriteByte(0);
                }
                File.Delete(probe);
                return true;
            }
            catch
            {
                if (probe != null)
                {
                    try { File.Delete(probe); } catch { }
                }
                return false;
            }
        }

        public static string VaultFile { get { return Path.Combine(DataDir, VaultFileName); } }
        public static string SettingsFile { get { return Path.Combine(DataDir, SettingsFileName); } }
        public static string LogFile { get { return Path.Combine(DataDir, LogFileName); } }
        public static string BackupsDir { get { return Path.Combine(DataDir, "backups"); } }

        public static void EnsureDataDir()
        {
            Directory.CreateDirectory(DataDir);
        }

        public static string NormalizeFullPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("路径不能为空。", "path");
            return Path.GetFullPath(path.Trim());
        }
    }

    /// <summary>轻量本地日志。绝不记录主密码、恢复密钥、账号密码或解密后的载荷。</summary>
    public static class AppLog
    {
        private static readonly object Gate = new object();
        private const long MaxBytes = 512 * 1024;

        public static void Info(string message)
        {
            Write("INFO", message, null);
        }

        public static void Warn(string message)
        {
            Write("WARN", message, null);
        }

        public static void Error(string message, Exception ex)
        {
            Write("ERROR", message, ex);
        }

        private static void Write(string level, string message, Exception ex)
        {
            try
            {
                lock (Gate)
                {
                    AppPaths.EnsureDataDir();
                    string path = AppPaths.LogFile;
                    RotateIfNeeded(path);
                    StringBuilder line = new StringBuilder();
                    line.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
                        .Append("] [").Append(level).Append("] ").Append(message ?? "");
                    if (ex != null)
                    {
                        line.Append(" | ").Append(ex.GetType().Name).Append(": ").Append(ex.Message);
                    }
                    line.AppendLine();
                    File.AppendAllText(path, line.ToString(), new UTF8Encoding(false));
                }
            }
            catch
            {
                // 日志失败不应阻断桌面应用；有意不把异常内容冒泡到 UI。
            }
        }

        private static void RotateIfNeeded(string path)
        {
            if (!File.Exists(path)) return;
            FileInfo info = new FileInfo(path);
            if (info.Length < MaxBytes) return;
            string backup = path + ".1";
            if (File.Exists(backup)) File.Delete(backup);
            File.Move(path, backup);
        }
    }

    /// <summary>读写非敏感的应用偏好（自动锁定时长、剪贴板清除时长、关闭行为）。</summary>
    public static class SettingsStore
    {
        public static AppSettings Load()
        {
            try
            {
                string path = AppPaths.SettingsFile;
                if (!File.Exists(path)) return new AppSettings();
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                AppSettings settings = serializer.Deserialize<AppSettings>(json);
                if (settings == null) return new AppSettings();
                return settings.Normalized();
            }
            catch (Exception ex)
            {
                AppLog.Warn("读取设置失败，已使用默认设置：" + ex.Message);
                return new AppSettings();
            }
        }

        public static void Save(AppSettings settings)
        {
            AppSettings normalized = (settings ?? new AppSettings()).Normalized();
            AppPaths.EnsureDataDir();
            string path = AppPaths.SettingsFile;
            string tmp = path + ".tmp";
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            File.WriteAllText(tmp, serializer.Serialize(normalized), new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
            else
            {
                File.Move(tmp, path);
            }
        }
    }
}
