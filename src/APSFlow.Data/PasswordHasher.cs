using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace APSFlow.Data;

/// <summary>
/// 비밀번호 해시 (PBKDF2-HMAC-SHA512, 반복 210,000회, salt 16바이트).
/// 저장 형식 : <c>v1$반복횟수$salt(Base64)$hash(Base64)</c>. 평문 비밀번호는 어디에도 저장하지 않는다.
/// </summary>
public static class PasswordHasher
{
    private const string Version = "v1";
    private const int Iterations = 210_000;
    private const int SaltSize = 16;
    private const int HashSize = 64;

    /// <summary>새 salt로 해시를 만든다 (같은 비밀번호도 매번 다른 값).</summary>
    public static string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA512, HashSize);
        return string.Join('$', Version, Iterations.ToString(CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    /// <summary>비밀번호가 저장된 해시와 맞는지 확인한다 (시간 차이로 정보가 새지 않는 비교).</summary>
    public static bool Verify(string password, string stored)
    {
        if (password is null || string.IsNullOrEmpty(stored))
            return false;
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != Version
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations) || iterations < 1)
            return false;
        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA512, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>관리자가 발급하는 임시 비밀번호 (영문 대소문자 + 숫자 + 특수문자, 12자, 헷갈리는 글자 제외).</summary>
    public static string NewTemporary()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", lower = "abcdefghijkmnpqrstuvwxyz", digits = "23456789", special = "!@#$%*?";
        const string all = upper + lower + digits + special;
        var chars = new List<char>
        {
            upper[RandomNumberGenerator.GetInt32(upper.Length)],
            lower[RandomNumberGenerator.GetInt32(lower.Length)],
            digits[RandomNumberGenerator.GetInt32(digits.Length)],
            special[RandomNumberGenerator.GetInt32(special.Length)],
        };
        while (chars.Count < 12)
            chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);
        // 섞기 (Fisher-Yates)
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars.ToArray());
    }
}
