using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Tests;

public class BatchTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    /// <summary>배치 장비 1대(Furnace). 각 Lot은 레시피 key의 Step 1개(공정 minutes)를 release 시각에 투입.</summary>
    private static SimulationResult Run(ToolGroup furnace, params (string Id, string Recipe, double Minutes, double Release)[] lots)
    {
        var fab = new FabModel();
        fab.ToolGroups.Add(furnace);
        fab.Tools.Add(new Tool("F01", furnace.Id));
        foreach (var (id, recipe, minutes, release) in lots)
        {
            var route = new Route($"R-{id}", [new Step("S1", furnace.Id, Min(minutes), recipe)]);
            fab.Routes.Add(route);
            fab.Lots.Add(new Lot(id, route, Min(release)));
        }
        return new Simulator(fab, new FifoRule()).Run();
    }

    [Fact]
    public void SameRecipe_ProcessedTogether_InOneRun()
    {
        var r = Run(new ToolGroup("F", "Furnace", batchSize: 3),
            ("L1", "OX", 100, 0), ("L2", "OX", 100, 0), ("L3", "OX", 100, 0));

        Assert.Equal(Min(100), r.Makespan); // 3 Lot이 한 번에
        Assert.Single(r.Operations.Select(o => o.BatchId).Distinct());
        Assert.All(r.Operations, o => Assert.Equal(3, o.BatchSize));
        var tool = Assert.Single(r.Tools);
        Assert.Equal(Min(100), tool.BusyTime); // 장비 사용은 한 번만 센다
        Assert.Equal(1.0, tool.Utilization, 6);
    }

    [Fact]
    public void BatchSize_LimitsLotsPerRun()
    {
        var r = Run(new ToolGroup("F", "Furnace", batchSize: 2),
            ("L1", "OX", 60, 0), ("L2", "OX", 60, 0), ("L3", "OX", 60, 0));

        Assert.Equal(2, r.Operations.Select(o => o.BatchId).Distinct().Count());
        Assert.Equal(Min(120), r.Makespan);
    }

    [Fact]
    public void DifferentRecipes_AreNotMixed()
    {
        var r = Run(new ToolGroup("F", "Furnace", batchSize: 4),
            ("L1", "OX", 60, 0), ("L2", "ANNEAL", 60, 0));

        Assert.Equal(2, r.Operations.Select(o => o.BatchId).Distinct().Count());
        Assert.Equal(Min(120), r.Makespan);
    }

    [Fact]
    public void MinBatch_WaitsForMoreLots_UntilAnotherArrives()
    {
        // 최소 2 Lot, 최대 90분 대기 : L1(0분)은 L2가 오는 30분까지 기다렸다가 함께 시작
        var r = Run(new ToolGroup("F", "Furnace", batchSize: 4, minBatchSize: 2, maxBatchWait: Min(90)),
            ("L1", "OX", 60, 0), ("L2", "OX", 60, 30));

        Assert.All(r.Operations, o => Assert.Equal(Min(30), o.Start));
        Assert.Equal(Min(90), r.Makespan);
        Assert.Equal(Min(30), r.Lots.Single(l => l.LotId == "L1").TotalWaitTime);
    }

    [Fact]
    public void MinBatch_StartsAlone_AfterMaxWait()
    {
        // 다음 Lot이 300분에야 오므로 L1은 최대 대기 90분 뒤 혼자 시작
        var r = Run(new ToolGroup("F", "Furnace", batchSize: 4, minBatchSize: 2, maxBatchWait: Min(90)),
            ("L1", "OX", 60, 0), ("L2", "OX", 60, 300));

        var first = r.Operations.Single(o => o.LotId == "L1");
        Assert.Equal(Min(90), first.Start);
        Assert.Equal(1, first.BatchSize);
    }

    [Fact]
    public void BatchRunTime_IsLongestStepInBatch()
    {
        var r = Run(new ToolGroup("F", "Furnace", batchSize: 2), ("L1", "OX", 60, 0), ("L2", "OX", 80, 0));

        Assert.All(r.Operations, o => Assert.Equal(Min(80), o.End));
    }

    [Fact]
    public void ToolGroup_RejectsInvalidBatchSettings()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ToolGroup("F", "F", batchSize: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ToolGroup("F", "F", batchSize: 2, minBatchSize: 3));
    }

    [Fact]
    public void Scenario_KeepsBatchSettings_AndCanChangeBatchSize()
    {
        var (fab, _) = OperatingFab.Create(new DateTime(2026, 12, 1, 6, 0, 0));
        var setupOnly = new WhatIf.Scenario { SetupMinutes = new Dictionary<string, double> { ["DIFF"] = 10 } }.Build(fab);
        var bigger = new WhatIf.Scenario { BatchSizes = new Dictionary<string, int> { ["DIFF"] = 6 } }.Build(fab);

        Assert.Equal(4, setupOnly.ToolGroups.Single(g => g.Id == "DIFF").BatchSize);
        Assert.Equal(6, bigger.ToolGroups.Single(g => g.Id == "DIFF").BatchSize);
        Assert.Contains(WhatIf.WhatIfFactor.Catalog(fab), f => f.Id == "BATCH:DIFF");
    }

    [Fact]
    public void Capacity_CountsBatchRuns_NotLots()
    {
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("F", "Furnace", batchSize: 4));
        fab.Tools.Add(new Tool("F01", "F"));
        var route = new Route("R", [new Step("S1", "F", Min(100), "OX")]);
        fab.Routes.Add(route);
        for (var i = 0; i < 6; i++)
            fab.Lots.Add(new Lot($"L{i}", route, TimeSpan.Zero));

        var c = Assert.Single(Analysis.CapacityAnalysis.Analyze(fab, TimeSpan.FromHours(24)));

        Assert.Equal(Min(200), c.ProcessLoad); // 6 Lot → 배치 2번 × 100분
    }

    [Fact]
    public void OperatingFab_DiffusionRunsInBatches()
    {
        var (fab, _) = OperatingFab.Create(new DateTime(2026, 12, 1, 6, 0, 0));
        var r = new Simulator(fab, DispatchRules.Create("WEIGHTED")).Run();

        var diff = r.Operations.Where(o => o.ToolGroupId == "DIFF").ToList();
        Assert.NotEmpty(diff);
        Assert.Contains(diff, o => o.BatchSize > 1);
        Assert.All(diff.GroupBy(o => o.BatchId), b => Assert.Single(b.Select(o => (o.ToolId, o.Start, o.End)).Distinct()));
        Assert.Equal(fab.Lots.Count, r.Lots.Count);
    }
}

public class FrozenPlanTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 6, 0, 0);

    private static SimulationResult Run(FabModel fab, string rule, FrozenPlan? frozen = null) =>
        new Simulator(fab, DispatchRules.Create(rule), frozen).Run();

    [Fact]
    public void SameData_WithFence_ReproducesPreviousPlan()
    {
        var (fab, _) = OperatingFab.Create(Start);
        var plan = Run(fab, "WEIGHTED");

        var again = Run(fab, "WEIGHTED", FrozenPlan.From(plan, TimeSpan.FromHours(8)));
        var change = PlanComparison.Compare(plan, again, TimeSpan.FromHours(8));

        Assert.Equal(0, change.Changed);
        Assert.Equal(plan.Makespan, again.Makespan);
    }

    [Fact]
    public void Fence_KeepsToolsAndOrder_EvenWithDifferentRule()
    {
        var (fab, _) = OperatingFab.Create(Start);
        var fence = TimeSpan.FromHours(6);
        var plan = Run(fab, "WEIGHTED");

        var replanned = Run(fab, "FIFO", FrozenPlan.From(plan, fence));
        var change = PlanComparison.Compare(plan, replanned, fence);

        Assert.True(change.InFenceCompared > 0);
        var byKey = replanned.Operations.ToDictionary(o => (o.LotId, o.StepId));
        foreach (var p in plan.Operations.Where(o => o.Start < fence))
        {
            Assert.Equal(p.ToolId, byKey[(p.LotId, p.StepId)].ToolId);
            Assert.True(byKey[(p.LotId, p.StepId)].Frozen);
        }
        // 장비별 고정 작업의 순서도 같다
        foreach (var tool in plan.Operations.Where(o => o.Start < fence).GroupBy(o => o.ToolId))
            Assert.Equal(
                tool.OrderBy(o => o.Start).Select(o => o.LotId).Distinct(),
                replanned.Operations.Where(o => o.ToolId == tool.Key && o.Frozen).OrderBy(o => o.Start).Select(o => o.LotId).Distinct());
        Assert.Equal(fab.Lots.Count, replanned.Lots.Count);
    }

    [Fact]
    public void Breakdown_DelaysFrozenWork_ButKeepsAssignment()
    {
        var (fab, _) = OperatingFab.Create(Start);
        var fence = TimeSpan.FromHours(4);
        var plan = Run(fab, "WEIGHTED");

        // 첫 작업을 맡았던 장비가 계획 시작부터 2시간 고장
        var first = plan.Operations.Where(o => o.Start < fence).OrderBy(o => o.Start).First(o => fab.Downtimes.All(d => d.ToolId != o.ToolId));
        fab.Downtimes.Add(new Downtime(first.ToolId, TimeSpan.Zero, TimeSpan.FromHours(2), DowntimeKind.Unscheduled));

        var frozen = Run(fab, "WEIGHTED", FrozenPlan.From(plan, fence));
        var free = Run(fab, "WEIGHTED");

        var op = frozen.Operations.Single(o => o.LotId == first.LotId && o.StepId == first.StepId);
        Assert.Equal(first.ToolId, op.ToolId);
        Assert.True(op.Start >= TimeSpan.FromHours(2));
        Assert.Equal(0, PlanComparison.Compare(plan, frozen, fence).InFenceCompared - plan.Operations.Count(o => o.Start < fence));
        Assert.True(PlanComparison.Compare(plan, frozen, fence).InFenceChanged
                    <= PlanComparison.Compare(plan, free, fence).InFenceChanged);
    }

    [Fact]
    public void FrozenOperations_ForUnknownLotsOrTools_AreIgnored()
    {
        var (fab, _) = OperatingFab.Create(Start);
        var frozen = new FrozenPlan(TimeSpan.FromHours(4),
        [
            new FrozenOperation("NO-SUCH-LOT", "S010", "CL01", TimeSpan.Zero),
            new FrozenOperation(fab.Lots[0].Id, fab.Lots[0].CurrentStep!.Id, "NO-SUCH-TOOL", TimeSpan.Zero),
        ]);

        var r = Run(fab, "FIFO", frozen);

        Assert.Equal(fab.Lots.Count, r.Lots.Count);
        Assert.DoesNotContain(r.Operations, o => o.Frozen);
    }

    [Fact]
    public void PlanComparison_CountsToolChangesAndShifts()
    {
        var (fab, _) = OperatingFab.Create(Start);
        var a = Run(fab, "WEIGHTED");
        var b = Run(fab, "FIFO");

        var change = PlanComparison.Compare(a, b, TimeSpan.FromHours(4));

        Assert.Equal(a.Operations.Count, change.Compared);
        Assert.True(change.Changed > 0);
        Assert.InRange(change.ChangeRate, 0, 1);
    }
}
