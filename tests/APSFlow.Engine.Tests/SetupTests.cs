using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Tests;

public class SetupTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    /// <summary>
    /// 장비 1대(셋업 15분). Lot들은 같은 시각에 투입되고, 각자 setupKey가 붙은 10분짜리 Step 1개.
    /// </summary>
    private static SimulationResult Run(IDispatchRule rule, params (string Id, string? SetupKey, double Release)[] lots)
    {
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("A", "A", setupTime: Min(15)));
        fab.Tools.Add(new Tool("A01", "A"));
        foreach (var (id, key, release) in lots)
        {
            var route = new Route($"R-{id}", [new Step("S1", "A", Min(10), key)]);
            fab.Routes.Add(route);
            fab.Lots.Add(new Lot(id, route, Min(release)));
        }
        return new Simulator(fab, rule).Run();
    }

    [Fact]
    public void FirstLot_NeedsSetup()
    {
        var op = Assert.Single(Run(new FifoRule(), ("L1", "X", 0)).Operations);

        Assert.Equal(Min(15), op.SetupTime);
        Assert.Equal(Min(15), op.ProcessStart);
        Assert.Equal(Min(25), op.End);
        Assert.Equal(Min(10), op.ProcessTime);
    }

    [Fact]
    public void SameSetupKey_NoSecondSetup()
    {
        var result = Run(new FifoRule(), ("L1", "X", 0), ("L2", "X", 0));

        Assert.Equal(1, result.TotalSetupCount);
        Assert.Equal(Min(35), result.Makespan); // 15 셋업 + 10 + 10
    }

    [Fact]
    public void NoSetupKey_NeverNeedsSetup()
    {
        var result = Run(new FifoRule(), ("L1", null, 0), ("L2", null, 0));

        Assert.Equal(0, result.TotalSetupCount);
        Assert.Equal(Min(20), result.Makespan);
    }

    [Fact]
    public void Fifo_AlternatingKeys_SetupEveryTime()
    {
        // L1(X) 처리 중에 L2(Y), L3(X) 대기 → FIFO는 Y, X 순서라 셋업 3번
        var result = Run(new FifoRule(), ("L1", "X", 0), ("L2", "Y", 1), ("L3", "X", 2));

        Assert.Equal(3, result.TotalSetupCount);
    }

    [Fact]
    public void SetupRule_GroupsSameKey()
    {
        // SETUP 규칙은 장비가 X 상태이므로 L3(X)를 먼저 → 셋업 2번
        var result = Run(new SetupRule(), ("L1", "X", 0), ("L2", "Y", 1), ("L3", "X", 2));

        Assert.Equal(2, result.TotalSetupCount);
        Assert.Equal(["L1", "L3", "L2"], result.Operations.OrderBy(o => o.Start).Select(o => o.LotId));
    }

    [Fact]
    public void Utilization_ExcludesSetup_SetupRatioReported()
    {
        var tool = Run(new FifoRule(), ("L1", "X", 0)).Tools.Single();

        Assert.Equal(Min(10), tool.BusyTime);
        Assert.Equal(Min(15), tool.SetupTime);
        Assert.Equal(10.0 / 25.0, tool.Utilization, 6);
        Assert.Equal(15.0 / 25.0, tool.SetupRatio, 6);
    }

    [Fact]
    public void QTime_IsCheckedAtProcessStart_AfterSetup()
    {
        // S1(A, 셋업 없음) 종료 → S2(B, 셋업 15분) 시작 ≤ 10분. 대기 0분이지만 셋업 때문에 15분 → 위반
        var fab = new FabModel();
        fab.ToolGroups.AddRange([new ToolGroup("A", "A"), new ToolGroup("B", "B", setupTime: Min(15))]);
        fab.Tools.AddRange([new Tool("A01", "A"), new Tool("B01", "B")]);
        var route = new Route("R",
            [new Step("S1", "A", Min(10)), new Step("S2", "B", Min(10), "K")],
            [new QTimeConstraint("S1", "S2", Min(10))]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, Min(0)));

        var violation = Assert.Single(new Simulator(fab, new FifoRule()).Run().QTimeViolations);
        Assert.Equal(Min(15), violation.Actual);
    }
}
