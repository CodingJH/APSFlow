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
        new("계획", "생산 계획 대시보드", "", "dashboard", "투입 산출 재공 WIP 납기 약속 동기화",
            "하나의 시뮬레이션에서 생산 계획(구간별 투입·산출·재공), 장비 그룹 상태, Lot별 납기 약속을 함께 보여줍니다.",
            ["계획 구간(2/4/8시간)을 바꾸면 같은 결과를 다른 단위로 묶어 봅니다.",
             "납기 약속 카드는 여유가 적은(지연) Lot부터 나옵니다. 빨간 카드가 지연 예상 Lot입니다.",
             "그룹별 Move 표에서 진한 칸이 진행량이 많은 구간입니다."],
            [("재공(WIP)", "투입됐지만 아직 완료되지 않은 Lot 수"),
             ("Move", "구간 동안 끝난 Step(공정) 수 = 진행량"),
             ("납기 약속", "시뮬레이션으로 예상한 완료 시각을 납기와 비교한 것")],
            ["delay", "whatif"]),

        new("계획", "작업 계획 (시뮬레이션)", "simulation", "gantt", "간트 Gantt 디스패칭 규칙 가중치 셋업 Q-time 설비",
            "선택한 디스패칭 규칙으로 시뮬레이션해 설비별 작업 순서(Gantt), KPI, 장비 가동률, Lot 결과를 보여줍니다.",
            ["WEIGHTED 규칙은 가중치를 바꾸면 바로 다시 계산합니다.",
             "Gantt 막대를 누르면(PC는 마우스를 올려도) 대기·셋업·공정 시간과 선택 사유(요인별 점수 × 가중치)를 볼 수 있습니다.",
             "빗금은 셋업, 빨간 테두리는 Hot Lot, 회색 막대는 PM, 붉은 빗금은 고장입니다."],
            [("디스패칭", "장비가 비었을 때 대기 중인 Lot 중 무엇을 먼저 처리할지 정하는 것"),
             ("선택 사유", "가중합 규칙이 그 Lot을 고른 근거 (요인 점수 × 가중치)"),
             ("가용률 / 가동률", "SEMI E10 기준. 장비가 쓸 수 있었던 비율 / 실제로 생산한 비율")],
            ["compare", "delay"]),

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

        new("What-if", "What-if 시뮬레이션", "whatif", "flask", "시나리오 실험 설계 최적화 PM 고장 장비 증설 수요",
            "기준 정보는 그대로 두고 장비 수, 셋업, 투입량, 규칙, 설비 정지(PM/고장)를 바꾼 시나리오를 실행해 비교합니다.",
            ["① 시나리오 비교: 한 가지 변경의 효과를 기준과 나란히 봅니다.",
             "② 실험 설계: 요인 × 수준의 모든 조합을 병렬 실행하고 요인별 영향(주효과)을 봅니다.",
             "③ 가중치 최적화: 시뮬레이션으로 WEIGHTED 규칙의 가중치를 자동 탐색합니다."],
            [("종합 지수", "KPI별 가중치로 합친 점수. 기준 = 100, 낮을수록 좋음"),
             ("주효과", "요인의 수준을 바꿨을 때 평균 결과가 얼마나 움직이는지"),
             ("PM / 고장", "계획 정지는 미리 피해서 배정, 고장은 처리 중인 Lot이 멈춤")],
            ["capacity", "delay"]),

        new("기준 정보", "기준 정보", "master", "list", "장비 그룹 Route Step Lot 마스터",
            "장비 그룹, 장비, Route(공정 흐름), Q-time 제약, Lot(투입·납기·우선순위)을 봅니다.",
            ["DB 연결 시 Oracle의 기준 정보를, 없으면 내장 샘플을 사용합니다.",
             "기준 정보를 바꾼 뒤에는 '다시 읽기'를 누르세요."],
            [("Route", "제품이 거치는 공정(Step)의 순서"),
             ("Q-time", "앞 공정이 끝난 뒤 다음 공정을 시작해야 하는 최대 시간")],
            ["health"]),

        new("기준 정보", "데이터 점검", "health", "check", "Health Check 검증 오류 이상치 결손 Capacity",
            "시뮬레이션 전에 기준 정보의 오류와 이상(지킬 수 없는 제약, 누락, 이상치)을 찾아 수정 방법을 제안합니다.",
            ["오류(Error)는 결과를 믿을 수 없게 만드는 문제, 경고(Warning)는 확인이 필요한 의심 항목입니다.",
             "'오류 예시 데이터'로 바꾸면 점검 규칙이 어떤 문제를 잡는지 볼 수 있습니다."],
            [("Health Check", "기준 정보가 계획에 쓸 수 있는 상태인지 자동 점검")],
            ["capacity", "master"]),

        new("기준 정보", "Capacity 점검", "capacity", "gauge", "RCCP 부하율 능력 증설 Shift 부족",
            "수요(Lot × 공정 시간)와 능력(장비 수 × 기간 − 정지)을 비교해 그룹별 부하율과 부족 여부, 대응안을 보여줍니다.",
            ["시뮬레이션 없이 계산하므로 빠르지만, 대기·순서 효과는 반영되지 않습니다.",
             "부하율이 목표 가동률을 넘는 그룹은 What-if에서 장비 증설·셋업 단축 효과를 확인하세요."],
            [("부하율", "필요 시간 ÷ 가용 시간"),
             ("RCCP", "Rough-Cut Capacity Planning, 개략 능력 계획")],
            ["whatif", "health"]),

        new("이력", "실행 이력", "history", "clock", "저장 결과 버전 비교 DB",
            "DB에 저장한 시뮬레이션 실행 결과의 요약을 봅니다.",
            ["작업 계획 화면에서 '결과 DB 저장'을 누르면 여기에 쌓입니다."],
            [],
            ["simulation"]),

        new("고객지원", "문의", "support", "mail", "문의 상담 연락 이메일 고객센터",
            "사용 중 궁금한 점이나 개선 의견을 남길 수 있는 문의 양식입니다.",
            ["필수 항목을 입력하고 개인정보 처리방침·수집 이용에 모두 동의해야 등록됩니다.",
             "연락처는 국가번호를 고른 뒤 하이픈 없이 숫자만 7~15자리로 입력합니다.",
             "등록된 문의는 담당자 메일(cs@apsflow.com)로 전달됩니다."],
            [],
            ["guide"]),

        new("고객지원", "사용자 가이드", "guide", "book", "문서 매뉴얼 사용법 설명서 PDF 처음",
            "APSFlow를 처음 쓰는 분을 위한 사용 설명서입니다. 화면 구성, 메뉴별 기능, APS 업무 흐름에 따른 사용 순서를 안내합니다.",
            ["오른쪽 위 'PDF 내려받기'로 같은 내용을 PDF 문서로 받을 수 있습니다.",
             "처음이라면 '6. 업무 흐름으로 따라 하기'부터 읽어 보세요."],
            [("APS", "Advanced Planning & Scheduling. 제약을 고려해 생산 계획과 작업 일정을 세우는 시스템")],
            ["", "support"]),

        new("고객지원", "오픈소스 사용 내역", "opensource", "scale", "라이선스 License 오픈소스 OSS 고지",
            "APSFlow에 사용된 오픈소스 소프트웨어와 각 라이선스를 안내합니다.",
            ["각 라이선스 이름을 누르면 원문 페이지로 이동합니다."],
            [("MIT / Apache-2.0", "출처와 라이선스 고지를 유지하면 사용·수정·배포가 자유로운 허용형 라이선스")],
            ["guide"]),
    ];

    public static IEnumerable<IGrouping<string, MenuItem>> Modules => Items.GroupBy(i => i.Module);

    /// <summary>현재 주소(상대 경로)에 해당하는 메뉴.</summary>
    public static MenuItem? Find(string relativePath)
    {
        var path = relativePath.Split('?', '#')[0].Trim('/');
        if (path == "dashboard") path = ""; // 대시보드는 기본 화면(/)과 같은 메뉴
        return Items.FirstOrDefault(i => i.Href == path);
    }

    public static MenuItem? ByHref(string href) => Items.FirstOrDefault(i => i.Href == href);

    public static IEnumerable<MenuItem> Search(string query) =>
        string.IsNullOrWhiteSpace(query)
            ? Items
            : Items.Where(i => $"{i.Module} {i.Title} {i.Keywords} {i.Help}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));
}
