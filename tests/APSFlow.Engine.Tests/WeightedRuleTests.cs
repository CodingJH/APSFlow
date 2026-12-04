using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Planning;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Tests;

public class WeightedRuleTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);
    private static readonly Tool Tool = new("A01", "A");

    private static QueuedLot Q(string id, double arrival, int priority = 0, double process = 10, string? setupKey = null,
        double? due = null, double? qDeadline = null) =>
        new(new Lot(id, new Route("R-" + id, [new Step("S1", "A", Min(process), setupKey)]), Min(0), priority,
            due is null ? null : Min(due.Value)), Min(arrival), qDeadline is null ? null : Min(qDeadline.Value));

    private static DispatchContext Ctx(double now = 100, string? setup = null) => new(Min(now), Tool, setup);

    private static WeightedRule Only(string factorId) => new(new Dictionary<string, double> { [factorId] = 1 });

    [Fact]
    public void OnlyWait_BehavesLikeFifo()
    {
        var picked = Only("WAIT").Select([Q("L1", 30), Q("L2", 10), Q("L3", 20)], Ctx());
        Assert.Equal("L2", picked.Lot.Id);
    }

    [Fact]
    public void OnlyPriority_PicksHotLot()
    {
        var picked = Only("PRIORITY").Select([Q("L1", 10), Q("HOT", 20, priority: 10)], Ctx());
        Assert.Equal("HOT", picked.Lot.Id);
    }

    [Fact]
    public void OnlySetup_PrefersCurrentSetup()
    {
        var picked = Only("SETUP").Select([Q("L1", 10, setupKey: "X"), Q("L2", 20, setupKey: "Y")], Ctx(setup: "Y"));
        Assert.Equal("L2", picked.Lot.Id);
    }

    [Fact]
    public void OnlyDue_PicksSmallestSlack()
    {
        // now 100, 처리 10분 → slack : L1 = 400-100-10 = 290, L2 = 150-100-10 = 40
        var picked = Only("DUE").Select([Q("L1", 10, due: 400), Q("L2", 20, due: 150)], Ctx());
        Assert.Equal("L2", picked.Lot.Id);
    }

    [Fact]
    public void TieBreak_EarliestArrival()
    {
        var picked = Only("SETUP").Select([Q("L1", 20), Q("L2", 10)], Ctx());
        Assert.Equal("L2", picked.Lot.Id);
    }

    [Fact]
    public void Weights_TradeOff_PriorityVersusQTime()
    {
        // Hot Lot vs Q-time 마감이 지난 Lot : 가중치에 따라 선택이 바뀐다
        IReadOnlyList<QueuedLot> queue = [Q("HOT", 10, priority: 10), Q("QT", 20, qDeadline: 90)];

        var priorityFirst = new WeightedRule(new Dictionary<string, double> { ["PRIORITY"] = 3, ["QTIME"] = 1 });
        var qTimeFirst = new WeightedRule(new Dictionary<string, double> { ["PRIORITY"] = 1, ["QTIME"] = 3 });

        Assert.Equal("HOT", priorityFirst.Select(queue, Ctx()).Lot.Id);
        Assert.Equal("QT", qTimeFirst.Select(queue, Ctx()).Lot.Id);
    }

    [Fact]
    public void Reason_ExplainsChoice()
    {
        var rule = new WeightedRule(new Dictionary<string, double> { ["PRIORITY"] = 3, ["WAIT"] = 1 });
        var (picked, reason) = rule.SelectWithReason([Q("L1", 10), Q("HOT", 50, priority: 10)], Ctx());

        Assert.Equal("HOT", picked.Lot.Id);
        Assert.Equal(2, reason.CandidateCount);
        Assert.Equal(1.0, reason.Factors.Single(f => f.FactorId == "PRIORITY").Score, 6);
        Assert.Equal(3 + 50.0 / 90.0, reason.TotalScore, 6); // 대기 : HOT 50분 / 최대 90분
        Assert.Contains("PRIORITY 1.00×3", reason.ToString());
    }

    [Fact]
    public void NegativeOrUnknownWeight_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WeightedRule(new Dictionary<string, double> { ["WAIT"] = -1 }));
        Assert.Throws<ArgumentException>(() => new WeightedRule(new Dictionary<string, double> { ["NOPE"] = 1 }));
    }

    [Fact]
    public void Simulator_RecordsReason_OnlyForExplainingRule()
    {
        var weighted = new Simulator(SampleFab.Create(), new WeightedRule()).Run();
        var fifo = new Simulator(SampleFab.Create(), new FifoRule()).Run();

        Assert.All(weighted.Operations, o => Assert.NotNull(o.Reason));
        Assert.All(fifo.Operations, o => Assert.Null(o.Reason));
    }

    [Fact]
    public void DueKpis_CountLateLots()
    {
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("A", "A"));
        fab.Tools.Add(new Tool("A01", "A"));
        var route = new Route("R", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0), dueTime: Min(15)));  // 10분에 완료 → 준수
        fab.Lots.Add(new Lot("L2", route, Min(0), dueTime: Min(15)));  // 20분에 완료 → 5분 지연
        fab.Lots.Add(new Lot("L3", route, Min(0)));                    // 납기 없음

        var result = new Simulator(fab, new FifoRule()).Run();

        Assert.Equal(0.5, result.OnTimeRate, 6);
        Assert.Equal(1, result.LateLotCount);
        Assert.Equal(Min(5), result.TotalTardiness);
    }

    [Fact]
    public void ProductionPlan_BucketsAddUp()
    {
        var result = new Simulator(SampleFab.Create(), new WeightedRule()).Run();
        var plan = ProductionPlan.From(result, TimeSpan.FromHours(4));

        Assert.Equal(result.Lots.Count, plan.Buckets.Sum(b => b.In));
        Assert.Equal(result.Lots.Count, plan.Buckets.Sum(b => b.Out));
        Assert.Equal(result.Operations.Count, plan.Buckets.Sum(b => b.Moves));
        Assert.Equal(0, plan.Buckets[^1].WipAtEnd);
        Assert.Equal(result.Lots.Count, plan.Commits.Count);
    }
}
