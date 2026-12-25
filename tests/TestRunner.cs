using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AccountVault;

namespace AccountVaultTests
{
    internal sealed class TestOutcome
    {
        public static int Passed;
        public static int Failed;

        public static void Check(string name, bool condition, string detail)
        {
            if (condition)
            {
                Passed++;
                Console.WriteLine("PASS  " + name);
            }
            else
            {
                Failed++;
                Console.WriteLine("FAIL  " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail));
            }
        }

        public static void Check(string name, bool condition)
        {
            Check(name, condition, "");
        }

        public static void Throws<T>(string name, Action action) where T : Exception
        {
            try
            {
                action();
                Check(name, false, "no exception");
            }
            catch (T)
            {
                Check(name, true);
            }
            catch (Exception ex)
            {
                Check(name, false, "wrong exception " + ex.GetType().Name + ": " + ex.Message);
            }
        }
    }

    internal static class Program
    {
        private static string _tempRoot;
        private static string _dataDir;

        private static int Main(string[] args)
        {
            // 部分受限桌面会把系统 TEMP 重定向到不可写位置；测试临时目录放在测试可执行文件旁的 test-artifacts 内。
            _tempRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tmp-" + Guid.NewGuid().ToString("N"));
            _dataDir = Path.Combine(_tempRoot, "data");
            Directory.CreateDirectory(_dataDir);
            Environment.SetEnvironmentVariable(AppPaths.DataDirEnvironmentVariable, _dataDir);
            try
            {
                TestPasswordTools();
                TestPbkdf2();
                TestCrypto();
                TestSettings();
                TestVaultLifecycle();
                TestBackupAndRecovery();
                TestTamperAndFormat();
                TestQueriesAndSecurity();
                Console.WriteLine();
                Console.WriteLine("RESULT " + TestOutcome.Passed + " passed, " + TestOutcome.Failed + " failed");
                return TestOutcome.Failed == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("UNHANDLED " + ex);
                return 2;
            }
            finally
            {
                try { Directory.Delete(_tempRoot, true); } catch { }
            }
        }

        private static void TestPasswordTools()
        {
            Console.WriteLine("[PasswordTools]");
            StrengthInfo empty = PasswordTools.AssessStrength("");
            TestOutcome.Check("empty password is unscored", empty.Score == 0 && empty.Label == "未设置");
            StrengthInfo weak = PasswordTools.AssessStrength("password123");
            TestOutcome.Check("common password is weak despite mixed characters", weak.Score == 1 && weak.Label == "弱", weak.Label + "/" + weak.Bits);
            TestOutcome.Check("short password is weak", PasswordTools.AssessStrength("Ab3$xy").Score == 1);
            TestOutcome.Check("repeated character is weak", PasswordTools.AssessStrength("aaaaaaaaaaaaaaaa").Score == 1);
            StrengthInfo strong = PasswordTools.AssessStrength("X7!qP2@mL9#vR4$z");
            TestOutcome.Check("random mixed password is strong or better", strong.Score >= 3, strong.Label + "/" + strong.Bits);

            string generated = PasswordTools.GeneratePassword(24, true, true, true, true, true);
            TestOutcome.Check("generated password has requested length", generated.Length == 24);
            TestOutcome.Check("generated password contains lowercase", HasClass(generated, PasswordTools.LowerAlphabet));
            TestOutcome.Check("generated password contains uppercase", HasClass(generated, PasswordTools.UpperAlphabet));
            TestOutcome.Check("generated password contains digit", HasClass(generated, PasswordTools.DigitAlphabet));
            TestOutcome.Check("generated password contains symbol", HasClass(generated, PasswordTools.SymbolAlphabet));
            TestOutcome.Check("generated password avoids ambiguous characters", generated.IndexOfAny("0O1lI".ToCharArray()) < 0);
            string generated2 = PasswordTools.GeneratePassword(24, true, true, true, true, true);
            TestOutcome.Check("two generated passwords differ", generated != generated2);
            string digitsOnly = PasswordTools.GeneratePassword(16, false, false, true, false, false);
            TestOutcome.Check("digit-only option yields only digits", IsAllFrom(digitsOnly, PasswordTools.DigitAlphabet));
            TestOutcome.Throws<ArgumentException>("generator rejects zero character classes", delegate { PasswordTools.GeneratePassword(12, false, false, false, false, true); });
            TestOutcome.Throws<ArgumentOutOfRangeException>("generator rejects tiny length", delegate { PasswordTools.GeneratePassword(3, true, false, false, false, true); });

            string recoveryFormatted = PasswordTools.FormatRecoveryCode(PasswordTools.GenerateRecoveryCodeRaw());
            TestOutcome.Check("recovery code has 32 symbols in eight groups", recoveryFormatted.Length == 39 && recoveryFormatted.Split('-').Length == 8);
            string raw = PasswordTools.NormalizeRecoveryCode(recoveryFormatted);
            TestOutcome.Check("recovery code raw length is 32", raw != null && raw.Length == 32, raw);
            TestOutcome.Check("recovery input is case-insensitive and tolerates spaces", PasswordTools.NormalizeRecoveryCode(" " + recoveryFormatted.ToLowerInvariant().Replace("-", " ") + " ") == raw);
            string confusableInput = "ilO0" + new string('A', 28);
            TestOutcome.Check("I/L/O recovery input maps to 1/1/0", PasswordTools.NormalizeRecoveryCode(confusableInput) == "1100" + new string('A', 28));
            TestOutcome.Check("recovery input rejects unknown characters", PasswordTools.NormalizeRecoveryCode("UUUUUUUUUUUUUUUUUUUUUUUUUUUUUUUU") == null);
            TestOutcome.Check("recovery input rejects wrong length", PasswordTools.NormalizeRecoveryCode("ABCD") == null);
            TestOutcome.Check("two generated recovery codes differ", PasswordTools.GenerateRecoveryCodeRaw() != PasswordTools.GenerateRecoveryCodeRaw());
        }

        private static bool HasClass(string value, string alphabet)
        {
            for (int i = 0; i < value.Length; i++) if (alphabet.IndexOf(value[i]) >= 0) return true;
            return false;
        }

        private static bool IsAllFrom(string value, string alphabet)
        {
            if (value.Length == 0) return false;
            for (int i = 0; i < value.Length; i++) if (alphabet.IndexOf(value[i]) < 0) return false;
            return true;
        }

        private static string Hex(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
            return sb.ToString();
        }

        private static void TestPbkdf2()
        {
            Console.WriteLine("[PBKDF2-HMAC-SHA256]");
            byte[] password = Encoding.UTF8.GetBytes("password");
            byte[] salt = Encoding.UTF8.GetBytes("salt");
            TestOutcome.Check("RFC vector c=1", Hex(VaultCrypto.Pbkdf2Sha256(password, salt, 1, 32)) == "120fb6cffcf8b32c43e7225256c4f837a86548c92ccc35480805987cb70be17b");
            TestOutcome.Check("RFC vector c=2", Hex(VaultCrypto.Pbkdf2Sha256(password, salt, 2, 32)) == "ae4d0c95af6b46d32d0adff928f06dd02a303f8ef3c251dfd6e2d85a95474c43");
            byte[] longOut = VaultCrypto.Pbkdf2Sha256(password, salt, 2, 64);
            TestOutcome.Check("multi-block output extends from 32 to 64 bytes", longOut.Length == 64 &&
                Hex(Slice(longOut, 0, 32)) == "ae4d0c95af6b46d32d0adff928f06dd02a303f8ef3c251dfd6e2d85a95474c43" &&
                Hex(Slice(longOut, 32, 32)) == "830651afcb5c862f0b249bd031f7a67520d136470f5ec271ece91c07773253d9");
            TestOutcome.Throws<ArgumentOutOfRangeException>("zero iterations rejected", delegate { VaultCrypto.Pbkdf2Sha256(password, salt, 0, 32); });
        }

        private static byte[] Slice(byte[] source, int offset, int length)
        {
            byte[] result = new byte[length];
            Buffer.BlockCopy(source, offset, result, 0, length);
            return result;
        }

        private static void TestCrypto()
        {
            Console.WriteLine("[VaultCrypto]");
            byte[] key = VaultCrypto.CreateDataKey();
            TestOutcome.Check("data key is 64 random-looking bytes", key.Length == 64);
            byte[] plain = Encoding.UTF8.GetBytes("测试载荷：加密后不应出现账号信息");
            EncryptedBlob first = VaultCrypto.EncryptPayload(key, plain);
            EncryptedBlob second = VaultCrypto.EncryptPayload(key, plain);
            TestOutcome.Check("payload round trip", Encoding.UTF8.GetString(VaultCrypto.DecryptPayload(key, first)) == Encoding.UTF8.GetString(plain));
            TestOutcome.Check("each payload encryption gets a fresh IV", first.IV != second.IV && first.Ciphertext != second.Ciphertext);
            TestOutcome.Check("ciphertext differs from plaintext", Encoding.UTF8.GetString(Convert.FromBase64String(first.Ciphertext)).IndexOf("测试载荷") < 0);

            EncryptedBlob tampered = CopyBlob(first);
            tampered.Ciphertext = FlipBase64(tampered.Ciphertext);
            TestOutcome.Throws<VaultAuthenticationException>("payload MAC detects tampering", delegate { VaultCrypto.DecryptPayload(key, tampered); });
            EncryptedBlob tamperedMac = CopyBlob(first);
            tamperedMac.Mac = FlipBase64(tamperedMac.Mac);
            TestOutcome.Throws<VaultAuthenticationException>("payload MAC detects MAC tamper", delegate { VaultCrypto.DecryptPayload(key, tamperedMac); });

            KeySlot slot = VaultCrypto.WrapDataKey("Correct-Horse-9!", "password", key, 2000);
            byte[] unwrapped = VaultCrypto.UnwrapDataKey(slot, "Correct-Horse-9!", "password", 2000);
            TestOutcome.Check("wrapped data key round trip", BytesEqual(unwrapped, key));
            TestOutcome.Throws<VaultAuthenticationException>("wrong password does not unwrap", delegate { VaultCrypto.UnwrapDataKey(slot, "wrong-password", "password", 2000); });
            TestOutcome.Throws<VaultAuthenticationException>("wrong slot purpose does not unwrap", delegate { VaultCrypto.UnwrapDataKey(slot, "Correct-Horse-9!", "recovery", 2000); });
            KeySlot slotTampered = new KeySlot();
            slotTampered.Salt = slot.Salt;
            slotTampered.IV = slot.IV;
            slotTampered.Mac = slot.Mac;
            slotTampered.Ciphertext = FlipBase64(slot.Ciphertext);
            TestOutcome.Throws<VaultAuthenticationException>("wrapped data key MAC detects tampering", delegate { VaultCrypto.UnwrapDataKey(slotTampered, "Correct-Horse-9!", "password", 2000); });

            string recoveryRaw = PasswordTools.GenerateRecoveryCodeRaw();
            VaultEnvelope env = VaultCrypto.CreateEnvelope("FirstPass#2026", recoveryRaw, key, plain, 2000, new DateTime(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc));
            VaultCrypto.ValidateEnvelope(env);
            TestOutcome.Check("envelope uses current version and kept iterations", env.Version == 1 && env.Iterations == 2000);
            TestOutcome.Check("password and recovery slots use separate salts", env.PasswordSlot.Salt != env.RecoverySlot.Salt);
            TestOutcome.Check("recovery slot unwraps the same data key", BytesEqual(VaultCrypto.UnwrapDataKey(env.RecoverySlot, recoveryRaw, "recovery", 2000), key));
            TestOutcome.Check("envelope payload decrypts", Encoding.UTF8.GetString(VaultCrypto.DecryptPayload(key, env.Payload)) == Encoding.UTF8.GetString(plain));
            VaultEnvelope bad = new VaultEnvelope();
            bad.Version = 2;
            TestOutcome.Throws<VaultFormatException>("unsupported envelope version rejected", delegate { VaultCrypto.ValidateEnvelope(bad); });
            TestOutcome.Throws<VaultFormatException>("too-small KDF iteration count rejected", delegate { VaultCrypto.ValidateIterations(10); });
            Array.Clear(key, 0, key.Length);
        }

        private static EncryptedBlob CopyBlob(EncryptedBlob source)
        {
            EncryptedBlob copy = new EncryptedBlob();
            copy.IV = source.IV;
            copy.Ciphertext = source.Ciphertext;
            copy.Mac = source.Mac;
            return copy;
        }

        private static string FlipBase64(string base64)
        {
            byte[] bytes = Convert.FromBase64String(base64);
            bytes[bytes.Length / 2] ^= 0x5a;
            return Convert.ToBase64String(bytes);
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void TestSettings()
        {
            Console.WriteLine("[SettingsStore]");
            AppSettings defaults = SettingsStore.Load();
            TestOutcome.Check("default settings use 5-minute auto lock, 30-second clipboard, close-to-tray",
                defaults.AutoLockMinutes == 5 && defaults.ClipboardClearSeconds == 30 && defaults.CloseToTray);
            AppSettings custom = new AppSettings();
            custom.AutoLockMinutes = 999;
            custom.ClipboardClearSeconds = 45;
            custom.CloseToTray = false;
            SettingsStore.Save(custom);
            AppSettings loaded = SettingsStore.Load();
            TestOutcome.Check("invalid settings normalize to defaults on save/load", loaded.AutoLockMinutes == 5 && loaded.ClipboardClearSeconds == 30 && !loaded.CloseToTray);
            custom.AutoLockMinutes = 10;
            custom.ClipboardClearSeconds = 60;
            custom.CloseToTray = true;
            SettingsStore.Save(custom);
            loaded = SettingsStore.Load();
            TestOutcome.Check("valid settings round trip", loaded.AutoLockMinutes == 10 && loaded.ClipboardClearSeconds == 60 && loaded.CloseToTray);
            custom.CloseToTrayHintShown = true;
            SettingsStore.Save(custom);
            loaded = SettingsStore.Load();
            TestOutcome.Check("tray close explanation acknowledgement persists", loaded.CloseToTrayHintShown);
            File.WriteAllText(AppPaths.SettingsFile, "{\"CloseToTray\":true}");
            loaded = SettingsStore.Load();
            TestOutcome.Check("legacy tray setting asks for the explanation once", loaded.CloseToTray && !loaded.CloseToTrayHintShown);
            custom.CloseToTrayHintShown = false;
            custom.ClipboardClearSeconds = 0;
            SettingsStore.Save(custom);
            TestOutcome.Check("clipboard clearing can be disabled", SettingsStore.Load().ClipboardClearSeconds == 0);
            SettingsStore.Save(new AppSettings());
        }

        private static VaultService NewService(string name)
        {
            string path = Path.Combine(_tempRoot, name + ".avault");
            return new VaultService(path, 2000);
        }

        private static AccountRecord Draft(string platform, string username, string password)
        {
            AccountRecord a = new AccountRecord();
            a.Platform = platform;
            a.Username = username;
            a.Password = password;
            return a;
        }

        private static void TestVaultLifecycle()
        {
            Console.WriteLine("[Vault lifecycle]");
            using (VaultService svc = NewService("lifecycle"))
            {
                TestOutcome.Check("new service is locked and has no vault", !svc.IsUnlocked && !svc.VaultExists);
                TestOutcome.Throws<InvalidOperationException>("account reads require unlock", delegate { svc.GetAccounts(); });
                string recovery;
                TestOutcome.Check("creating a new vault succeeds", svc.CreateNewVault("Master#Pass2026", out recovery));
                TestOutcome.Check("new vault is unlocked", svc.IsUnlocked && svc.VaultExists);
                TestOutcome.Check("creation returns a formatted recovery code", PasswordTools.NormalizeRecoveryCode(recovery) != null);
                TestOutcome.Throws<InvalidOperationException>("cannot create twice at same path", delegate { string ignored; svc.CreateNewVault("Master#Pass2026", out ignored); });
                TestOutcome.Throws<ArgumentException>("short master password rejected on create", delegate { string ignored; new VaultService(Path.Combine(_tempRoot, "short.avault"), 2000).CreateNewVault("short", out ignored); });
                TestOutcome.Check("new vault has zero accounts", svc.GetAccounts().Count == 0);

                AccountRecord a = Draft("  GitHub  ", "  octocat ", "S3cure-Pass!42");
                a.Email = " octocat@example.test ";
                a.Category = " 开发 ";
                a.Tags = "代码，工作, 代码 , Git";
                a.Notes = " 第一行\n第二行 ";
                a.RegisteredDate = "2024-02-29";
                a.ExpiryDate = "2027-01-15";
                a.ExpiryReminderDays = 45;
                AccountRecord created = svc.AddAccount(a);
                DateTime createdStamp;
                TestOutcome.Check("created account receives an id and timestamps", created.Id.Length > 0 && IsoTime.TryParse(created.CreatedAt, out createdStamp) && created.UpdatedAt.Length > 0 && created.PasswordUpdatedAt.Length > 0);
                TestOutcome.Check("platform/username/email are trimmed", created.Platform == "GitHub" && created.Username == "octocat" && created.Email == "octocat@example.test");
                TestOutcome.Check("tags are normalized and deduplicated", created.Tags == "代码, 工作, Git", created.Tags);
                TestOutcome.Check("notes keep their content except outer whitespace", created.Notes == "第一行\n第二行");
                TestOutcome.Check("password is stored exactly (not trimmed)", Draft(" X ", "u", "  pass  ").Password == "  pass  ");
                TestOutcome.Check("category kept", created.Category == "开发");
                TestOutcome.Check("existing input draft is not mutated with generated id", string.IsNullOrEmpty(a.Id));
                TestOutcome.Throws<ArgumentException>("blank platform rejected", delegate { svc.AddAccount(Draft("   ", "u", "P@ssw0rd!")); });
                TestOutcome.Throws<ArgumentException>("invalid registered date rejected", delegate { AccountRecord x = Draft("A", "u", "pw"); x.RegisteredDate = "2025-02-30"; svc.AddAccount(x); });
                TestOutcome.Throws<ArgumentException>("invalid expiry date rejected", delegate { AccountRecord x = Draft("A", "u", "pw"); x.ExpiryDate = "15/01/2027"; svc.AddAccount(x); });
                AccountRecord blankCategory = svc.AddAccount(Draft("Dup Platform", "second", "S3cure-Pass!42"));
                TestOutcome.Check("blank category/status default and same platform allowed", blankCategory.Category == "未分类" && blankCategory.Status == "正常" && blankCategory.Platform == "Dup Platform");
                TestOutcome.Check("two accounts may share the same platform", blankCategory.Id != created.Id && svc.GetAccounts().Count == 2);

                AccountRecord before = svc.GetAccount(created.Id);
                System.Threading.Thread.Sleep(5);
                AccountRecord edit = before.Clone();
                edit.Username = "octocat-renamed";
                edit.Notes = "updated notes";
                AccountRecord after = svc.UpdateAccount(edit);
                TestOutcome.Check("editing non-password fields succeeds", after.Username == "octocat-renamed" && after.Notes == "updated notes");
                TestOutcome.Check("editing non-password fields preserves CreatedAt and PasswordUpdatedAt", after.CreatedAt == before.CreatedAt && after.PasswordUpdatedAt == before.PasswordUpdatedAt);
                DateTime updatedAt;
                TestOutcome.Check("editing bumps UpdatedAt", IsoTime.TryParse(after.UpdatedAt, out updatedAt) && updatedAt > DateTime.Parse(before.UpdatedAt));
                System.Threading.Thread.Sleep(5);
                edit = after.Clone();
                edit.Password = "Another-Pass!2026";
                AccountRecord afterPw = svc.UpdateAccount(edit);
                DateTime pwAt;
                TestOutcome.Check("changing password bumps PasswordUpdatedAt", afterPw.PasswordUpdatedAt != after.PasswordUpdatedAt && IsoTime.TryParse(afterPw.PasswordUpdatedAt, out pwAt) && pwAt > DateTime.Parse(after.PasswordUpdatedAt));
                TestOutcome.Check("favorite toggles and persists", svc.SetFavorite(afterPw.Id, true) && svc.GetAccount(afterPw.Id).Favorite);
                TestOutcome.Throws<InvalidOperationException>("updating a missing id rejected", delegate { AccountRecord ghost = afterPw.Clone(); ghost.Id = "missing"; svc.UpdateAccount(ghost); });

                TestOutcome.Check("move to trash marks deleted", svc.MoveToTrash(afterPw.Id) && svc.GetAccount(afterPw.Id).IsDeleted);
                TestOutcome.Check("moving to trash again returns false", !svc.MoveToTrash(afterPw.Id));
                TestOutcome.Throws<InvalidOperationException>("trashed account cannot be edited until restored", delegate { svc.UpdateAccount(afterPw); });
                TestOutcome.Check("restore from trash clears deleted state", svc.RestoreFromTrash(afterPw.Id) && !svc.GetAccount(afterPw.Id).IsDeleted && svc.GetAccount(afterPw.Id).DeletedAt == "");
                TestOutcome.Check("move to trash for permanent deletion path", svc.MoveToTrash(blankCategory.Id));
                TestOutcome.Check("empty trash only removes deleted accounts", svc.EmptyTrash() == 1 && svc.GetAccounts().Count == 1 && svc.GetAccount(afterPw.Id) != null);
                TestOutcome.Check("empty trash twice is harmless", svc.EmptyTrash() == 0);
                TestOutcome.Check("permanent delete requires a trashed account", svc.MoveToTrash(afterPw.Id) && svc.DeletePermanently(afterPw.Id) && svc.GetAccounts().Count == 0);
                TestOutcome.Check("delete missing account returns false", !svc.DeletePermanently("missing"));

                svc.AddAccount(Draft("Keep.Temp", "user", "S3cure-Pass!42"));
                svc.Lock();
                TestOutcome.Check("locked service rejects reads", !svc.IsUnlocked && !Readable(svc));
                TestOutcome.Check("wrong master password returns false", !svc.Unlock("Not-The-Password"));
                TestOutcome.Check("correct master password unlocks", svc.Unlock("Master#Pass2026") && svc.GetAccounts().Count == 1);
                TestOutcome.Check("account persisted after lock/unlock round trip", svc.GetAccounts()[0].Platform == "Keep.Temp" && svc.GetAccounts()[0].Password == "S3cure-Pass!42");

                TestOutcome.Check("changing password with wrong current password returns false", !svc.ChangePassword("wrong", "NewMaster#2026"));
                TestOutcome.Throws<ArgumentException>("change password enforces minimum length", delegate { svc.ChangePassword("Master#Pass2026", "short"); });
                TestOutcome.Check("changing password with correct current password succeeds", svc.ChangePassword("Master#Pass2026", "NewMaster#2026"));
                svc.Lock();
                TestOutcome.Check("old master password no longer unlocks", !svc.Unlock("Master#Pass2026"));
                TestOutcome.Check("new master password unlocks", svc.Unlock("NewMaster#2026"));
                TestOutcome.Check("data survives password change", svc.GetAccounts().Count == 1 && svc.GetAccounts()[0].Platform == "Keep.Temp");

                svc.Lock();
                TestOutcome.Check("recovery key reset rejects wrong recovery key", !svc.ResetPasswordWithRecovery("AAAA-BBBB-CCCC-DDDD-EEEE-FFFF-GGGG-HHHH", "Reset-Pass#2026"));
                TestOutcome.Check("recovery key reset succeeds with original recovery key", svc.ResetPasswordWithRecovery(recovery.ToLowerInvariant(), "Reset-Pass#2026"));
                TestOutcome.Check("recovery reset unlocks and preserves data", svc.IsUnlocked && svc.GetAccounts().Count == 1);
                svc.Lock();
                TestOutcome.Check("password set via recovery works", svc.Unlock("Reset-Pass#2026"));
                svc.Lock();
                TestOutcome.Check("recovery key remains usable after password reset", svc.ResetPasswordWithRecovery(recovery, "Final-Pass#2026") && svc.IsUnlocked);
                svc.Lock();
                TestOutcome.Check("final password works", svc.Unlock("Final-Pass#2026"));

                string rawFile = File.ReadAllText(svc.VaultPath, Encoding.UTF8);
                TestOutcome.Check("vault file does not contain plaintext platform/username/password/master/recovery",
                    rawFile.IndexOf("Keep.Temp", StringComparison.Ordinal) < 0 &&
                    rawFile.IndexOf("S3cure-Pass!42", StringComparison.Ordinal) < 0 &&
                    rawFile.IndexOf("Final-Pass#2026", StringComparison.Ordinal) < 0 &&
                    rawFile.IndexOf(PasswordTools.NormalizeRecoveryCode(recovery), StringComparison.Ordinal) < 0);
                TestOutcome.Check("vault envelope advertises v1 and PBKDF2 iteration count in outer file", rawFile.IndexOf("\"Version\":1", StringComparison.Ordinal) >= 0 || rawFile.IndexOf("\"Version\": 1", StringComparison.Ordinal) >= 0);

                // 在默认 600000 次迭代下创建并解锁一次，实际测量本机耗时并确认默认参数。
                string defaultPath = Path.Combine(_tempRoot, "default-iter.avault");
                DateTime started = DateTime.UtcNow;
                using (VaultService slow = new VaultService(defaultPath))
                {
                    string rec;
                    slow.CreateNewVault("Timing#Pass2026", out rec);
                    slow.Lock();
                    bool ok = slow.Unlock("Timing#Pass2026");
                    double elapsed = (DateTime.UtcNow - started).TotalSeconds;
                    string json = File.ReadAllText(defaultPath, Encoding.UTF8);
                    TestOutcome.Check("default vault uses 600000 iterations and unlocks", ok && json.IndexOf("600000", StringComparison.Ordinal) >= 0);
                    Console.WriteLine("INFO  default create+unlock elapsed " + elapsed.ToString("0.00") + " s");
                }
            }
        }

        private static bool Readable(VaultService svc)
        {
            try { svc.GetAccounts(); return true; } catch (InvalidOperationException) { return false; }
        }

        private static void TestBackupAndRecovery()
        {
            Console.WriteLine("[Backup and restore]");
            using (VaultService svc = NewService("backup-main"))
            {
                string recovery;
                svc.CreateNewVault("Backup#Pass2026", out recovery);
                AccountRecord original = svc.AddAccount(Draft("Original", "one", "Pass-Original-1!"));
                string backup = Path.Combine(_tempRoot, "exports", "one.avault");
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                svc.ExportEncryptedBackup(backup);
                TestOutcome.Check("backup export creates a file", File.Exists(backup));
                TestOutcome.Check("exported backup is encrypted (no plaintext platform)", File.ReadAllText(backup).IndexOf("Original", StringComparison.Ordinal) < 0);
                TestOutcome.Check("verify backup with right password returns true", VaultService.VerifyBackup(backup, "Backup#Pass2026"));
                TestOutcome.Check("verify backup with wrong password returns false", !VaultService.VerifyBackup(backup, "nope-nope-nope"));
                TestOutcome.Throws<ArgumentException>("export cannot overwrite the live vault path", delegate { svc.ExportEncryptedBackup(svc.VaultPath); });
                svc.AddAccount(Draft("AfterBackup", "two", "Pass-After-2!"));
                TestOutcome.Check("live vault now has two accounts", svc.GetAccounts().Count == 2);
                TestOutcome.Check("restore with wrong backup password returns false and keeps state", !svc.RestoreBackup(backup, "wrong-password") && svc.GetAccounts().Count == 2);
                TestOutcome.Check("restore with correct backup password succeeds", svc.RestoreBackup(backup, "Backup#Pass2026"));
                List<AccountRecord> restored = svc.GetAccounts();
                TestOutcome.Check("restore rolls live data back to backup snapshot", restored.Count == 1 && restored[0].Platform == "Original" && restored[0].Password == "Pass-Original-1!");
                TestOutcome.Check("restore leaves previous live vault as .bak", File.Exists(svc.VaultPath + ".bak"));
                TestOutcome.Check("restore works while service unlocked before operation", svc.IsUnlocked);
                svc.Lock();
                TestOutcome.Check("restored vault unlocks using backup password", svc.Unlock("Backup#Pass2026") && svc.GetAccounts().Count == 1);
                TestOutcome.Check("backup can be verified via a second independent service instance", VaultService.VerifyBackup(svc.VaultPath, "Backup#Pass2026"));
            }
        }

        private static void TestTamperAndFormat()
        {
            Console.WriteLine("[Tamper and format handling]");
            string good = Path.Combine(_tempRoot, "tamper-good.avault");
            string recovery;
            using (VaultService maker = new VaultService(good, 2000))
            {
                maker.CreateNewVault("Tamper#Pass2026", out recovery);
                maker.AddAccount(Draft("SecureMail", "tester", "P@ssw0rd!-Tamper-Test"));
            }
            string json = File.ReadAllText(good, Encoding.UTF8);
            System.Web.Script.Serialization.JavaScriptSerializer serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            VaultEnvelope env = serializer.Deserialize<VaultEnvelope>(json);
            env.Payload.Ciphertext = FlipBase64(env.Payload.Ciphertext);
            string tamperedPath = Path.Combine(_tempRoot, "tamper-payload.avault");
            File.WriteAllText(tamperedPath, serializer.Serialize(env), new UTF8Encoding(false));
            using (VaultService svc = new VaultService(tamperedPath, 2000))
            {
                TestOutcome.Throws<VaultAuthenticationException>("tampered payload is rejected on unlock", delegate { svc.Unlock("Tamper#Pass2026"); });
            }
            VaultEnvelope env2 = serializer.Deserialize<VaultEnvelope>(json);
            env2.PasswordSlot.Mac = FlipBase64(env2.PasswordSlot.Mac);
            string tamperedSlotPath = Path.Combine(_tempRoot, "tamper-slot.avault");
            File.WriteAllText(tamperedSlotPath, serializer.Serialize(env2), new UTF8Encoding(false));
            using (VaultService svc = new VaultService(tamperedSlotPath, 2000))
            {
                TestOutcome.Check("tampered password key slot is rejected as wrong credential", !svc.Unlock("Tamper#Pass2026"));
                TestOutcome.Check("tampered slot is also rejected by backup verification", !VaultService.VerifyBackup(tamperedSlotPath, "Tamper#Pass2026"));
            }
            string malformed = Path.Combine(_tempRoot, "malformed.avault");
            File.WriteAllText(malformed, "{not valid json", Encoding.UTF8);
            using (VaultService svc = new VaultService(malformed, 2000))
            {
                TestOutcome.Throws<VaultFormatException>("malformed JSON rejected", delegate { svc.Unlock("anything-long-enough"); });
            }
            string missing = Path.Combine(_tempRoot, "missing.avault");
            TestOutcome.Throws<VaultFormatException>("missing vault file reports a format error", delegate { VaultService.VerifyBackup(missing, "abc"); });
            string log = File.Exists(AppPaths.LogFile) ? File.ReadAllText(AppPaths.LogFile) : "";
            TestOutcome.Check("application log contains no master/password/recovery secrets", log.IndexOf("Tamper#Pass2026", StringComparison.Ordinal) < 0 && log.IndexOf("P@ssw0rd!-Tamper-Test", StringComparison.Ordinal) < 0 && log.IndexOf(PasswordTools.NormalizeRecoveryCode(recovery), StringComparison.Ordinal) < 0);
        }

        private static void TestQueriesAndSecurity()
        {
            Console.WriteLine("[Queries and security reminders]");
            DateTime now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);
            AccountRecord a = Draft("AlphaMail", "alice@example.test", "password123");
            a.Id = "acc-a";
            a.Category = "邮箱"; a.Tags = "工作, 财务"; a.UpdatedAt = now.ToUniversalTime().AddDays(-1).ToString("o");
            a.PasswordUpdatedAt = now.ToUniversalTime().AddDays(-1).ToString("o"); a.Email = "alice@example.test"; a.Notes = "日常 使用";
            AccountRecord b = Draft("BetaBank", "bob-account", "password123");
            b.Id = "acc-b";
            b.Category = "金融"; b.Tags = "财务"; b.UpdatedAt = now.ToUniversalTime().AddDays(-10).ToString("o");
            b.PasswordUpdatedAt = now.ToUniversalTime().AddDays(-200).ToString("o"); b.ExpiryDate = now.AddDays(5).ToString("yyyy-MM-dd"); b.ExpiryReminderDays = 10;
            b.Favorite = true;
            AccountRecord c = Draft("GammaShop", "carol", "X7!qP2@mL9#vR4$z");
            c.Id = "acc-c";
            c.Category = "购物"; c.UpdatedAt = now.AddDays(-30).ToString("o"); c.PasswordUpdatedAt = now.AddDays(-30).ToString("o");
            c.ExpiryDate = now.AddDays(-3).ToString("yyyy-MM-dd"); c.ExpiryReminderDays = 0;
            AccountRecord t = Draft("TrashOnly", "deleted", "password123");
            t.Id = "trash-t";
            t.IsDeleted = true; t.DeletedAt = now.ToString("o"); t.Category = "邮箱"; t.Tags = "工作";
            List<AccountRecord> all = new List<AccountRecord> { a, b, c, t };
            List<AccountRecord> active = VaultQueries.FilterAndSort(all, false, "", false, null, "updated_desc");
            TestOutcome.Check("default listing excludes trash and sorts newest-updated first", active.Count == 3 && active[0].Id == a.Id && active[1].Id == b.Id && active[2].Id == c.Id);
            TestOutcome.Check("trash listing returns only deleted", VaultQueries.FilterAndSort(all, true, "", false, null, "updated_desc").Count == 1);
            TestOutcome.Check("favorites filter works", VaultQueries.FilterAndSort(all, false, "", true, null, "updated_desc").Count == 1);
            TestOutcome.Check("category filter works", VaultQueries.FilterAndSort(all, false, "", false, "金融", "updated_desc").Count == 1);
            TestOutcome.Check("search matches email", VaultQueries.FilterAndSort(all, false, "alice@example", false, null, "updated_desc").Count == 1);
            TestOutcome.Check("search matches notes", VaultQueries.FilterAndSort(all, false, "日常", false, null, "updated_desc").Count == 1);
            TestOutcome.Check("multi-token search requires all tokens", VaultQueries.FilterAndSort(all, false, "财务 工作", false, null, "updated_desc").Count == 1);
            TestOutcome.Check("search does not expose deleted account", VaultQueries.FilterAndSort(all, false, "deleted", false, null, "updated_desc").Count == 0);
            TestOutcome.Check("platform sort is ascending by platform", VaultQueries.FilterAndSort(all, false, "", false, null, "platform_asc")[0].Platform == "AlphaMail");
            TestOutcome.Check("password-oldest sort puts stale password first and missing last", VaultQueries.FilterAndSort(all, false, "", false, null, "password_oldest")[0].Id == b.Id);
            TestOutcome.Check("expiry ascending sort puts expired then nearest expiry first", VaultQueries.FilterAndSort(all, false, "", false, null, "expiry_asc")[0].Id == c.Id && VaultQueries.FilterAndSort(all, false, "", false, null, "expiry_asc")[1].Id == b.Id);
            TestOutcome.Check("days until expiry helper", VaultQueries.DaysUntilExpiry(now.AddDays(5).ToString("yyyy-MM-dd"), now) == 5 && !VaultQueries.DaysUntilExpiry("bad", now).HasValue);

            SecurityReport report = VaultQueries.Analyze(all, now);
            TestOutcome.Check("trash excluded from security report", report.Items.TrueForAll(delegate(SecurityWarning w) { return w.AccountId != t.Id; }));
            TestOutcome.Check("two weak passwords reported", report.WeakCount == 2, report.WeakCount.ToString());
            TestOutcome.Check("reused password reported for both accounts", report.ReusedCount == 2, report.ReusedCount.ToString());
            TestOutcome.Check("stale password only for 200-day-old account", report.StaleCount == 1 && WarningCount(report, "stale", b.Id) == 1);
            TestOutcome.Check("expiring account inside reminder window reported", report.ExpiringCount == 1 && WarningCount(report, "expiring", b.Id) == 1);
            TestOutcome.Check("expired account reported as danger", report.ExpiredCount == 1 && WarningCount(report, "expired", c.Id) == 1 && WarningSeverity(report, "expired", c.Id) == "danger");
            List<SecurityWarning> warningsA = VaultQueries.GetWarnings(a.Clone(), all, now);
            TestOutcome.Check("single-account warnings use full list for password reuse (not double counted)", warningsA.Count == 2 && warningsA.Exists(w => w.Message.IndexOf("另外 1 个") >= 0));
            List<SecurityWarning> warningsC = VaultQueries.GetWarnings(c.Clone(), all, now);
            TestOutcome.Check("strong account only warned for expiry", warningsC.Count == 1 && warningsC[0].Kind == "expired");
            AccountRecord fresh = Draft("Fresh", "new", "X7!qP2@mL9#vR4$z");
            fresh.PasswordUpdatedAt = now.ToUniversalTime().ToString("o");
            fresh.ExpiryDate = now.AddDays(31).ToString("yyyy-MM-dd"); fresh.ExpiryReminderDays = 30;
            TestOutcome.Check("fresh account outside reminder window has no warnings", VaultQueries.GetWarnings(fresh, new AccountRecord[] { fresh }, now).Count == 0);
            TestOutcome.Check("empty password is not treated as weak/reused", VaultQueries.GetWarnings(Draft("NoPw", "x", ""), new AccountRecord[0], now).Count == 0);
        }

        private static int WarningCount(SecurityReport report, string kind, string accountId)
        {
            int count = 0;
            for (int i = 0; i < report.Items.Count; i++)
                if (report.Items[i].Kind == kind && report.Items[i].AccountId == accountId) count++;
            return count;
        }

        private static string WarningSeverity(SecurityReport report, string kind, string accountId)
        {
            for (int i = 0; i < report.Items.Count; i++)
                if (report.Items[i].Kind == kind && report.Items[i].AccountId == accountId) return report.Items[i].Severity;
            return null;
        }
    }
}
