using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>고객지원 문의 1건 (개인정보 포함).</summary>
/// <param name="PhoneRegion">연락처 국가 (ISO 3166-1 alpha-2, 예 : KR).</param>
/// <param name="PhoneCountryCode">국가번호 (예 : +82).</param>
/// <param name="Phone">국가번호를 뺀 전화번호, 숫자만 (예 : 01012345678).</param>
public sealed record SupportInquiry(
    string Name, string? Organization, string PhoneRegion, string PhoneCountryCode, string Phone, string Email, string Content,
    bool PrivacyAgreed, bool CollectAgreed, string PolicyVersion, long? MemberId = null);

/// <summary>문의 처리 상태 : 접수 · 처리 중 · 완료.</summary>
public enum InquiryStatus { Received, InProgress, Done }

/// <summary>관리자 화면에 보여 줄 문의 1건.</summary>
public sealed record InquiryRecord(
    long Id, DateTime CreatedAt, string Name, string? Organization, string PhoneCountryCode, string Phone, string Email, string Content,
    InquiryStatus Status, string MailStatus, long? MemberId, string? MemberEmail, string? AdminMemo, DateTime? HandledAt, string PolicyVersion);

/// <summary>메일 전달 상태.</summary>
public enum MailStatus { Pending, Sent, Skipped, Failed }

/// <summary>고객지원 문의를 DB에 저장한다.</summary>
public sealed class SupportRepository(string connectionString)
{
    /// <summary>문의를 저장하고 새 문의 번호를 돌려준다. 동의하지 않은 문의는 저장하지 않는다.</summary>
    public long Save(SupportInquiry inquiry)
    {
        if (!inquiry.PrivacyAgreed || !inquiry.CollectAgreed)
            throw new InvalidOperationException("개인정보 처리방침과 수집·이용에 모두 동의해야 문의를 등록할 수 있습니다.");

        // 화면을 거치지 않고 들어온 값도 막도록 저장 직전에 한 번 더 검증한다
        if (InquiryValidation.CheckName(inquiry.Name) is { } nameError)
            throw new ArgumentException(nameError, nameof(inquiry));
        if (!InquiryValidation.IsRegion(inquiry.PhoneRegion) || !InquiryValidation.IsDialCode(inquiry.PhoneCountryCode))
            throw new ArgumentException("국가번호가 올바르지 않습니다.", nameof(inquiry));
        if (!InquiryValidation.IsPhoneDigits(inquiry.Phone))
            throw new ArgumentException("전화번호는 숫자만 7~15자리로 입력해 주세요.", nameof(inquiry));
        if (!InquiryValidation.IsEmail(inquiry.Email))
            throw new ArgumentException("이메일 형식이 올바르지 않습니다.", nameof(inquiry));

        try
        {
            return Insert(inquiry);
        }
        catch (OracleException ex) when (ex.Number == 942) // ORA-00942: 테이블 없음 → 스키마를 맞추고 한 번 더
        {
            new SchemaManager(connectionString).EnsureCreated();
            return Insert(inquiry);
        }
    }

    public void UpdateMailStatus(long inquiryId, MailStatus status)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        Db.Execute(c, null, "UPDATE SUPPORT_INQUIRY SET MAIL_STATUS = :p_status WHERE INQUIRY_ID = :p_id",
            ("p_status", status.ToString().ToUpperInvariant()), ("p_id", inquiryId));
    }

    /// <summary>문의 1건을 삭제한다 (정보주체의 삭제 요구, 보유 기간 경과 시 파기).</summary>
    public void Delete(long inquiryId)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        Db.Execute(c, null, "DELETE FROM SUPPORT_INQUIRY WHERE INQUIRY_ID = :p_id", ("p_id", inquiryId));
    }

    /// <summary>문의 1건의 메일 상태 (없으면 null).</summary>
    public string? GetMailStatus(long inquiryId)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        return Db.Query(c, "SELECT MAIL_STATUS FROM SUPPORT_INQUIRY WHERE INQUIRY_ID = :p_id", r => r.Str("MAIL_STATUS"), ("p_id", inquiryId))
            .SingleOrDefault();
    }

    /// <summary>문의 1건의 연락처 (국가, 국가번호, 번호). 없으면 null.</summary>
    public (string Region, string CountryCode, string Phone)? GetPhone(long inquiryId)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        var rows = Db.Query(c, "SELECT PHONE_REGION, PHONE_COUNTRY_CODE, PHONE FROM SUPPORT_INQUIRY WHERE INQUIRY_ID = :p_id",
            r => (r.Str("PHONE_REGION").Trim(), r.Str("PHONE_COUNTRY_CODE"), r.Str("PHONE")), ("p_id", inquiryId));
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>문의 목록 (관리자 화면 · 내 문의). status가 null이면 전체, memberId가 있으면 그 회원의 문의만.</summary>
    public List<InquiryRecord> List(InquiryStatus? status = null, long? memberId = null, string? keyword = null, int max = 500)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        var where = new List<string>();
        var ps = new List<(string, object?)> { ("p_max", max) };
        if (status is { } s) { where.Add("Q.STATUS = :p_status"); ps.Add(("p_status", StatusCode(s))); }
        if (memberId is { } m) { where.Add("Q.MEMBER_ID = :p_member"); ps.Add(("p_member", m)); }
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            where.Add("(LOWER(Q.NAME) LIKE :p_kw OR LOWER(Q.EMAIL) LIKE :p_kw OR LOWER(Q.ORGANIZATION) LIKE :p_kw OR LOWER(Q.CONTENT) LIKE :p_kw)");
            ps.Add(("p_kw", "%" + keyword.Trim().ToLowerInvariant() + "%"));
        }
        return Db.Query(c,
            "SELECT Q.INQUIRY_ID, Q.CREATED_AT, Q.NAME, Q.ORGANIZATION, Q.PHONE_COUNTRY_CODE, Q.PHONE, Q.EMAIL, Q.CONTENT, Q.STATUS, Q.MAIL_STATUS, " +
            "Q.MEMBER_ID, M.EMAIL AS MEMBER_EMAIL, Q.ADMIN_MEMO, Q.HANDLED_AT, Q.POLICY_VERSION " +
            "FROM SUPPORT_INQUIRY Q LEFT JOIN MEMBER M ON M.MEMBER_ID = Q.MEMBER_ID" +
            (where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "") +
            " ORDER BY Q.INQUIRY_ID DESC FETCH FIRST :p_max ROWS ONLY",
            r => new InquiryRecord((long)r.GetDecimal(r.GetOrdinal("INQUIRY_ID")), r.GetDateTime(r.GetOrdinal("CREATED_AT")),
                r.Str("NAME"), r.StrOrNull("ORGANIZATION"), r.Str("PHONE_COUNTRY_CODE"), r.Str("PHONE"), r.Str("EMAIL"), r.Str("CONTENT"),
                ParseStatus(r.Str("STATUS")), r.Str("MAIL_STATUS"),
                r.IsDBNull(r.GetOrdinal("MEMBER_ID")) ? null : (long)r.GetDecimal(r.GetOrdinal("MEMBER_ID")),
                r.StrOrNull("MEMBER_EMAIL"), r.StrOrNull("ADMIN_MEMO"), r.DateOrNull("HANDLED_AT"), r.Str("POLICY_VERSION")),
            ps.ToArray());
    }

    /// <summary>상태별 문의 수.</summary>
    public Dictionary<InquiryStatus, int> CountByStatus()
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        return Db.Query(c, "SELECT STATUS, COUNT(*) AS N FROM SUPPORT_INQUIRY GROUP BY STATUS", r => (S: ParseStatus(r.Str("STATUS")), N: r.Int("N")))
            .GroupBy(x => x.S).ToDictionary(g => g.Key, g => g.Sum(x => x.N));
    }

    /// <summary>관리자 처리 : 상태와 메모를 저장한다.</summary>
    public void UpdateHandling(long inquiryId, InquiryStatus status, string? memo, long? adminId)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        Db.Execute(c, null,
            "UPDATE SUPPORT_INQUIRY SET STATUS = :p_status, ADMIN_MEMO = :p_memo, HANDLED_AT = SYSTIMESTAMP, HANDLED_BY = :p_admin WHERE INQUIRY_ID = :p_id",
            ("p_status", StatusCode(status)), ("p_memo", string.IsNullOrWhiteSpace(memo) ? null : memo.Trim()), ("p_admin", adminId), ("p_id", inquiryId));
    }

    internal static string StatusCode(InquiryStatus s) => s switch
    {
        InquiryStatus.InProgress => "IN_PROGRESS",
        InquiryStatus.Done => "DONE",
        _ => "RECEIVED",
    };

    internal static InquiryStatus ParseStatus(string s) => s switch
    {
        "IN_PROGRESS" => InquiryStatus.InProgress,
        "DONE" => InquiryStatus.Done,
        _ => InquiryStatus.Received,
    };

    private long Insert(SupportInquiry q)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        using var cmd = Db.Command(c,
            "INSERT INTO SUPPORT_INQUIRY (MEMBER_ID, NAME, ORGANIZATION, PHONE_REGION, PHONE_COUNTRY_CODE, PHONE, EMAIL, CONTENT, PRIVACY_AGREED, COLLECT_AGREED, POLICY_VERSION) " +
            "VALUES (:p_member, :p_name, :p_org, :p_region, :p_dial, :p_phone, :p_email, :p_content, 'Y', 'Y', :p_ver) RETURNING INQUIRY_ID INTO :p_id",
            null,
            ("p_name", q.Name), ("p_org", string.IsNullOrWhiteSpace(q.Organization) ? null : q.Organization),
            ("p_region", q.PhoneRegion), ("p_dial", q.PhoneCountryCode), ("p_phone", q.Phone), ("p_email", q.Email), ("p_content", q.Content), ("p_ver", q.PolicyVersion), ("p_member", q.MemberId));
        var id = new OracleParameter("p_id", OracleDbType.Int64, ParameterDirection.Output);
        cmd.Parameters.Add(id);
        cmd.ExecuteNonQuery();
        return long.Parse(id.Value!.ToString()!);
    }
}
