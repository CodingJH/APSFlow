using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Tests;

public class E10Tests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    /// <summary>
    /// A01(셋업 15분)에서 L1(10분) 처리 후 B01(셋업 없음)에서 20분 처리. Makespan = 25 + 20 = 45분.
    /// A01 : 셋업 15 + 공정 10 + 대기 20 / B01 : 대기 25 + 공정 20.
    /// </summary>
    private static SimulationResult Run()
    {
        var fab = new FabModel();
        fab.ToolGroups.AddRange([new ToolGroup("A", "A", setupTime: Min(15)), new ToolGroup("B", "B")]);
        fab.Tools.AddRange([new Tool("A01", "A"), new Tool("B01", "B")]);
        var route = new Route("R", [new Step("S1", "A", Min(10), "K"), new Step("S2", "B", Min(20))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));
        return new Simulator(fab, new FifoRule()).Run();
    }

    [Fact]
    public void Tool_TimeIsSplitIntoProductiveSetupAndStandby()
    {
        var a = Run().Tools.Single(t => t.ToolId == "A01").E10;

        Assert.Equal(Min(10), a.Productive);
        Assert.Equal(Min(15), a.ScheduledDown);   // 셋업 = 계획 정지
        Assert.Equal(Min(20), a.Standby);         // B에서 처리하는 동안 A는 대기
        Assert.Equal(TimeSpan.Zero, a.UnscheduledDown);
        Assert.Equal(Min(45), a.Total);
    }

    [Fact]
    public void Metrics_FollowE10Definitions()
    {
        var a = Run().Tools.Single(t => t.ToolId == "A01").E10;

        Assert.Equal(30.0 / 45.0, a.UptimeRatio, 6);           // (생산 10 + 대기 20) / 45
        Assert.Equal(10.0 / 45.0, a.OperationalUtilization, 6); // 생산 10 / 45
        Assert.Equal(10.0 / 30.0, a.UtilizationOfUptime, 6);    // 생산 10 / Uptime 30
    }

    [Fact]
    public void ToolGroup_SumsItsTools()
    {
        var group = Run().ToolGroups.Single(g => g.ToolGroupId == "B");

        Assert.Equal(1, group.ToolCount);
        Assert.Equal(Min(20), group.E10.Productive);
        Assert.Equal(Min(25), group.E10.Standby);
    }

    [Fact]
    public void NonScheduled_IsExcludedFromOperationsTime()
    {
        var e10 = E10Breakdown.Zero with { Productive = Min(30), Standby = Min(30), NonScheduled = Min(40) };

        Assert.Equal(Min(100), e10.Total);
        Assert.Equal(Min(60), e10.OperationsTime);
        Assert.Equal(0.5, e10.OperationalUtilization, 6);
        Assert.Equal(0.3, e10.TotalUtilization, 6);
    }

    [Theory]
    [InlineData("FIFO")]
    [InlineData("PRIORITY")]
    [InlineData("SPT")]
    [InlineData("QTIME")]
    [InlineData("SETUP")]
    public void SampleFab_EveryToolStateSumsToMakespan(string ruleName)
    {
        IDispatchRule[] rules = [new FifoRule(), new PriorityRule(), new SptRule(), new QTimeRule(), new SetupRule()];
        var result = new Simulator(SampleFab.Create(), rules.Single(r => r.Name == ruleName)).Run();

        Assert.All(result.Tools, t =>
        {
            Assert.Equal(result.Makespan, t.E10.Total);
            Assert.True(t.E10.Standby >= TimeSpan.Zero);
        });
    }
}
