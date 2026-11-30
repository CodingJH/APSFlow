using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>고객지원 문의 1건 (개인정보 포함).</summary>
/// <param name="PhoneRegion">연락처 국가 (ISO 3166-1 alpha-2, 예: KR).</param>
/// <param name="PhoneCountryCode">국가번호 (예: +82).</param>
/// <param name="Phone">국가번호를 뺀 전화번호, 숫자만 (예: 01012345678).</param>
public sealed record SupportInquiry(
    string Name, string? Organization, string PhoneRegion, string PhoneCountryCode, string Phone, string Email, string Content,
    bool PrivacyAgreed, bool CollectAgreed, string PolicyVersion);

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

    private long Insert(SupportInquiry q)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        using var cmd = Db.Command(c,
            "INSERT INTO SUPPORT_INQUIRY (NAME, ORGANIZATION, PHONE_REGION, PHONE_COUNTRY_CODE, PHONE, EMAIL, CONTENT, PRIVACY_AGREED, COLLECT_AGREED, POLICY_VERSION) " +
            "VALUES (:p_name, :p_org, :p_region, :p_dial, :p_phone, :p_email, :p_content, 'Y', 'Y', :p_ver) RETURNING INQUIRY_ID INTO :p_id",
            null,
            ("p_name", q.Name), ("p_org", string.IsNullOrWhiteSpace(q.Organization) ? null : q.Organization),
            ("p_region", q.PhoneRegion), ("p_dial", q.PhoneCountryCode), ("p_phone", q.Phone), ("p_email", q.Email), ("p_content", q.Content), ("p_ver", q.PolicyVersion));
        var id = new OracleParameter("p_id", OracleDbType.Int64, ParameterDirection.Output);
        cmd.Parameters.Add(id);
        cmd.ExecuteNonQuery();
        return long.Parse(id.Value!.ToString()!);
    }
}
