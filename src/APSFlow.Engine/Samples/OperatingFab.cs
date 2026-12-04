using APSFlow.Engine.Enterprise;
using APSFlow.Engine.Model;

namespace APSFlow.Engine.Samples;

/// <summary>
/// 운영 데이터 : ERP·MES와 연계된 상태의 Fab을 재현한다 (항상 같은 결과가 나오도록 고정 Seed).
///  - 기준 정보 : 장비 그룹 8개(장비 19대), 제품 4종(재진입 Route 9~13 Step), Q-time, 셋업(레티클·이온 종류),
///    배치 장비(DIFF Furnace : 같은 레시피 최대 4 Lot, 최소 2 Lot, 최대 120분 대기)
///  - ERP : 고객 수주 16건 (긴급 2건) → 주문별 Lot과 납기
///  - MES : 계획 시작 시점에 이미 공정 중인 재공 Lot(대기 중인 Step), 설비 이벤트(고장 1건, PM 3건)
///  - 연계 이력 : 최근 24시간의 ERP·MES 인터페이스 실행 기록
/// 테스트용 소형 데이터는 <see cref="SampleFab"/>를 쓴다.
/// </summary>
public static class OperatingFab
{
    public const int UrgentPriority = 10;

    /// <summary>수주 납기 배수에 곱하는 값 (작을수록 납기가 촉박).</summary>
    private const double DueTightness = 0.56;

    public static (FabModel Fab, EnterpriseData Enterprise) Create(DateTime? planStart = null)
    {
        var start = planStart ?? DateTime.Today.AddHours(6); // 주간 Shift 시작
        var fab = new FabModel();

        fab.ToolGroups.AddRange(
        [
            new ToolGroup("CLEAN", "Wet Clean (세정)"),
            new ToolGroup("DIFF", "Diffusion / Oxidation (확산·산화)", batchSize: 4, minBatchSize: 2, maxBatchWait: Min(120)), // Furnace 배치
            new ToolGroup("DEPO", "CVD Deposition (증착)"),
            new ToolGroup("PHOTO", "Photolithography (노광)", Min(20)), // 레티클 교체
            new ToolGroup("ETCH", "Dry Etch (식각)"),
            new ToolGroup("IMP", "Ion Implant (이온 주입)", Min(15)),   // 이온 종류·에너지 변경
            new ToolGroup("CMP", "CMP (평탄화)"),
            new ToolGroup("METRO", "Metrology (계측)"),
        ]);
        (string Group, string Prefix, int Count)[] tools =
        [
            ("CLEAN", "CL", 2), ("DIFF", "DF", 2), ("DEPO", "CV", 3), ("PHOTO", "PH", 3),
            ("ETCH", "ET", 3), ("IMP", "IM", 2), ("CMP", "CM", 2), ("METRO", "MT", 2),
        ];
        foreach (var (group, prefix, count) in tools)
            for (var i = 1; i <= count; i++)
                fab.Tools.Add(new Tool($"{prefix}{i:00}", group));

        var routes = new Dictionary<string, Route>
        {
            ["LG28"] = new("LG28",
            [
                S("S010", "CLEAN", 30), S("S020", "DIFF", 180, "FN-GATEOX"), S("S030", "PHOTO", 45, "RET-LG-01"), S("S040", "ETCH", 55),
                S("S050", "CLEAN", 30), S("S060", "IMP", 40, "IMP-BORON"), S("S070", "DEPO", 70), S("S080", "CMP", 45),
                S("S090", "PHOTO", 45, "RET-LG-02"), S("S100", "ETCH", 55), S("S110", "DEPO", 70), S("S120", "CMP", 45),
                S("S130", "METRO", 20),
            ],
            [new QTimeConstraint("S010", "S020", Min(120)), new QTimeConstraint("S100", "S110", Min(120))]),

            ["DR1X"] = new("DR1X",
            [
                S("S010", "CLEAN", 30), S("S020", "DEPO", 85), S("S030", "PHOTO", 40, "RET-DR-01"), S("S040", "ETCH", 60),
                S("S050", "IMP", 45, "IMP-PHOS"), S("S060", "DIFF", 150, "FN-ANNEAL"), S("S070", "PHOTO", 40, "RET-DR-02"), S("S080", "ETCH", 60),
                S("S090", "CLEAN", 30), S("S100", "DEPO", 85), S("S110", "CMP", 50), S("S120", "METRO", 20),
            ],
            [new QTimeConstraint("S050", "S060", Min(180)), new QTimeConstraint("S090", "S100", Min(120))]),

            ["NA3D"] = new("NA3D",
            [
                S("S010", "CLEAN", 30), S("S020", "DEPO", 110), S("S030", "DEPO", 110), S("S040", "PHOTO", 50, "RET-NA-01"),
                S("S050", "ETCH", 90), S("S060", "CLEAN", 35), S("S070", "DEPO", 90), S("S080", "CMP", 55),
                S("S090", "PHOTO", 50, "RET-NA-02"), S("S100", "ETCH", 70), S("S110", "METRO", 25),
            ],
            [new QTimeConstraint("S060", "S070", Min(90))]),

            ["PM90"] = new("PM90",
            [
                S("S010", "CLEAN", 30), S("S020", "DIFF", 180, "FN-GATEOX"), S("S030", "PHOTO", 35, "RET-PM-01"), S("S040", "IMP", 50, "IMP-ARSENIC"),
                S("S050", "DIFF", 150, "FN-ANNEAL"), S("S060", "PHOTO", 35, "RET-PM-02"), S("S070", "ETCH", 50), S("S080", "DEPO", 60),
                S("S090", "METRO", 20),
            ],
            [new QTimeConstraint("S010", "S020", Min(120))]),
        };
        fab.Routes.AddRange(routes.Values);

        var ent = new EnterpriseData { PlanStart = start };
        ent.Products.AddRange(
        [
            new Product("P-LG28", "28nm Logic AP", "Logic", "LG28"),
            new Product("P-DR1X", "DRAM 1x nm 16Gb", "Memory", "DR1X"),
            new Product("P-NA3D", "3D NAND 176L 1Tb", "Memory", "NA3D"),
            new Product("P-PM90", "PMIC 90nm", "Analog", "PM90"),
        ]);

        // ERP 수주 : (고객, 제품, Lot 수, 그중 MES 재공 수, 납기 배수, 긴급 여부)
        (string Customer, string Product, int Lots, int Wip, double DueFactor, bool Urgent)[] orders =
        [
            ("알파모바일", "LG28", 5, 4, 2.6, false), ("베타오토", "PM90", 4, 3, 2.8, false),
            ("감마클라우드", "DR1X", 5, 4, 2.7, false), ("델타스토리지", "NA3D", 4, 3, 2.9, false),
            ("알파모바일", "DR1X", 3, 2, 3.0, false), ("엡실론IoT", "PM90", 3, 2, 2.5, false),
            ("감마클라우드", "NA3D", 4, 3, 3.1, false), ("베타오토", "LG28", 4, 3, 2.7, false),
            ("제타가전", "PM90", 4, 2, 3.0, false), ("알파모바일", "LG28", 4, 2, 3.2, false),
            ("델타스토리지", "DR1X", 4, 2, 3.0, false), ("에타메디컬", "LG28", 3, 1, 3.3, false),
            ("감마클라우드", "NA3D", 4, 2, 3.4, false), ("엡실론IoT", "DR1X", 3, 1, 3.2, false),
            ("베타오토", "PM90", 2, 0, 2.7, true),   // 긴급 : 차량용 PMIC 공급 부족
            ("알파모바일", "LG28", 2, 1, 2.6, true), // 긴급 : 신모델 양산 일정 앞당김
        ];

        var random = new Random(20261201);
        var releaseCursor = TimeSpan.Zero;
        var lotSerial = 1000;
        for (var k = 0; k < orders.Length; k++)
        {
            var o = orders[k];
            var route = routes[o.Product];
            var orderId = $"SO-{start:yyMM}-{k + 1:000}";
            var lots = new List<(string Id, TimeSpan Release, int StartStep)>();

            for (var i = 0; i < o.Lots; i++)
            {
                var id = $"{o.Product}-{++lotSerial}";
                if (i < o.Wip)
                {
                    // MES 재공 : 앞선 수주일수록 공정이 많이 진행됨
                    var progress = Math.Clamp(0.75 - k * 0.04 + random.NextDouble() * 0.2, 0.1, 0.9);
                    lots.Add((id, TimeSpan.Zero, Math.Max(1, (int)Math.Round(progress * (route.Steps.Count - 1)))));
                }
                else
                {
                    // ERP 투입 예정 : 48시간 동안 나눠 투입 (긴급 주문은 바로 투입)
                    releaseCursor += Min(o.Urgent ? 0 : 40 + random.Next(0, 4) * 10);
                    lots.Add((id, o.Urgent ? Min(30 + i * 20) : releaseCursor, 0));
                }
            }

            // 납기 = 가장 늦게 끝날 Lot 기준 (투입 + 남은 순수 공정 × 배수), 정시로 올림
            var due = lots.Max(l => l.Release + Remaining(route, l.StartStep) * o.DueFactor * DueTightness);
            due = TimeSpan.FromHours(Math.Ceiling(due.TotalHours));
            var priority = o.Urgent ? UrgentPriority : 0;
            foreach (var l in lots)
            {
                fab.Lots.Add(new Lot(l.Id, route, l.Release, priority, due, l.StartStep));
                ent.Lots[l.Id] = new LotLink(l.Id, orderId, 25, l.StartStep > 0 ? LotSource.MesWip : LotSource.ErpPlanned);
            }
            ent.Orders.Add(new SalesOrder(orderId, o.Customer, $"P-{o.Product}", o.Lots, o.Lots * 25, due,
                o.Urgent ? OrderType.Urgent : OrderType.Normal,
                start.AddHours(o.Urgent ? -3 - k % 3 : -24 * (orders.Length - k) / 3.0 - 6)));
        }

        // MES 설비 이벤트 : 현재 고장 수리 중 1건 + 예정된 PM 3건
        fab.Downtimes.AddRange(
        [
            new Downtime("ET03", Min(0), Min(100), DowntimeKind.Unscheduled, "RF 전원 이상 (수리 중)"),
            new Downtime("PH02", Min(720), Min(180), DowntimeKind.Scheduled, "정기 PM"),
            new Downtime("CV02", Min(1680), Min(240), DowntimeKind.Scheduled, "챔버 세정 PM"),
            new Downtime("IM01", Min(2400), Min(120), DowntimeKind.Scheduled, "빔 라인 점검"),
        ]);

        // DB에서 읽을 때와 같은 순서 (투입 시각 → Lot ID) : 같은 시각에 도착한 Lot의 대기열 순서가 같아야 결과가 같다
        var ordered = fab.Lots.OrderBy(l => l.ReleaseTime).ThenBy(l => l.Id, StringComparer.Ordinal).ToList();
        fab.Lots.Clear();
        fab.Lots.AddRange(ordered);

        AddInterfaceHistory(ent, fab);
        return (fab, ent);
    }

    /// <summary>최근 24시간의 연계 기록 (ERP 수주 수신, MES 재공·설비 수신, APS 계획 배포).</summary>
    private static void AddInterfaceHistory(EnterpriseData ent, FabModel fab)
    {
        var t0 = ent.PlanStart;
        var wip = fab.Lots.Count(l => l.IsWip);
        for (var h = 24; h >= 1; h--)
        {
            var at = t0.AddHours(-h);
            if (h % 6 == 0)
                ent.Interfaces.Add(new InterfaceRecord(at.AddMinutes(-20), "ERP", "IN", "수주·품목 수신", 1 + h % 4, "OK"));
            ent.Interfaces.Add(new InterfaceRecord(at.AddMinutes(-5), "MES", "IN", "재공(WIP) 위치 수신", wip + h % 5, "OK"));
            if (h % 2 == 0)
                ent.Interfaces.Add(new InterfaceRecord(at.AddMinutes(-3), "MES", "IN", "설비 상태 수신", 19,
                    h == 10 ? "WARN" : "OK", h == 10 ? "MT02 상태 응답 지연 (재시도 후 수신)" : null));
            if (h % 8 == 0)
                ent.Interfaces.Add(new InterfaceRecord(at, "MES", "OUT", "작업 지시(Dispatch List) 배포", 40 + h, "OK"));
        }

        // 계획 시작 직전 최신 동기화
        ent.Interfaces.Add(new InterfaceRecord(t0.AddMinutes(-15), "ERP", "IN", "수주·품목 수신", ent.Orders.Count, "OK",
            $"긴급 수주 {ent.Orders.Count(o => o.Type == OrderType.Urgent)}건 포함"));
        ent.Interfaces.Add(new InterfaceRecord(t0.AddMinutes(-5), "MES", "IN", "재공(WIP) 위치 수신", wip, "OK"));
        ent.Interfaces.Add(new InterfaceRecord(t0.AddMinutes(-3), "MES", "IN", "설비 상태 수신", fab.Tools.Count, "OK",
            $"고장 {fab.Downtimes.Count(d => d.Kind == DowntimeKind.Unscheduled)}건, PM 예정 {fab.Downtimes.Count(d => d.Kind == DowntimeKind.Scheduled)}건"));
        ent.Interfaces.Sort((a, b) => a.At.CompareTo(b.At));
    }

    private static TimeSpan Remaining(Route route, int startStep) =>
        route.Steps.Skip(startStep).Aggregate(TimeSpan.Zero, (sum, s) => sum + s.ProcessTime);

    private static Step S(string id, string group, double minutes, string? setupKey = null) => new(id, group, Min(minutes), setupKey);

    private static TimeSpan Min(double minutes) => TimeSpan.FromMinutes(minutes);
}
