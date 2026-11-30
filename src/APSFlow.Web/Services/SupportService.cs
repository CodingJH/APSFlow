using System.Net;
using System.Net.Mail;
using APSFlow.Data;

namespace APSFlow.Web.Services;

/// <summary>문의 등록 한도 초과.</summary>
public sealed class SupportLimitException() : Exception("지금은 문의가 많아 등록을 잠시 제한하고 있습니다. 잠시 후 다시 시도해 주세요.");

/// <summary>
/// 고객지원 문의 처리: DB에 저장한 뒤 담당자 메일(Support:Email, 기본 cs@apsflow.com)로 전달한다.
/// 메일 서버(Smtp:Host)가 설정되지 않았으면 메일은 건너뛰고(SKIPPED) DB에만 저장한다.
/// 설정 예 (서버 환경 변수): Smtp__Host, Smtp__Port, Smtp__User, Smtp__Password, Smtp__From
/// </summary>
public sealed class SupportService(IConfiguration config, ILogger<SupportService> logger)
{
    public const string DefaultSupportEmail = "cs@apsflow.com";

    private readonly string? _conn = Db.ConnectionStringFromEnvironment() ?? config.GetConnectionString("Oracle");

    private readonly bool _isPublic = PublicMode.IsOn(config);

    // 공개 모드의 문의 등록 한도 (방문자 전체 합산, 앱을 다시 시작하면 초기화)
    private readonly SlidingWindowLimit _limit = new((5, TimeSpan.FromMinutes(10)), (30, TimeSpan.FromDays(1)));

    public string SupportEmail => config["Support:Email"] is { Length: > 0 } e ? e : DefaultSupportEmail;
    public bool CanSave => _conn is not null;

    /// <summary>문의를 저장하고 문의 번호를 돌려준다. 메일 전달 실패는 저장 결과에 영향을 주지 않는다.</summary>
    public async Task<long> SubmitAsync(SupportInquiry inquiry)
    {
        if (_conn is null)
            throw new InvalidOperationException("DB 연결 정보가 없어 문의를 저장할 수 없습니다.");
        if (_isPublic && !_limit.TryAcquire(DateTime.UtcNow))
            throw new SupportLimitException();

        var repo = new SupportRepository(_conn);
        var id = await Task.Run(() => repo.Save(inquiry));

        var status = await SendMailAsync(id, inquiry);
        try { await Task.Run(() => repo.UpdateMailStatus(id, status)); }
        catch (Exception ex) { logger.LogWarning(ex, "문의 {Id} 메일 상태 기록 실패", id); }
        return id;
    }

    private async Task<MailStatus> SendMailAsync(long id, SupportInquiry q)
    {
        var host = config["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            logger.LogInformation("문의 {Id} 저장 완료. SMTP 미설정으로 메일 전달은 건너뜀.", id);
            return MailStatus.Skipped;
        }

        try
        {
            using var client = new SmtpClient(host, config.GetValue("Smtp:Port", 587))
            {
                EnableSsl = config.GetValue("Smtp:EnableSsl", true),
                Credentials = config["Smtp:User"] is { Length: > 0 } user
                    ? new NetworkCredential(user, config["Smtp:Password"])
                    : null,
            };
            using var mail = new MailMessage(config["Smtp:From"] ?? SupportEmail, SupportEmail)
            {
                Subject = $"[APSFlow 문의 #{id}] {q.Name}" + (string.IsNullOrWhiteSpace(q.Organization) ? "" : $" ({q.Organization})"),
                Body = $"""
                    문의 번호: {id}
                    성함: {q.Name}
                    소속: {q.Organization ?? "-"}
                    연락처: ({q.PhoneCountryCode}) {q.Phone}  [{q.PhoneRegion}]
                    이메일: {q.Email}
                    약관 버전: {q.PolicyVersion} (개인정보 처리방침·수집 이용 동의)

                    [문의 내용]
                    {q.Content}
                    """,
            };
            mail.ReplyToList.Add(new MailAddress(q.Email, q.Name));
            await client.SendMailAsync(mail);
            return MailStatus.Sent;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "문의 {Id} 메일 전달 실패", id);
            return MailStatus.Failed;
        }
    }
}
