using APSFlow.Engine.Samples;
using APSFlow.Engine.WhatIf;

namespace APSFlow.Engine.Tests;

public class WhatIfTests
{
    [Fact]
    public void Scenario_ChangesToolsSetupAndLots_WithoutTouchingBase()
    {
        var fab = SampleFab.Create();
        var scenario = new Scenario
        {
            ToolCounts = new Dictionary<string, int> { ["DEPO"] = 2, ["ETCH"] = 1 },
            SetupMinutes = new Dictionary<string, double> { ["PHOTO"] = 5 },
            LotCount = 20,
        };

        var built = scenario.Build(fab);

        Assert.Equal(["DP01", "DP02"], built.Tools.Where(t => t.ToolGroupId == "DEPO").Select(t => t.Id));
        Assert.Single(built.Tools, t => t.ToolGroupId == "ETCH");
        Assert.Equal(TimeSpan.FromMinutes(5), built.ToolGroups.Single(g => g.Id == "PHOTO").SetupTime);
        Assert.Equal(20, built.Lots.Count);
        Assert.Empty(built.Validate());

        // 기준 모델은 그대로
        Assert.Single(fab.Tools, t => t.ToolGroupId == "DEPO");
        Assert.Equal(16, fab.Lots.Count);
    }

    [Fact]
    public void Scenario_ExtraLotsRepeatProductMixAndKeepDueAllowance()
    {
        var fab = SampleFab.Create();
        var built = new Scenario { LotCount = 32 }.Build(fab);

        var extra = built.Lots[16];       // 17번째 = 첫 Lot의 반복
        var template = fab.Lots[0];
        Assert.Equal(template.Route, extra.Route);
        Assert.True(extra.ReleaseTime > fab.Lots.Max(l => l.ReleaseTime));
        Assert.Equal(template.DueTime - template.ReleaseTime, extra.DueTime - extra.ReleaseTime);
    }

    [Theory]
    [InlineData("1, 2, 3", new[] { 1.0, 2, 3 })]
    [InlineData("10~40:10", new[] { 10.0, 20, 30, 40 })]
    [InlineData("0.5~1.5:0.5", new[] { 0.5, 1.0, 1.5 })]
    public void LevelSpec_Parse(string text, double[] expected) =>
        Assert.Equal(expected, LevelSpec.Parse(text).Values);

    [Fact]
    public void Experiment_RunsFullFactorial_Deterministically()
    {
        var fab = SampleFab.Create();
        var catalog = WhatIfFactor.Catalog(fab);
        var design = new ExperimentDesign(new Scenario(),
        [
            (catalog.Single(f => f.Id == "TOOLS:DEPO"), LevelSpec.Parse("1, 2")),
            (catalog.Single(f => f.Id == "SETUP:PHOTO"), LevelSpec.Parse("10~30:10")),
        ]);

        var a = ExperimentRunner.Run(fab, design, Objective.Default);
        var b = ExperimentRunner.Run(fab, design, Objective.Default);

        Assert.Equal(6, a.Runs.Count);
        Assert.Equal(a.Runs.Select(r => r.Score), b.Runs.Select(r => r.Score));
        Assert.Equal(2, a.MainEffects.Count);
        Assert.Equal(3, a.MainEffects[1].Levels.Count);

        // 병목(DEPO) 장비를 늘리면 평균적으로 좋아진다
        var depo = a.MainEffects[0].Levels;
        Assert.True(depo[1].AvgScore < depo[0].AvgScore);
    }

    [Fact]
    public void Objective_BaselineScoresHundred()
    {
        var kpis = ExperimentRunner.Evaluate(SampleFab.Create(), new Scenario());
        Assert.Equal(100, Objective.Default.Score(kpis, kpis), 6);
    }

    [Fact]
    public void Optimizer_NeverWorseThanStart_AndDeterministic()
    {
        var fab = SampleFab.Create();
        var a = WeightOptimizer.Optimize(fab, new Scenario(), Objective.Default, rounds: 4, seed: 7);
        var b = WeightOptimizer.Optimize(fab, new Scenario(), Objective.Default, rounds: 4, seed: 7);

        Assert.True(a.BestScore <= a.InitialScore);
        Assert.Equal(a.BestWeights, b.BestWeights);
        Assert.Equal(4, a.History.Count);
        Assert.All(a.BestWeights.Values, w => Assert.InRange(w, 0, WeightOptimizer.MaxWeight));
    }

    [Theory]
    [InlineData(1515, 25.3)] // 25.25시간 : 은행가 반올림(25.2)이 아니라 0.5 올림 — 화면마다 같은 값이 보이도록
    [InlineData(1509, 25.2)]
    [InlineData(1521, 25.4)]
    public void Display_RoundsTimeHalfUp(double minutes, double expectedHours) =>
        Assert.Equal(expectedHours, Kpis.Display(KpiId.Tardiness, minutes));

    [Fact]
    public void Display_RoundsCountHalfUp() => Assert.Equal(3, Kpis.Display(KpiId.LateLots, 2.5));
}
