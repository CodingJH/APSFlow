using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Tests;

public class SimulatorTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    /// <summary>장비 그룹 이름과 장비 수로 간단한 공장을 만든다.</summary>
    private static FabModel Fab(params (string Group, int ToolCount)[] groups)
    {
        var fab = new FabModel();
        foreach (var (group, count) in groups)
        {
            fab.ToolGroups.Add(new ToolGroup(group, group));
            for (var i = 1; i <= count; i++)
                fab.Tools.Add(new Tool($"{group}{i:00}", group));
        }
        return fab;
    }

    private static SimulationResult Run(FabModel fab) => new Simulator(fab, new FifoRule()).Run();

    [Fact]
    public void TwoLots_OneTool_ProcessSequentially()
    {
        var fab = Fab(("A", 1));
        var route = new Route("R", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));
        fab.Lots.Add(new Lot("L2", route, Min(0)));

        var result = Run(fab);

        Assert.Equal(Min(20), result.Makespan);
        var l2 = result.Operations.Single(o => o.LotId == "L2");
        Assert.Equal(Min(10), l2.Start);
        Assert.Equal(Min(10), l2.WaitTime);
        Assert.Equal(1.0, result.Tools.Single().Utilization, 6);
    }

    [Fact]
    public void TwoTools_ProcessInParallel()
    {
        var fab = Fab(("A", 2));
        var route = new Route("R", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));
        fab.Lots.Add(new Lot("L2", route, Min(0)));

        var result = Run(fab);

        Assert.Equal(Min(10), result.Makespan);
        Assert.Equal(["A01", "A02"], result.Operations.Select(o => o.ToolId).Order());
    }

    [Fact]
    public void IdleTools_LongestIdleToolGetsNextLot()
    {
        // L1(0분)은 A01에서 10분 처리. L2(20분) 도착 시 둘 다 비어 있지만
        // A02는 0분부터, A01은 10분부터 쉬었으므로 A02가 받는다 (Id 순이면 A01에 쏠림).
        var fab = Fab(("A", 2));
        var route = new Route("R", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));
        fab.Lots.Add(new Lot("L2", route, Min(20)));

        var result = Run(fab);

        Assert.Equal("A01", result.Operations.Single(o => o.LotId == "L1").ToolId);
        Assert.Equal("A02", result.Operations.Single(o => o.LotId == "L2").ToolId);
    }

    [Fact]
    public void ReentrantRoute_VisitsSameToolGroupTwice()
    {
        var fab = Fab(("A", 1), ("B", 1));
        var route = new Route("R",
        [
            new Step("S1", "A", Min(10)),
            new Step("S2", "B", Min(10)),
            new Step("S3", "A", Min(10)),
        ]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));

        var result = Run(fab);

        Assert.Equal(Min(30), result.Makespan);
        Assert.Equal(["S1", "S2", "S3"], result.Operations.Select(o => o.StepId));
        var toolA = result.Tools.Single(t => t.ToolId == "A01");
        Assert.Equal(Min(20), toolA.BusyTime);
        Assert.Equal(20.0 / 30.0, toolA.Utilization, 6);
    }

    [Fact]
    public void Fifo_PicksEarliestArrival()
    {
        var fab = Fab(("A", 1));
        var route = new Route("R", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));  // 장비 점유
        fab.Lots.Add(new Lot("L2", route, Min(2)));  // 늦게 도착
        fab.Lots.Add(new Lot("L3", route, Min(1)));  // 먼저 도착

        var result = Run(fab);

        Assert.Equal(["L1", "L3", "L2"], result.Operations.OrderBy(o => o.Start).Select(o => o.LotId));
    }

    [Fact]
    public void LotResult_HasCycleTimeAndWait()
    {
        var fab = Fab(("A", 1));
        var route = new Route("R", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));
        fab.Lots.Add(new Lot("L2", route, Min(5)));

        var l2 = Run(fab).Lots.Single(l => l.LotId == "L2");

        Assert.Equal(Min(20), l2.CompletionTime);
        Assert.Equal(Min(15), l2.CycleTime);
        Assert.Equal(Min(5), l2.TotalWaitTime);
    }

    [Fact]
    public void Run_DoesNotChangeModelLots_AndIsRepeatable()
    {
        var fab = Fab(("A", 1));
        var route = new Route("R", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));

        var first = Run(fab);
        var second = Run(fab);

        Assert.Equal(LotStatus.Waiting, fab.Lots[0].Status);
        Assert.Equal(first.Operations, second.Operations);
    }

    [Fact]
    public void Run_InvalidModel_Throws()
    {
        var fab = Fab(("A", 1));
        var route = new Route("R", [new Step("S1", "MISSING", Min(10))]);
        fab.Routes.Add(route);

        Assert.Throws<InvalidOperationException>(() => Run(fab));
    }
}
