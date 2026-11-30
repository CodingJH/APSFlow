<#
.SYNOPSIS
    사용자 가이드 PDF를 만든다 (웹의 /guide/print 화면을 Edge로 인쇄).

.DESCRIPTION
    1) 웹을 먼저 실행해 둔다:  dotnet run --project src/APSFlow.Web
    2) 이 스크립트를 실행한다: ./tools/build-guide-pdf.ps1
    결과: src/APSFlow.Web/wwwroot/guide/APSFlow-User-Guide.pdf (웹의 'PDF 내려받기'가 이 파일을 제공)

    가이드 내용(Components/Shared/GuideContent.razor)이나 화면을 바꾸면 다시 실행해 PDF를 갱신한다.
    쪽 번호는 CSS @page 여백 상자로 넣으므로 Chromium 131 이상(Edge 최신)이 필요하다.
#>
param(
    [string]$Url = "http://localhost:5013/guide/print",
    [string]$Out = (Join-Path $PSScriptRoot "..\src\APSFlow.Web\wwwroot\guide\APSFlow-User-Guide.pdf")
)

$ErrorActionPreference = "Stop"

$edge = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw "Microsoft Edge를 찾을 수 없습니다." }

try { Invoke-WebRequest $Url -UseBasicParsing -TimeoutSec 10 | Out-Null }
catch { throw "웹이 실행 중이 아닙니다 ($Url). 먼저 dotnet run --project src/APSFlow.Web 를 실행하세요." }

$Out = [System.IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
if (Test-Path $Out) { Remove-Item $Out }

# 매번 새 임시 프로필로 실행한다: 사용 중인 Edge 창과 섞이지 않고, 지난번 캐시(옛 그림)를 쓰지 않는다.
# Edge가 표준 오류로 내보내는 진단 로그는 무시한다 (PDF 생성 여부는 아래에서 파일로 확인).
$profileDir = Join-Path $env:TEMP ("apsflow-guide-pdf-" + [guid]::NewGuid().ToString("N"))
$ErrorActionPreference = "Continue"
& $edge --headless=new --disable-gpu --no-first-run --user-data-dir="$profileDir" `
    --no-pdf-header-footer --virtual-time-budget=10000 `
    --print-to-pdf="$Out" $Url 2>&1 | Out-Null
$ErrorActionPreference = "Stop"

for ($i = 0; $i -lt 30 -and -not (Test-Path $Out); $i++) { Start-Sleep -Milliseconds 500 }
Remove-Item $profileDir -Recurse -Force -ErrorAction SilentlyContinue
if (-not (Test-Path $Out)) { throw "PDF가 만들어지지 않았습니다." }

$size = [math]::Round((Get-Item $Out).Length / 1KB)
Write-Host "가이드 PDF 생성: $Out ($size KB)"
