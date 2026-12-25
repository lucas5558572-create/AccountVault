using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AccountVault
{
    public class StrengthInfo
    {
        public int Score { get; set; }
        public int Bits { get; set; }
        public string Label { get; set; }
        public string Hint { get; set; }
    }

    /// <summary>密码生成、强度评估与恢复码的编码工具。</summary>
    public static class PasswordTools
    {
        public const string LowerAlphabet = "abcdefghijklmnopqrstuvwxyz";
        public const string UpperAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        public const string DigitAlphabet = "0123456789";
        public const string SymbolAlphabet = "!@#$%^&*()-_=+[]{};:,.?";
        private const string AmbiguousCharacters = "0O1lI";
        private const string RecoveryAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        public const int RecoveryCodeLength = 32;

        public static string GeneratePassword(int length, bool lower, bool upper, bool digits,
            bool symbols, bool excludeAmbiguous)
        {
            if (length < 4 || length > 256) throw new ArgumentOutOfRangeException("length", "密码长度需在 4 到 256 之间。");
            List<char[]> classes = new List<char[]>();
            if (lower) classes.Add(FilterAlphabet(LowerAlphabet, excludeAmbiguous));
            if (upper) classes.Add(FilterAlphabet(UpperAlphabet, excludeAmbiguous));
            if (digits) classes.Add(FilterAlphabet(DigitAlphabet, excludeAmbiguous));
            if (symbols) classes.Add(FilterAlphabet(SymbolAlphabet, excludeAmbiguous));
            if (classes.Count == 0) throw new ArgumentException("至少选择一种字符类型。");
            if (length < classes.Count) throw new ArgumentException("当前长度不足以覆盖已选择的字符类型。");
            StringBuilder all = new StringBuilder();
            for (int i = 0; i < classes.Count; i++) all.Append(classes[i]);
            string pool = all.ToString();
            char[] result = new char[length];
            int pos = 0;
            for (int i = 0; i < classes.Count; i++)
                result[pos++] = classes[i][NextInt(classes[i].Length)];
            while (pos < length) result[pos++] = pool[NextInt(pool.Length)];
            for (int i = length - 1; i > 0; i--)
            {
                int j = NextInt(i + 1);
                char tmp = result[i];
                result[i] = result[j];
                result[j] = tmp;
            }
            return new string(result);
        }

        private static char[] FilterAlphabet(string alphabet, bool excludeAmbiguous)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < alphabet.Length; i++)
            {
                if (excludeAmbiguous && AmbiguousCharacters.IndexOf(alphabet[i]) >= 0) continue;
                builder.Append(alphabet[i]);
            }
            return builder.ToString().ToCharArray();
        }

        private static int NextInt(int exclusiveMax)
        {
            if (exclusiveMax <= 0) throw new ArgumentOutOfRangeException("exclusiveMax");
            byte[] buffer = new byte[4];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                uint limit = uint.MaxValue - (uint.MaxValue % (uint)exclusiveMax);
                while (true)
                {
                    rng.GetBytes(buffer);
                    uint value = BitConverter.ToUInt32(buffer, 0);
                    if (value < limit) return (int)(value % (uint)exclusiveMax);
                }
            }
        }

        public static StrengthInfo AssessStrength(string password)
        {
            StrengthInfo info = new StrengthInfo();
            if (string.IsNullOrEmpty(password))
            {
                info.Score = 0;
                info.Bits = 0;
                info.Label = "未设置";
                info.Hint = "尚未记录登录密码";
                return info;
            }
            bool lower = false, upper = false, digit = false, symbol = false, other = false;
            HashSet<char> distinct = new HashSet<char>();
            for (int i = 0; i < password.Length; i++)
            {
                char c = password[i];
                distinct.Add(c);
                if (c >= 'a' && c <= 'z') lower = true;
                else if (c >= 'A' && c <= 'Z') upper = true;
                else if (c >= '0' && c <= '9') digit = true;
                else if (char.IsLetterOrDigit(c)) other = true;
                else symbol = true;
            }
            int pool = 0;
            if (lower) pool += 26;
            if (upper) pool += 26;
            if (digit) pool += 10;
            if (symbol) pool += 24;
            if (other) pool += 100;
            double bits = password.Length * Math.Log(Math.Max(2, pool), 2);
            string normalized = password.ToLowerInvariant().Replace("@", "a").Replace("0", "o")
                .Replace("1", "i").Replace("3", "e").Replace("$", "s").Replace("5", "s");
            string[] common = new string[] {
                "password", "123456", "12345678", "123456789", "qwerty", "asdfgh", "zxcvbn",
                "abc123", "admin", "letmein", "iloveyou", "welcome", "888888", "666666", "000000",
                "111111", "11111111", "qazwsx", "passw0rd", "dragon", "monkey", "football"
            };
            bool commonHit = false;
            for (int i = 0; i < common.Length; i++)
            {
                if (normalized.IndexOf(common[i], StringComparison.Ordinal) >= 0)
                {
                    commonHit = true;
                    break;
                }
            }
            if (commonHit) bits = Math.Min(bits, 24);
            if (distinct.Count <= 1) bits = Math.Min(bits, 12);
            if (password.Length < 8) bits = Math.Min(bits, 35);
            info.Bits = (int)Math.Round(bits);
            if (password.Length < 8 || bits < 40)
            {
                info.Score = 1;
                info.Label = "弱";
                info.Hint = "容易猜测，建议改用更长的随机密码";
            }
            else if (bits < 65)
            {
                info.Score = 2;
                info.Label = "一般";
                info.Hint = "建议至少 12 位并混合大小写、数字和符号";
            }
            else if (bits < 90)
            {
                info.Score = 3;
                info.Label = "强";
                info.Hint = "长度和字符组合良好";
            }
            else
            {
                info.Score = 4;
                info.Label = "很强";
                info.Hint = "随机生成的高强度密码";
            }
            return info;
        }

        public static string GenerateRecoveryCodeRaw()
        {
            byte[] bytes = new byte[20];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return EncodeRecoveryBytes(bytes);
        }

        private static string EncodeRecoveryBytes(byte[] bytes)
        {
            StringBuilder builder = new StringBuilder();
            int buffer = 0;
            int bitsLeft = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                buffer = (buffer << 8) | bytes[i];
                bitsLeft += 8;
                while (bitsLeft >= 5)
                {
                    bitsLeft -= 5;
                    builder.Append(RecoveryAlphabet[(buffer >> bitsLeft) & 31]);
                }
            }
            if (bitsLeft > 0) builder.Append(RecoveryAlphabet[(buffer << (5 - bitsLeft)) & 31]);
            return builder.ToString();
        }

        /// <summary>接受带空格/连字符、大小写混合以及易混淆 I/L/O 的恢复密钥输入；无效时返回 null。</summary>
        public static string NormalizeRecoveryCode(string input)
        {
            if (string.IsNullOrEmpty(input)) return null;
            StringBuilder builder = new StringBuilder();
            string upper = input.ToUpperInvariant();
            for (int i = 0; i < upper.Length; i++)
            {
                char c = upper[i];
                if (c == ' ' || c == '\r' || c == '\n' || c == '\t' || c == '-' || c == '_') continue;
                if (c == 'I' || c == 'L') c = '1';
                else if (c == 'O') c = '0';
                if (RecoveryAlphabet.IndexOf(c) < 0) return null;
                builder.Append(c);
            }
            if (builder.Length != RecoveryCodeLength) return null;
            return builder.ToString();
        }

        public static string FormatRecoveryCode(string raw)
        {
            string normalized = NormalizeRecoveryCode(raw);
            if (normalized == null) throw new ArgumentException("恢复密钥格式无效。", "raw");
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < normalized.Length; i++)
            {
                if (i > 0 && i % 4 == 0) builder.Append('-');
                builder.Append(normalized[i]);
            }
            return builder.ToString();
        }
    }

    /// <summary>
    /// 加密格式 v1：PBKDF2-HMAC-SHA256 派生 KEK；AES-256-CBC（PKCS7）+ HMAC-SHA256 加密认证；
    /// 数据密钥由独立主密码槽和恢复密钥槽包裹；每次保存载荷重新随机生成 IV。
    /// </summary>
    public static class VaultCrypto
    {
        public const int CurrentVersion = 1;
        public const int DefaultIterations = 600000;
        public const int MinIterations = 1000;
        public const int MaxIterations = 2000000;
        public const int SaltBytes = 16;
        public const int IVBytes = 16;
        public const int MacBytes = 32;
        public const int DataKeyBytes = 64;
        private const int KekBytes = 64;
        private const int MaxCiphertextBytes = 64 * 1024 * 1024;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static byte[] RandomBytes(int length)
        {
            if (length < 1) throw new ArgumentOutOfRangeException("length");
            byte[] bytes = new byte[length];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return bytes;
        }

        public static byte[] CreateDataKey()
        {
            return RandomBytes(DataKeyBytes);
        }

        /// <summary>标准 PBKDF2-HMAC-SHA256。手动实现以确保在 .NET Framework 4.8 上算法明确。</summary>
        public static byte[] Pbkdf2Sha256(byte[] password, byte[] salt, int iterations, int outputBytes)
        {
            if (password == null) throw new ArgumentNullException("password");
            if (salt == null) throw new ArgumentNullException("salt");
            if (iterations < 1) throw new ArgumentOutOfRangeException("iterations");
            if (outputBytes < 1) throw new ArgumentOutOfRangeException("outputBytes");
            int blockCount = (outputBytes + 31) / 32;
            byte[] result = new byte[outputBytes];
            int offset = 0;
            using (HMACSHA256 hmac = new HMACSHA256(password))
            {
                for (int blockIndex = 1; blockIndex <= blockCount; blockIndex++)
                {
                    byte[] firstInput = new byte[salt.Length + 4];
                    Buffer.BlockCopy(salt, 0, firstInput, 0, salt.Length);
                    firstInput[salt.Length] = (byte)(blockIndex >> 24);
                    firstInput[salt.Length + 1] = (byte)(blockIndex >> 16);
                    firstInput[salt.Length + 2] = (byte)(blockIndex >> 8);
                    firstInput[salt.Length + 3] = (byte)blockIndex;
                    byte[] u = hmac.ComputeHash(firstInput);
                    byte[] t = (byte[])u.Clone();
                    for (int round = 1; round < iterations; round++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int j = 0; j < t.Length; j++) t[j] ^= u[j];
                    }
                    int take = Math.Min(32, outputBytes - offset);
                    Buffer.BlockCopy(t, 0, result, offset, take);
                    offset += take;
                }
            }
            return result;
        }

        private static byte[] DeriveKek(string secret, byte[] salt, int iterations, string purpose)
        {
            if (secret == null) throw new ArgumentNullException("secret");
            byte[] material = Encoding.UTF8.GetBytes("AccountVault:v1:" + purpose + ":" + secret);
            try
            {
                return Pbkdf2Sha256(material, salt, iterations, KekBytes);
            }
            finally
            {
                Array.Clear(material, 0, material.Length);
            }
        }

        private static byte[] AesCbcEncrypt(byte[] key, byte[] iv, byte[] plaintext)
        {
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = key;
                aes.IV = iv;
                using (ICryptoTransform encryptor = aes.CreateEncryptor())
                    return encryptor.TransformFinalBlock(plaintext, 0, plaintext.Length);
            }
        }

        private static byte[] AesCbcDecrypt(byte[] key, byte[] iv, byte[] ciphertext)
        {
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = key;
                aes.IV = iv;
                using (ICryptoTransform decryptor = aes.CreateDecryptor())
                    return decryptor.TransformFinalBlock(ciphertext, 0, ciphertext.Length);
            }
        }

        private static byte[] Combine(params byte[][] parts)
        {
            int total = 0;
            for (int i = 0; i < parts.Length; i++) total += parts[i].Length;
            byte[] result = new byte[total];
            int offset = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                Buffer.BlockCopy(parts[i], 0, result, offset, parts[i].Length);
                offset += parts[i].Length;
            }
            return result;
        }

        private static byte[] Hmac(byte[] key, byte[] data)
        {
            using (HMACSHA256 hmac = new HMACSHA256(key)) return hmac.ComputeHash(data);
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static byte[] SlotAad(string purpose)
        {
            return Encoding.ASCII.GetBytes("AccountVault:key-slot:" + purpose + ":v1");
        }

        private static byte[] PayloadAad()
        {
            return Encoding.ASCII.GetBytes("AccountVault:payload:v1");
        }

        public static KeySlot WrapDataKey(string secret, string purpose, byte[] dataKey, int iterations)
        {
            if (dataKey == null || dataKey.Length != DataKeyBytes) throw new ArgumentException("数据密钥长度无效。");
            byte[] salt = RandomBytes(SaltBytes);
            byte[] iv = RandomBytes(IVBytes);
            byte[] kek = DeriveKek(secret, salt, iterations, purpose);
            try
            {
                byte[] encKey = new byte[32];
                byte[] macKey = new byte[32];
                Buffer.BlockCopy(kek, 0, encKey, 0, 32);
                Buffer.BlockCopy(kek, 32, macKey, 0, 32);
                byte[] ciphertext = AesCbcEncrypt(encKey, iv, dataKey);
                byte[] mac = Hmac(macKey, Combine(SlotAad(purpose), salt, iv, ciphertext));
                KeySlot slot = new KeySlot();
                slot.Salt = Convert.ToBase64String(salt);
                slot.IV = Convert.ToBase64String(iv);
                slot.Ciphertext = Convert.ToBase64String(ciphertext);
                slot.Mac = Convert.ToBase64String(mac);
                return slot;
            }
            finally
            {
                Array.Clear(kek, 0, kek.Length);
            }
        }

        /// <summary>解开数据密钥。秘密不正确或槽被篡改时抛出 VaultAuthenticationException。</summary>
        public static byte[] UnwrapDataKey(KeySlot slot, string secret, string purpose, int iterations)
        {
            if (slot == null) throw new VaultFormatException("密钥槽缺失。");
            byte[] salt, iv, ciphertext, mac;
            try
            {
                salt = Convert.FromBase64String(slot.Salt ?? "");
                iv = Convert.FromBase64String(slot.IV ?? "");
                ciphertext = Convert.FromBase64String(slot.Ciphertext ?? "");
                mac = Convert.FromBase64String(slot.Mac ?? "");
            }
            catch (FormatException)
            {
                throw new VaultFormatException("密钥槽编码损坏。");
            }
            if (salt.Length != SaltBytes || iv.Length != IVBytes || mac.Length != MacBytes ||
                ciphertext.Length != DataKeyBytes + 16)
                throw new VaultFormatException("密钥槽长度无效。");
            byte[] kek = DeriveKek(secret, salt, iterations, purpose);
            byte[] encKey = new byte[32];
            byte[] macKey = new byte[32];
            try
            {
                Buffer.BlockCopy(kek, 0, encKey, 0, 32);
                Buffer.BlockCopy(kek, 32, macKey, 0, 32);
                byte[] expected = Hmac(macKey, Combine(SlotAad(purpose), salt, iv, ciphertext));
                if (!FixedTimeEquals(expected, mac)) throw new VaultAuthenticationException("密码不正确或密钥槽已损坏。");
                byte[] plaintext;
                try
                {
                    plaintext = AesCbcDecrypt(encKey, iv, ciphertext);
                }
                catch (CryptographicException)
                {
                    throw new VaultAuthenticationException("密码不正确或密钥槽已损坏。");
                }
                if (plaintext.Length != DataKeyBytes) throw new VaultAuthenticationException("数据密钥长度无效。");
                return plaintext;
            }
            finally
            {
                Array.Clear(kek, 0, kek.Length);
                Array.Clear(encKey, 0, encKey.Length);
                Array.Clear(macKey, 0, macKey.Length);
            }
        }

        public static EncryptedBlob EncryptPayload(byte[] dataKey, byte[] plaintext)
        {
            if (dataKey == null || dataKey.Length != DataKeyBytes) throw new ArgumentException("数据密钥长度无效。");
            if (plaintext == null) throw new ArgumentNullException("plaintext");
            byte[] encKey = new byte[32];
            byte[] macKey = new byte[32];
            Buffer.BlockCopy(dataKey, 0, encKey, 0, 32);
            Buffer.BlockCopy(dataKey, 32, macKey, 0, 32);
            byte[] iv = RandomBytes(IVBytes);
            byte[] ciphertext = AesCbcEncrypt(encKey, iv, plaintext);
            byte[] mac = Hmac(macKey, Combine(PayloadAad(), iv, ciphertext));
            EncryptedBlob blob = new EncryptedBlob();
            blob.IV = Convert.ToBase64String(iv);
            blob.Ciphertext = Convert.ToBase64String(ciphertext);
            blob.Mac = Convert.ToBase64String(mac);
            return blob;
        }

        public static byte[] DecryptPayload(byte[] dataKey, EncryptedBlob blob)
        {
            if (dataKey == null || dataKey.Length != DataKeyBytes) throw new ArgumentException("数据密钥长度无效。");
            if (blob == null) throw new VaultFormatException("加密载荷缺失。");
            byte[] iv, ciphertext, mac;
            try
            {
                iv = Convert.FromBase64String(blob.IV ?? "");
                ciphertext = Convert.FromBase64String(blob.Ciphertext ?? "");
                mac = Convert.FromBase64String(blob.Mac ?? "");
            }
            catch (FormatException)
            {
                throw new VaultFormatException("加密载荷编码损坏。");
            }
            if (iv.Length != IVBytes || mac.Length != MacBytes || ciphertext.Length == 0 ||
                ciphertext.Length % 16 != 0 || ciphertext.Length > MaxCiphertextBytes)
                throw new VaultFormatException("加密载荷长度无效。");
            byte[] encKey = new byte[32];
            byte[] macKey = new byte[32];
            Buffer.BlockCopy(dataKey, 0, encKey, 0, 32);
            Buffer.BlockCopy(dataKey, 32, macKey, 0, 32);
            byte[] expected = Hmac(macKey, Combine(PayloadAad(), iv, ciphertext));
            if (!FixedTimeEquals(expected, mac)) throw new VaultAuthenticationException("载荷完整性校验失败。");
            try
            {
                return AesCbcDecrypt(encKey, iv, ciphertext);
            }
            catch (CryptographicException)
            {
                throw new VaultAuthenticationException("载荷解密失败。");
            }
        }

        public static VaultEnvelope CreateEnvelope(string password, string recoveryRaw, byte[] dataKey,
            byte[] payloadPlaintext, int iterations, DateTime utcNow)
        {
            ValidateIterations(iterations);
            string now = IsoTime.FromUtc(utcNow);
            VaultEnvelope env = new VaultEnvelope();
            env.Version = CurrentVersion;
            env.CreatedAt = now;
            env.UpdatedAt = now;
            env.Iterations = iterations;
            env.PasswordSlot = WrapDataKey(password, "password", dataKey, iterations);
            env.RecoverySlot = WrapDataKey(recoveryRaw, "recovery", dataKey, iterations);
            env.Payload = EncryptPayload(dataKey, payloadPlaintext);
            return env;
        }

        public static void ValidateIterations(int iterations)
        {
            if (iterations < MinIterations || iterations > MaxIterations)
                throw new VaultFormatException("不支持的密钥派生迭代次数。");
        }

        public static void ValidateEnvelope(VaultEnvelope env)
        {
            if (env == null) throw new VaultFormatException("保险库文件为空。");
            if (env.Version != CurrentVersion) throw new VaultFormatException("不支持的保险库版本。");
            ValidateIterations(env.Iterations);
            ValidateSlot(env.PasswordSlot);
            ValidateSlot(env.RecoverySlot);
            if (env.Payload == null) throw new VaultFormatException("加密载荷缺失。");
            byte[] iv = DecodeStrict(env.Payload.IV, "载荷 IV 无效。");
            byte[] mac = DecodeStrict(env.Payload.Mac, "载荷 MAC 无效。");
            byte[] cipher = DecodeStrict(env.Payload.Ciphertext, "载荷密文无效。");
            if (iv.Length != IVBytes || mac.Length != MacBytes || cipher.Length == 0 ||
                cipher.Length % 16 != 0 || cipher.Length > MaxCiphertextBytes)
                throw new VaultFormatException("加密载荷长度无效。");
        }

        private static void ValidateSlot(KeySlot slot)
        {
            if (slot == null) throw new VaultFormatException("密钥槽缺失。");
            byte[] salt = DecodeStrict(slot.Salt, "密钥槽盐值无效。");
            byte[] iv = DecodeStrict(slot.IV, "密钥槽 IV 无效。");
            byte[] mac = DecodeStrict(slot.Mac, "密钥槽 MAC 无效。");
            byte[] cipher = DecodeStrict(slot.Ciphertext, "密钥槽密文无效。");
            if (salt.Length != SaltBytes || iv.Length != IVBytes || mac.Length != MacBytes ||
                cipher.Length != DataKeyBytes + 16)
                throw new VaultFormatException("密钥槽长度无效。");
        }

        private static byte[] DecodeStrict(string value, string error)
        {
            try
            {
                return Convert.FromBase64String(value ?? "");
            }
            catch (FormatException)
            {
                throw new VaultFormatException(error);
            }
        }
    }
}
