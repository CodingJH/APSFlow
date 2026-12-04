using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>
/// 홈페이지 관리에서 바꾼 화면 문구(SITE_CONTENT). 없는 키는 코드의 기본 문구를 쓴다.
/// </summary>
public sealed class ContentRepository(string connectionString)
{
    /// <summary>저장된 덮어쓰기 문구 전체 (키 → 값).</summary>
    public Dictionary<string, string> LoadAll()
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        return Db.Query(c, "SELECT CONTENT_KEY, CONTENT_VALUE FROM SITE_CONTENT", r => (K: r.Str("CONTENT_KEY"), V: r.Str("CONTENT_VALUE")))
            .ToDictionary(x => x.K, x => x.V, StringComparer.Ordinal);
    }

    /// <summary>문구를 저장한다 (있으면 바꾸고, 없으면 추가).</summary>
    public void Set(string key, string value, long? adminId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        using var c = new OracleConnection(connectionString);
        c.Open();
        Db.Execute(c, null,
            "MERGE INTO SITE_CONTENT T USING (SELECT :p_key AS K FROM DUAL) S ON (T.CONTENT_KEY = S.K) " +
            "WHEN MATCHED THEN UPDATE SET T.CONTENT_VALUE = :p_value, T.UPDATED_AT = SYSTIMESTAMP, T.UPDATED_BY = :p_admin " +
            "WHEN NOT MATCHED THEN INSERT (CONTENT_KEY, CONTENT_VALUE, UPDATED_BY) VALUES (:p_key, :p_value, :p_admin)",
            ("p_key", key), ("p_value", value), ("p_admin", adminId));
    }

    /// <summary>문구를 지워 기본 문구로 되돌린다. prefix로 끝나는 키(예 : "help.whatif")를 한꺼번에 지울 수도 있다.</summary>
    public void Remove(string key, bool prefix = false)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        if (prefix)
            Db.Execute(c, null, "DELETE FROM SITE_CONTENT WHERE CONTENT_KEY = :p_key OR CONTENT_KEY LIKE :p_like ESCAPE '\\'",
                ("p_key", key), ("p_like", key.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + ".%"));
        else
            Db.Execute(c, null, "DELETE FROM SITE_CONTENT WHERE CONTENT_KEY = :p_key", ("p_key", key));
    }
}

/// <summary>관리자가 입력한 화면 문구를 화면용 HTML로 바꾼다.</summary>
public static partial class ContentText
{
    /// <summary>
    /// HTML 이스케이프 → **굵게** → 줄바꿈(&lt;br /&gt;). 입력에 태그나 스크립트가 있어도 글자로만 보인다.
    /// </summary>
    public static string ToHtml(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var encoded = System.Net.WebUtility.HtmlEncode(text.Replace("\r\n", "\n"));
        return Bold().Replace(encoded, "<b>$1</b>").Replace("\n", "<br />");
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial System.Text.RegularExpressions.Regex Bold();
}
