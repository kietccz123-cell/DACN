using System;
using System.Security.Cryptography;

namespace WebQuanLyKhachSan.Services
{
    /// <summary>
    /// Băm và kiểm tra mật khẩu bằng PBKDF2-SHA256 (có sẵn trong .NET, không cần thư viện ngoài).
    /// Định dạng lưu trong DB: PBKDF2$<số vòng lặp>$<salt base64>$<hash base64>
    /// </summary>
    public static class PasswordHasher
    {
        private const string Prefix = "PBKDF2";
        private const int Iterations = 100_000;
        private const int SaltSize = 16;   // 128 bit
        private const int KeySize = 32;    // 256 bit

        /// <summary>
        /// Giá trị đánh dấu tài khoản Google tạo từ phiên bản cũ (trước đây dùng mật khẩu cố định "GoogleLogin").
        /// Không phải định dạng PBKDF2 nên KHÔNG BAO GIỜ đăng nhập bằng mật khẩu được.
        /// </summary>
        public const string GoogleLegacyMarker = "GOOGLE_LEGACY";

        public static string Hash(string password)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
            byte[] key = Rfc2898DeriveBytes.Pbkdf2(password ?? string.Empty, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
            return $"{Prefix}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
        }

        public static bool IsHashed(string? stored)
            => !string.IsNullOrEmpty(stored) && stored.StartsWith(Prefix + "$", StringComparison.Ordinal);

        public static bool Verify(string? password, string? stored)
        {
            if (password == null || !IsHashed(stored)) return false;

            var parts = stored!.Split('$');
            if (parts.Length != 4 || !int.TryParse(parts[1], out int iterations) || iterations <= 0) return false;

            try
            {
                byte[] salt = Convert.FromBase64String(parts[2]);
                byte[] expected = Convert.FromBase64String(parts[3]);
                byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
                return CryptographicOperations.FixedTimeEquals(actual, expected);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        /// <summary>Tạo mật khẩu ngẫu nhiên đã băm (dùng cho tài khoản đăng nhập bằng Google).</summary>
        public static string RandomHashed()
            => Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    }
}

