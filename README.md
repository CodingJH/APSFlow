# APSFlow

반도체 Fab의 공정 흐름을 **이산 사건 시뮬레이션(DES)** 으로 재현하는 C# 스케줄링 시뮬레이터입니다.
한 번의 시뮬레이션으로 **설비별 작업 계획(Gantt)** 과 **구간별 투입·산출 계획, 납기 예측**을 함께 만들고,
**What-if 시나리오 · 실험 설계 · 가중치 최적화**로 "무엇을 바꾸면 얼마나 좋아지는가"를 분석합니다.

| 생산 계획 대시보드 | 작업 계획 (Gantt + 선택 사유) |
|---|---|
| ![대시보드](docs/dashboard.jpg) | ![작업 계획](docs/web.jpg) |
| **납기 지연 원인 + Lot 이력** | **기준 정보 데이터 점검** |
| ![지연 원인](docs/delay.jpg) | ![데이터 점검](docs/health.jpg) |
| **What-if 실험 설계** | **가중치 최적화** |
| ![실험 설계](docs/whatif.jpg) | ![가중치 최적화](docs/optimize.jpg) |

## 주요 기능

### 1. Fab 스케줄링 엔진
- **재진입(re-entrant) Route**: 같은 장비 그룹을 여러 번 방문하는 반도체 공정 흐름
- **이산 사건 시뮬레이션**: 이벤트 시각으로만 건너뛰며 진행. 같은 시각 이벤트를 모두 처리한 뒤 디스패칭하고, 같은 입력이면 항상 같은 결과
- **Tool-driven 디스패칭**: 장비가 비면 규칙에게 다음 Lot을 묻는다 (가장 오래 쉰 장비부터 → 장비 간 부하 균등)
- **제약**: 순서 의존 셋업(레시피/레티클), 공정 간 Q-time, Hot Lot 우선순위, **납기**
- **KPI**: 납기 준수율 · 지연, Cycle Time, Hot Lot CT, 셋업, Q-time 위반, Makespan, **SEMI E10 장비 상태 분해**(생산 / 셋업 = 계획 정지 / 대기)

### 2. 가중합(Weighted Sum) 디스패칭 + 선택 사유
단일 기준 규칙(FIFO, SPT 등)은 한두 지표만 좋아집니다. WEIGHTED 규칙은 여러 요인을 **0~1 점수로 정규화한 뒤 가중치로 합산**해 가장 높은 Lot을 고릅니다.

| 요인 | 점수가 높은 Lot |
|---|---|
| WAIT | 오래 기다린 Lot (FIFO 성향) |
| PRIORITY | 우선순위가 높은 Lot (Hot Lot) |
| SETUP | 장비의 현재 셋업 그대로 처리할 수 있는 Lot |
| QTIME | Q-time 마감이 임박한 Lot |
| SPT | 이번 공정 처리 시간이 짧은 Lot |
| DUE | 납기 여유(납기 − 현재 − 남은 처리 시간)가 적은 Lot |

모든 디스패칭 결정에 **선택 사유**(요인별 점수 × 가중치, 총점, 경쟁 후보 수)를 기록합니다. Gantt 막대에 마우스를 올리면 "왜 이 Lot이 먼저 처리됐는지" 확인할 수 있습니다.

```
선택 사유: PRIORITY 1.00×3 + SETUP 1.00×1 + DUE 0.54×2 = 5.08 (후보 2)
```

### 3. 동기화된 계획 (Synchronized Plan)
같은 모델 · 같은 실행에서 세 가지 계획을 동시에 만들어, 계획끼리 어긋나지 않습니다.
- **작업 계획**: 설비별 Lot 처리 순서와 시각 (Gantt)
- **생산 계획**: 구간(2/4/8시간)별 투입 · 산출 · 재공(WIP), 장비 그룹별 진행량(Move)
- **납기 약속**: Lot별 예상 완료 시각 vs 납기 (여유 / 지연)

### 4. What-if 플랫폼
기준 정보는 그대로 두고, 바꾼 내용을 적용한 새 모델로 시뮬레이션합니다.
- **시나리오 비교**: 장비 수, 셋업 시간, 투입량(수요), 투입 간격, 규칙과 가중치, **설비 정지(PM / 고장)** 를 바꾸고 기준과 KPI 비교
- **실험 설계**: 요인과 수준(목록 `1, 2` 또는 범위 `10~30:10`)을 정하면 **모든 조합을 병렬 실행** → 종합 지수 순위, 요인별 **주효과(Main Effect)**
- **가중치 최적화**: 시뮬레이션을 평가 함수로 삼아 WEIGHTED 규칙의 가중치를 자동 탐색 (최선값 주변 탐색 + 무작위 탐색, Seed 고정 시 재현 가능)
- **종합 지수**: KPI별 가중치로 여러 지표를 하나의 점수로 (기준 = 100, 낮을수록 좋음)

### 5. 설비 정지 (PM / 고장)
- **PM(계획 정지)**: 미리 알고 있으므로 PM 전에 끝낼 수 없는 Lot은 시작하지 않음
- **고장(비계획 정지)**: 예측할 수 없으므로 처리 중이던 Lot이 고장 동안 멈췄다가 이어서 처리
- E10 상태에 계획 정지(셋업 + PM) / 비계획 정지(고장)로 반영하고 Gantt에 정지 구간 표시
- 예: 병목 DEPO에 PM 2시간을 넣으면 납기 지연이 얼마나 늘어나는지 What-if로 확인

### 6. 분석과 데이터 점검
- **납기 지연 원인**: Lot별 Cycle Time = 공정 + 셋업 + 대기 + 고장 정지로 나누고, 대기를 장비 그룹별로 쪼개 주원인을 찾음 (샘플: 지연 Lot 대기의 95%가 DEPO). Lot을 누르면 Step별 **Lot 이력** 타임라인
- **Capacity 점검 (RCCP)**: 수요(Lot × 공정 시간) vs 능력(장비 수 × 기간 − 정지)으로 그룹별 부하율 · 필요 장비 수 · 대응안(증설, Shift 연장, 셋업 묶음, 물량 이동). 빠른 1차 점검 후 상세 검증은 시뮬레이션으로
- **기준 정보 Health Check**: 실행 전에 참조 오류, 지킬 수 없는 Q-time · 납기, 셋업 설정 누락, 공정 시간 이상치, Capacity 부족을 찾아 수정 방법 제안 (오류 예시 데이터로 시연 가능)

### 7. 화면 구성
- 업무 모듈별 메뉴: **계획**(대시보드, 작업 계획) · **분석**(규칙 비교, 지연 원인) · **What-if** · **기준 정보**(기준 정보, 데이터 점검, Capacity) · **이력**
- 오른쪽 **화면 도움말 패널**: 지금 화면의 설명, 볼 것, 용어, 함께 볼 메뉴. 메뉴 검색(예: "PM", "지연")
- **모바일 우선 반응형**: 휴대폰 → 태블릿 → PC 순으로 확장. 좁은 화면에서는 ☰ 메뉴 서랍, 막대·카드를 누르면 상세 팝업

### 8. 고객지원
- **문의**: 문의 양식(성함 · 소속 · 연락처 · 이메일 · 문의 내용). 연락처는 국가번호 검색 선택(기본 KR +82) + 숫자만 7~15자리, 성함은 자음·모음 낱자 불가, 이메일 형식 검증. 개인정보 처리방침 · 수집 이용에 모두 동의해야 등록되며, 국가 · 국가번호 · 번호를 각각의 컬럼으로 Oracle에 저장하고 담당자 메일(cs@apsflow.com)로 전달 (SMTP 설정 시)
- **사용자 가이드**: 화면 구성, 메뉴별 사용법, APS 업무 흐름에 따른 사용 순서를 담은 설명서 (웹 화면 + [PDF](src/APSFlow.Web/wwwroot/guide/APSFlow-User-Guide.pdf))
- **오픈소스 사용 내역**: 사용한 오픈소스와 라이선스 고지

## 결과 (샘플 공장: 장비 4대, 제품 2종, Lot 16개 중 Hot Lot 4개)

### 규칙 비교

| 규칙 | 납기 준수 | 납기 지연 | 평균 CT | Hot Lot CT | 셋업 | Q-time 위반 | Makespan |
|---|---:|---:|---:|---:|---:|---:|---:|
| FIFO | 12% | 5805 | 1009 | 1038 | 32 | 16 | 1480 |
| PRIORITY | 31% | 2960 | 833 | 308 | 24 | 13 | 1340 |
| SPT | 38% | 3880 | 806 | 793 | **19** | 11 | **1300** |
| QTIME | **44%** | 3960 | 808 | 825 | 32 | **1** | 1480 |
| SETUP | 12% | 4235 | 908 | 950 | 23 | 16 | 1330 |
| **WEIGHTED** | **44%** | **1960** | **740** | **293** | 21 | 5 | 1440 |

(단위: 분) 단일 규칙은 각자 한 지표만 좋습니다. PRIORITY는 Hot Lot만, QTIME은 Q-time만, SPT는 Makespan만 좋고, SPT는 병목(DEPO)에서 공정이 짧은 제품만 먼저 처리해 제품 간 불공평(LOGIC 588분 vs MEM 1025분)까지 생깁니다.
WEIGHTED는 **납기 지연을 FIFO 대비 66% 줄이면서** 평균 CT와 Hot Lot CT도 가장 좋습니다.

### What-if: 병목 장비 1대 추가

| 지표 | 기준 | DEPO 2대 | 변화 |
|---|---:|---:|---:|
| 납기 지연 (분) | 1960 | 630 | −68% |
| 납기 준수율 | 44% | 62% | +19%p |
| 평균 CT | 740 | 636 | −14% |
| 셋업 횟수 | 21 | 12 | −43% |

실험 설계(DEPO 장비 수 × PHOTO 셋업 시간 × 투입량, 12개 조합)에서는 투입량 > PHOTO 셋업 시간 > DEPO 장비 수 순으로 영향이 컸습니다.
**셋업 시간을 20분 → 10분으로 줄이는 것만으로도** 장비 추가 없이 종합 지수가 100 → 86.9로 좋아집니다.

### 장비 가동률 (SEMI E10, FIFO 기준)

| 장비 | 가용률 (Uptime) | 가동률 (생산) | 해석 |
|---|---:|---:|---|
| DP01 (DEPO) | 100% | **86%** | 생산만으로 86%를 점유하는 병목 후보 |
| PH01 (PHOTO) | **57%** | 54% | 생산 54% + 셋업 43% = 97% 점유. **셋업 때문에 병목이 된 장비** |
| ET01 / ET02 (ETCH) | 100% | 35% / 32% | 장비는 남는데 앞 공정에서 Lot이 오지 않음 (WIP 부족) |

가동률만 보면 PHOTO와 ETCH가 비슷하게 "낮아" 보이지만, E10으로 나누면 원인이 다릅니다. PHOTO는 **장비가 못 쓰는 시간(셋업)**, ETCH는 **물량이 없는 시간(Standby)** 때문입니다.

## 시스템 구성

```mermaid
flowchart TB
    subgraph UI["UI 계층"]
        Web["웹 (Blazor Server)<br/>대시보드 · 시뮬레이션 · 규칙 비교 · What-if · 기준 정보 · 이력"]
        Win["데스크톱 (WinForms)<br/>Gantt · KPI · 규칙 비교"]
        Cli["콘솔<br/>DB 초기화 · 일괄 실행"]
    end
    subgraph Engine["엔진 (APSFlow.Engine · DB/UI 의존 없음)"]
        Core["Core Engine<br/>DES Simulator · Model"]
        Rules["Dispatching<br/>규칙 등록부 · 가중합 요인"]
        Plan["Planning<br/>동기화 계획 · 납기 약속"]
        WhatIf["What-if<br/>시나리오 · 실험 설계 · 최적화"]
        Analysis["Analysis<br/>지연 원인 · Capacity · Health Check"]
    end
    subgraph Data["데이터 계층 (APSFlow.Data)"]
        Repo["Repository (ADO.NET)"]
        DB[("Oracle<br/>기준 정보 · 실행 결과")]
    end
    Web & Win & Cli --> Engine
    Web & Win & Cli --> Repo
    Repo --> DB
    Rules --> Core
    Core --> Plan
    WhatIf --> Core
    Analysis --> Core
```

- 엔진은 DB와 UI를 모르도록 분리해서, 같은 엔진을 웹 · WinForms · 콘솔에서 재사용합니다.
- 새 디스패칭 기준은 `IDispatchFactor`(요인) 또는 `IDispatchRule`(규칙)만 구현하면 엔진 수정 없이 추가됩니다.
- What-if 시나리오는 기준 모델을 바꾸지 않고 **변경을 적용한 새 모델**을 만들어 실행합니다 (기준 정보와 시나리오 분리).

## 구조

```
src/
├─ APSFlow.Engine
│  ├─ Model              # ToolGroup, Tool, Step, Route, QTimeConstraint, Lot(납기), Downtime(PM/고장), FabModel
│  ├─ Dispatching        # IDispatchRule, 단일 규칙 5종, WeightedRule + DispatchFactors(요인), 규칙 등록부
│  ├─ Simulation         # Simulator(DES), SimulationResult(KPI), E10 상태 분해
│  ├─ Planning           # ProductionPlan (구간별 투입/산출/WIP, 납기 약속)
│  ├─ WhatIf             # Scenario(정지 포함), KPI/종합 지수, 실험 설계(Full Factorial, 병렬), 가중치 최적화
│  ├─ Analysis           # 지연 원인(DelayAnalysis), Capacity(RCCP), 기준 정보 Health Check
│  └─ Samples            # 데모용 샘플 공장
├─ APSFlow.Data          # Oracle 스키마(+마이그레이션), 기준 정보 / 결과 Repository
├─ APSFlow.Web           # Blazor Server (모듈별 메뉴 + 도움말 패널, 화면 12개, 사용자 가이드 · 문의 · 오픈소스)
├─ APSFlow.WinForms      # 데스크톱 UI
└─ APSFlow.ConsoleRunner # 콘솔 실행기
tests/
└─ APSFlow.Engine.Tests  # xUnit 107개 (엔진, 가중합 규칙, What-if, 설비 정지, 분석, 문의 입력 검증, Oracle 통합)
```

## 실행 방법

요구 사항: .NET 10 SDK (WinForms는 Windows 전용, 웹은 Windows/Linux 모두 가능)

```powershell
dotnet build
dotnet test                                     # DB 없이도 실행 (DB 테스트는 자동으로 건너뜀)
./tools/run-web.ps1                             # 웹 빌드 + 실행 → http://localhost:5013
dotnet run --project src/APSFlow.WinForms       # 데스크톱 화면 실행
dotnet run --project src/APSFlow.ConsoleRunner  # 샘플 데이터로 규칙 비교
```

`run-web.ps1`은 실행 중인 웹을 끄고, 빌드 결과(실행에 필요한 파일)만 `artifacts/web` 한 폴더에 모은 뒤 그 폴더에서 웹을 실행합니다. 소스를 고친 뒤 다시 실행하면 바로 반영되며, 이 PC를 외부에 공개할 때는 Cloudflare Tunnel이 `localhost:5013`을 도메인에 연결합니다.

DB 연결 정보가 없으면 내장 샘플 데이터로 동작합니다.

### 사용자 가이드 PDF 다시 만들기

가이드 내용(`Components/Shared/GuideContent.razor`)을 바꾼 뒤, 웹을 실행한 상태에서:

```powershell
./tools/build-guide-pdf.ps1   # /guide/print 화면을 Edge로 인쇄 → wwwroot/guide/APSFlow-User-Guide.pdf
```

### 문의 메일 전달 (선택)

문의는 DB에 저장되고, SMTP를 설정하면 `Support:Email`(기본 cs@apsflow.com)로도 전달됩니다. 비밀번호는 환경 변수로 넣습니다.

```powershell
$env:Smtp__Host = "smtp.example.com"; $env:Smtp__User = "<계정>"; $env:Smtp__Password = "<비밀번호>"
```

### Oracle 연동 (선택)

1. Oracle AI Database Free 설치 후 앱 전용 계정 생성 (`DB_DEVELOPER_ROLE` 권한)
2. 연결 문자열을 환경 변수로 설정 (코드나 저장소에 비밀번호를 두지 않음)
   ```powershell
   [Environment]::SetEnvironmentVariable('APSFLOW_ORACLE', 'User Id=apsflow;Password=<비밀번호>;Data Source=localhost:1521/FREEPDB1', 'User')
   ```
   웹은 환경 변수 대신 설정값 `ConnectionStrings:Oracle`도 읽습니다 (개발: `dotnet user-secrets`, 서버: 환경 변수 `ConnectionStrings__Oracle`).
3. 테이블 생성과 샘플 데이터 입력, 실행
   ```powershell
   dotnet run --project src/APSFlow.ConsoleRunner -- init-db   # 테이블 재생성 + 샘플 기준 정보 (이력 삭제)
   dotnet run --project src/APSFlow.ConsoleRunner -- migrate   # 스키마만 최신화 (데이터 유지)
   dotnet run --project src/APSFlow.ConsoleRunner -- seed      # 스키마 최신화 + 기준 정보만 교체 (이력 유지)
   dotnet run --project src/APSFlow.ConsoleRunner -- db-run    # DB 데이터로 실행 후 결과 저장
   dotnet run --project src/APSFlow.ConsoleRunner -- runs      # 실행 이력 조회
   ```

## 서버 배포

Docker Compose로 Oracle Free + 웹 + Caddy(자동 HTTPS)를 한 번에 띄웁니다. 자세한 절차는 [docs/DEPLOY.md](docs/DEPLOY.md).

```bash
cp .env.example .env   # 비밀번호 입력
docker compose up -d --build
```

## 기술 스택

C# · .NET 10 · ASP.NET Core Blazor Server · WinForms · Oracle AI Database 26ai Free · ODP.NET (Oracle.ManagedDataAccess.Core) · xUnit · Docker Compose · Caddy · Oracle Cloud (ARM VM)

## 로드맵

- [x] 시뮬레이션 엔진 (재진입 Route, 셋업, Q-time, 디스패칭 규칙)
- [x] WinForms UI (Gantt, KPI, 규칙 비교)
- [x] Oracle 연동 (기준 정보, 결과 이력)
- [x] ASP.NET Core 웹 UI (Blazor Server)
- [x] SEMI E10 가동률 분해, 납기 KPI
- [x] 가중합 디스패칭 + 선택 사유, 동기화 계획 대시보드
- [x] What-if (시나리오 비교, 실험 설계, 가중치 최적화)
- [x] 설비 정지(PM/고장), 지연 원인 분석, Capacity 점검, 기준 정보 Health Check, 모듈별 메뉴 + 도움말 패널
- [x] 고객지원 (문의 양식 + DB 저장, 사용자 가이드 + PDF, 오픈소스 고지), 모바일 우선 반응형
- [ ] 클라우드 VM 배포
