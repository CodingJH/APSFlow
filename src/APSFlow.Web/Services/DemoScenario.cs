using APSFlow.Engine.Analysis;
using APSFlow.Engine.Model;
using APSFlow.Engine.WhatIf;

namespace APSFlow.Web.Services;

/// <summary>원클릭 데모 · 업무 활용 화면에서 쓰는 고정 돌발 상황.</summary>
/// <param name="Text">사람이 읽는 설명 (예 : "긴급 주문 DR1X 2 Lot + CV01 4시간 고장").</param>
public sealed record DemoScenario(Scenario Baseline, Scenario Disrupted, IReadOnlyList<string> AffectedGroups, string Text)
{
    /// <summary>
    /// What-if › 돌발 상황 대응 화면의 기본 예시와 같은 조건 (시연 화면과 What-if 화면의 숫자가 같도록) :
    /// 첫 번째 Route 제품의 긴급 주문 2 Lot(계획 시작 2시간 뒤, 10분 간격, 납기 = 순수 공정 시간 × 1.6 올림),
    /// 같은 시각 Capacity 부하가 가장 큰 그룹의 첫 장비 4시간 고장.
    /// </summary>
    public static DemoScenario Build(FabModel fab)
    {
        var route = fab.Routes[0];
        var group = CapacityAnalysis.Analyze(fab, TimeSpan.FromHours(48)).MaxBy(c => c.LoadRatio)!.ToolGroupId;
        var tool = fab.Tools.First(t => t.ToolGroupId == group);
        var priority = Math.Max(1, fab.Lots.Max(l => l.Priority));
        var at = TimeSpan.FromHours(2);
        var due = at + TimeSpan.FromHours(Math.Ceiling(route.TotalProcessTime.TotalHours * 1.6));
        var added = Enumerable.Range(1, 2)
            .Select(i => new Lot($"URG-{i:00}", route, at + TimeSpan.FromMinutes(10 * (i - 1)), priority, due))
            .ToList();
        var breakdown = new Downtime(tool.Id, at, TimeSpan.FromMinutes(240), DowntimeKind.Unscheduled, "돌발 고장");

        var baseline = new Scenario { Name = "기준", RuleName = "WEIGHTED" };
        var disrupted = baseline with { Name = "돌발 상황", AddedLots = added, Downtimes = [breakdown] };
        return new DemoScenario(baseline, disrupted, [group], $"긴급 주문 {route.Id} 2 Lot + {tool.Id} 4시간 고장");
    }

    public DisruptionAnalysis Analyze(FabModel fab) => DisruptionPlanner.Analyze(fab, Baseline, Disrupted, Objective.Default, AffectedGroups);

    /// <summary>돌발 상황으로 나빠진 종합 지수를 추천안이 되돌린 비율(%). 충격이 없으면 "-".</summary>
    public static string Recovery(DisruptionAnalysis da)
    {
        var shock = da.Disrupted.Score - 100;
        return shock <= 0 ? "-" : Fmt.N(Fmt.R0(Math.Clamp((da.Disrupted.Score - da.Best.Score) / shock, -1, 1) * 100));
    }
}
