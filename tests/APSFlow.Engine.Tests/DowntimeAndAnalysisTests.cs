using APSFlow.Engine.Analysis;
using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;
using APSFlow.Engine.WhatIf;

namespace APSFlow.Engine.Tests;

public class DowntimeAndAnalysisTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    /// <summary>장비 1대, Lot 1개(10분짜리 Step 1개, 0분 투입) + 정지 구간.</summary>
    private static SimulationResult RunOneLot(params Downtime[] downtimes)
    {
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("A", "A"));
        fab.Tools.Add(new Tool("A01", "A"));
        var route = new Route("R", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));
        fab.Downtimes.AddRange(downtimes);
        return new Simulator(fab, new FifoRule()).Run();
    }

    [Fact]
    public void Pm_LotThatCannotFinishBeforePm_WaitsUntilPmEnds()
    {
        // PM 5~15분 : 0분에 시작하면 10분에 끝나 PM과 겹치므로 시작하지 않고 PM 후 15분에 시작
        var result = RunOneLot(new Downtime("A01", Min(5), Min(10)));
        var op = Assert.Single(result.Operations);

        Assert.Equal(Min(15), op.Start);
        Assert.Equal(Min(25), op.End);
        Assert.Equal(Min(10), result.Tools.Single().E10.ScheduledDown); // PM = 계획 정지
    }

    [Fact]
    public void Pm_LotThatFitsBeforePm_StartsImmediately()
    {
        var op = Assert.Single(RunOneLot(new Downtime("A01", Min(30), Min(10))).Operations);
        Assert.Equal(Min(0), op.Start);
    }

    [Fact]
    public void Breakdown_PausesRunningLot()
    {
        // 고장 5~15분 : 0분에 시작한 Lot이 5분 일하고 멈췄다가 15분부터 나머지 5분 → 20분 완료
        var result = RunOneLot(new Downtime("A01", Min(5), Min(10), DowntimeKind.Unscheduled));
        var op = Assert.Single(result.Operations);

        Assert.Equal(Min(20), op.End);
        Assert.Equal(Min(10), op.Interrupted);
        Assert.Equal(Min(10), op.ProcessTime);

        var e10 = result.Tools.Single().E10;
        Assert.Equal(Min(10), e10.UnscheduledDown);
        Assert.Equal(Min(10), e10.Productive);
        Assert.Equal(TimeSpan.Zero, e10.Standby);
    }

    [Fact]
    public void Downtime_ForUnknownToolOrOverlapping_IsInvalid()
    {
        var fab = SampleFab.Create();
        fab.Downtimes.Add(new Downtime("NOPE", Min(0), Min(10)));
        fab.Downtimes.Add(new Downtime("DP01", Min(0), Min(30)));
        fab.Downtimes.Add(new Downtime("DP01", Min(20), Min(30)));

        var errors = fab.Validate();
        Assert.Contains(errors, e => e.Contains("NOPE"));
        Assert.Contains(errors, e => e.Contains("겹칩니다"));
    }

    [Fact]
    public void Scenario_WithPmOnBottleneck_IncreasesTardiness()
    {
        var fab = SampleFab.Create();
        var baseline = ExperimentRunner.Evaluate(fab, new Scenario());
        var withPm = ExperimentRunner.Evaluate(fab, new Scenario { Downtimes = [new Downtime("DP01", Min(300), Min(120))] });

        Assert.True(withPm[KpiId.Tardiness] > baseline[KpiId.Tardiness]);
    }

    [Fact]
    public void DelayAnalysis_CycleTimeAddsUp_AndFindsBottleneck()
    {
        var result = new Simulator(SampleFab.Create(), new WeightedRule()).Run();
        var analysis = DelayAnalysis.From(result);

        Assert.All(analysis.Lots, l => Assert.Equal(l.Lot.CycleTime, l.Process + l.Setup + l.Wait + l.Interrupted));
        Assert.NotEmpty(analysis.LateLots);
        Assert.Equal("DEPO", analysis.LateWaitByGroup[0].Group); // 샘플의 병목
    }

    [Fact]
    public void DelayAnalysis_LotWithoutWait_HasNoMainGroupAndCauseDoesNotThrow()
    {
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("A", "A"));
        fab.Tools.Add(new Tool("A01", "A"));
        fab.Routes.Add(new Route("R", [new Step("S1", "A", Min(60))]));
        fab.Lots.Add(new Lot("L1", fab.Routes[0], Min(0)));

        var lot = DelayAnalysis.From(new Simulator(fab, new WeightedRule()).Run()).Lots.Single();

        Assert.Null(lot.MainWaitGroup);
        Assert.Equal("대기 없음", lot.Cause);
    }

    [Fact]
    public void Capacity_ComputesLoadAndRequiredTools()
    {
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("A", "A"));
        fab.Tools.Add(new Tool("A01", "A"));
        var route = new Route("R", [new Step("S1", "A", Min(60))]);
        fab.Routes.Add(route);
        for (var i = 0; i < 10; i++)
            fab.Lots.Add(new Lot($"L{i}", route, Min(0)));
        fab.Downtimes.Add(new Downtime("A01", Min(0), Min(120)));

        // 부하 600분, 가용 8시간(480분) − PM 120분 = 360분 → 167%, 부족
        var c = Assert.Single(CapacityAnalysis.Analyze(fab, TimeSpan.FromHours(8)));

        Assert.Equal(Min(600), c.ProcessLoad);
        Assert.Equal(Min(360), c.Available);
        Assert.Equal(CapacityStatus.Short, c.Status);
        Assert.Equal(2, c.RequiredTools); // 장비당 (480−120)×0.85 = 306분 → 600/306 = 1.96 → 2대
        Assert.NotEmpty(c.Actions);
    }

    [Fact]
    public void HealthCheck_SampleIsClean_ButBrokenSampleHasErrors()
    {
        var clean = DataHealthCheck.Run(SampleFab.Create());
        Assert.DoesNotContain(clean, i => i.Severity == IssueSeverity.Error);

        var broken = DataHealthCheck.Run(SampleFab.CreateWithDataIssues());
        Assert.Contains(broken, i => i.Severity == IssueSeverity.Error && i.Category == "Q-time");
        Assert.Contains(broken, i => i.Severity == IssueSeverity.Error && i.Category == "납기" && i.Target.Contains("LOT901"));
        Assert.Contains(broken, i => i.Category == "공정 시간");
        Assert.Contains(broken, i => i.Category == "셋업");
        Assert.Contains(broken, i => i.Category == "구조" && i.Target.Contains("CMP") || i.Message.Contains("CMP"));
    }
}
