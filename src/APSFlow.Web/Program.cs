using APSFlow.Web.Components;
using APSFlow.Web.Services;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// 개발·운영을 나누지 않고 운영(Production) 한 가지로 실행한다.
// DB·메일 설정은 user-secrets(이 PC)에서도 읽고, 환경 변수가 있으면 환경 변수가 우선한다.
builder.Configuration.AddUserSecrets<Program>(optional: true);
builder.Configuration.AddEnvironmentVariables();

// 오류가 나면 원인을 바로 볼 수 있게 상세 오류를 항상 표시한다 (화면 상호작용 오류 포함).
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options => options.DetailedErrors = true);
builder.Services.AddSingleton<SimulationService>();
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

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
