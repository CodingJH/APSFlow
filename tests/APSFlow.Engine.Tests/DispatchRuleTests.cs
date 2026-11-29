using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Tests;

public class DispatchRuleTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    /// <summary>
    /// 장비 1대. L0이 0~10분 장비를 점유하는 동안 나머지 Lot이 대기열에 쌓인다.
    /// 10분에 장비가 비면 규칙에 따라 다음 Lot이 정해진다.
    /// </summary>
    private static List<string> StartOrder(IDispatchRule rule, params (string Id, double Release, double Process, int Priority)[] lots)
    {
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("A", "A"));
        fab.Tools.Add(new Tool("A01", "A"));

        var blocker = new Route("R-BLOCK", [new Step("S1", "A", Min(10))]);
        fab.Routes.Add(blocker);
        fab.Lots.Add(new Lot("L0", blocker, Min(0)));

        foreach (var (id, release, process, priority) in lots)
        {
            var route = new Route($"R-{id}", [new Step("S1", "A", Min(process))]);
            fab.Routes.Add(route);
            fab.Lots.Add(new Lot(id, route, Min(release), priority));
        }

        return new Simulator(fab, rule).Run().Operations
            .OrderBy(o => o.Start).Select(o => o.LotId).Skip(1).ToList();
    }

    [Fact]
    public void Priority_PicksHighestPriorityFirst()
    {
        var order = StartOrder(new PriorityRule(),
            ("L1", 1, 10, 0),
            ("L2", 2, 10, 5),
            ("L3", 3, 10, 9));

        Assert.Equal(["L3", "L2", "L1"], order);
    }

    [Fact]
    public void Priority_TieBreaksByArrival()
    {
        var order = StartOrder(new PriorityRule(),
            ("L1", 2, 10, 5),
            ("L2", 1, 10, 5));

        Assert.Equal(["L2", "L1"], order);
    }

    [Fact]
    public void Spt_PicksShortestProcessTimeFirst()
    {
        var order = StartOrder(new SptRule(),
            ("L1", 1, 30, 0),
            ("L2", 2, 5, 0),
            ("L3", 3, 15, 0));

        Assert.Equal(["L2", "L3", "L1"], order);
    }

    [Fact]
    public void Spt_TieBreaksByArrival()
    {
        var order = StartOrder(new SptRule(),
            ("L1", 2, 10, 0),
            ("L2", 1, 10, 0));

        Assert.Equal(["L2", "L1"], order);
    }

    [Fact]
    public void Fifo_IgnoresPriorityAndProcessTime()
    {
        var order = StartOrder(new FifoRule(),
            ("L1", 1, 30, 0),
            ("L2", 2, 5, 9));

        Assert.Equal(["L1", "L2"], order);
    }
}
