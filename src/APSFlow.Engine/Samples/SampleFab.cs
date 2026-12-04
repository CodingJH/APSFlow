using APSFlow.Engine.Model;

namespace APSFlow.Engine.Samples;

/// <summary>
/// 데모용 샘플 공장 : 장비 그룹 3개, 제품 2종(재진입 Route), Lot 16개 (그중 Hot Lot 4개 = 제품별 2개).
/// 제품마다 짧은 공정이 엇갈린다 : LOGIC은 증착이 짧고, MEM은 사진/식각이 짧고 증착(두꺼운 막)이 길다.
/// PHOTO는 제품/레이어마다 레티클이 달라서, 다른 레티클의 Lot을 처리하려면 셋업 20분이 든다.
/// 식각(S30) 후 증착(S40)까지 Q-time 제약이 있다.
/// 납기 = 투입 + 순수 공정 시간 × 4 (Hot Lot은 × 2).
/// </summary>
public static class SampleFab
{
    public const int HotPriority = 10;

    /// <summary>납기 = 투입 + 순수 공정 시간 × 이 배수 (X-factor 목표). Hot Lot은 더 촉박하다.</summary>
    public const double NormalDueFactor = 4.0;
    public const double HotDueFactor = 2.0;

    public static FabModel Create()
    {
        var fab = new FabModel();
        fab.ToolGroups.AddRange(
        [
            new ToolGroup("PHOTO", "Photolithography", setupTime: Min(20)), // 레티클 교체
            new ToolGroup("ETCH", "Etch"),
            new ToolGroup("DEPO", "Deposition"),
        ]);
        fab.Tools.AddRange(
        [
            new Tool("PH01", "PHOTO"),
            new Tool("ET01", "ETCH"), new Tool("ET02", "ETCH"),
            new Tool("DP01", "DEPO"),
        ]);

        var logic = new Route("LOGIC-A",
        [
            new Step("S10", "DEPO", Min(30)),
            new Step("S20", "PHOTO", Min(30), "RET-A1"),
            new Step("S30", "ETCH", Min(50)),
            new Step("S40", "DEPO", Min(30)),
            new Step("S50", "PHOTO", Min(30), "RET-A2"),
            new Step("S60", "ETCH", Min(50)),
        ],
        [
            new QTimeConstraint("S30", "S40", Min(60)), // 식각 후 60분 안에 증착
        ]);
        var memory = new Route("MEM-B",
        [
            new Step("S10", "DEPO", Min(50)),
            new Step("S20", "PHOTO", Min(20), "RET-B1"),
            new Step("S30", "ETCH", Min(25)),
            new Step("S40", "DEPO", Min(50)),
            new Step("S50", "PHOTO", Min(20), "RET-B2"),
        ],
        [
            new QTimeConstraint("S30", "S40", Min(45)),
        ]);
        fab.Routes.AddRange([logic, memory]);

        for (var i = 1; i <= 16; i++)
        {
            var route = i % 2 == 1 ? logic : memory;
            var priority = i is 3 or 6 or 11 or 14 ? HotPriority : 0; // LOGIC 2개(3, 11), MEM 2개(6, 14)
            var release = Min((i - 1) * 15);
            var rawProcess = route.Steps.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.ProcessTime);
            var due = release + rawProcess * (priority == HotPriority ? HotDueFactor : NormalDueFactor);
            fab.Lots.Add(new Lot($"LOT{i:000}", route, release, priority, due));
        }

        return fab;
    }

    /// <summary>
    /// 기준 정보 점검(Health Check) 데모용 : 샘플 공장에 흔한 입력 실수를 몇 가지 넣은 모델.
    /// (지킬 수 없는 Q-time, 순수 공정 시간보다 짧은 납기, 자릿수 실수로 보이는 공정 시간, 셋업 시간 누락)
    /// </summary>
    public static FabModel CreateWithDataIssues()
    {
        var fab = Create();
        fab.ToolGroups.Add(new ToolGroup("CMP", "Chemical Mechanical Polishing")); // 장비가 없는 그룹

        var route = new Route("LOGIC-B",
        [
            new Step("S10", "DEPO", Min(30)),
            new Step("S20", "PHOTO", Min(30), "RET-C1"),
            new Step("S30", "ETCH", Min(500)),            // 50분을 500분으로 잘못 입력
            new Step("S40", "DEPO", Min(30)),
            new Step("S50", "ETCH", Min(50), "ETCH-RCP"), // ETCH는 셋업 시간이 0인데 셋업 키 지정
        ],
        [
            new QTimeConstraint("S20", "S50", Min(60)), // 사이 공정만 530분 → 지킬 수 없음
        ]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("LOT901", route, Min(0), 0, Min(300)));   // 순수 공정 640분인데 납기 300분
        fab.Lots.Add(new Lot("LOT902", route, Min(30), 0, Min(1000))); // 여유 1.5배 미만
        return fab;
    }

    private static TimeSpan Min(double minutes) => TimeSpan.FromMinutes(minutes);
}
