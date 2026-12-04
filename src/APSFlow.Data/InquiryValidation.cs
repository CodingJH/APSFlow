using System.Text.RegularExpressions;

namespace APSFlow.Data;

/// <summary>
/// 문의 입력값 검증 규칙. 화면(입력 양식)과 저장(Repository)에서 같은 규칙을 쓴다.
/// </summary>
public static partial class InquiryValidation
{
    /// <summary>성함 검증. 문제가 없으면 null, 있으면 사용자에게 보여 줄 메시지.</summary>
    public static string? CheckName(string? name)
    {
        var n = name?.Trim() ?? "";
        if (n.Length == 0) return "성함을 입력해 주세요.";
        if (n.Length < 2 || n.Length > 50) return "성함은 2~50자로 입력해 주세요.";

        // 한글 자음·모음(ㄱ, ㅏ 등) 낱자가 섞이면 실제 이름이 아니다 (예 : ㅋㅋㅋ, ㅏㅏ, 홍ㄱ동)
        if (n.Any(IsHangulJamo)) return "성함은 자음이나 모음만으로 입력할 수 없습니다.";

        if (n.Any(char.IsDigit)) return "성함에는 숫자를 쓸 수 없습니다.";
        if (!n.All(c => char.IsLetter(c) || c is ' ' or '.' or '-' or '\'' or '·'))
            return "성함에는 글자와 공백, 마침표(.), 하이픈(-)만 쓸 수 있습니다.";
        if (!n.Any(char.IsLetter)) return "성함을 입력해 주세요.";
        return null;
    }

    /// <summary>전화번호(국가번호 제외)는 숫자만 7~15자리 (국제 표준 E.164 최대 15자리).</summary>
    public static bool IsPhoneDigits(string? phone) => phone is not null && PhoneDigits().IsMatch(phone);

    /// <summary>
    /// 이메일 형식 : 아이디@도메인.최상위도메인 (예 : name@example.com).
    /// 아이디는 영문·숫자·._%+-, 도메인은 영문·숫자·하이픈 이름을 점으로 잇고 최상위 도메인은 영문 2자 이상.
    /// 점이 연속되거나 맨 앞·뒤에 오면 안 된다.
    /// </summary>
    public static bool IsEmail(string? email) =>
        email is { Length: > 0 and <= 200 } && !email.Contains("..") && Email().IsMatch(email);

    /// <summary>국가번호 형식 : +와 숫자 1~4자리 (예 : +82, +1, +886).</summary>
    public static bool IsDialCode(string? code) => code is not null && DialCode().IsMatch(code);

    /// <summary>국가 코드 형식 : ISO 3166-1 alpha-2 대문자 (예 : KR).</summary>
    public static bool IsRegion(string? region) => region is not null && Region().IsMatch(region);

    /// <summary>한글 자모 낱자 (초성·중성·종성, 호환 자모, 확장 자모).</summary>
    public static bool IsHangulJamo(char c) =>
        c is >= (char)0x1100 and <= (char)0x11FF      // 한글 자모
          or >= (char)0x3130 and <= (char)0x318F      // 호환 자모 (ㄱ, ㅏ …)
          or >= (char)0xA960 and <= (char)0xA97F      // 자모 확장-A
          or >= (char)0xD7B0 and <= (char)0xD7FF;     // 자모 확장-B

    /// <summary>사업자등록번호 10자리(숫자만)와 국세청 검증 규칙(가중치 1,3,7,1,3,7,1,3,5 체크섬).</summary>
    public static bool IsBizNo(string? bizNo)
    {
        if (bizNo is not { Length: 10 } || !bizNo.All(char.IsAsciiDigit))
            return false;
        int[] weights = [1, 3, 7, 1, 3, 7, 1, 3, 5];
        var sum = 0;
        for (var i = 0; i < 9; i++)
            sum += (bizNo[i] - '0') * weights[i];
        sum += (bizNo[8] - '0') * 5 / 10;
        return (10 - sum % 10) % 10 == bizNo[9] - '0';
    }

    /// <summary>비밀번호 규칙 : 8~64자, 영문 · 숫자 · 특수문자를 모두 포함, 공백 없음. 문제가 없으면 null.</summary>
    public static string? CheckPassword(string? password)
    {
        var p = password ?? "";
        if (p.Length < 8 || p.Length > 64) return "비밀번호는 8~64자로 입력해 주세요.";
        if (p.Any(char.IsWhiteSpace)) return "비밀번호에는 공백을 쓸 수 없습니다.";
        if (!p.Any(char.IsAsciiLetter) || !p.Any(char.IsAsciiDigit) || !p.Any(c => !char.IsLetterOrDigit(c)))
            return "비밀번호는 영문, 숫자, 특수문자를 모두 포함해야 합니다.";
        return null;
    }

    /// <summary>이메일을 가린다 (예 : abcdef@domain.com → ab****@do****.com). 아이디 찾기 결과에 쓴다.</summary>
    public static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0) return "***";
        var local = email[..at];
        var domain = email[(at + 1)..];
        var dot = domain.LastIndexOf('.');
        var host = dot > 0 ? domain[..dot] : domain;
        var tld = dot > 0 ? domain[dot..] : "";
        static string Mask(string s) => s.Length <= 2 ? s[..1] + new string('*', Math.Max(1, s.Length - 1)) : s[..2] + new string('*', s.Length - 2);
        return Mask(local) + "@" + Mask(host) + tld;
    }

    [GeneratedRegex(@"^[0-9]{7,15}$")]
    private static partial Regex PhoneDigits();

    [GeneratedRegex(@"^\+[0-9]{1,4}$")]
    private static partial Regex DialCode();

    [GeneratedRegex(@"^[A-Z]{2}$")]
    private static partial Regex Region();

    [GeneratedRegex(@"^[A-Za-z0-9_%+-]+(\.[A-Za-z0-9_%+-]+)*@[A-Za-z0-9]([A-Za-z0-9-]*[A-Za-z0-9])?(\.[A-Za-z0-9]([A-Za-z0-9-]*[A-Za-z0-9])?)*\.[A-Za-z]{2,}$")]
    private static partial Regex Email();
}
