using APSFlow.Engine.Model;

namespace APSFlow.Engine.Samples;

/// <summary>
/// 데모용 샘플 공장: 장비 그룹 3개, 제품 2종(재진입 Route), Lot 10개 (그중 Hot Lot 2개).
/// PHOTO는 제품/레이어마다 레티클이 달라서, 다른 레티클의 Lot을 처리하려면 셋업 20분이 든다.
/// 식각(S30) 후 증착(S40)까지 Q-time 제약이 있다.
/// </summary>
public static class SampleFab
{
    public const int HotPriority = 10;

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
            new Step("S10", "DEPO", Min(40)),
            new Step("S20", "PHOTO", Min(30), "RET-A1"),
            new Step("S30", "ETCH", Min(50)),
            new Step("S40", "DEPO", Min(40)),
            new Step("S50", "PHOTO", Min(30), "RET-A2"),
            new Step("S60", "ETCH", Min(50)),
        ],
        [
            new QTimeConstraint("S30", "S40", Min(60)), // 식각 후 60분 안에 증착
        ]);
        var memory = new Route("MEM-B",
        [
            new Step("S10", "DEPO", Min(15)),
            new Step("S20", "PHOTO", Min(20), "RET-B1"),
            new Step("S30", "ETCH", Min(25)),
            new Step("S40", "DEPO", Min(15)),
            new Step("S50", "PHOTO", Min(20), "RET-B2"),
        ],
        [
            new QTimeConstraint("S30", "S40", Min(45)),
        ]);
        fab.Routes.AddRange([logic, memory]);

        for (var i = 1; i <= 10; i++)
        {
            var route = i % 2 == 1 ? logic : memory;
            var priority = i is 6 or 9 ? HotPriority : 0;
            fab.Lots.Add(new Lot($"LOT{i:000}", route, Min((i - 1) * 15), priority));
        }

        return fab;
    }

    private static TimeSpan Min(double minutes) => TimeSpan.FromMinutes(minutes);
}
