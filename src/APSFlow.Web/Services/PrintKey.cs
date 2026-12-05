using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace APSFlow.Web.Services;

/// <summary>
/// 개발 명세 PDF를 만드는 스크립트(tools/build-guide-pdf.ps1)용 1회성 열쇠.
/// 서버가 켜질 때마다 새로 만들어 이 PC의 임시 폴더에만 적어 두고, 인쇄용 화면 주소에 <c>?printKey=</c>로 붙여 오면
/// 로그인 없이 개발자 권한으로 그 화면만 열어 준다. 파일을 읽을 수 있는 사람(같은 PC의 같은 사용자)만 쓸 수 있다.
/// </summary>
public static class PrintKey
{
    public static readonly string FilePath = Path.Combine(Path.GetTempPath(), "apsflow-print.key");

    /// <summary>열쇠로 열 수 있는 화면 (개발자 권한이 필요한 인쇄용 화면).</summary>
    public const string PrintPath = "/dev/spec/print";

    public static string CreateAndSave()
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        File.WriteAllText(FilePath, key);
        return key;
    }

    public static bool Matches(string key, string? given) =>
        given is { Length: > 0 } g &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(key), Encoding.ASCII.GetBytes(g));

    /// <summary>열쇠로 들어온 요청에 붙이는 사용자 (회원 아님, 개발자 권한만).</summary>
    public static ClaimsPrincipal Principal() => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.Name, "PDF"), new Claim(ClaimTypes.Role, AuthClaims.DeveloperRole)], "PrintKey"));
}
