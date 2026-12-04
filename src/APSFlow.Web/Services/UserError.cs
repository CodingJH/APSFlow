using System.Data.Common;
using System.Text.RegularExpressions;

namespace APSFlow.Web.Services;

/// <summary>
/// 화면에 보여 줄 오류 문구. 예외 원문(DB 오류 코드, 서버 위치, 내부 오류 문장)은 방문자에게 보이지 않게 하고
/// 서버 콘솔에만 남긴다. APSFlow가 직접 만든 한국어 안내(입력 형식, 업무 규칙)만 그대로 보여 준다.
/// </summary>
public static partial class UserError
{
    public const string Generic = "처리하지 못했습니다. 잠시 후 다시 시도해 주세요.";

    /// <summary>보여 줄 문구를 돌려주고, 원문은 콘솔 로그에 남긴다.</summary>
    /// <param name="where">로그에 남길 위치 (예 : "작업 계획 · 재계획").</param>
    public static string Of(Exception ex, string where)
    {
        if (IsOwnMessage(ex))
            return ex.Message;
        Console.Error.WriteLine($"[APSFlow] {where} 오류 : {ex}");
        return Generic;
    }

    /// <summary>APSFlow 코드가 던진 한국어 안내인가 (DB 드라이버 · .NET의 영어 원문은 아님).</summary>
    private static bool IsOwnMessage(Exception ex) =>
        ex is not DbException
        && ex is ArgumentException or InvalidOperationException or FormatException
        && Hangul().IsMatch(ex.Message)
        && !ex.Message.Contains("ORA-", StringComparison.Ordinal);

    [GeneratedRegex(@"[가-힣]")]
    private static partial Regex Hangul();
}
