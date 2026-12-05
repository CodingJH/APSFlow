using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>회원 구분.</summary>
public enum MemberType { Corp, Personal }

/// <summary>회원 상태 : 승인 대기 · 승인 · 거절 · 정지.</summary>
public enum MemberStatus { Pending, Approved, Rejected, Suspended }

/// <summary>회원 권한.</summary>
/// <summary>권한 : 일반(User) · 개발자(Developer = 개발자 메뉴) · 관리자(Admin = 개발자 메뉴 + 관리자 메뉴).</summary>
public enum MemberRole { User, Developer, Admin }

/// <summary>회원가입 신청 내용. 비밀번호는 평문으로 받아 저장 직전에 해시로 바꾼다 (평문은 저장하지 않음).</summary>
public sealed record MemberSignup(
    MemberType Type, string Email, string Password, string Name, string? Affiliation,
    string PhoneRegion, string PhoneCountryCode, string Phone,
    string? BizNo, string? CompanyName, string? CeoName,
    string? CompanyPhoneRegion, string? CompanyPhoneCountryCode, string? CompanyPhone,
    string TermsVersion, string PrivacyVersion);

/// <summary>회원 1명 (비밀번호 해시는 담지 않는다).</summary>
public sealed record Member(
    long Id, string Email, MemberType Type, string Name, string? Affiliation,
    string PhoneRegion, string PhoneCountryCode, string Phone,
    string? BizNo, string? CompanyName, string? CeoName,
    string? CompanyPhoneRegion, string? CompanyPhoneCountryCode, string? CompanyPhone,
    MemberRole Role, MemberStatus Status, string? StatusNote, string? TenantId,
    string TermsVersion, string PrivacyVersion, DateTime AgreedAt, DateTime CreatedAt,
    DateTime? ApprovedAt, DateTime? LastLoginAt, bool MustChangePassword)
{
    /// <summary>회원이 보는 데이터 공간 : 승인된 회원은 자기 공간, 그 밖에는 공개 데이터.</summary>
    public string DataTenant => Status == MemberStatus.Approved && TenantId is { Length: > 0 } t ? t : Tenants.Public;
}

/// <summary>로그인 결과.</summary>
public enum LoginOutcome { Ok, Invalid, Locked, Pending, Rejected, Suspended }

/// <summary>비밀번호 재설정 요청 1건.</summary>
public sealed record AccountRequest(long Id, long MemberId, string Email, string Name, DateTime RequestedAt, string Status);

/// <summary>관리자 조작 기록 1건.</summary>
public sealed record AdminLogEntry(long Id, DateTime At, long? AdminId, string? AdminEmail, string Action, string? Target, string? TargetEmail, string? Detail);

/// <summary>회원 · 로그인 · 재설정 요청 · 관리자 기록을 DB와 주고받는다.</summary>
public sealed class MemberRepository(string connectionString)
{
    /// <summary>이 횟수만큼 연달아 틀리면 잠근다.</summary>
    public const int MaxFailures = 5;

    /// <summary>잠금 시간.</summary>
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);

    private const string Columns =
        "MEMBER_ID, EMAIL, MEMBER_TYPE, NAME, AFFILIATION, PHONE_REGION, PHONE_COUNTRY_CODE, PHONE, BIZ_NO, COMPANY_NAME, CEO_NAME, " +
        "COMPANY_PHONE_REGION, COMPANY_PHONE_COUNTRY_CODE, COMPANY_PHONE, ROLE, STATUS, STATUS_NOTE, TENANT_ID, TERMS_VERSION, PRIVACY_VERSION, " +
        "AGREED_AT, CREATED_AT, APPROVED_AT, LAST_LOGIN_AT, MUST_CHANGE_PW";

    private OracleConnection Open()
    {
        var c = new OracleConnection(connectionString);
        c.Open();
        return c;
    }

    /// <summary>아이디(이메일)는 앞뒤 공백을 빼고 소문자로 맞춘다.</summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    /// <summary>회원가입 신청 내용 검증. 문제가 없으면 빈 목록.</summary>
    public static List<string> Validate(MemberSignup s)
    {
        var errors = new List<string>();
        if (!InquiryValidation.IsEmail(s.Email?.Trim())) errors.Add("아이디는 이메일 형식으로 입력해 주세요.");
        if (InquiryValidation.CheckPassword(s.Password) is { } pw) errors.Add(pw);
        if (InquiryValidation.CheckName(s.Name) is { } name) errors.Add(name);
        if (!InquiryValidation.IsRegion(s.PhoneRegion) || !InquiryValidation.IsDialCode(s.PhoneCountryCode) || !InquiryValidation.IsPhoneDigits(s.Phone))
            errors.Add("연락처는 숫자만 7~15자리로 입력해 주세요.");
        if (s.Type == MemberType.Personal)
        {
            if (string.IsNullOrWhiteSpace(s.Affiliation)) errors.Add("소속을 입력해 주세요.");
        }
        else
        {
            if (!InquiryValidation.IsBizNo(s.BizNo)) errors.Add("사업자등록번호 10자리가 올바르지 않습니다.");
            if (string.IsNullOrWhiteSpace(s.CompanyName)) errors.Add("상호(법인)명을 입력해 주세요.");
            if (InquiryValidation.CheckName(s.CeoName) is { } ceo) errors.Add("대표자명 : " + ceo);
            if (!InquiryValidation.IsRegion(s.CompanyPhoneRegion) || !InquiryValidation.IsDialCode(s.CompanyPhoneCountryCode)
                || !InquiryValidation.IsPhoneDigits(s.CompanyPhone))
                errors.Add("기업 연락처는 숫자만 7~15자리로 입력해 주세요.");
        }
        return errors;
    }

    /// <summary>가입 신청을 저장하고 새 회원 번호를 돌려준다 (상태 : 승인 대기). 같은 아이디가 있으면 예외.</summary>
    public long Register(MemberSignup s)
    {
        var errors = Validate(s);
        if (errors.Count > 0)
            throw new ArgumentException(string.Join(Environment.NewLine, errors), nameof(s));

        var email = NormalizeEmail(s.Email);
        using var c = Open();
        if (EmailExists(c, email))
            throw new InvalidOperationException("이미 가입 신청한 아이디입니다.");

        var corp = s.Type == MemberType.Corp;
        using var cmd = Db.Command(c,
            "INSERT INTO MEMBER (EMAIL, PASSWORD_HASH, MEMBER_TYPE, NAME, AFFILIATION, PHONE_REGION, PHONE_COUNTRY_CODE, PHONE, " +
            "BIZ_NO, COMPANY_NAME, CEO_NAME, COMPANY_PHONE_REGION, COMPANY_PHONE_COUNTRY_CODE, COMPANY_PHONE, TERMS_VERSION, PRIVACY_VERSION, AGREED_AT) " +
            "VALUES (:p_email, :p_hash, :p_type, :p_name, :p_aff, :p_region, :p_dial, :p_phone, :p_biz, :p_company, :p_ceo, :p_cregion, :p_cdial, :p_cphone, " +
            ":p_terms, :p_privacy, SYSTIMESTAMP) RETURNING MEMBER_ID INTO :p_id",
            null,
            ("p_email", email), ("p_hash", PasswordHasher.Hash(s.Password)), ("p_type", corp ? "CORP" : "PERSONAL"),
            ("p_name", s.Name.Trim()), ("p_aff", corp ? null : s.Affiliation?.Trim()),
            ("p_region", s.PhoneRegion), ("p_dial", s.PhoneCountryCode), ("p_phone", s.Phone),
            ("p_biz", corp ? s.BizNo : null), ("p_company", corp ? s.CompanyName?.Trim() : null), ("p_ceo", corp ? s.CeoName?.Trim() : null),
            ("p_cregion", corp ? s.CompanyPhoneRegion : null), ("p_cdial", corp ? s.CompanyPhoneCountryCode : null), ("p_cphone", corp ? s.CompanyPhone : null),
            ("p_terms", s.TermsVersion), ("p_privacy", s.PrivacyVersion));
        var id = new OracleParameter("p_id", OracleDbType.Int64, ParameterDirection.Output);
        cmd.Parameters.Add(id);
        cmd.ExecuteNonQuery();
        return long.Parse(id.Value!.ToString()!);
    }

    public bool EmailExists(string email)
    {
        using var c = Open();
        return EmailExists(c, NormalizeEmail(email));
    }

    private static bool EmailExists(OracleConnection c, string email) =>
        Db.Query(c, "SELECT COUNT(*) AS N FROM MEMBER WHERE EMAIL = :p_email", r => r.Int("N"), ("p_email", email)).Single() > 0;

    /// <summary>
    /// 로그인 확인. 실패 횟수와 잠금을 기록한다.
    /// 아이디가 없거나 비밀번호가 틀리면 똑같이 <see cref="LoginOutcome.Invalid"/> (어느 쪽이 틀렸는지 알려 주지 않는다).
    /// 승인 대기 · 거절 · 정지는 비밀번호가 맞을 때만 알려 준다.
    /// </summary>
    public (LoginOutcome Outcome, Member? Member) Authenticate(string email, string password)
    {
        using var c = Open();
        var row = Db.Query(c, "SELECT MEMBER_ID, PASSWORD_HASH, FAILED_COUNT, LOCKED_UNTIL FROM MEMBER WHERE EMAIL = :p_email",
            r => (Id: (long)r.GetDecimal(r.GetOrdinal("MEMBER_ID")), Hash: r.Str("PASSWORD_HASH"),
                  Failed: r.Int("FAILED_COUNT"), LockedUntil: r.DateOrNull("LOCKED_UNTIL")),
            ("p_email", NormalizeEmail(email))).SingleOrDefault();

        if (row.Id == 0)
        {
            PasswordHasher.Verify(password, Dummy); // 아이디가 없을 때도 비슷한 시간이 걸리게
            return (LoginOutcome.Invalid, null);
        }
        if (row.LockedUntil is { } until && until > DateTime.Now)
            return (LoginOutcome.Locked, null);

        if (!PasswordHasher.Verify(password, row.Hash))
        {
            var failed = row.Failed + 1;
            var lockNow = failed >= MaxFailures;
            Db.Execute(c, null, "UPDATE MEMBER SET FAILED_COUNT = :p_n, LOCKED_UNTIL = :p_until WHERE MEMBER_ID = :p_id",
                ("p_n", lockNow ? 0 : failed), ("p_until", lockNow ? DateTime.Now.Add(LockTime) : null), ("p_id", row.Id));
            return (lockNow ? LoginOutcome.Locked : LoginOutcome.Invalid, null);
        }

        var member = Get(c, row.Id)!;
        switch (member.Status)
        {
            case MemberStatus.Pending: return (LoginOutcome.Pending, member);
            case MemberStatus.Rejected: return (LoginOutcome.Rejected, member);
            case MemberStatus.Suspended: return (LoginOutcome.Suspended, member);
        }
        Db.Execute(c, null, "UPDATE MEMBER SET FAILED_COUNT = 0, LOCKED_UNTIL = NULL, LAST_LOGIN_AT = SYSTIMESTAMP WHERE MEMBER_ID = :p_id",
            ("p_id", row.Id));
        return (LoginOutcome.Ok, member);
    }

    private static readonly string Dummy = PasswordHasher.Hash("dummy-password-for-timing");

    public Member? Get(long memberId)
    {
        using var c = Open();
        return Get(c, memberId);
    }

    private static Member? Get(OracleConnection c, long memberId) =>
        Db.Query(c, $"SELECT {Columns} FROM MEMBER WHERE MEMBER_ID = :p_id", Map, ("p_id", memberId)).SingleOrDefault();

    public Member? FindByEmail(string email)
    {
        using var c = Open();
        return Db.Query(c, $"SELECT {Columns} FROM MEMBER WHERE EMAIL = :p_email", Map, ("p_email", NormalizeEmail(email))).SingleOrDefault();
    }

    /// <summary>회원 목록 (관리자 화면). status · type이 null이면 전체, keyword는 아이디 · 성함 · 상호에서 찾는다.</summary>
    /// <summary>회원 목록. 아이디 · 성함 · 소속(개인회원 소속 또는 기업회원 상호)은 각각 부분 일치로 거른다.</summary>
    public List<Member> List(MemberStatus? status = null, MemberType? type = null, string? email = null, string? name = null, string? org = null, MemberRole? role = null)
    {
        using var c = Open();
        var where = new List<string>();
        var ps = new List<(string, object?)>();
        if (role is { } ro) { where.Add("ROLE = :p_role"); ps.Add(("p_role", RoleCode(ro))); }
        if (status is { } st) { where.Add("STATUS = :p_status"); ps.Add(("p_status", StatusCode(st))); }
        if (type is { } ty) { where.Add("MEMBER_TYPE = :p_type"); ps.Add(("p_type", ty == MemberType.Corp ? "CORP" : "PERSONAL")); }
        if (!string.IsNullOrWhiteSpace(email)) { where.Add("LOWER(EMAIL) LIKE :p_email"); ps.Add(("p_email", Like(email))); }
        if (!string.IsNullOrWhiteSpace(name)) { where.Add("LOWER(NAME) LIKE :p_name"); ps.Add(("p_name", Like(name))); }
        if (!string.IsNullOrWhiteSpace(org))
        {
            where.Add("(LOWER(COMPANY_NAME) LIKE :p_org OR LOWER(AFFILIATION) LIKE :p_org2)");
            ps.Add(("p_org", Like(org)));
            ps.Add(("p_org2", Like(org)));
        }
        var sql = $"SELECT {Columns} FROM MEMBER" + (where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "") + " ORDER BY MEMBER_ID DESC";
        return Db.Query(c, sql, Map, ps.ToArray());
    }

    /// <summary>권한의 DB 값 (USER · DEVELOPER · ADMIN).</summary>
    public static string RoleCode(MemberRole role) => role switch
    {
        MemberRole.Admin => "ADMIN",
        MemberRole.Developer => "DEVELOPER",
        _ => "USER",
    };

    private static MemberRole ParseRole(string code) => code switch
    {
        "ADMIN" => MemberRole.Admin,
        "DEVELOPER" => MemberRole.Developer,
        _ => MemberRole.User,
    };

    private static string Like(string text) => "%" + text.Trim().ToLowerInvariant() + "%";

    /// <summary>상태별 회원 수.</summary>
    public Dictionary<MemberStatus, int> CountByStatus()
    {
        using var c = Open();
        return Db.Query(c, "SELECT STATUS, COUNT(*) AS N FROM MEMBER GROUP BY STATUS", r => (S: ParseStatus(r.Str("STATUS")), N: r.Int("N")))
            .ToDictionary(x => x.S, x => x.N);
    }

    /// <summary>승인 : 상태를 바꾸고 데이터 공간을 정한다 (공개 데이터 복사는 <see cref="TenantRepository.CopyPublicTo"/>).</summary>
    public string Approve(long memberId, long? adminId)
    {
        var tenant = Tenants.OfMember(memberId);
        using var c = Open();
        Db.Execute(c, null,
            "UPDATE MEMBER SET STATUS = 'APPROVED', STATUS_NOTE = NULL, TENANT_ID = :p_tenant, APPROVED_AT = SYSTIMESTAMP, APPROVED_BY = :p_admin " +
            "WHERE MEMBER_ID = :p_id", ("p_tenant", tenant), ("p_admin", adminId), ("p_id", memberId));
        return tenant;
    }

    /// <summary>상태 변경 (거절 · 정지 · 복구). 승인에는 <see cref="Approve"/>를 쓴다.</summary>
    public void SetStatus(long memberId, MemberStatus status, string? note)
    {
        using var c = Open();
        Db.Execute(c, null, "UPDATE MEMBER SET STATUS = :p_status, STATUS_NOTE = :p_note WHERE MEMBER_ID = :p_id",
            ("p_status", StatusCode(status)), ("p_note", string.IsNullOrWhiteSpace(note) ? null : note.Trim()), ("p_id", memberId));
    }

    public void SetRole(long memberId, MemberRole role)
    {
        using var c = Open();
        Db.Execute(c, null, "UPDATE MEMBER SET ROLE = :p_role WHERE MEMBER_ID = :p_id",
            ("p_role", RoleCode(role)), ("p_id", memberId));
    }

    /// <summary>승인된 관리자 수 (마지막 관리자를 해제하지 못하게 할 때 쓴다).</summary>
    public int CountAdmins()
    {
        using var c = Open();
        return Db.Query(c, "SELECT COUNT(*) AS N FROM MEMBER WHERE ROLE = 'ADMIN' AND STATUS = 'APPROVED'", r => r.Int("N")).Single();
    }

    /// <summary>비밀번호를 바꾼다. mustChange면 다음 로그인 때 변경을 강제한다 (임시 비밀번호). 잠금도 푼다.</summary>
    public void SetPassword(long memberId, string password, bool mustChange)
    {
        if (InquiryValidation.CheckPassword(password) is { } error)
            throw new ArgumentException(error, nameof(password));
        using var c = Open();
        Db.Execute(c, null,
            "UPDATE MEMBER SET PASSWORD_HASH = :p_hash, MUST_CHANGE_PW = :p_must, FAILED_COUNT = 0, LOCKED_UNTIL = NULL WHERE MEMBER_ID = :p_id",
            ("p_hash", PasswordHasher.Hash(password)), ("p_must", mustChange ? "Y" : "N"), ("p_id", memberId));
    }

    /// <summary>현재 비밀번호를 확인하고 새 비밀번호로 바꾼다.</summary>
    public bool ChangePassword(long memberId, string current, string next)
    {
        using var c = Open();
        var hash = Db.Query(c, "SELECT PASSWORD_HASH FROM MEMBER WHERE MEMBER_ID = :p_id", r => r.Str("PASSWORD_HASH"), ("p_id", memberId))
            .SingleOrDefault();
        if (hash is null || !PasswordHasher.Verify(current, hash))
            return false;
        SetPassword(memberId, next, mustChange: false);
        return true;
    }

    /// <summary>회원 정보와 그 회원의 데이터 공간을 지운다 (탈퇴 · 거절 후 파기).</summary>
    public void Delete(long memberId)
    {
        var member = Get(memberId);
        if (member?.TenantId is { } t && t != Tenants.Public)
            new TenantRepository(connectionString).Delete(t);
        using var c = Open();
        Db.Execute(c, null, "UPDATE SUPPORT_INQUIRY SET MEMBER_ID = NULL WHERE MEMBER_ID = :p_id", ("p_id", memberId));
        Db.Execute(c, null, "DELETE FROM MEMBER WHERE MEMBER_ID = :p_id", ("p_id", memberId));
    }

    /// <summary>아이디 찾기 : 성함과 연락처(숫자)가 맞는 회원의 아이디를 가려서 돌려준다.</summary>
    public List<string> FindMaskedEmails(string name, string phone)
    {
        using var c = Open();
        return Db.Query(c, "SELECT EMAIL FROM MEMBER WHERE NAME = :p_name AND PHONE = :p_phone ORDER BY MEMBER_ID",
                r => r.Str("EMAIL"), ("p_name", name.Trim()), ("p_phone", phone.Trim()))
            .Select(InquiryValidation.MaskEmail).ToList();
    }

    /// <summary>비밀번호 재설정 요청 : 아이디와 성함이 맞으면 요청을 남긴다. 결과는 화면에 구분해 보여 주지 않는다 (아이디 확인 방지).</summary>
    public bool RequestPasswordReset(string email, string name)
    {
        using var c = Open();
        var id = Db.Query(c, "SELECT MEMBER_ID FROM MEMBER WHERE EMAIL = :p_email AND NAME = :p_name",
            r => (long)r.GetDecimal(r.GetOrdinal("MEMBER_ID")), ("p_email", NormalizeEmail(email)), ("p_name", name.Trim())).SingleOrDefault();
        if (id == 0)
            return false;
        var open = Db.Query(c, "SELECT COUNT(*) AS N FROM ACCOUNT_REQUEST WHERE MEMBER_ID = :p_id AND STATUS = 'OPEN'",
            r => r.Int("N"), ("p_id", id)).Single();
        if (open == 0)
            Db.Execute(c, null, "INSERT INTO ACCOUNT_REQUEST (MEMBER_ID) VALUES (:p_id)", ("p_id", id));
        return true;
    }

    /// <summary>재설정 요청 목록 (openOnly면 처리 전만).</summary>
    public List<AccountRequest> ListRequests(bool openOnly = true)
    {
        using var c = Open();
        return Db.Query(c,
            "SELECT A.REQUEST_ID, A.MEMBER_ID, M.EMAIL, M.NAME, A.REQUESTED_AT, A.STATUS FROM ACCOUNT_REQUEST A JOIN MEMBER M ON M.MEMBER_ID = A.MEMBER_ID " +
            (openOnly ? "WHERE A.STATUS = 'OPEN' " : "") + "ORDER BY A.REQUEST_ID DESC FETCH FIRST 200 ROWS ONLY",
            r => new AccountRequest((long)r.GetDecimal(r.GetOrdinal("REQUEST_ID")), (long)r.GetDecimal(r.GetOrdinal("MEMBER_ID")),
                r.Str("EMAIL"), r.Str("NAME"), r.GetDateTime(r.GetOrdinal("REQUESTED_AT")), r.Str("STATUS")));
    }

    /// <summary>회원의 열린 재설정 요청을 처리 완료(DONE) 또는 취소(CANCELED)로 닫는다.</summary>
    public void CloseRequests(long memberId, bool done, long? adminId)
    {
        using var c = Open();
        Db.Execute(c, null,
            "UPDATE ACCOUNT_REQUEST SET STATUS = :p_status, HANDLED_AT = SYSTIMESTAMP, HANDLED_BY = :p_admin WHERE MEMBER_ID = :p_id AND STATUS = 'OPEN'",
            ("p_status", done ? "DONE" : "CANCELED"), ("p_admin", adminId), ("p_id", memberId));
    }

    /// <summary>관리자 조작을 기록한다 (adminId가 null이면 콘솔).</summary>
    public void Log(long? adminId, string action, string? target, string? detail = null)
    {
        using var c = Open();
        Db.Execute(c, null, "INSERT INTO ADMIN_LOG (ADMIN_ID, ACTION, TARGET, DETAIL) VALUES (:p_admin, :p_action, :p_target, :p_detail)",
            ("p_admin", adminId), ("p_action", action), ("p_target", target),
            ("p_detail", detail is { Length: > 1000 } ? detail[..1000] : detail));
    }

    /// <summary>최근 관리자 조작 기록.</summary>
    public List<AdminLogEntry> ListLog(int max = 100)
    {
        using var c = Open();
        return Db.Query(c,
            "SELECT L.LOG_ID, L.LOGGED_AT, L.ADMIN_ID, M.EMAIL, L.ACTION, L.TARGET, T.EMAIL AS TARGET_EMAIL, L.DETAIL FROM ADMIN_LOG L " +
            "LEFT JOIN MEMBER M ON M.MEMBER_ID = L.ADMIN_ID LEFT JOIN MEMBER T ON L.TARGET = 'member:' || T.MEMBER_ID " +
            "ORDER BY L.LOG_ID DESC FETCH FIRST :p_max ROWS ONLY",
            r => new AdminLogEntry((long)r.GetDecimal(r.GetOrdinal("LOG_ID")), r.GetDateTime(r.GetOrdinal("LOGGED_AT")),
                r.IsDBNull(r.GetOrdinal("ADMIN_ID")) ? null : (long)r.GetDecimal(r.GetOrdinal("ADMIN_ID")),
                r.StrOrNull("EMAIL"), r.Str("ACTION"), r.StrOrNull("TARGET"), r.StrOrNull("TARGET_EMAIL"), r.StrOrNull("DETAIL")),
            ("p_max", max));
    }

    /// <summary>
    /// 관리자 계정을 만들거나(없으면) 기존 회원을 관리자로 올린다. 승인 상태가 되고 데이터 공간을 정한다.
    /// 새로 만들면 가입 정보는 최소값(성함 = 관리자)으로 채운다.
    /// </summary>
    public (long MemberId, bool Created) EnsureAdmin(string email, string password, string termsVersion, string privacyVersion)
    {
        if (!InquiryValidation.IsEmail(email.Trim())) throw new ArgumentException("아이디는 이메일 형식이어야 합니다.", nameof(email));
        if (InquiryValidation.CheckPassword(password) is { } error) throw new ArgumentException(error, nameof(password));

        var existing = FindByEmail(email);
        long id;
        var created = existing is null;
        if (existing is null)
        {
            id = Register(new MemberSignup(MemberType.Personal, email, password, "관리자", "APSFlow",
                "KR", "+82", "0000000000", null, null, null, null, null, null, termsVersion, privacyVersion));
        }
        else
        {
            id = existing.Id;
            SetPassword(id, password, mustChange: false);
        }
        SetRole(id, MemberRole.Admin);
        Approve(id, null);
        return (id, created);
    }

    private static Member Map(OracleDataReader r) => new(
        (long)r.GetDecimal(r.GetOrdinal("MEMBER_ID")), r.Str("EMAIL"),
        r.Str("MEMBER_TYPE") == "CORP" ? MemberType.Corp : MemberType.Personal,
        r.Str("NAME"), r.StrOrNull("AFFILIATION"),
        r.Str("PHONE_REGION").Trim(), r.Str("PHONE_COUNTRY_CODE"), r.Str("PHONE"),
        r.StrOrNull("BIZ_NO"), r.StrOrNull("COMPANY_NAME"), r.StrOrNull("CEO_NAME"),
        r.StrOrNull("COMPANY_PHONE_REGION")?.Trim(), r.StrOrNull("COMPANY_PHONE_COUNTRY_CODE"), r.StrOrNull("COMPANY_PHONE"),
        ParseRole(r.Str("ROLE")),
        ParseStatus(r.Str("STATUS")), r.StrOrNull("STATUS_NOTE"), r.StrOrNull("TENANT_ID"),
        r.Str("TERMS_VERSION"), r.Str("PRIVACY_VERSION"),
        r.GetDateTime(r.GetOrdinal("AGREED_AT")), r.GetDateTime(r.GetOrdinal("CREATED_AT")),
        r.DateOrNull("APPROVED_AT"), r.DateOrNull("LAST_LOGIN_AT"), r.Str("MUST_CHANGE_PW") == "Y");

    internal static string StatusCode(MemberStatus s) => s.ToString().ToUpperInvariant();

    internal static MemberStatus ParseStatus(string s) => s switch
    {
        "APPROVED" => MemberStatus.Approved,
        "REJECTED" => MemberStatus.Rejected,
        "SUSPENDED" => MemberStatus.Suspended,
        _ => MemberStatus.Pending,
    };
}
