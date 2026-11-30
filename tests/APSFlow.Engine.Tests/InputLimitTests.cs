using APSFlow.Engine.Samples;
using APSFlow.Engine.WhatIf;

namespace APSFlow.Engine.Tests;

public class InputLimitTests
{
    public static TheoryData<Scenario> TooLarge => new()
    {
        new Scenario { LotCount = Scenario.MaxLots + 1 },
        new Scenario { ToolCounts = new Dictionary<string, int> { ["DEPO"] = int.MaxValue } },
        new Scenario { SetupMinutes = new Dictionary<string, double> { ["PHOTO"] = double.NaN } },
        new Scenario { ReleaseIntervalMinutes = double.PositiveInfinity },
    };

    [Theory]
    [MemberData(nameof(TooLarge))]
    public void Build_RejectsOutOfRangeInput(Scenario scenario) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => scenario.Build(SampleFab.Create()));

    [Theory]
    [InlineData("0~1000000000:0.000001")]
    [InlineData("0~500:1")]
    public void Range_RejectsTooManyLevels(string text) =>
        Assert.Throws<ArgumentException>(() => LevelSpec.Parse(text).Values);

    [Fact]
    public void RunCount_DoesNotOverflow()
    {
        var factor = WhatIfFactor.Catalog(SampleFab.Create()).First();
        var levels = LevelSpec.Parse("1~500:1");
        var design = new ExperimentDesign(new Scenario(), Enumerable.Repeat((factor, levels), 4).ToList());

        Assert.Equal(int.MaxValue, design.RunCount);
    }
}
