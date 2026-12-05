namespace APSFlow.Web.Services;

/// <summary>메뉴 항목 하나와 그 화면의 도움말.</summary>
/// <param name="Keywords">메뉴 검색용 추가 단어.</param>
/// <param name="Help">화면 설명 (도움말 패널 첫 문단).</param>
/// <param name="Tips">이 화면에서 볼 것 / 사용법.</param>
/// <param name="Terms">이 화면에 나오는 용어 설명.</param>
/// <param name="Related">함께 보면 좋은 메뉴의 Href.</param>
public sealed record MenuItem(
    string Module, string Title, string Href, string Icon, string Keywords, // Icon = Icon.razor의 아이콘 이름
    string Help, string[] Tips, (string Term, string Meaning)[] Terms, string[] Related);

/// <summary>
/// 화면 메뉴 구성 (업무 모듈별 그룹) + 화면별 도움말.
/// 사이드 메뉴, 상단 위치 표시, 오른쪽 도움말 패널, 메뉴 검색이 모두 이 정의 하나를 쓴다.
/// </summary>
public static class AppMenu
{
    public static IReadOnlyList<MenuItem> Items { get; } =
    [
        new("시작하기", "환영합니다", "", "home", "환영 홈 첫 화면 소개 동영상 영상 ERP APS MES 도입 효과 시작",
            "APSFlow가 무엇인지 한눈에 소개합니다. 소개 영상, ERP · APS · MES의 역할, 도입 효과, 처음 둘러볼 곳을 안내합니다.",
            ["소개 영상(약 1분 20초)은 접속하면 소리 없이 자동 재생됩니다. 소리는 영상의 음량 버튼으로 켜세요.",
             "도입 효과 숫자는 지금 데이터로 방금 계산한 값입니다.",
             "처음이라면 아래 '어디서부터 볼까요?'의 5분 투어부터 시작하세요."],
            [("ERP", "Enterprise Resource Planning. 수주·품목·납기를 관리"),
             ("APS", "Advanced Planning & Scheduling. 제약을 고려해 생산 계획과 작업 일정을 세우는 시스템"),
             ("MES", "Manufacturing Execution System. 공장의 Lot 진행과 설비 상태를 기록·지시")],
            ["demo", "guide"]),


        new("시작하기", "5분 투어", "demo", "run", "5분 투어 시연 데모 소개 처음 둘러보기 demo",
            "APSFlow의 핵심 흐름(ERP·MES 연계 → 데이터 점검 → 생산 계획 대시보드 → 작업 계획 → 규칙 비교 → What-if → 계획 확정)을 약 5분 동안 순서대로 둘러봅니다.",
            ["단계별로 '화면 열기'를 눌러 이동하고, 설명된 부분을 확인한 뒤 돌아오세요.",
             "위쪽 숫자(납기 준수율, 데이터 점검)는 지금 데이터로 방금 계산한 값입니다.",
             "'계획 확정 · MES 전송'은 DB에 실제로 기록하므로 승인된 회원만 할 수 있습니다. 시연에서는 설명만 해도 됩니다."],
            [("APS", "Advanced Planning & Scheduling. 제약을 고려해 생산 계획과 작업 일정을 세우는 시스템"),
             ("디스패칭 규칙", "장비가 비었을 때 대기 Lot 중 무엇을 먼저 처리할지 정하는 기준")],
            ["demo/auto", "guide"]),

        new("시작하기", "업무 활용", "demo/script", "script", "업무 활용 시연 대본 스토리 설명 이해 처음 소개 시나리오 하루",
            "계획 담당자의 하루(데이터 수신 → 점검 → 계획 → 규칙 비교 → 돌발 대응 → 확정)를 따라가며 APSFlow가 무엇을 왜 하는지 장면별로 설명합니다.",
            ["장면마다 '화면 열기'로 해당 화면을 열고 '할 일'을 따라 해 보세요.",
             "'설명'의 숫자는 지금 데이터로 계산한 값이라 화면과 같습니다.",
             "처음 보는 용어는 맨 아래 '용어 정리'에 있습니다."],
            [("APS", "Advanced Planning & Scheduling. 제약을 고려해 생산 계획과 작업 일정을 세우는 시스템"),
             ("DES", "Discrete Event Simulation. 사건이 일어나는 시각으로만 건너뛰며 진행하는 시뮬레이션")],
            ["demo", "demo/auto"]),

        new("시작하기", "원클릭 데모", "demo/auto", "play", "원클릭 데모 자동 시연 원클릭 실행 요약 규칙 비교 돌발",
            "버튼 한 번으로 데이터 점검 → 디스패칭 규칙 비교 → 돌발 상황(긴급 주문 + 장비 고장) 대응안 추천을 차례로 실행하고 결과를 한 화면에 요약합니다.",
            ["'데모 실행'을 누르면 단계별 진행 상태가 표시되고, 끝나면 요약 · 규칙 비교표 · 대응안 표가 나옵니다.",
             "돌발 상황은 What-if › 돌발 상황 대응의 기본 예시(긴급 주문 2 Lot + 병목 그룹 장비 4시간 고장)와 같은 조건이라 결과도 같습니다.",
             "DB에는 아무것도 기록하지 않으므로 여러 번 실행해도 됩니다."],
            [("종합 지수", "KPI별 가중치로 합친 점수. 평상시(돌발 상황 없음) = 100, 낮을수록 좋음"),
             ("회복률", "돌발 상황으로 나빠진 종합 지수를 추천안이 얼마나 되돌렸는지")],
            ["demo", "whatif"]),

        new("시작하기", "사용자 가이드", "guide", "book", "문서 매뉴얼 사용법 설명서 PDF 처음",
            "APSFlow를 처음 쓰는 분을 위한 사용 설명서입니다. 화면 구성, 메뉴별 기능, APS 업무 흐름에 따른 사용 순서를 안내합니다.",
            ["오른쪽 위 'PDF 내려받기'로 같은 내용을 PDF 문서로 받을 수 있습니다.",
             "처음이라면 '6. 업무 흐름으로 따라 하기'부터 읽어 보세요."],
            [("APS", "Advanced Planning & Scheduling. 제약을 고려해 생산 계획과 작업 일정을 세우는 시스템")],
            ["", "demo"]),

        new("데이터", "ERP·MES 연계", "integration", "link", "ERP MES 인터페이스 수주 재공 WIP 설비 상태 작업 지시 연동",
            "APS가 ERP(수주·품목)와 MES(재공 위치·설비 상태)에서 받은 데이터와, 확정한 계획을 MES로 보낸 기록을 한눈에 봅니다.",
            ["데이터 흐름도에서 시스템별로 무엇을 주고받는지 확인하세요.",
             "MES 재공 위치는 계획 시작 시점에 각 장비 그룹 앞에서 기다리는 Lot 수입니다.",
             "연계 이력의 WARN·FAIL은 수신 지연·오류입니다. 계획을 만들기 전에 확인하세요."],
            [("ERP", "Enterprise Resource Planning. 수주·품목·납기를 관리"),
             ("MES", "Manufacturing Execution System. 공장의 Lot 진행과 설비 상태를 기록·지시"),
             ("작업 지시 (Dispatch List)", "확정한 계획에서 장비별로 어떤 Lot을 어떤 순서로 처리할지 MES로 보낸 목록")],
            ["health", "simulation"]),

        new("데이터", "기준 정보", "master", "list", "장비 그룹 Route Step Lot 마스터",
            "장비 그룹, 장비, Route(공정 흐름), Q-time 제약, Lot(투입·납기·우선순위)을 봅니다.",
            ["DB에 연결되어 있으면 DB의 기준 정보와 MES 재공 위치·설비 이벤트를, 아니면 내장 운영 데이터를 사용합니다.",
             "기준 정보를 바꾼 뒤에는 '다시 읽기'를 누르세요."],
            [("Route", "제품이 거치는 공정(Step)의 순서"),
             ("Q-time", "앞 공정이 끝난 뒤 다음 공정을 시작해야 하는 최대 시간")],
            ["health"]),

        new("데이터", "데이터 점검", "health", "check", "Health Check 검증 오류 이상치 결손 Capacity",
            "시뮬레이션 전에 기준 정보의 오류와 이상(지킬 수 없는 제약, 누락, 이상치)을 찾아 수정 방법을 제안합니다.",
            ["오류(Error)는 결과를 믿을 수 없게 만드는 문제, 경고(Warning)는 확인이 필요한 의심 항목입니다.",
             "'오류 예시 데이터'로 바꾸면 점검 규칙이 어떤 문제를 잡는지 볼 수 있습니다."],
            [("Health Check", "기준 정보가 계획에 쓸 수 있는 상태인지 자동 점검")],
            ["capacity", "master"]),

        new("계획", "Capacity 점검", "capacity", "gauge", "RCCP 부하율 능력 증설 Shift 부족",
            "수요(Lot × 공정 시간)와 능력(장비 수 × 기간 − 정지)을 비교해 그룹별 부하율과 부족 여부, 대응안을 보여줍니다.",
            ["시뮬레이션 없이 계산하므로 빠르지만, 대기·순서 효과는 반영되지 않습니다.",
             "부하율이 목표 가동률을 넘는 그룹은 What-if에서 장비 증설·셋업 단축 효과를 확인하세요."],
            [("부하율", "필요 시간 ÷ 가용 시간"),
             ("RCCP", "Rough-Cut Capacity Planning, 개략 능력 계획")],
            ["whatif", "health"]),

        new("계획", "생산 계획 대시보드", "dashboard", "dashboard", "투입 산출 재공 WIP 납기 약속 동기화",
            "하나의 시뮬레이션에서 생산 계획(구간별 투입·산출·재공), 장비 그룹 상태, Lot별 납기 약속을 함께 보여줍니다.",
            ["계획 구간(2/4/8시간)을 바꾸면 같은 결과를 다른 단위로 묶어 봅니다.",
             "수주별 납기 약속은 여유시간이 적은 주문부터, Lot 카드는 여유시간이 적은 Lot부터 나옵니다. 빨간색이 지연 예상입니다.",
             "그룹별 Move 표에서 진한 칸이 진행량이 많은 구간입니다."],
            [("재공(WIP)", "투입됐지만 아직 완료되지 않은 Lot 수"),
             ("Move", "구간 동안 끝난 Step(공정) 수 = 진행량"),
             ("납기 약속", "시뮬레이션으로 예상한 완료 시각을 납기와 비교한 것")],
            ["delay", "whatif"]),

        new("계획", "작업 계획 (시뮬레이션)", "simulation", "gantt", "간트 Gantt 디스패칭 규칙 가중치 셋업 Q-time 설비 확정 MES 전송",
            "ERP 수주와 MES 재공·설비 상태로 선택한 디스패칭 규칙의 작업 계획(Gantt), KPI, 장비 가동률, Lot 결과를 만들고, 확정한 계획을 MES로 보냅니다.",
            ["규칙이나 WEIGHTED 가중치를 바꾸면 바로 다시 계산하고, 화면 위에 이전 결과와 달라진 점을 보여줍니다.",
             "'최신 데이터로 재계획'은 DB에서 수주·재공·설비 상태를 다시 읽어 계산합니다. 데이터가 같으면 결과도 같습니다.",
             "'계획 확정 · MES 전송'은 계획을 실행 이력에 저장하고 작업 지시를 MES로 보낸 기록을 연계 이력에 남깁니다. 로그인한 승인 회원만 할 수 있고, 회원의 데이터 공간에 기록됩니다.",
             "Gantt 막대를 누르면(PC는 마우스를 올려도) 대기·셋업·공정 시간과 선택 사유(요인별 점수 × 가중치)를 볼 수 있습니다.",
             "빗금은 셋업, 빨간 테두리는 Hot Lot, 회색 막대는 PM·반납, 붉은 빗금은 고장입니다."],
            [("디스패칭", "장비가 비었을 때 대기 중인 Lot 중 무엇을 먼저 처리할지 정하는 것"),
             ("재공(WIP) Lot", "계획 시작 전에 이미 공장 안에서 공정 중인 Lot. MES에서 위치(대기 중인 Step)를 받는다"),
             ("선택 사유", "가중합 규칙이 그 Lot을 고른 근거 (요인 점수 × 가중치)"),
             ("가용률 / 가동률", "SEMI E10 기준. 장비가 쓸 수 있었던 비율 / 실제로 생산한 비율")],
            ["compare", "integration"]),

        new("분석", "규칙 비교", "compare", "compare", "FIFO SPT PRIORITY QTIME SETUP WEIGHTED 벤치마크",
            "같은 공장을 규칙만 바꿔 실행해 KPI를 나란히 비교합니다. 초록색이 열별 최선 값입니다.",
            ["단일 기준 규칙은 한두 지표만 좋아지는 경향을 확인해 보세요.",
             "규칙 이름을 누르면 그 규칙의 작업 계획(Gantt)으로 이동합니다."],
            [("Makespan", "첫 투입부터 마지막 Lot 완료까지 걸린 시간"),
             ("Cycle Time", "Lot 하나가 투입부터 완료까지 걸린 시간")],
            ["simulation", "whatif"]),

        new("분석", "납기 지연 원인", "delay", "alert", "지연 원인 분석 Lot 이력 병목 대기 Tardiness",
            "지연된 Lot의 Cycle Time을 공정·셋업·대기·고장 정지로 나누고, 어느 장비 그룹에서 기다리느라 늦었는지 찾습니다.",
            ["위쪽 막대는 지연 Lot들의 대기가 어느 그룹에 몰렸는지(지연 기여도)를 보여줍니다.",
             "표에서 Lot을 누르면 그 Lot의 이력(Step별 대기 → 셋업 → 공정 타임라인)이 나옵니다."],
            [("Tardiness", "납기를 넘긴 시간 (늦게 끝난 만큼)"),
             ("Lot 이력", "Lot이 거친 Step마다 언제 도착해 얼마나 기다리고 처리됐는지 기록")],
            ["capacity", "whatif"]),

        new("What-if", "What-if 시뮬레이션", "whatif", "flask", "시나리오 실험 설계 최적화 PM 고장 장비 증설 수요 돌발 긴급 주문 반납 대응",
            "지금 계획은 그대로 둔 채 조건을 바꿔 시뮬레이션합니다. 돌발 상황의 대응안을 찾고, 장비 · 셋업 · 투입량 · 규칙 · 설비 정지를 바꾼 효과를 비교합니다.",
            ["① 돌발 상황 대응 : 긴급 주문 · 장비 고장 · 장비 반납을 넣으면 규칙 변경 · 가중치 · 장비 지원 대응안을 모두 시뮬레이션해 추천합니다.",
             "② 시나리오 비교 : 한 가지 변경의 효과를 기준과 나란히 봅니다.",
             "③ 실험 설계 : 요인 × 수준의 모든 조합을 병렬로 실행하고 어떤 요인이 결과에 가장 영향이 큰지(주효과) 봅니다.",
             "④ 가중치 최적화 : WEIGHTED 규칙의 가중치를 시뮬레이션으로 자동 탐색합니다."],
            [("종합 지수", "KPI별 가중치로 합친 점수. 기준 = 100, 낮을수록 좋음"),
             ("주효과", "요인의 수준을 바꿨을 때 평균 결과가 얼마나 움직이는지"),
             ("PM / 고장 / 반납", "계획 정지·반납은 미리 피해서 배정, 고장은 처리 중인 Lot이 멈춤")],
            ["capacity", "delay"]),

        new("이력", "실행 이력", "history", "clock", "저장 결과 버전 비교 DB 확정 계획",
            "확정한 계획(작업 지시를 MES로 보낸 계획)의 요약을 봅니다.",
            ["작업 계획 화면에서 '계획 확정 · MES 전송'을 누르면 여기에 번호로 쌓입니다. 로그인한 회원은 자기 데이터 공간의 이력만 봅니다.",
             "같은 번호가 ERP·MES 연계 이력의 '작업 지시 배포' 기록에도 남습니다."],
            [],
            ["simulation", "integration"]),

        new("고객지원", "문의", "support", "mail", "문의 상담 연락 이메일 고객센터",
            "사용 중 궁금한 점이나 개선 의견을 남길 수 있는 문의 양식입니다.",
            ["필수 항목을 입력하고 개인정보 처리방침·수집 이용에 모두 동의해야 등록됩니다.",
             "연락처는 국가번호를 고른 뒤 하이픈 없이 숫자만 7~15자리로 입력합니다.",
             "등록된 문의는 담당자가 확인한 뒤 입력한 이메일로 답변합니다."],
            [],
            ["guide"]),

        new("고객지원", "오픈소스 사용 내역", "opensource", "scale", "라이선스 License 오픈소스 OSS 고지",
            "APSFlow에 사용된 오픈소스 소프트웨어와 각 라이선스를 안내합니다.",
            ["각 라이선스 이름을 누르면 원문 페이지로 이동합니다."],
            [("MIT / Apache-2.0", "출처와 라이선스 고지를 유지하면 사용·수정·배포가 자유로운 허용형 라이선스")],
            ["guide"]),

        new(DevModule, "APSFlow 개발 명세", "dev/spec", "code", "개발 명세 아키텍처 Architecture ERD DB 설계 Front-End Back-End 컴포넌트 로직",
            "개발자를 위한 산출물입니다. 시스템 아키텍처, DB ERD, 화면(Front-End) 구조와 컴포넌트, 엔진·데이터(Back-End) 로직을 설명합니다.",
            ["오른쪽 위 'PDF 내려받기'로 같은 내용을 PDF로 받을 수 있습니다.",
             "'인쇄용 보기'는 표지·목차가 있는 문서 형태로 엽니다."],
            [("DES", "Discrete Event Simulation. 사건이 일어나는 시각으로만 건너뛰며 진행하는 시뮬레이션"),
             ("ERD", "Entity Relationship Diagram. 테이블과 관계를 그린 그림")],
            ["guide"]),

        new(DevModule, "APSFlow DES", "des", "events", "DES 이산 사건 시뮬레이션 Discrete Event Simulation 엔진 원리 Time Horizon 계획 기간 수평선 Rolling 소스 구현 사건 큐 디스패칭 가중합 요인 KPI Cycle Time X-factor Little E10 최적화 검증 가정 한계 용어",
            "APSFlow 계획 엔진인 이산 사건 시뮬레이션(DES)을 설명합니다. DES의 개념, 계획 기간(Time Horizon), APS 업무와의 연결, 엔진 소스, 디스패칭 규칙, 결과 지표, 시뮬레이션 기반 의사결정, 검증과 모델링 가정까지 그림과 코드로 보여 줍니다.",
            ["처음이라면 '1. DES란?'의 그림 1 · 2로 개념부터 잡으세요.",
             "'5. 엔진 구현'의 코드는 APSFlow.Engine의 실제 소스를 옮긴 것입니다 (일부 요약).",
             "6.3 결정 사유, 7장 지표, 9장 사건 추적, 10장 검증 결과는 지금 데이터로 방금 계산한 값입니다.",
             "결과를 계획에 쓰기 전에 '11. 모델링 가정과 한계'를 함께 읽어 보세요."],
            [("DES", "Discrete Event Simulation. 사건이 일어나는 시각으로만 건너뛰며 진행하는 시뮬레이션"),
             ("사건 큐", "앞으로 일어날 사건을 시각 순으로 모아 둔 목록 (Future Event List)"),
             ("Time Horizon", "계획이 내다보는 기간. 계획 시작(MES 스냅샷)부터 수평선 끝까지"),
             ("Rolling Horizon", "주기마다 새 공장 상태에서 수평선을 앞으로 밀어 다시 계획하는 방식"),
             ("X-factor", "Cycle Time ÷ 순수 공정 시간. 1에 가까울수록 기다림 없이 흐름"),
             ("Little의 법칙", "평균 재공 = 처리율 × 평균 Cycle Time")],
            ["dev/spec", "simulation"]),

        new(AdminModule, "회원 관리", "admin/members", "users", "회원 가입 승인 거절 정지 관리자 권한 기업회원 개인회원 비밀번호 재설정 임시 비밀번호",
            "회원가입을 신청한 기업회원 · 개인회원을 확인하고 승인 · 거절 · 정지합니다. 비밀번호 재설정 요청에는 임시 비밀번호를 발급합니다.",
            ["승인하면 공개 데이터를 복사해 회원 전용 데이터 공간을 만듭니다. 그 뒤 회원이 확정한 계획은 그 회원에게만 보입니다.",
             "임시 비밀번호는 발급한 화면에서 한 번만 보입니다. 회원은 첫 로그인 때 비밀번호를 바꿔야 합니다.",
             "모든 처리는 회원 관리 이력에 남습니다."],
            [("데이터 공간", "회원마다 따로 쌓이는 기준 정보 · 수주 · 재공 · 실행 이력. 손님과 승인 전 회원은 공개 데이터를 봄"),
             ("임시 비밀번호", "관리자가 발급하는 1회용 비밀번호. 로그인하면 바로 새 비밀번호로 바꿔야 함")],
            ["admin/inquiries", "admin/site"]),

        new(AdminModule, "문의 내역 관리", "admin/inquiries", "mail", "문의 내역 처리 상태 접수 처리 중 완료 메모 답변",
            "고객지원 › 문의로 접수된 내역을 확인하고 처리 상태(접수 → 처리 중 → 완료)와 관리자 메모를 남깁니다.",
            ["회원이 로그인한 채 남긴 문의는 회원 아이디가 함께 보입니다.",
             "답변은 문의에 적힌 이메일로 보내고, 보낸 내용은 메모에 남겨 두세요."],
            [],
            ["admin/members", "support"]),

        new(AdminModule, "홈페이지 관리", "admin/site", "edit", "홈페이지 관리 메뉴 이름 순서 숨기기 화면 문구 설명 도움말 공지 배너 첫 화면 문구 편집",
            "메뉴(표시 · 이름 · 순서), 화면 제목 아래 설명과 안내 상자, 도움말 패널, 공지 배너, 첫 화면 문구를 고칩니다. 저장하면 바로 반영됩니다.",
            ["항목마다 기본 문구가 함께 보이며, '기본값'을 누르면 처음 문구로 돌아갑니다.",
             "문구는 일반 텍스트입니다. **두 별표**로 감싸면 굵게, 줄바꿈은 그대로 보입니다. HTML 태그는 글자로 보입니다."],
            [],
            ["admin/members"]),
    ];

    /// <summary>관리자로 로그인했을 때만 보이는 모듈.</summary>
    public const string AdminModule = "관리자";
    public const string DevModule = "개발자";

    /// <summary>처음 보는 사람을 위한 안내 모듈.</summary>
    public const string StartModule = "시작하기";

    /// <summary>사이드 메뉴에서 뒤에 구분선을 긋는 모듈 : 안내(시작하기) | 업무 메뉴 | 고객지원 | 개발자 | 관리자.</summary>
    public static readonly IReadOnlySet<string> DividerAfter = new HashSet<string> { StartModule, "고객지원", "개발자" };

    public static IEnumerable<IGrouping<string, MenuItem>> Modules => Items.GroupBy(i => i.Module);

    /// <summary>현재 주소(상대 경로)에 해당하는 메뉴.</summary>
    public static MenuItem? Find(string relativePath)
    {
        var path = relativePath.Split('?', '#')[0].Trim('/');
        return Items.FirstOrDefault(i => i.Href == path);
    }

    public static MenuItem? ByHref(string href) => Items.FirstOrDefault(i => i.Href == href);

    public static IEnumerable<MenuItem> Search(string query) =>
        string.IsNullOrWhiteSpace(query)
            ? Items
            : Items.Where(i => $"{i.Module} {i.Title} {i.Keywords} {i.Help}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));
}
