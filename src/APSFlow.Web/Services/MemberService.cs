using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using APSFlow.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;

namespace APSFlow.Web.Services;

/// <summary>로그인 쿠키에 넣는 정보(Claim) 이름.</summary>
public static class AuthClaims
{
    public const string MemberId = "apsflow:member";
    public const string Tenant = "apsflow:tenant";
    public const string MustChangePassword = "apsflow:mustchange";
    /// <summary>인사 문구에 부르는 이름 : 기업회원 = 상호(법인)명, 개인회원 = 성함.</summary>
    public const string Greeting = "apsflow:greeting";
    public const string AdminRole = "Admin";
    public const string DeveloperRole = "Developer";
    /// <summary>개발자 메뉴를 볼 수 있는 권한 (Authorize Roles용).</summary>
    public const string DeveloperOrAdmin = DeveloperRole + "," + AdminRole;

    public static string RoleName(MemberRole role) => role switch
    {
        MemberRole.Admin => AdminRole,
        MemberRole.Developer => DeveloperRole,
        _ => "User",
    };

    public static ClaimsPrincipal ToPrincipal(Member m) => new(new ClaimsIdentity(
    [
        new Claim(MemberId, m.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        new Claim(ClaimTypes.Name, m.Name),
        new Claim(Greeting, m.Type == MemberType.Corp && !string.IsNullOrWhiteSpace(m.CompanyName) ? m.CompanyName : m.Name),
        new Claim(ClaimTypes.Email, m.Email),
        new Claim(ClaimTypes.Role, RoleName(m.Role)),
        new Claim(Tenant, m.DataTenant),
        new Claim(MustChangePassword, m.MustChangePassword ? "Y" : "N"),
    ], CookieAuthenticationDefaults.AuthenticationScheme));
}

/// <summary>
/// 현재 화면을 보는 사람 (손님 또는 로그인한 회원). 로그인 · 로그아웃은 페이지를 새로 읽으므로 연결(회로) 하나 동안은 바뀌지 않는다.
/// </summary>
public sealed class CurrentUser
{
    public CurrentUser(AuthenticationStateProvider auth)
    {
        // 서버 렌더링에서는 인증 상태가 이미 정해져 있어 바로 끝난다
        var user = auth.GetAuthenticationStateAsync().GetAwaiter().GetResult().User;
        if (user.Identity?.IsAuthenticated == true && long.TryParse(user.FindFirstValue(AuthClaims.MemberId), out var id))
        {
            MemberId = id;
            Name = user.FindFirstValue(ClaimTypes.Name) ?? "";
            // 이 Claim이 없던 예전 쿠키는 성함으로
            GreetingName = user.FindFirstValue(AuthClaims.Greeting) is { Length: > 0 } g ? g : Name;
            Email = user.FindFirstValue(ClaimTypes.Email) ?? "";
            IsAdmin = user.IsInRole(AuthClaims.AdminRole);
            IsDeveloper = IsAdmin || user.IsInRole(AuthClaims.DeveloperRole);
            Tenant = user.FindFirstValue(AuthClaims.Tenant) ?? Tenants.Public;
            MustChangePassword = user.FindFirstValue(AuthClaims.MustChangePassword) == "Y";
        }
    }

    public long? MemberId { get; }
    public bool IsSignedIn => MemberId is not null;
    public string Name { get; } = "";

    /// <summary>인사 문구에 부르는 이름 (기업회원 = 상호(법인)명, 개인회원 = 성함).</summary>
    public string GreetingName { get; } = "";
    public string Email { get; } = "";
    public bool IsAdmin { get; }

    /// <summary>개발자 메뉴를 볼 수 있는가 (개발자 · 관리자).</summary>
    public bool IsDeveloper { get; }

    /// <summary>보는 데이터 공간 (손님 = 공개 데이터).</summary>
    public string Tenant { get; } = Tenants.Public;

    /// <summary>승인된 회원으로 자기 데이터 공간이 있는가 (계획 확정 같은 쓰기 동작 가능).</summary>
    public bool CanWrite => IsSignedIn && Tenant != Tenants.Public;

    /// <summary>임시 비밀번호로 로그인해 비밀번호를 바꿔야 하는가.</summary>
    public bool MustChangePassword { get; }
}

/// <summary>
/// 데이터 공간별 <see cref="SimulationService"/>를 하나씩 만들어 둔다 (처음 쓸 때 DB에서 읽음).
/// </summary>
public sealed class TenantRegistry(IConfiguration config)
{
    private readonly string? _conn = Db.ConnectionStringFromEnvironment() ?? config.GetConnectionString("Oracle");
    private readonly ConcurrentDictionary<string, Lazy<SimulationService>> _services = new();

    public SimulationService Get(string tenant) =>
        _services.GetOrAdd(tenant, t => new Lazy<SimulationService>(() => new SimulationService(_conn, t))).Value;

    /// <summary>공간을 다시 읽게 한다 (데이터 초기화 · 삭제 뒤).</summary>
    public void Forget(string tenant) => _services.TryRemove(tenant, out _);
}

/// <summary>
/// 로그인 화면(실시간 연결)에서 비밀번호를 확인한 뒤, 쿠키는 일반 HTTP 요청에서 써야 하므로
/// 60초짜리 1회용 표(ticket)를 발급해 /account/signin 으로 넘긴다.
/// </summary>
public sealed class SignInTickets
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    private readonly ConcurrentDictionary<string, (ClaimsPrincipal? Principal, DateTime Expires)> _tickets = new();

    /// <summary>로그인용 표 (principal) 또는 로그아웃용 표 (null).</summary>
    public string Issue(ClaimsPrincipal? principal)
    {
        foreach (var (key, value) in _tickets)
            if (value.Expires < DateTime.UtcNow)
                _tickets.TryRemove(key, out _);
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _tickets[ticket] = (principal, DateTime.UtcNow.Add(Lifetime));
        return ticket;
    }

    /// <summary>표를 한 번만 쓸 수 있게 꺼낸다. 없거나 만료되면 false.</summary>
    public bool TryConsume(string? ticket, out ClaimsPrincipal? principal)
    {
        principal = null;
        if (string.IsNullOrEmpty(ticket) || !_tickets.TryRemove(ticket, out var entry) || entry.Expires < DateTime.UtcNow)
            return false;
        principal = entry.Principal;
        return true;
    }
}

/// <summary>
/// 회원 기능 (가입 · 로그인 · 계정 찾기 · 관리자 처리). DB가 없으면 회원 기능을 쓸 수 없다.
/// </summary>
public sealed class MemberService(IConfiguration config, TenantRegistry registry, ILogger<MemberService> logger)
{
    private readonly string? _conn = Db.ConnectionStringFromEnvironment() ?? config.GetConnectionString("Oracle");
    private readonly ConcurrentDictionary<long, (string Stamp, DateTime CheckedAt)> _stamps = new();

    public bool Available => _conn is not null;

    private string Conn => _conn ?? throw new InvalidOperationException("DB 연결 정보가 없어 회원 기능을 쓸 수 없습니다.");
    public MemberRepository Members => new(Conn);
    public SupportRepository Inquiries => new(Conn);
    public ContentRepository Contents => new(Conn);

    public Task<(LoginOutcome Outcome, Member? Member)> LoginAsync(string email, string password) =>
        Task.Run(() => Members.Authenticate(email, password));

    public Task<long> RegisterAsync(MemberSignup signup) => Task.Run(() => Members.Register(signup));

    /// <summary>승인 : 상태 변경 + 공개 데이터를 회원 공간으로 복사.</summary>
    public void Approve(long memberId, long? adminId)
    {
        var tenant = Members.Approve(memberId, adminId);
        new TenantRepository(Conn).CopyPublicTo(tenant);
        registry.Forget(tenant);
        Members.Log(adminId, "APPROVE", $"member:{memberId}", $"데이터 공간 {tenant} 생성(공개 데이터 복사)");
        Invalidate(memberId);
    }

    /// <summary>내 데이터 초기화 : 실행 이력까지 지우고 공개 데이터로 다시 채운다.</summary>
    public void ResetData(string tenant)
    {
        new TenantRepository(Conn).Reset(tenant);
        registry.Forget(tenant);
    }

    /// <summary>회원 삭제 (회원 정보 + 데이터 공간 파기).</summary>
    public void Delete(long memberId, long? adminId)
    {
        var m = Members.Get(memberId);
        Members.Delete(memberId);
        if (m?.TenantId is { } t) registry.Forget(t);
        Members.Log(adminId, "DELETE", $"member:{memberId}", m is null ? null : $"{InquiryValidation.MaskEmail(m.Email)} 삭제");
        Invalidate(memberId);
    }

    /// <summary>상태 · 권한이 바뀐 회원은 다음 요청에서 로그인 쿠키를 다시 확인한다.</summary>
    public void Invalidate(long memberId) => _stamps.TryRemove(memberId, out _);

    /// <summary>
    /// 로그인 쿠키 확인 (요청마다) : 그 사이 정지 · 권한 변경 · 데이터 공간 변경이 있으면 쿠키를 무효로 한다.
    /// DB 조회는 회원마다 30초에 한 번만.
    /// </summary>
    public bool IsPrincipalCurrent(ClaimsPrincipal principal)
    {
        if (_conn is null || !long.TryParse(principal.FindFirstValue(AuthClaims.MemberId), out var id))
            return false;
        var claimed = Stamp(principal.FindFirstValue(ClaimTypes.Role), principal.FindFirstValue(AuthClaims.Tenant),
            principal.FindFirstValue(AuthClaims.MustChangePassword) == "Y");
        if (_stamps.TryGetValue(id, out var cached) && DateTime.UtcNow - cached.CheckedAt < TimeSpan.FromSeconds(30))
            return cached.Stamp == claimed;
        try
        {
            var m = Members.Get(id);
            var stamp = m is null || m.Status != MemberStatus.Approved
                ? "invalid"
                : Stamp(AuthClaims.RoleName(m.Role), m.DataTenant, m.MustChangePassword);
            _stamps[id] = (stamp, DateTime.UtcNow);
            return stamp == claimed;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "로그인 확인 중 DB 오류 (이번 요청은 통과)");
            return true;
        }
    }

    private static string Stamp(string? role, string? tenant, bool mustChange) => $"{role}|{tenant}|{mustChange}";
}

/// <summary>문의 처리 상태의 화면 표시.</summary>
public static class InquiryText
{
    public static string Label(InquiryStatus s) => s switch
    {
        InquiryStatus.InProgress => "처리 중",
        InquiryStatus.Done => "완료",
        _ => "접수",
    };

    /// <summary>상태 꼬리표(tag) 색 클래스.</summary>
    public static string Tag(InquiryStatus s) => s switch
    {
        InquiryStatus.InProgress => "warn",
        InquiryStatus.Done => "good",
        _ => "",
    };
}

/// <summary>권한의 화면 표시.</summary>
public static class RoleText
{
    public static string Label(MemberRole role) => role switch
    {
        MemberRole.Admin => "관리자",
        MemberRole.Developer => "개발자",
        _ => "일반",
    };
}
