# APSFlow 웹 실행 (하나뿐인 실행 방법)
#  1) 이미 실행 중인 APSFlow 웹(5013)이 있으면 끈다
#  2) 소스를 빌드해 실행에 필요한 파일만 artifacts\web 한 폴더에 모은다 (dotnet publish)
#  3) 그 폴더에서 웹을 실행한다 → http://localhost:5013 (Cloudflare Tunnel이 apsflow.com으로 연결)
# 웹이 읽고 내보내는 파일은 artifacts\web 안의 것뿐이다 (소스 폴더는 외부에 노출되지 않는다).
# 종료: Ctrl+C
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'artifacts\web'
$port = 5013

# 1) 실행 중인 APSFlow 웹 종료 (다른 프로그램이 포트를 쓰고 있으면 중단)
$listener = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
if ($listener) {
    $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$($listener.OwningProcess)"
    if ($proc.CommandLine -notmatch 'APSFlow\.Web') { throw "Port $port is used by another program: $($proc.Name)" }
    Write-Host "Stopping running APSFlow web (pid $($proc.ProcessId))"
    Stop-Process -Id $proc.ProcessId -Force
    Wait-Process -Id $proc.ProcessId -Timeout 15 -ErrorAction SilentlyContinue
}

# 2) 빌드 → 한 폴더에 모으기 (이전 결과는 지우고 새로 만든다)
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish (Join-Path $root 'src\APSFlow.Web') -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

# 3) 실행: 개발 모드(상세 오류 표시), 이 PC(localhost)에서만 접속을 받는다
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_DETAILEDERRORS = 'true'
$env:ASPNETCORE_URLS = "http://localhost:$port"
$env:AllowedHosts = 'apsflow.com;www.apsflow.com;localhost'

# 사용자 환경 변수의 DB 연결 정보를 읽는다 (값은 출력하지 않음)
if (-not $env:APSFLOW_ORACLE) {
    $env:APSFLOW_ORACLE = [Environment]::GetEnvironmentVariable('APSFLOW_ORACLE', 'User')
}
if ($env:APSFLOW_ORACLE) { Write-Host 'DB setting: APSFLOW_ORACLE' }
else { Write-Host 'DB setting: APSFLOW_ORACLE not found (user-secrets is used if present)' }

Push-Location $out
try { dotnet APSFlow.Web.dll }
finally { Pop-Location }
