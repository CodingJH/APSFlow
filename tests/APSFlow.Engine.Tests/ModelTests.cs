using APSFlow.Engine.Model;

namespace APSFlow.Engine.Tests;

public class ModelTests
{
    private static Route ReentrantRoute() => new("R1",
    [
        new Step("S10", "PHOTO", TimeSpan.FromMinutes(30)),
        new Step("S20", "ETCH", TimeSpan.FromMinutes(45)),
        new Step("S30", "PHOTO", TimeSpan.FromMinutes(30)), // PHOTO 재방문
    ]);

    [Fact]
    public void Route_AllowsReentrantToolGroups()
    {
        var route = ReentrantRoute();

        Assert.Equal(3, route.Steps.Count);
        Assert.Equal(TimeSpan.FromMinutes(105), route.TotalProcessTime);
    }

    [Fact]
    public void Route_RejectsDuplicateStepIds()
    {
        Assert.Throws<ArgumentException>(() => new Route("R1",
        [
            new Step("S10", "PHOTO", TimeSpan.FromMinutes(30)),
            new Step("S10", "ETCH", TimeSpan.FromMinutes(30)),
        ]));
    }

    [Fact]
    public void Route_RejectsEmptySteps()
    {
        Assert.Throws<ArgumentException>(() => new Route("R1", []));
    }

    [Fact]
    public void Step_RejectsNonPositiveProcessTime()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Step("S10", "PHOTO", TimeSpan.Zero));
    }

    [Fact]
    public void Lot_ProgressesThroughAllSteps()
    {
        var lot = new Lot("L1", ReentrantRoute(), TimeSpan.Zero);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(LotStatus.Waiting, lot.Status);
            Assert.Equal(i, lot.CurrentStepIndex);
            lot.StartProcessing();
            Assert.Equal(LotStatus.Processing, lot.Status);
            lot.CompleteStep();
        }

        Assert.Equal(LotStatus.Completed, lot.Status);
        Assert.Null(lot.CurrentStep);
    }

    [Fact]
    public void Lot_CannotCompleteWithoutStarting()
    {
        var lot = new Lot("L1", ReentrantRoute(), TimeSpan.Zero);

        Assert.Throws<InvalidOperationException>(lot.CompleteStep);
    }

    [Fact]
    public void FabModel_ValidModel_HasNoErrors()
    {
        var route = ReentrantRoute();
        var fab = new FabModel();
        fab.ToolGroups.AddRange([new ToolGroup("PHOTO", "Photo"), new ToolGroup("ETCH", "Etch")]);
        fab.Tools.AddRange([new Tool("PH01", "PHOTO"), new Tool("ET01", "ETCH")]);
        fab.Routes.Add(route);
        fab.Lots.Add(new Lot("L1", route, TimeSpan.Zero));

        Assert.Empty(fab.Validate());
    }

    [Fact]
    public void FabModel_ReportsBrokenReferences()
    {
        var route = ReentrantRoute();
        var fab = new FabModel();
        fab.ToolGroups.Add(new ToolGroup("PHOTO", "Photo"));      // ETCH 그룹 없음
        fab.Tools.Add(new Tool("PH01", "PHOTO"));
        fab.Tools.Add(new Tool("XX01", "NOPE"));                   // 없는 그룹
        fab.Lots.Add(new Lot("L1", route, TimeSpan.Zero));         // Route 미등록

        var errors = fab.Validate();

        Assert.Contains(errors, e => e.Contains("XX01"));
        Assert.Contains(errors, e => e.Contains("Lot 'L1'"));
        Assert.DoesNotContain(errors, e => e.Contains("S20")); // Route가 등록 안 됐으니 Step 검사 대상 아님
    }
}
