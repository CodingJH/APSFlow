# 공개 시연용 실행: 운영 모드 + 공개 모드, 이 PC(localhost)에서만 접속을 받는다.
# 외부 접속은 Cloudflare Tunnel이 http://localhost:5013 으로 연결한다. 종료: Ctrl+C
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'artifacts\public'

dotnet publish (Join-Path $root 'src\APSFlow.Web') -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw 'publish failed. Stop any running web app first.' }

$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:ASPNETCORE_URLS = 'http://localhost:5013'
$env:AllowedHosts = 'apsflow.com;www.apsflow.com;localhost'
$env:PublicMode = 'true'

# A terminal opened before the user variable was set does not have it, so read it directly (never printed).
if (-not $env:APSFLOW_ORACLE) {
    $env:APSFLOW_ORACLE = [Environment]::GetEnvironmentVariable('APSFLOW_ORACLE', 'User')
}
if ($env:APSFLOW_ORACLE) { Write-Host 'DB setting: APSFLOW_ORACLE' }
else { Write-Host 'DB setting: APSFLOW_ORACLE not found (user-secrets is used if present)' }

Push-Location $out
try { dotnet APSFlow.Web.dll }
finally { Pop-Location }
