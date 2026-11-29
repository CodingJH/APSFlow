using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Tests;

public class QTimeTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);
    private static readonly DispatchContext Ctx = new(TimeSpan.FromMinutes(10), new Tool("A01", "A"), null);

    [Fact]
    public void Route_RejectsQTimeWithUnknownStep()
    {
        Assert.Throws<ArgumentException>(() => new Route("R",
            [new Step("S1", "A", Min(10)), new Step("S2", "B", Min(10))],
            [new QTimeConstraint("S1", "S9", Min(30))]));
    }

    [Fact]
    public void Route_RejectsQTimeInWrongOrder()
    {
        Assert.Throws<ArgumentException>(() => new Route("R",
            [new Step("S1", "A", Min(10)), new Step("S2", "B", Min(10))],
            [new QTimeConstraint("S2", "S1", Min(30))]));
    }

    /// <summary>
    /// A(1대) → B(1대), Q-time A 종료 → B 시작 ≤ limit.
    /// BLOCK Lot이 0분에 B를 50분간 점유한다.
    /// L1은 A를 0~10분에 처리하고 B를 50분에 시작 → 실제 대기 40분.
    /// </summary>
    private static SimulationResult RunBlockedScenario(double limit)
    {
        var fab = new FabModel();
        fab.ToolGroups.AddRange([new ToolGroup("A", "A"), new ToolGroup("B", "B")]);
        fab.Tools.AddRange([new Tool("A01", "A"), new Tool("B01", "B")]);

        var route = new Route("R",
            [new Step("S1", "A", Min(10)), new Step("S2", "B", Min(10))],
            [new QTimeConstraint("S1", "S2", Min(limit))]);
        var block = new Route("R-BLOCK", [new Step("S1", "B", Min(50))]);
        fab.Routes.AddRange([route, block]);
        fab.Lots.Add(new Lot("BLOCK", block, Min(0)));
        fab.Lots.Add(new Lot("L1", route, Min(0)));

        return new Simulator(fab, new FifoRule()).Run();
    }

    [Fact]
    public void WaitOverLimit_IsRecordedAsViolation()
    {
        var violation = Assert.Single(RunBlockedScenario(limit: 30).QTimeViolations);

        Assert.Equal("L1", violation.LotId);
        Assert.Equal(Min(40), violation.Actual);
        Assert.Equal(Min(10), violation.Excess);
    }

    [Fact]
    public void WaitWithinLimit_IsNotViolation()
    {
        Assert.Empty(RunBlockedScenario(limit: 40).QTimeViolations);
    }

    [Fact]
    public void QTimeRule_PicksEarliestDeadlineFirst()
    {
        var rule = new QTimeRule();
        var lot = new Lot("X", new Route("R", [new Step("S1", "A", Min(10))]), Min(0));
        QueuedLot[] queue =
        [
            new(lot, Min(0)),                 // 제약 없음, 가장 먼저 도착
            new(lot, Min(1), Min(100)),
            new(lot, Min(2), Min(50)),        // 마감 가장 임박
        ];

        Assert.Same(queue[2], rule.Select(queue, Ctx));
    }

    [Fact]
    public void QTimeRule_WithoutDeadlines_BehavesLikeFifo()
    {
        var rule = new QTimeRule();
        var lot = new Lot("X", new Route("R", [new Step("S1", "A", Min(10))]), Min(0));
        QueuedLot[] queue = [new(lot, Min(5)), new(lot, Min(1))];

        Assert.Same(queue[1], rule.Select(queue, Ctx));
    }
}
