using APSFlow.Engine.Analysis;
using APSFlow.Engine.Model;
using APSFlow.Engine.WhatIf;

namespace APSFlow.Web.Services;

/// <summary>시연(자동 시연 · 시연 대본)에서 쓰는 고정 돌발 상황.</summary>
/// <param name="Text">사람이 읽는 설명 (예: "긴급 주문 LG28 2 Lot + CV01 4시간 고장").</param>
public sealed record DemoScenario(Scenario Baseline, Scenario Disrupted, IReadOnlyList<string> AffectedGroups, string Text)
{
    /// <summary>가장 많이 쓰는 Route에 긴급 주문 2 Lot(2시간 뒤 투입), 부하가 가장 큰 그룹의 장비 1대 4시간 고장(4시간 뒤).</summary>
    public static DemoScenario Build(FabModel fab)
    {
        var route = fab.Lots.GroupBy(l => l.Route).MaxBy(g => g.Count())!.Key;
        var group = CapacityAnalysis.Analyze(fab, TimeSpan.FromHours(48)).MaxBy(c => c.LoadRatio)!.ToolGroupId;
        var tool = fab.Tools.First(t => t.ToolGroupId == group);
        var priority = Math.Max(1, fab.Lots.Max(l => l.Priority));
        var at = TimeSpan.FromHours(2);
        var due = at + TimeSpan.FromHours(Math.Ceiling(route.TotalProcessTime.TotalHours * 1.6));
        var added = Enumerable.Range(1, 2)
            .Select(i => new Lot($"URG-{i:00}", route, at + TimeSpan.FromMinutes(10 * (i - 1)), priority, due))
            .ToList();
        var breakdown = new Downtime(tool.Id, TimeSpan.FromHours(4), TimeSpan.FromHours(4), DowntimeKind.Unscheduled, "돌발 고장");

        var baseline = new Scenario { Name = "기준", RuleName = "WEIGHTED" };
        var disrupted = baseline with { Name = "돌발 상황", AddedLots = added, Downtimes = [breakdown] };
        return new DemoScenario(baseline, disrupted, [group], $"긴급 주문 {route.Id} 2 Lot + {tool.Id} 4시간 고장");
    }

    public DisruptionAnalysis Analyze(FabModel fab) => DisruptionPlanner.Analyze(fab, Baseline, Disrupted, Objective.Default, AffectedGroups);

    /// <summary>돌발 상황으로 나빠진 종합 지수를 추천안이 되돌린 비율(%). 충격이 없으면 "-".</summary>
    public static string Recovery(DisruptionAnalysis da)
    {
        var shock = da.Disrupted.Score - 100;
        return shock <= 0 ? "-" : Fmt.N(Math.Round(Math.Clamp((da.Disrupted.Score - da.Best.Score) / shock, -1, 1) * 100));
    }
}
