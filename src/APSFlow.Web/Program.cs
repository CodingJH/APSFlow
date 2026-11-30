using APSFlow.Web.Components;
using APSFlow.Web.Services;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSingleton<SimulationService>();
builder.Services.AddSingleton<SupportService>();
builder.Services.AddSingleton<HeavyRunGate>();

// 공개 모드는 이 PC에서 운영 모드로 실행하므로, DB·메일 설정을 user-secrets에서도 읽는다.
// (환경 변수가 user-secrets보다 우선하도록 환경 변수를 다시 추가)
if (PublicMode.IsOn(builder.Configuration))
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);
    builder.Configuration.AddEnvironmentVariables();
}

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
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
