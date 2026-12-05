# APSFlow

반도체 Fab의 공정 흐름을 **이산 사건 시뮬레이션(DES)** 으로 재현하는 C# APS(계획·스케줄링) 시스템입니다.
**ERP 수주**(납기·수량)와 **MES 재공·설비 상태**(Lot 위치, 고장·PM)를 받아 한 번의 시뮬레이션으로 **설비별 작업 계획(Gantt)**, **구간별 투입·산출 계획**, **수주별 납기 약속**을 함께 만들고,
확정한 계획을 작업 지시로 MES에 보냅니다. **What-if 시나리오 · 실험 설계 · 가중치 최적화 · 돌발 상황 대응**으로 "무엇을 바꾸면 얼마나 좋아지는가"를 분석합니다.

| 생산 계획 대시보드 | 작업 계획 (Gantt + 선택 사유) |
|---|---|
| ![대시보드](docs/dashboard.png) | ![작업 계획](docs/web.png) |
| **ERP·MES 연계** | **납기 지연 원인 + Lot 이력** |
| ![ERP·MES 연계](docs/integration.png) | ![지연 원인](docs/delay.png) |
| **What-if 실험 설계** | **What-if 돌발 상황 대응** |
| ![실험 설계](docs/whatif.png) | ![돌발 상황 대응](docs/disruption.png) |

## 주요 기능

### 1. ERP · MES 연계 (운영 데이터)
- **ERP → APS**: 품목(제품 4종 ↔ Route), 고객 수주 16건(긴급 2건) — 수량(Lot · 웨이퍼), 납기, 구분
- **MES → APS**: 재공 Lot의 현재 위치(기다리는 Step, 35 Lot), 설비 이벤트(고장 수리 중 1건, PM 예정 3건)
- **APS → MES**: 계획을 확정하면 실행 이력에 저장하고 작업 지시(Dispatch List) 배포를 연계 이력(IF_LOG)에 기록
- 공장 : 장비 그룹 8개(세정 · 확산 · 증착 · 노광 · 식각 · 이온 주입 · CMP · 계측), 장비 19대(확산 Furnace 2대는 배치 장비), 재진입 Route 9~13 Step, 신규 투입 23 Lot 포함 58 Lot
- 화면 **ERP·MES 연계**: 데이터 흐름도, 수주, MES 재공 위치, 설비 상태, 연계 이력(OK · WARN · FAIL)

### 2. Fab 스케줄링 엔진
- **재진입(re-entrant) Route**: 같은 장비 그룹을 여러 번 방문하는 반도체 공정 흐름
- **이산 사건 시뮬레이션**: 이벤트 시각으로만 건너뛰며 진행. 같은 시각 이벤트를 모두 처리한 뒤 디스패칭하고, 같은 입력이면 항상 같은 결과
- **Tool-driven 디스패칭**: 장비가 비면 규칙에게 다음 Lot을 묻는다 (가장 오래 쉰 장비부터 → 장비 간 부하 균등)
- **제약**: 순서 의존 셋업(레시피/레티클), 공정 간 Q-time, Hot Lot 우선순위, **납기**
- **배치 장비 (Furnace)**: 같은 레시피의 Lot을 최대 N개까지 묶어 한 번에 처리. 최소 배치가 모일 때까지 최대 대기 시간만큼 기다렸다가, 마감이 되면 있는 Lot만으로 시작 (운영 데이터 : DIFF 최대 4 · 최소 2 Lot · 최대 대기 2시간)
- **Frozen 구간 (Time Fence)**: 재계획할 때 확정한 계획에서 앞 N시간 안에 시작하던 작업은 장비 · 순서를 고정하고 나머지만 다시 계산. 확정 계획 대비 **계획 변경량(Nervousness)** 을 함께 표시
- **KPI**: 납기 준수율 · 지연, Cycle Time, Hot Lot CT, 셋업, Q-time 위반, Makespan, **SEMI E10 장비 상태 분해**(생산 / 계획 정지 = 셋업·PM / 고장 / 대기)
- **재공(WIP) 반영**: MES에서 받은 Lot은 지금 기다리는 Step부터 시뮬레이션 (계획 시작 시점의 공장 상태에서 출발)

### 3. 가중합(Weighted Sum) 디스패칭 + 선택 사유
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
선택 사유 : PRIORITY 1.00×3 + SETUP 1.00×1 + DUE 0.54×2 = 5.08 (후보 2)
```

### 4. 동기화된 계획 (Synchronized Plan)
같은 모델 · 같은 실행에서 세 가지 계획을 동시에 만들어, 계획끼리 어긋나지 않습니다.
- **작업 계획**: 설비별 Lot 처리 순서와 시각 (Gantt)
- **생산 계획**: 구간(2/4/8시간)별 투입 · 산출 · 재공(WIP), 장비 그룹별 진행량(Move)
- **납기 약속**: ERP 수주별 · Lot별 예상 완료 시각 vs 납기 (여유시간 / 지연)
- **계획 확정 · MES 전송**: 채택한 계획을 실행 이력에 저장하고 작업 지시 배포를 연계 이력에 기록 (승인된 회원만, 자기 데이터 공간에)

### 5. What-if 플랫폼
기준 정보는 그대로 두고, 바꾼 내용을 적용한 새 모델로 시뮬레이션합니다.
- **돌발 상황 대응** (화면 첫 탭) : 긴급 주문 · 장비 고장 · 장비 반납을 넣으면 대응안(규칙 변경, 긴급·납기 우선 가중치, 장비 1대 지원)을 모두 시뮬레이션해 평상시 = 100 기준으로 순위와 추천안 제시. 대응안마다 기준 계획 대비 계획 변경량을 보여 주고, Frozen 구간을 주면 앞부분을 고정한 채 재계획
- **시나리오 비교**: 장비 수, 셋업 시간, **배치 크기**, 투입량(수요), 투입 간격, 규칙과 가중치, **설비 정지(PM / 고장)** 를 바꾸고 기준과 KPI 비교
- **실험 설계**: 요인을 고르면 종류에 맞는 수준 입력(장비 수 · 가중치는 값 고르기, 시간 · Lot 수는 최소 ~ 최대 · 간격)이 나오고, 범위 · 정수 여부를 화면과 엔진에서 검사한 뒤 **모든 조합을 병렬 실행** → 종합 지수 순위, 요인별 **주효과(Main Effect)**
- **가중치 최적화**: 시뮬레이션을 평가 함수로 삼아 WEIGHTED 규칙의 가중치를 자동 탐색 (최선값 주변 탐색 + 무작위 탐색, Seed 고정 시 재현 가능)
- **종합 지수**: KPI별 가중치로 여러 지표를 하나의 점수로 (기준 = 100, 낮을수록 좋음)

### 6. 설비 정지 (PM / 고장)
- **PM(계획 정지)**: 미리 알고 있으므로 PM 전에 끝낼 수 없는 Lot은 시작하지 않음
- **고장(비계획 정지)**: 예측할 수 없으므로 처리 중이던 Lot이 고장 동안 멈췄다가 이어서 처리
- E10 상태에 계획 정지(셋업 + PM) / 비계획 정지(고장)로 반영하고 Gantt에 정지 구간 표시
- 예 : 병목 DEPO에 PM 2시간을 넣으면 납기 지연이 얼마나 늘어나는지 What-if로 확인

### 7. 분석과 데이터 점검
- **납기 지연 원인**: Lot별 Cycle Time = 공정 + 셋업 + 대기 + 고장 정지로 나누고, 대기를 장비 그룹별로 쪼개 주원인을 찾음. Lot을 누르면 Step별 **Lot 이력** 타임라인
- **Capacity 점검 (RCCP)**: 수요(Lot × 공정 시간) vs 능력(장비 수 × 기간 − 정지)으로 그룹별 부하율 · 필요 장비 수 · 대응안(증설, Shift 연장, 셋업 묶음, 물량 이동). 빠른 1차 점검 후 상세 검증은 시뮬레이션으로
- **기준 정보 Health Check**: 실행 전에 참조 오류, 지킬 수 없는 Q-time · 납기, 셋업 설정 누락, 공정 시간 이상치, Capacity 부족을 찾아 수정 방법 제안 (오류 예시 데이터로 시연 가능)

### 8. 화면 구성
- 업무 모듈별 메뉴 : **시작하기**(환영합니다, 5분 투어, 업무 활용, 원클릭 데모, 사용자 가이드 — 구분선으로 업무 메뉴와 분리) · **데이터**(ERP·MES 연계, 기준 정보, 데이터 점검) · **계획**(Capacity 점검, 대시보드, 작업 계획) · **분석**(규칙 비교, 지연 원인) · **What-if** · **이력**(실행 이력) · **고객지원**(문의, 오픈소스 사용 내역) · **개발자**(APSFlow 개발 명세, APSFlow DES — 구분선으로 고객지원과 분리) · **관리자**(회원 관리, 문의 내역 관리, 홈페이지 관리 — 관리자로 로그인했을 때만 보임)
- 상단 바(도움말 왼쪽)와 왼쪽 메뉴(검색창 아래)에 **로그인** 버튼, 로그인 후에는 "안녕하세요, ○○님."과 로그아웃(확인 팝업)
- 시간 표시 : 시점은 실제 날짜·시각(12/01 14:30), 기간은 단위를 붙여(3시간 20분), KPI는 시간 단위
- 오른쪽 **화면 도움말 패널**: 지금 화면의 설명, 볼 것, 용어, 함께 볼 메뉴. 메뉴 검색(예 : "PM", "지연")
- **모바일 우선 반응형**: 휴대폰 → 태블릿 → PC 순으로 확장. 좁은 화면에서는 ☰ 메뉴 서랍, 막대·카드를 누르면 상세 팝업

### 9. 시작하기 · 고객지원 · 개발자
- **시작하기**: 환영합니다(첫 화면 : 로고, 소개 영상, ERP · APS · MES 역할, 도입 효과), 5분 투어(7단계 카드 + 실시간 수치), 업무 활용(계획 담당자의 하루를 장면별로 따라가는 설명), 원클릭 데모(데이터 점검 → 규칙 비교 → 돌발 대응 추천을 버튼 하나로 실행 · 요약)
- **문의**: 문의 양식(성함 · 소속 · 연락처 · 이메일 · 문의 내용). 연락처는 국가번호 검색 선택(기본 KR +82) + 숫자만 7~15자리, 성함은 자음·모음 낱자 불가, 이메일 형식 검증. 개인정보 처리방침 · 수집 이용에 모두 동의해야 등록되며, 국가 · 국가번호 · 번호를 각각의 컬럼으로 Oracle에 저장 (SMTP를 설정하면 담당자 메일로도 전달)
- **사용자 가이드**: 화면 구성, 메뉴별 사용법, APS 업무 흐름에 따른 사용 순서를 담은 설명서 (웹 화면 + [PDF](src/APSFlow.Web/wwwroot/guide/APSFlow-User-Guide.pdf))
- **오픈소스 사용 내역**: 사용한 오픈소스와 라이선스 고지
- **APSFlow 개발 명세**: Architecture, DB ERD, Front-End Logic · UI Component, Back-End Logic, 품질 · 운영 (웹 화면 + [PDF](src/APSFlow.Web/wwwroot/dev/APSFlow-Dev-Spec.pdf))
- **회원 · 로그인**: 아이디(이메일) · 비밀번호 로그인, 회원가입(기업회원 : 사업자등록번호 · 상호 · 대표자 · 연락처 + 담당자 / 개인회원 : 성함 · 소속 · 연락처, 서비스 이용약관 · 개인정보 수집 이용 · 처리방침 필수 동의, **관리자 승인 후 로그인**), 아이디 찾기 · 비밀번호 재설정 요청(관리자가 임시 비밀번호 발급 → 첫 로그인 때 변경). 조회는 누구나, 승인된 회원은 **자기 데이터 공간**(공개 데이터 복사본)에서 계획을 확정하고 이력을 쌓음
- **관리자 메뉴**: 회원 관리(승인 · 거절 · 정지 · 권한 변경(일반 · 개발자 · 관리자) · 임시 비밀번호), 문의 내역 관리(처리 상태 · 메모), 홈페이지 관리(메뉴 표시 · 이름 · 순서, 화면 설명 · 안내 상자, 도움말, 공지 배너, 첫 화면 문구 — 항목마다 기본값 복원)
- **APSFlow DES**: 계획 엔진인 이산 사건 시뮬레이션(DES) 해설 — 개념, Time Horizon · Rolling 재계획, APS 업무와의 연결, 엔진 소스(사건 정의 · 사건 큐 · 메인 루프 · 디스패칭 · 고장 건너뛰기 · 배치 장비 · Frozen 구간), 디스패칭 요인과 결정 사유, KPI · CT 구성(X-factor) · Little의 법칙 · SEMI E10, 시뮬레이션 기반 의사결정, 불변 조건 검증, 모델링 가정과 한계, 용어 — 13장 · 그림 11개, 숫자는 지금 데이터로 계산

## 결과 (운영 데이터 : 장비 19대, 제품 4종, 수주 16건 → 58 Lot 중 재공 35, 긴급 4)

### 규칙 비교

| 규칙 | 납기 준수 | 지연 합계 | 평균 CT | Hot Lot CT | 셋업 | Q-time 위반 | Makespan |
|---|---:|---:|---:|---:|---:|---:|---:|
| FIFO | 72% | 42.7 | 13.9 | 18.6 | 80 | 35 | 37.8 |
| PRIORITY | 83% | 33.1 | 13.8 | **13.1** | 82 | 32 | **37.4** |
| SPT | 91% | 29.3 | **12.1** | 13.7 | 77 | 8 | 41.4 |
| QTIME | 79% | 27.8 | 13.5 | 17.5 | 80 | **2** | 38.2 |
| SETUP | 72% | 42.7 | 13.9 | 18.6 | 79 | 35 | 37.8 |
| **WEIGHTED** | **95%** | **4.2** | 13.7 | 13.5 | **77** | 8 | 38.0 |

(시간 단위, 셋업은 회, Q-time은 건) 단일 규칙은 각자 한 지표만 좋습니다. PRIORITY는 Hot Lot만, QTIME은 Q-time만, SPT는 평균 CT만 좋고, SPT는 준수율이 91%로 높아도 지연 합계는 WEIGHTED의 7배입니다.
WEIGHTED는 **납기 지연을 FIFO 대비 90% 줄이면서**(42.7 → 4.2시간) Hot Lot CT와 Q-time도 고르게 좋습니다.

### What-if : 확산 Furnace 배치 크기 (DIFF 최대 1 / 2 / 4 Lot)

| DIFF 최대 배치 | 납기 준수 | 지연 합계 | 평균 CT | Q-time 위반 |
|---:|---:|---:|---:|---:|
| 1 (배치 없음) | 78% | 84.7 | 15.5 | 21 |
| 2 | 97% | 3.3 | 13.6 | 6 |
| **4 (기준)** | 95% | 4.2 | 13.7 | 8 |

Furnace를 Lot 하나씩 돌리면 확산 공정이 병목이 되어 지연이 20배로 늘어납니다. 반대로 배치를 4로 키워도 2보다 나아지지 않습니다. 이미 레시피마다 모이는 Lot이 2개 안팎이라(운영 데이터 WEIGHTED : 28 Lot을 15번에, 평균 1.9 Lot) 큰 배치는 기다림만 늘기 때문입니다.

### What-if : 병목 장비 1대 추가 (DEPO 3 → 4대)

| 지표 | 기준 | DEPO 4대 | 변화 |
|---|---:|---:|---:|
| 평균 CT (시간) | 13.7 | 11.3 | −18% |
| Makespan (시간) | 38.0 | 31.8 | −16% |
| 납기 지연 합계 (시간) | 4.2 | 0.0 | −100% |
| 납기 준수율 | 95% | 100% | +5.2%p |

Capacity 점검에서 24시간 부하율 137%로 가장 부족한 DEPO에 장비를 1대 더하면 흐름이 빨라지고 납기 지연이 사라집니다.

### What-if : 돌발 상황 대응 (긴급 주문 DR1X 2 Lot + DEPO 장비 CV01 4시간 고장)

| 대응안 | 종합 지수 (평상시 100) | 납기 준수 | 계획 변경 |
|---|---:|---:|---:|
| 대응 없음 | 424.0 | 75% | 70% |
| **DEPO 장비 1대 지원 (추천)** | **86.9** | 97% | 72% |
| 긴급·납기 우선 가중치 | 242.4 | 77% | 75% |
| 규칙 SPT | 524.8 | 87% | 86% |

대응안마다 시뮬레이션해 비교하면, 장비 1대 지원으로 충격을 모두 회복하고, 장비를 구할 수 없으면 가중치만 바꿔도 424.0 → 242.4로 낮출 수 있습니다. 계획 변경은 기준 계획의 작업 중 장비가 바뀌었거나 30분 이상 움직인 비율로, 현장이 다시 준비해야 할 양을 보여 줍니다.
Frozen 구간 4시간을 주면 확정 계획의 앞 4시간(70개 작업)은 장비 · 순서를 그대로 두고 재계획하므로 계획 변경이 대응 없음 기준 70% → 66%로 줄고, 긴급·납기 우선 가중치의 납기 준수는 77% → 82%가 됩니다.

### 장비 가동률 (SEMI E10, WEIGHTED 기준)

| 장비 | 가용률 (Uptime) | 가동률 (생산) | 해석 |
|---|---:|---:|---|
| CV01 (DEPO) | 100% | **91%** | 생산만으로 91%를 점유하는 병목 |
| PH02 (PHOTO) | **75%** | 40% | 계획 정지 9.3시간(셋업 19회 + 정기 PM 3시간). **셋업 · PM 때문에 능력 손실** |
| CL01 (CLEAN) | 100% | 35% | 장비는 남는데 앞 공정에서 Lot이 오지 않음 (WIP 부족) |

가동률만 보면 PHOTO와 CLEAN이 모두 "낮아" 보이지만, E10으로 나누면 원인이 다릅니다. PHOTO는 **장비가 못 쓰는 시간(셋업 · PM)**, CLEAN은 **물량이 없는 시간(Standby)** 때문입니다.

## 시스템 구성

```mermaid
flowchart TB
    subgraph Ext["외부 시스템"]
        ERP["ERP<br/>수주 · 품목 · 납기"]
        MES["MES<br/>재공 위치 · 설비 상태"]
    end
    subgraph UI["UI 계층"]
        Web["웹 (Blazor Server)<br/>대시보드 · 작업 계획 · ERP·MES 연계 · 분석 · What-if · 기준 정보 · 이력 · 개발 명세"]
        Win["데스크톱 (WinForms)<br/>Gantt · KPI · 규칙 비교"]
        Cli["콘솔<br/>DB 초기화 · 일괄 실행"]
    end
    subgraph Engine["엔진 (APSFlow.Engine · DB/UI 의존 없음)"]
        Core["Core Engine<br/>DES Simulator · Model"]
        Rules["Dispatching<br/>규칙 등록부 · 가중합 요인"]
        Plan["Planning<br/>동기화 계획 · 수주·Lot 납기 약속"]
        WhatIf["What-if<br/>시나리오 · 실험 설계 · 최적화 · 돌발 대응"]
        Analysis["Analysis<br/>지연 원인 · Capacity · Health Check"]
    end
    subgraph Data["데이터 계층 (APSFlow.Data)"]
        Repo["Repository (ADO.NET)"]
        DB[("Oracle<br/>기준 정보 · ERP·MES 연계 · 확정 계획<br/>회원 · 화면 문구 (회원별 데이터 공간)")]
    end
    ERP -- 수주 --> DB
    MES -- 재공 · 설비 --> DB
    Web -. 작업 지시 .-> MES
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
- 업무 테이블은 모두 `TENANT_ID`(데이터 공간)로 나뉩니다. 손님은 공개 데이터(`PUBLIC`)를, 승인된 회원은 승인 때 복사된 자기 공간(`M{회원번호}`)을 씁니다.
- 로그인은 쿠키 인증(HttpOnly, 8시간), 비밀번호는 PBKDF2-SHA512(21만 회, salt)로 해시만 저장, 5회 실패 시 15분 잠금. 관리자 화면은 서버에서 권한을 검사합니다.
- What-if 시나리오는 기준 모델을 바꾸지 않고 **변경을 적용한 새 모델**을 만들어 실행합니다 (기준 정보와 시나리오 분리).

## 구조

```
src/
├─ APSFlow.Engine
│  ├─ Model              # ToolGroup, Tool, Step, Route, QTimeConstraint, Lot(납기, 재공 시작 Step), Downtime(PM/고장/반납), FabModel
│  ├─ Dispatching        # IDispatchRule, 단일 규칙 5종, WeightedRule + DispatchFactors(요인), 규칙 등록부
│  ├─ Simulation         # Simulator(DES), SimulationResult(KPI), E10 상태 분해
│  ├─ Planning           # ProductionPlan (구간별 투입/산출/WIP), OrderPlan (수주별 납기 약속)
│  ├─ WhatIf             # Scenario, KPI/종합 지수, 실험 설계(요인 종류별 수준 검사, 병렬), 가중치 최적화, 돌발 상황 대응
│  ├─ Analysis           # 지연 원인(DelayAnalysis), Capacity(RCCP), 기준 정보 Health Check
│  ├─ Enterprise         # ERP·MES 업무 데이터 (품목, 수주, Lot-수주 연결, 연계 이력)
│  └─ Samples            # OperatingFab(운영 데이터), SampleFab(테스트용 소형 공장)
├─ APSFlow.Data          # Oracle 스키마(+마이그레이션), 기준 정보 · 연계 · 결과 · 회원 · 화면 문구 Repository, 비밀번호 해시
├─ APSFlow.Web           # Blazor Server (모듈별 메뉴 + 도움말 패널, 회원 · 로그인 · 관리자 메뉴, 사용자 가이드 · 개발 명세 · 문의 · 오픈소스)
├─ APSFlow.WinForms      # 데스크톱 UI
└─ APSFlow.ConsoleRunner # 콘솔 실행기 (규칙 비교, init-db · migrate · seed · admin · members)
tests/
└─ APSFlow.Engine.Tests  # xUnit 167개 (엔진, 가중합 규칙, What-if, 입력 제한, 운영 데이터·재공·돌발 대응, 설비 정지, 분석, 문의 · 회원 입력 검증, 비밀번호 해시, Oracle 통합)
```

## 실행 방법

요구 사항 : .NET 10 SDK (WinForms는 Windows 전용, 웹은 Windows/Linux 모두 가능)

```powershell
dotnet build
dotnet test                                     # DB 없이도 실행 (DB 테스트는 테스트 전용 스키마가 없으면 건너뜀)
./tools/run-web.ps1                             # 웹 빌드 + 실행 → http://localhost:5013
dotnet run --project src/APSFlow.WinForms       # 데스크톱 화면 실행
dotnet run --project src/APSFlow.ConsoleRunner -- operating  # 운영 데이터로 규칙 비교 (DB 없이)
```

`run-web.ps1`은 실행 중인 웹을 끄고, 빌드 결과(실행에 필요한 파일)만 `artifacts/web` 한 폴더에 모은 뒤 그 폴더에서 웹을 실행합니다. 소스를 고친 뒤 다시 실행하면 바로 반영되며, 이 PC를 외부에 공개할 때는 Cloudflare Tunnel이 `localhost:5013`을 도메인에 연결합니다.

DB 연결 정보가 없으면 프로그램에 들어 있는 같은 운영 데이터로 동작합니다.

### 사용자 가이드 · 개발 명세 PDF 다시 만들기

가이드(`Components/Shared/GuideContent.razor`)나 개발 명세(`DevSpecContent.razor`)를 바꾼 뒤, 웹을 실행한 상태에서 :

```powershell
./tools/build-guide-pdf.ps1   # 인쇄용 화면을 Edge로 인쇄 → wwwroot/guide/APSFlow-User-Guide.pdf, wwwroot/dev/APSFlow-Dev-Spec.pdf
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
   웹은 환경 변수 대신 설정값 `ConnectionStrings:Oracle`도 읽습니다 (개발 : `dotnet user-secrets`, 서버 : 환경 변수 `ConnectionStrings__Oracle`).
3. 테이블 생성과 운영 데이터 입력, 실행
   ```powershell
   dotnet run --project src/APSFlow.ConsoleRunner -- init-db   # 테이블 재생성 + 운영 데이터 (이력 삭제)
   dotnet run --project src/APSFlow.ConsoleRunner -- migrate   # 스키마만 최신화 (데이터 유지)
   dotnet run --project src/APSFlow.ConsoleRunner -- seed      # 스키마 최신화 + 기준 정보·ERP·MES 연계 데이터만 교체 (이력·문의 유지)
   dotnet run --project src/APSFlow.ConsoleRunner -- db-run    # DB 데이터로 실행 후 결과 저장
   dotnet run --project src/APSFlow.ConsoleRunner -- runs      # 실행 이력 조회
   dotnet run --project src/APSFlow.ConsoleRunner -- admin <이메일>   # 관리자 계정 생성 · 지정 (비밀번호는 콘솔에서 가려서 입력)
   dotnet run --project src/APSFlow.ConsoleRunner -- members   # 회원 목록
   ```
   기존 DB에 처음 `migrate`를 실행하면 업무 테이블을 `*_BAK`으로 백업한 뒤 데이터 공간(TENANT_ID) 구조로 바꾸고, 기존 데이터를 공개 공간(PUBLIC)으로 옮깁니다. 끝나면 테이블별 백업 · 공개 건수를 보여 줍니다.
4. (선택) DB 통합 테스트용 스키마 : 테스트는 서비스 데이터를 덮어쓰지 않도록 **별도 계정 `apsflow_test`** 에만 접속합니다.
   ```powershell
   sqlplus system@localhost:1521/FREEPDB1 @tools/create-test-schema.sql   # 비밀번호는 실행 중 입력
   [Environment]::SetEnvironmentVariable('APSFLOW_TEST_ORACLE', 'User Id=apsflow_test;Password=<비밀번호>;Data Source=localhost:1521/FREEPDB1', 'User')
   ```
   `APSFLOW_TEST_ORACLE`이 없으면 DB 테스트는 건너뛰고, 서비스 계정(`APSFLOW_ORACLE`과 같은 사용자)을 가리키면 실행하지 않고 실패합니다.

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
- [x] ERP·MES 연계 (수주, 재공 위치, 설비 이벤트, 연계 이력, 계획 확정 · 작업 지시), 수주별 납기 약속, 돌발 상황 대응, 개발 명세(Architecture · ERD · Front-End · Back-End)
- [x] 도메인 공개 (Cloudflare Tunnel → 운영 PC)
- [x] 배치 장비(Furnace : 같은 레시피 묶음, 최소 배치 대기), Frozen 구간(확정 계획 고정 재계획) + 계획 변경량(Nervousness)
- [x] 회원 · 로그인(기업 · 개인, 관리자 승인), 회원별 데이터 공간, 관리자 메뉴(회원가입 · 문의 · 홈페이지 관리)
- [ ] 클라우드 VM 배포, SMTP 메일 연동
