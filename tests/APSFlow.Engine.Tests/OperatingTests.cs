using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Planning;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;
using APSFlow.Engine.WhatIf;

namespace APSFlow.Engine.Tests;

/// <summary>ERP·MES 연계 운영 데이터와 그 위에서 동작하는 기능 (재공, 긴급 주문, 돌발 대응, 수주 납기).</summary>
public class OperatingTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void WipLot_StartsAtItsStep_AndSkipsEarlierSteps()
    {
        var route = new Route("R", [new Step("S1", "A", Min(10)), new Step("S2", "A", Min(20)), new Step("S3", "A", Min(30))]);
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("A", "A"));
        fab.Tools.Add(new Tool("T1", "A"));
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("W", route, Min(0), startStepIndex: 2));

        var result = new Simulator(fab, new FifoRule()).Run();

        var op = Assert.Single(result.Operations);
        Assert.Equal("S3", op.StepId);
        Assert.Equal(Min(30), result.Lots.Single().CompletionTime);
        Assert.True(result.Lots.Single().IsWip);
    }

    [Fact]
    public void OperatingFab_IsValidDeterministic_AndHasWipOrdersAndEvents()
    {
        var (fab, ent) = OperatingFab.Create(new DateTime(2026, 12, 1, 6, 0, 0));
        var (again, _) = OperatingFab.Create(new DateTime(2026, 12, 1, 6, 0, 0));

        Assert.Empty(fab.Validate());
        Assert.Contains(fab.Lots, l => l.IsWip);
        Assert.Contains(fab.Lots, l => !l.IsWip);
        Assert.All(fab.Lots, l => Assert.NotNull(ent.OrderOfLot(l.Id)));
        Assert.Contains(fab.Downtimes, d => d.Kind == DowntimeKind.Unscheduled);

        var a = new Simulator(fab, new WeightedRule()).Run();
        var b = new Simulator(again, new WeightedRule()).Run();
        Assert.Equal(a.Makespan, b.Makespan);
        Assert.Equal(a.TotalTardiness, b.TotalTardiness);
    }

    [Fact]
    public void Scenario_LotCount_KeepsWipAndChangesOnlyNewReleases()
    {
        var (fab, _) = OperatingFab.Create();
        var wip = fab.Lots.Count(l => l.IsWip);

        var built = new Scenario { LotCount = fab.Lots.Count + 5 }.Build(fab);

        Assert.Equal(wip, built.Lots.Count(l => l.IsWip));
        Assert.Equal(fab.Lots.Count + 5, built.Lots.Count);
        Assert.Equal(built.Lots.Count, built.Lots.Select(l => l.Id).Distinct().Count());
        Assert.Empty(built.Validate());
    }

    [Fact]
    public void Scenario_OverlappingDowntimes_AreMerged()
    {
        var (fab, _) = OperatingFab.Create();
        var pm = fab.Downtimes.First(d => d.Kind == DowntimeKind.Scheduled);

        // PM 전에 반납 → PM은 반납 구간 안이라 사라지고, 모델은 유효
        var built = new Scenario { Downtimes = [DisruptionPlanner.Removal(pm.ToolId, pm.Start - Min(60))] }.Build(fab);

        Assert.Empty(built.Validate());
        Assert.Single(built.Downtimes, d => d.ToolId == pm.ToolId);
    }

    [Fact]
    public void FactorCheck_RejectsOutOfRangeAndFractionalCounts()
    {
        var catalog = WhatIfFactor.Catalog(OperatingFab.Create().Fab);
        var tools = catalog.Single(f => f.Id == "TOOLS:DEPO");
        var setup = catalog.Single(f => f.Id == "SETUP:PHOTO");

        Assert.Null(tools.Check(4));
        Assert.NotNull(tools.Check(2.5));
        Assert.NotNull(tools.Check(0));
        Assert.NotNull(setup.Check(-5));
        Assert.DoesNotContain(catalog, f => f.Id == "SETUP:ETCH"); // 셋업 키가 없는 그룹은 요인에서 제외

        var design = new ExperimentDesign(new Scenario(), [(tools, new LevelSpec.List([2.5]))]);
        Assert.Throws<InvalidOperationException>(() => ExperimentRunner.Run(OperatingFab.Create().Fab, design, Objective.Default));
    }

    [Fact]
    public void Disruption_UrgentOrderAndBreakdown_ProducesRankedResponses()
    {
        var (fab, _) = OperatingFab.Create();
        var route = fab.Routes[0];
        var urgent = new Lot("URG-01", route, Min(60), 10, Min(60) + route.TotalProcessTime * 2);
        var baseline = new Scenario { RuleName = "WEIGHTED" };
        var disrupted = baseline with
        {
            AddedLots = [urgent],
            Downtimes = [new Downtime("CV01", Min(60), Min(240), DowntimeKind.Unscheduled)],
        };

        var analysis = DisruptionPlanner.Analyze(fab, baseline, disrupted, Objective.Default, ["DEPO"]);

        Assert.True(analysis.Disrupted.Score > 100); // 돌발 상황은 평상시보다 나쁨
        Assert.Contains(analysis.Responses, r => r.Name == "DEPO 장비 1대 지원");
        Assert.DoesNotContain(analysis.Responses, r => r.Name == "규칙 WEIGHTED"); // 대응 없음과 같은 안은 제외
        Assert.Equal(analysis.Responses.OrderBy(r => r.Score).Select(r => r.Name), analysis.Responses.Select(r => r.Name));
        Assert.True(analysis.Best.Score <= analysis.Disrupted.Score);
    }

    [Fact]
    public void OrderPlan_UsesLastLotOfEachOrder()
    {
        var (fab, ent) = OperatingFab.Create();
        var result = new Simulator(fab, new WeightedRule()).Run();

        var orders = OrderPlan.From(result, ent);

        Assert.Equal(ent.Orders.Count, orders.Count);
        foreach (var o in orders)
        {
            var lots = ent.Lots.Values.Where(l => l.OrderId == o.Order.Id).Select(l => result.Lots.Single(r => r.LotId == l.LotId)).ToList();
            Assert.Equal(lots.Max(l => l.CompletionTime), o.ExpectedCompletion);
            Assert.Equal(lots.Count, o.Lots);
        }
    }
}
