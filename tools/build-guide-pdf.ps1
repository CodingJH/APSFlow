<#
.SYNOPSIS
    사용자 가이드와 개발 명세 PDF를 만든다 (웹의 인쇄용 화면을 Edge로 인쇄).

.DESCRIPTION
    1) 웹을 먼저 실행해 둔다 :  ./tools/run-web.ps1
    2) 이 스크립트를 실행한다 : ./tools/build-guide-pdf.ps1
    결과 (웹의 'PDF 내려받기'가 이 파일들을 제공)
      /guide/print     → src/APSFlow.Web/wwwroot/guide/APSFlow-User-Guide.pdf
      /dev/spec/print  → src/APSFlow.Web/wwwroot/dev/APSFlow-Dev-Spec.pdf

    가이드(Components/Shared/GuideContent.razor)나 개발 명세(DevSpecContent.razor), 화면을 바꾸면 다시 실행한다.
    PDF를 바꾼 뒤에는 run-web.ps1로 다시 실행해야 웹이 새 파일을 제공한다 (정적 파일 목록은 빌드할 때 정해진다).
    쪽 번호는 CSS @page 여백 상자로 넣으므로 Chromium 131 이상(Edge 최신)이 필요하다.
#>
param(
    [string]$BaseUrl = "http://localhost:5013/"
)

$ErrorActionPreference = "Stop"
$wwwroot = Join-Path $PSScriptRoot "..\src\APSFlow.Web\wwwroot"
$documents = @(
    @{ Path = "guide/print"; Out = "guide\APSFlow-User-Guide.pdf"; Name = "사용자 가이드" },
    @{ Path = "dev/spec/print"; Out = "dev\APSFlow-Dev-Spec.pdf"; Name = "개발 명세"; NeedsKey = $true }
)

# 개발 명세 인쇄용 화면은 개발자 · 관리자만 볼 수 있어, 웹이 켜질 때 이 PC의 임시 폴더에 적어 둔 열쇠로 연다 (Services/PrintKey.cs)
$keyFile = Join-Path ([System.IO.Path]::GetTempPath()) "apsflow-print.key"

$edge = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw "Microsoft Edge를 찾을 수 없습니다." }

try { Invoke-WebRequest $BaseUrl -UseBasicParsing -TimeoutSec 10 | Out-Null }
catch { throw "웹이 실행 중이 아닙니다 ($BaseUrl). 먼저 ./tools/run-web.ps1 를 실행하세요." }

foreach ($doc in $documents) {
    $out = [System.IO.Path]::GetFullPath((Join-Path $wwwroot $doc.Out))
    New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null
    if (Test-Path $out) { Remove-Item $out }

    $url = $BaseUrl + $doc.Path
    if ($doc.NeedsKey) {
        if (-not (Test-Path $keyFile)) { throw "인쇄 열쇠($keyFile)가 없습니다. 이 PC에서 ./tools/run-web.ps1 로 웹을 다시 실행하세요." }
        $url += "?printKey=" + (Get-Content $keyFile -Raw).Trim()
    }

    # 매번 새 임시 프로필로 실행한다 : 사용 중인 Edge 창과 섞이지 않고, 지난번 캐시(옛 그림)를 쓰지 않는다.
    # 드물게 headless Edge가 끝나지 않을 때가 있어, 90초 안에 끝나지 않으면 종료하고 한 번 더 시도한다.
    for ($try = 1; $try -le 2 -and -not (Test-Path $out); $try++) {
        $profileDir = Join-Path $env:TEMP ("apsflow-pdf-" + [guid]::NewGuid().ToString("N"))
        $edgeArgs = @("--headless=new", "--disable-gpu", "--no-first-run", "--user-data-dir=`"$profileDir`"",
            "--no-pdf-header-footer", "--virtual-time-budget=10000", "--print-to-pdf=`"$out`"", $url)
        $proc = Start-Process $edge -ArgumentList $edgeArgs -PassThru -WindowStyle Hidden
        if (-not $proc.WaitForExit(90000)) {
            Get-CimInstance Win32_Process -Filter "Name='msedge.exe'" |
                Where-Object { $_.CommandLine -like "*$profileDir*" } |
                ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
            Write-Host "$($doc.Name) : Edge가 응답하지 않아 다시 시도합니다."
        }
        for ($i = 0; $i -lt 30 -and -not (Test-Path $out); $i++) { Start-Sleep -Milliseconds 500 }
        Remove-Item $profileDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (-not (Test-Path $out)) { throw "$($doc.Name) PDF가 만들어지지 않았습니다." }

    $size = [math]::Round((Get-Item $out).Length / 1KB)
    Write-Host "$($doc.Name) PDF 생성 : $out ($size KB)"
}
