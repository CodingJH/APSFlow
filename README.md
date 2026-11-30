# APSFlow

반도체 Fab의 공정 흐름을 이산 사건 시뮬레이션(DES)으로 재현하고, **디스패칭 규칙에 따라 Cycle Time · 장비 가동률 · 셋업 · Q-time 위반이 어떻게 달라지는지** 비교하는 C# 스케줄링 시뮬레이터입니다.

| 웹 (Blazor Server) | 데스크톱 (WinForms) |
|---|---|
| ![APSFlow 웹 화면](docs/web.jpg) | ![APSFlow WinForms 화면](docs/screenshot.png) |

## 주요 기능

- **재진입(re-entrant) 공정 흐름**: 같은 장비 그룹을 여러 번 방문하는 반도체 Route 모델
- **이산 사건 시뮬레이션 엔진**: 이벤트 시각으로만 건너뛰며 Lot을 장비에 배정 (가장 오래 쉰 장비부터 배정, 같은 입력이면 항상 같은 결과)
- **디스패칭 규칙 5종**: 빈 장비가 규칙에게 다음 Lot을 묻는 tool-driven 방식
  | 규칙 | 기준 |
  |---|---|
  | FIFO | 먼저 도착한 Lot |
  | PRIORITY | 우선순위(Hot Lot) |
  | SPT | 이번 공정 처리시간이 짧은 Lot |
  | QTIME | Q-time 마감이 임박한 Lot |
  | SETUP | 장비의 현재 셋업과 같은 Lot (셋업 교체 최소화) |
- **셋업(Sequence-dependent setup)**: 레시피/레티클이 바뀌면 셋업 시간 발생
- **Q-time 제약**: 공정 간 최대 대기 시간 초과 시 위반 기록
- **KPI**: Makespan, Cycle Time, 대기 시간, 병목 장비
- **SEMI E10 장비 상태 분해**: 생산(Productive) / 계획 정지(셋업) / 대기(Standby)로 나눠 가용률과 가동률을 구분
- **웹 UI (Blazor Server)**: SVG Gantt, KPI, 규칙 비교 + 자동 해석, 기준 정보(Route 흐름), 실행 이력
- **WinForms UI**: 직접 그린 Gantt 차트, KPI 카드, 규칙 비교표, 가동률 막대
- **Oracle 연동**: 기준 정보를 DB에서 읽고 시뮬레이션 결과·이력을 DB에 저장

## 규칙 비교 결과 (샘플 공장: 장비 4대, 제품 2종, Lot 16개 중 Hot Lot 4개)

| 규칙 | Makespan | 평균 CT | Hot Lot CT | 셋업 횟수 | Q-time 위반 |
|---|---:|---:|---:|---:|---:|
| FIFO | 1480 | 1009 | 1038 | 32 | 16 |
| PRIORITY | 1340 | 833 | **308** | 24 | 13 |
| SPT | **1300** | **806** | 793 | **19** | 11 |
| QTIME | 1480 | 808 | 825 | 32 | **1** |
| SETUP | 1330 | 908 | 950 | 23 | 16 |

(단위: 분) 하나의 규칙이 모든 지표를 만족하지 못합니다.

- **PRIORITY**: Hot Lot CT를 1038 → 308분으로 줄이지만, 일반 Lot은 FIFO와 비슷하게 기다립니다.
- **SPT**: Makespan과 평균 CT는 가장 좋지만 **제품 간 불공평**이 숨어 있습니다. 병목인 증착(DEPO)에서 공정이 짧은 LOGIC만 계속 먼저 처리돼서, 제품별 평균 CT가 LOGIC 588분, MEM 1025분으로 벌어집니다.
- **QTIME**: Q-time 위반을 16 → 1건으로 줄이면서도 평균 CT는 SPT와 거의 같습니다 (808 vs 806).
- **SETUP**: 셋업 횟수를 줄이지만, 같은 레티클 Lot을 몰아 처리하느라 Q-time 위반은 줄지 않습니다.

실제 Fab이 여러 기준을 조합한 규칙을 쓰는 이유입니다.

### 장비 가동률 (SEMI E10, FIFO 기준)

| 장비 | 가용률 (Uptime) | 가동률 (생산) | 해석 |
|---|---:|---:|---|
| DP01 (DEPO) | 100% | **86%** | 생산만으로 86%를 점유하는 병목 후보 |
| PH01 (PHOTO) | **57%** | 54% | 생산 54% + 셋업 43% = 97% 점유. **셋업 때문에 병목이 된 장비** → 셋업만 줄여도 처리 능력이 늘어남 |
| ET01 / ET02 (ETCH) | 100% | 35% / 32% | 장비는 남는데 앞 공정에서 Lot이 오지 않음 (WIP 부족) |

가동률만 보면 PHOTO와 ETCH가 비슷하게 "낮아" 보이지만, E10으로 나누면 원인이 다릅니다. PHOTO는 **장비가 못 쓰는 시간(셋업)** 때문이고, ETCH는 **물량이 없는 시간(Standby)** 때문입니다.


## 구조

```
src/
├─ APSFlow.Engine        # 도메인 모델 + 시뮬레이션 엔진 + 디스패칭 규칙 (DB/UI 의존 없음)
│  ├─ Model              # ToolGroup, Tool, Step, Route, QTimeConstraint, Lot, FabModel
│  ├─ Dispatching        # IDispatchRule 및 규칙 구현
│  ├─ Simulation         # Simulator(DES), SimulationResult(KPI)
│  └─ Samples            # 데모용 샘플 공장
├─ APSFlow.Data          # Oracle 스키마, 기준 정보 / 결과 Repository (ADO.NET)
├─ APSFlow.Web           # 웹 UI (Blazor Server: 시뮬레이션, 규칙 비교, 기준 정보, 실행 이력)
├─ APSFlow.WinForms      # 데스크톱 UI (Gantt, KPI, 비교표, 실행 이력)
└─ APSFlow.ConsoleRunner # 콘솔 실행기
tests/
└─ APSFlow.Engine.Tests  # xUnit (엔진 단위 테스트 + Oracle 통합 테스트)
```

엔진은 DB와 UI를 전혀 모르도록 분리해서, 같은 엔진을 웹 · WinForms · 콘솔에서 재사용합니다.

## 실행 방법

요구 사항: .NET 10 SDK (WinForms는 Windows 전용, 웹은 Windows/Linux 모두 가능)

```powershell
dotnet build
dotnet test                                     # DB 없이도 실행 (DB 테스트는 자동으로 건너뜀)
dotnet run --project src/APSFlow.Web            # 웹 실행 → http://localhost:5013
dotnet run --project src/APSFlow.WinForms       # 데스크톱 화면 실행
dotnet run --project src/APSFlow.ConsoleRunner  # 샘플 데이터로 규칙 비교
```

DB 연결 정보가 없으면 내장 샘플 데이터로 동작합니다.

### Oracle 연동 (선택)

1. Oracle AI Database Free 설치 후 앱 전용 계정 생성 (`DB_DEVELOPER_ROLE` 권한)
2. 연결 문자열을 환경 변수로 설정 (코드나 저장소에 비밀번호를 두지 않음)
   ```powershell
   [Environment]::SetEnvironmentVariable('APSFLOW_ORACLE', 'User Id=apsflow;Password=<비밀번호>;Data Source=localhost:1521/FREEPDB1', 'User')
   ```
   웹은 환경 변수 대신 설정값 `ConnectionStrings:Oracle`도 읽습니다 (개발: `dotnet user-secrets`, 서버: 환경 변수 `ConnectionStrings__Oracle`).
3. 테이블 생성과 샘플 데이터 입력, 실행
   ```powershell
   dotnet run --project src/APSFlow.ConsoleRunner -- init-db   # 테이블 재생성 + 샘플 기준 정보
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
- [ ] 클라우드 VM 배포
