using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AccountVault
{
    /// <summary>
    /// 账号保险库服务：管理加密文件、锁定状态与账号台账变更。
    /// 所有账号密码只存在于加密载荷解密后的内存、以及由 UI 主动复制到剪贴板的内容中。
    /// </summary>
    public class VaultService : IDisposable
    {
        private readonly object _gate = new object();
        private readonly JavaScriptSerializer _serializer;
        private readonly string _vaultPath;
        private readonly int _newVaultIterations;
        private byte[] _dataKey;
        private VaultPayload _payload;
        private VaultEnvelope _envelope;

        public VaultService() : this(AppPaths.VaultFile, VaultCrypto.DefaultIterations) { }

        public VaultService(string vaultPath) : this(vaultPath, VaultCrypto.DefaultIterations) { }

        public VaultService(string vaultPath, int iterationsForNewVault)
        {
            _vaultPath = AppPaths.NormalizeFullPath(vaultPath);
            VaultCrypto.ValidateIterations(iterationsForNewVault);
            _newVaultIterations = iterationsForNewVault;
            _serializer = new JavaScriptSerializer();
            _serializer.MaxJsonLength = int.MaxValue;
        }

        public string VaultPath { get { return _vaultPath; } }
        public string BackupPath { get { return _vaultPath + ".bak"; } }

        public bool VaultExists { get { return File.Exists(_vaultPath); } }

        public bool IsUnlocked
        {
            get
            {
                lock (_gate) return _dataKey != null && _payload != null;
            }
        }

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        // ------------------------------------------------------------------ 建库 / 解锁 / 锁定

        /// <summary>创建新库。成功后处于解锁状态，并返回仅此一次明文展示的格式化恢复密钥。</summary>
        public bool CreateNewVault(string masterPassword, out string formattedRecoveryCode)
        {
            ValidateNewPassword(masterPassword);
            formattedRecoveryCode = null;
            lock (_gate)
            {
                if (File.Exists(_vaultPath)) throw new InvalidOperationException("已存在保险库文件，无法重复创建。");
                string recoveryRaw = PasswordTools.GenerateRecoveryCodeRaw();
                byte[] key = VaultCrypto.CreateDataKey();
                VaultPayload payload = new VaultPayload();
                byte[] plaintext = SerializePayload(payload);
                VaultEnvelope envelope = VaultCrypto.CreateEnvelope(masterPassword, recoveryRaw, key, plaintext,
                    _newVaultIterations, DateTime.UtcNow);
                Array.Clear(plaintext, 0, plaintext.Length);
                string dir = Path.GetDirectoryName(_vaultPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                WriteEnvelopeAtomic(envelope, false);
                _dataKey = key;
                _payload = payload;
                _envelope = envelope;
                formattedRecoveryCode = PasswordTools.FormatRecoveryCode(recoveryRaw);
                AppLog.Info("已创建新的本地账号保险库。");
                return true;
            }
        }

        /// <summary>用主密码解锁；密码错误返回 false，文件损坏抛出 VaultException。</summary>
        public bool Unlock(string masterPassword)
        {
            if (masterPassword == null) masterPassword = "";
            lock (_gate)
            {
                VaultEnvelope env = ReadEnvelopeFrom(_vaultPath);
                byte[] key;
                try
                {
                    key = VaultCrypto.UnwrapDataKey(env.PasswordSlot, masterPassword, "password", env.Iterations);
                }
                catch (VaultAuthenticationException)
                {
                    return false;
                }
                VaultPayload payload;
                try
                {
                    payload = DecryptEnvelopePayload(env, key);
                }
                catch
                {
                    Array.Clear(key, 0, key.Length);
                    throw;
                }
                ReplaceState(env, key, payload);
                AppLog.Info("保险库已解锁。");
                return true;
            }
        }

        public void Lock()
        {
            lock (_gate)
            {
                if (_dataKey != null) Array.Clear(_dataKey, 0, _dataKey.Length);
                _dataKey = null;
                _payload = null;
                _envelope = null;
            }
        }

        public void Dispose()
        {
            Lock();
        }

        private void ReplaceState(VaultEnvelope env, byte[] key, VaultPayload payload)
        {
            if (_dataKey != null) Array.Clear(_dataKey, 0, _dataKey.Length);
            _envelope = env;
            _dataKey = key;
            _payload = payload;
        }

        // ------------------------------------------------------------------ 账号台账 CRUD

        /// <summary>返回账号的副本（包含回收站内账号）。调用前需已解锁。</summary>
        public List<AccountRecord> GetAccounts()
        {
            lock (_gate)
            {
                EnsureUnlocked();
                List<AccountRecord> result = new List<AccountRecord>(_payload.Accounts.Count);
                for (int i = 0; i < _payload.Accounts.Count; i++) result.Add(_payload.Accounts[i].Clone());
                return result;
            }
        }

        public AccountRecord GetAccount(string id)
        {
            lock (_gate)
            {
                EnsureUnlocked();
                AccountRecord found = FindAccount(_payload, id);
                return found == null ? null : found.Clone();
            }
        }

        public AccountRecord AddAccount(AccountRecord draft)
        {
            if (draft == null) throw new ArgumentNullException("draft");
            lock (_gate)
            {
                EnsureUnlocked();
                string now = IsoTime.Now();
                AccountRecord record = draft.Clone();
                PrepareForSave(record, true, existing: null, now: now);
                MutatePayload(delegate(VaultPayload payload) { payload.Accounts.Add(record); });
                return record.Clone();
            }
        }

        public AccountRecord UpdateAccount(AccountRecord updated)
        {
            if (updated == null) throw new ArgumentNullException("updated");
            lock (_gate)
            {
                EnsureUnlocked();
                int index = FindIndex(_payload, updated.Id);
                if (index < 0) throw new InvalidOperationException("账号不存在或已被删除。");
                AccountRecord existing = _payload.Accounts[index];
                if (existing.IsDeleted) throw new InvalidOperationException("回收站中的账号需先恢复才能编辑。");
                string now = IsoTime.Now();
                AccountRecord record = updated.Clone();
                record.Id = existing.Id;
                record.IsDeleted = false;
                record.DeletedAt = "";
                record.CreatedAt = existing.CreatedAt;
                PrepareForSave(record, false, existing, now);
                MutatePayload(delegate(VaultPayload payload)
                {
                    int idx = FindIndex(payload, record.Id);
                    if (idx < 0) throw new InvalidOperationException("账号不存在或已被删除。");
                    payload.Accounts[idx] = record;
                });
                return record.Clone();
            }
        }

        private void PrepareForSave(AccountRecord record, bool isNew, AccountRecord existing, string now)
        {
            record.Platform = Clean(record.Platform);
            if (record.Platform.Length == 0) throw new ArgumentException("平台名称不能为空。");
            if (record.Platform.Length > 120) throw new ArgumentException("平台名称不能超过 120 个字符。");
            record.Username = Clean(record.Username);
            record.Password = record.Password ?? "";
            record.Phone = Clean(record.Phone);
            record.Email = Clean(record.Email);
            record.Website = Clean(record.Website);
            record.Category = Clean(record.Category);
            if (record.Category.Length == 0) record.Category = "未分类";
            record.Tags = NormalizeTags(record.Tags);
            record.Notes = (record.Notes ?? "").Trim();
            record.RegisteredDate = ValidateOptionalDate(record.RegisteredDate, "注册日期");
            record.ExpiryDate = ValidateOptionalDate(record.ExpiryDate, "到期日");
            if (record.ExpiryReminderDays < 0) record.ExpiryReminderDays = 0;
            if (record.ExpiryReminderDays > 365) record.ExpiryReminderDays = 365;
            record.Status = Clean(record.Status);
            if (record.Status.Length == 0) record.Status = "正常";
            record.Balance = Clean(record.Balance);
            if (isNew)
            {
                record.Id = Guid.NewGuid().ToString("N");
                record.IsDeleted = false;
                record.DeletedAt = "";
                record.CreatedAt = now;
                record.PasswordUpdatedAt = record.Password.Length > 0 ? now : "";
            }
            else
            {
                bool passwordChanged = !string.Equals(existing.Password, record.Password, StringComparison.Ordinal);
                if (passwordChanged)
                    record.PasswordUpdatedAt = record.Password.Length > 0 ? now : "";
                else if (record.Password.Length == 0)
                    record.PasswordUpdatedAt = "";
                else
                    record.PasswordUpdatedAt = string.IsNullOrEmpty(existing.PasswordUpdatedAt)
                        ? now : existing.PasswordUpdatedAt;
            }
            record.UpdatedAt = now;
        }

        public bool SetFavorite(string id, bool favorite)
        {
            lock (_gate)
            {
                EnsureUnlocked();
                int index = FindIndex(_payload, id);
                if (index < 0 || _payload.Accounts[index].IsDeleted) return false;
                MutatePayload(delegate(VaultPayload payload)
                {
                    int idx = FindIndex(payload, id);
                    if (idx < 0) return;
                    payload.Accounts[idx].Favorite = favorite;
                    payload.Accounts[idx].UpdatedAt = IsoTime.Now();
                });
                return true;
            }
        }

        public bool MoveToTrash(string id)
        {
            lock (_gate)
            {
                EnsureUnlocked();
                int index = FindIndex(_payload, id);
                if (index < 0 || _payload.Accounts[index].IsDeleted) return false;
                MutatePayload(delegate(VaultPayload payload)
                {
                    int idx = FindIndex(payload, id);
                    if (idx < 0) return;
                    payload.Accounts[idx].IsDeleted = true;
                    payload.Accounts[idx].DeletedAt = IsoTime.Now();
                    payload.Accounts[idx].UpdatedAt = IsoTime.Now();
                });
                return true;
            }
        }

        public bool RestoreFromTrash(string id)
        {
            lock (_gate)
            {
                EnsureUnlocked();
                int index = FindIndex(_payload, id);
                if (index < 0 || !_payload.Accounts[index].IsDeleted) return false;
                MutatePayload(delegate(VaultPayload payload)
                {
                    int idx = FindIndex(payload, id);
                    if (idx < 0) return;
                    payload.Accounts[idx].IsDeleted = false;
                    payload.Accounts[idx].DeletedAt = "";
                    payload.Accounts[idx].UpdatedAt = IsoTime.Now();
                });
                return true;
            }
        }

        public bool DeletePermanently(string id)
        {
            lock (_gate)
            {
                EnsureUnlocked();
                int index = FindIndex(_payload, id);
                if (index < 0 || !_payload.Accounts[index].IsDeleted) return false;
                MutatePayload(delegate(VaultPayload payload)
                {
                    int idx = FindIndex(payload, id);
                    if (idx >= 0) payload.Accounts.RemoveAt(idx);
                });
                return true;
            }
        }

        /// <summary>只从回收站永久清空；普通账号不受影响。返回清掉的条数。</summary>
        public int EmptyTrash()
        {
            lock (_gate)
            {
                EnsureUnlocked();
                int count = 0;
                for (int i = 0; i < _payload.Accounts.Count; i++)
                    if (_payload.Accounts[i].IsDeleted) count++;
                if (count == 0) return 0;
                MutatePayload(delegate(VaultPayload payload) { payload.Accounts.RemoveAll(delegate(AccountRecord a) { return a.IsDeleted; }); });
                return count;
            }
        }

        // ------------------------------------------------------------------ 主密码修改 / 恢复密钥重设

        public bool ChangePassword(string currentPassword, string newPassword)
        {
            if (newPassword == null) newPassword = "";
            ValidateNewPassword(newPassword);
            lock (_gate)
            {
                EnsureUnlocked();
                VaultEnvelope env = _envelope;
                byte[] verifiedKey;
                try
                {
                    verifiedKey = VaultCrypto.UnwrapDataKey(env.PasswordSlot, currentPassword ?? "", "password", env.Iterations);
                }
                catch (VaultAuthenticationException)
                {
                    return false;
                }
                try
                {
                    if (!KeysEqual(verifiedKey, _dataKey)) throw new VaultException("当前主密码校验异常，请重新打开保险库。");
                }
                finally
                {
                    Array.Clear(verifiedKey, 0, verifiedKey.Length);
                }
                KeySlot newSlot = VaultCrypto.WrapDataKey(newPassword, "password", _dataKey, env.Iterations);
                VaultEnvelope next = CopyEnvelope(env);
                next.PasswordSlot = newSlot;
                next.UpdatedAt = IsoTime.Now();
                WriteEnvelopeAtomic(next, true);
                _envelope = next;
                AppLog.Info("主密码已更改；恢复密钥保持有效。");
                return true;
            }
        }

        /// <summary>用恢复密钥验证身份并重设主密码。成功后直接进入解锁状态。失败返回 false。</summary>
        public bool ResetPasswordWithRecovery(string recoveryInput, string newPassword)
        {
            ValidateNewPassword(newPassword);
            string raw = PasswordTools.NormalizeRecoveryCode(recoveryInput);
            if (raw == null) return false;
            lock (_gate)
            {
                VaultEnvelope env = ReadEnvelopeFrom(_vaultPath);
                byte[] key;
                try
                {
                    key = VaultCrypto.UnwrapDataKey(env.RecoverySlot, raw, "recovery", env.Iterations);
                }
                catch (VaultAuthenticationException)
                {
                    return false;
                }
                VaultPayload payload;
                try
                {
                    payload = DecryptEnvelopePayload(env, key);
                }
                catch
                {
                    Array.Clear(key, 0, key.Length);
                    throw;
                }
                KeySlot newSlot = VaultCrypto.WrapDataKey(newPassword, "password", key, env.Iterations);
                VaultEnvelope next = CopyEnvelope(env);
                next.PasswordSlot = newSlot;
                next.UpdatedAt = IsoTime.Now();
                WriteEnvelopeAtomic(next, true);
                ReplaceState(next, key, payload);
                AppLog.Info("已通过恢复密钥重设主密码。");
                return true;
            }
        }

        private static bool KeysEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static void ValidateNewPassword(string password)
        {
            if (password == null || password.Length < 8) throw new ArgumentException("主密码至少需要 8 个字符。");
            if (password.Length > 256) throw new ArgumentException("主密码不能超过 256 个字符。");
        }

        // ------------------------------------------------------------------ 备份导出 / 恢复

        public void ExportEncryptedBackup(string destinationPath)
        {
            string dest = AppPaths.NormalizeFullPath(destinationPath);
            if (string.Equals(dest, _vaultPath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dest, BackupPath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dest, AppPaths.SettingsFile, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("不能把备份保存到当前保险库或设置文件的位置。");
            lock (_gate)
            {
                EnsureUnlocked();
                string dir = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = dest + ".tmp-" + Guid.NewGuid().ToString("N");
                try
                {
                    File.Copy(_vaultPath, tmp, true);
                    if (File.Exists(dest)) File.Copy(tmp, dest, true);
                    else File.Move(tmp, dest);
                }
                finally
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                AppLog.Info("已导出加密备份。");
            }
        }

        /// <summary>验证备份文件格式与密码，不解密后暴露内容。返回 false 表示密码错误。</summary>
        public static bool VerifyBackup(string backupPath, string masterPassword)
        {
            string path = AppPaths.NormalizeFullPath(backupPath);
            VaultEnvelope env = ReadEnvelopeFrom(path);
            byte[] key;
            try
            {
                key = VaultCrypto.UnwrapDataKey(env.PasswordSlot, masterPassword ?? "", "password", env.Iterations);
            }
            catch (VaultAuthenticationException)
            {
                return false;
            }
            try
            {
                DecryptEnvelopePayloadStatic(env, key);
                return true;
            }
            finally
            {
                Array.Clear(key, 0, key.Length);
            }
        }

        /// <summary>
        /// 从加密备份恢复并立即进入解锁状态。恢复后使用备份当时的主密码。
        /// 当前保险库会以原子替换方式变为 .bak，可用导出备份另行保留。
        /// </summary>
        public bool RestoreBackup(string backupPath, string backupPassword)
        {
            string source = AppPaths.NormalizeFullPath(backupPath);
            if (string.Equals(source, _vaultPath, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("备份文件不能就是当前保险库本身。");
            lock (_gate)
            {
                VaultEnvelope env = ReadEnvelopeFrom(source);
                byte[] key;
                try
                {
                    key = VaultCrypto.UnwrapDataKey(env.PasswordSlot, backupPassword ?? "", "password", env.Iterations);
                }
                catch (VaultAuthenticationException)
                {
                    return false;
                }
                VaultPayload payload;
                try
                {
                    payload = DecryptEnvelopePayload(env, key);
                }
                catch
                {
                    Array.Clear(key, 0, key.Length);
                    throw;
                }
                string dir = Path.GetDirectoryName(_vaultPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = _vaultPath + ".restore-" + Guid.NewGuid().ToString("N");
                try
                {
                    File.Copy(source, tmp, true);
                    if (File.Exists(_vaultPath)) File.Replace(tmp, _vaultPath, BackupPath);
                    else File.Move(tmp, _vaultPath);
                }
                finally
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                ReplaceState(env, key, payload);
                AppLog.Info("已从加密备份恢复保险库。");
                return true;
            }
        }

        // ------------------------------------------------------------------ 内部：加密与序列化

        private void EnsureUnlocked()
        {
            if (_dataKey == null || _payload == null) throw new InvalidOperationException("保险库处于锁定状态。");
        }

        private byte[] SerializePayload(VaultPayload payload)
        {
            return new UTF8Encoding(false).GetBytes(_serializer.Serialize(payload));
        }

        private VaultPayload DeserializePayload(byte[] plaintext)
        {
            try
            {
                string json = StrictUtf8.GetString(plaintext);
                VaultPayload payload = _serializer.Deserialize<VaultPayload>(json);
                if (payload == null) throw new VaultFormatException("载荷为空。");
                if (payload.Accounts == null) payload.Accounts = new List<AccountRecord>();
                for (int i = 0; i < payload.Accounts.Count; i++)
                {
                    AccountRecord a = payload.Accounts[i];
                    if (a == null) throw new VaultFormatException("账号记录损坏。");
                    EnsureStrings(a);
                    if (string.IsNullOrEmpty(a.Id)) a.Id = Guid.NewGuid().ToString("N");
                }
                return payload;
            }
            catch (VaultException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new VaultFormatException("保险库载荷无法解析：" + ex.Message);
            }
        }

        private static void EnsureStrings(AccountRecord a)
        {
            a.Id = a.Id ?? "";
            a.Platform = a.Platform ?? "";
            a.Username = a.Username ?? "";
            a.Password = a.Password ?? "";
            a.Phone = a.Phone ?? "";
            a.Email = a.Email ?? "";
            a.Website = a.Website ?? "";
            a.Category = a.Category ?? "";
            a.Tags = a.Tags ?? "";
            a.Notes = a.Notes ?? "";
            a.RegisteredDate = a.RegisteredDate ?? "";
            a.ExpiryDate = a.ExpiryDate ?? "";
            a.Status = a.Status ?? "";
            a.Balance = a.Balance ?? "";
            a.DeletedAt = a.DeletedAt ?? "";
            a.CreatedAt = a.CreatedAt ?? "";
            a.UpdatedAt = a.UpdatedAt ?? "";
            a.PasswordUpdatedAt = a.PasswordUpdatedAt ?? "";
        }

        private VaultPayload DecryptEnvelopePayload(VaultEnvelope env, byte[] key)
        {
            byte[] plaintext = VaultCrypto.DecryptPayload(key, env.Payload);
            try
            {
                return DeserializePayload(plaintext);
            }
            finally
            {
                Array.Clear(plaintext, 0, plaintext.Length);
            }
        }

        private static VaultPayload DecryptEnvelopePayloadStatic(VaultEnvelope env, byte[] key)
        {
            // 仅用于静态备份校验：用独立实例的序列化器，避免触碰实例字段。
            byte[] plaintext = VaultCrypto.DecryptPayload(key, env.Payload);
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                string json = StrictUtf8.GetString(plaintext);
                VaultPayload payload = serializer.Deserialize<VaultPayload>(json);
                if (payload == null) throw new VaultFormatException("载荷为空。");
                if (payload.Accounts == null) payload.Accounts = new List<AccountRecord>();
                for (int i = 0; i < payload.Accounts.Count; i++)
                {
                    if (payload.Accounts[i] == null) throw new VaultFormatException("账号记录损坏。");
                    EnsureStrings(payload.Accounts[i]);
                }
                return payload;
            }
            catch (VaultException) { throw; }
            catch (Exception ex) { throw new VaultFormatException("保险库载荷无法解析：" + ex.Message); }
            finally
            {
                Array.Clear(plaintext, 0, plaintext.Length);
            }
        }

        private static VaultEnvelope ReadEnvelopeFrom(string path)
        {
            if (!File.Exists(path)) throw new VaultFormatException("找不到保险库文件。");
            try
            {
                FileInfo info = new FileInfo(path);
                if (info.Length > 72 * 1024 * 1024) throw new VaultFormatException("保险库文件过大。");
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                VaultEnvelope env = serializer.Deserialize<VaultEnvelope>(json);
                VaultCrypto.ValidateEnvelope(env);
                return env;
            }
            catch (VaultException) { throw; }
            catch (Exception ex)
            {
                throw new VaultFormatException("保险库文件无法读取或格式损坏：" + ex.Message);
            }
        }

        private static VaultEnvelope CopyEnvelope(VaultEnvelope source)
        {
            VaultEnvelope copy = new VaultEnvelope();
            copy.Version = source.Version;
            copy.CreatedAt = source.CreatedAt;
            copy.UpdatedAt = source.UpdatedAt;
            copy.Iterations = source.Iterations;
            copy.PasswordSlot = source.PasswordSlot;
            copy.RecoverySlot = source.RecoverySlot;
            copy.Payload = source.Payload;
            return copy;
        }

        private void WriteEnvelopeAtomic(VaultEnvelope envelope, bool replaceExisting)
        {
            string dir = Path.GetDirectoryName(_vaultPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = _vaultPath + ".tmp-" + Guid.NewGuid().ToString("N");
            byte[] bytes = new UTF8Encoding(false).GetBytes(_serializer.Serialize(envelope));
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                if (replaceExisting || File.Exists(_vaultPath)) File.Replace(tmp, _vaultPath, BackupPath);
                else File.Move(tmp, _vaultPath);
            }
            catch (Exception ex)
            {
                throw new VaultException("保存保险库失败：" + ex.Message, ex);
            }
            finally
            {
                if (File.Exists(tmp)) { try { File.Delete(tmp); } catch { } }
            }
        }

        private void PersistPayload()
        {
            byte[] plaintext = SerializePayload(_payload);
            EncryptedBlob blob;
            try
            {
                blob = VaultCrypto.EncryptPayload(_dataKey, plaintext);
            }
            finally
            {
                Array.Clear(plaintext, 0, plaintext.Length);
            }
            VaultEnvelope next = CopyEnvelope(_envelope);
            next.Payload = blob;
            next.UpdatedAt = IsoTime.Now();
            WriteEnvelopeAtomic(next, true);
            _envelope = next;
        }

        private void MutatePayload(Action<VaultPayload> mutation)
        {
            VaultPayload snapshot = DeepClonePayload(_payload);
            try
            {
                mutation(_payload);
                PersistPayload();
            }
            catch
            {
                _payload = snapshot;
                throw;
            }
        }

        private VaultPayload DeepClonePayload(VaultPayload source)
        {
            VaultPayload clone = new VaultPayload();
            for (int i = 0; i < source.Accounts.Count; i++) clone.Accounts.Add(source.Accounts[i].Clone());
            clone.Note = source.Note;
            return clone;
        }

        private static AccountRecord FindAccount(VaultPayload payload, string id)
        {
            int index = FindIndex(payload, id);
            return index < 0 ? null : payload.Accounts[index];
        }

        private static int FindIndex(VaultPayload payload, string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < payload.Accounts.Count; i++)
                if (string.Equals(payload.Accounts[i].Id, id, StringComparison.Ordinal)) return i;
            return -1;
        }

        private static string Clean(string value) { return (value ?? "").Trim(); }

        private static string ValidateOptionalDate(string value, string label)
        {
            string date = Clean(value);
            if (date.Length == 0) return "";
            DateTime parsed;
            if (!IsoTime.TryParseDateOnly(date, out parsed))
                throw new ArgumentException(label + "格式应为 yyyy-MM-dd，且必须是有效日期。");
            return date;
        }

        private static string NormalizeTags(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string[] parts = raw.Split(new char[] { ',', '，', ';', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> result = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string tag = parts[i].Trim();
                if (tag.Length == 0) continue;
                bool exists = false;
                for (int j = 0; j < result.Count; j++)
                    if (string.Equals(result[j], tag, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                if (!exists) result.Add(tag);
                if (result.Count >= 20) break;
            }
            return string.Join(", ", result.ToArray());
        }
    }
}
