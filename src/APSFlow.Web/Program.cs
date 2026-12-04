using APSFlow.Web.Components;
using APSFlow.Web.Services;
using APSFlow.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// 개발·운영을 나누지 않고 운영(Production) 한 가지로 실행한다.
// DB·메일 설정은 user-secrets(이 PC)에서도 읽고, 환경 변수가 있으면 환경 변수가 우선한다.
builder.Configuration.AddUserSecrets<Program>(optional: true);
builder.Configuration.AddEnvironmentVariables();

// 오류가 나면 원인을 바로 볼 수 있게 상세 오류를 항상 표시한다 (화면 상호작용 오류 포함).
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options => options.DetailedErrors = true);
// 회원 / 로그인 : 쿠키 인증. 로그인 화면이 비밀번호를 확인하고 1회용 표를 발급하면 /account/signin 이 쿠키를 쓴다.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "apsflow.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.Events.OnValidatePrincipal = async context =>
        {
            var members = context.HttpContext.RequestServices.GetRequiredService<MemberService>();
            if (context.Principal is null || !members.IsPrincipalCurrent(context.Principal))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddSingleton<SignInTickets>();
builder.Services.AddSingleton<MemberService>();
builder.Services.AddSingleton<SiteContent>();
builder.Services.AddScoped<CurrentUser>();

// 데이터 공간별 시뮬레이션 서비스 : 손님 · 승인 전 회원은 공개 데이터, 승인 회원은 자기 공간
builder.Services.AddSingleton<TenantRegistry>();
builder.Services.AddScoped(sp => sp.GetRequiredService<TenantRegistry>().Get(sp.GetRequiredService<CurrentUser>().Tenant));
builder.Services.AddSingleton<SupportService>();
builder.Services.AddSingleton<HeavyRunGate>();
builder.Services.AddScoped<ToastService>();

// 서버에서는 Caddy(리버스 프록시) 뒤에서 실행되므로, 원래 요청의 https/IP 정보를 헤더로 전달받는다.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear(); // Docker 내부 네트워크의 프록시를 신뢰
    options.KnownProxies.Clear();
});

var app = builder.Build();

DatabaseInitializer.InitializeIfConfigured(app.Configuration, app.Logger);

app.UseForwardedHeaders();
app.UseDeveloperExceptionPage(); // 페이지 오류도 상세 내용(예외, 호출 위치)을 표시
app.UseHsts();
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();

// 로그인 · 로그아웃 : 1회용 표를 확인하고 쿠키를 쓰거나 지운 뒤 돌아갈 화면으로 보낸다 (같은 사이트 안의 주소만)
app.MapGet("/account/signin", async (HttpContext http, SignInTickets tickets, string? ticket, string? returnUrl) =>
{
    if (!tickets.TryConsume(ticket, out var principal) || principal is null)
        return Results.Redirect("/login?expired=1");
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
    return Results.LocalRedirect(SafeReturn(returnUrl));
});
app.MapGet("/account/signout", async (HttpContext http, SignInTickets tickets, string? ticket) =>
{
    if (tickets.TryConsume(ticket, out _))
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.LocalRedirect("/?signedout=1");
});
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

static string SafeReturn(string? url) =>
    url is { Length: > 0 } u && u.StartsWith('/') && !u.StartsWith("//") && !u.StartsWith("/\\") ? u : "/";
