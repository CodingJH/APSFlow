using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.WhatIf;

/// <summary>돌발 상황 대응안 하나와 그 결과.</summary>
/// <param name="Change">기준 계획과 비교한 계획 변경량 (현장이 받아들여야 할 혼란의 크기).</param>
public sealed record ResponseResult(string Name, string Description, Scenario Scenario, KpiSet Kpis, double Score, PlanChange Change);

/// <summary>
/// 돌발 상황 분석 결과.
/// Baseline = 돌발 상황이 없을 때(기준 계획), Disrupted = 돌발 상황이 생겼는데 아무 대응도 안 했을 때.
/// 점수는 모두 Baseline = 100 기준 (높을수록 나쁨) → Disrupted 점수가 돌발 상황의 충격, 대응안 점수가 회복 정도.
/// </summary>
/// <param name="Fence">Frozen 구간 : 재계획할 때 기준 계획에서 이 시간 안에 시작하던 작업은 장비·순서를 고정 (0이면 고정 없음).</param>
public sealed record DisruptionAnalysis(KpiSet Baseline, ResponseResult Disrupted, IReadOnlyList<ResponseResult> Responses, TimeSpan Fence = default)
{
    public ResponseResult Best => Responses.Prepend(Disrupted).MinBy(r => r.Score)!;
}

/// <summary>
/// 돌발 상황(긴급 주문, 장비 고장, 장비 반납)이 생겼을 때 대응안을 자동으로 만들어 시뮬레이션으로 비교한다.
/// 대응안 : 디스패칭 규칙 변경, 긴급·납기 우선 가중치, 영향받은 장비 그룹에 장비 1대 지원(타 라인 지원·임대).
/// </summary>
public static class DisruptionPlanner
{
    /// <summary>긴급 주문과 납기를 가장 앞세우는 가중치.</summary>
    public static IReadOnlyDictionary<string, double> UrgentFirstWeights { get; } = new Dictionary<string, double>
    {
        ["WAIT"] = 1, ["PRIORITY"] = 5, ["SETUP"] = 1, ["QTIME"] = 2, ["SPT"] = 0, ["DUE"] = 4,
    };

    /// <param name="baseline">돌발 상황이 없는 기준 시나리오.</param>
    /// <param name="disrupted">기준 시나리오에 돌발 상황(추가 Lot, 정지 구간)을 넣은 시나리오.</param>
    /// <param name="affectedGroups">고장·반납으로 능력이 줄어든 장비 그룹 (장비 지원 대응안을 만든다).</param>
    /// <param name="fence">Frozen 구간. 0보다 크면 모든 재계획(대응 없음 포함)이 기준 계획의 앞부분을 고정한 채로 계산된다.</param>
    public static DisruptionAnalysis Analyze(FabModel model, Scenario baseline, Scenario disrupted, Objective objective,
        IEnumerable<string> affectedGroups, TimeSpan fence = default)
    {
        var options = new List<(string Name, string Description, Scenario Scenario)>();
        // 지금 규칙(가중치까지 같으면)과 같은 대응안은 "대응 없음"과 같으므로 뺀다
        foreach (var rule in DispatchRules.Names.Where(r => r != disrupted.RuleName || (r == "WEIGHTED" && disrupted.Weights is not null)))
            options.Add(($"규칙 {rule}", $"{rule} 규칙으로 바꿔 재계획", disrupted with { RuleName = rule, Weights = null }));
        options.Add(("긴급·납기 우선 가중치", "WEIGHTED 규칙의 PRIORITY · DUE 가중치를 높여 긴급 주문과 납기가 임박한 Lot부터 처리",
            disrupted with { RuleName = "WEIGHTED", Weights = UrgentFirstWeights }));

        foreach (var group in affectedGroups.Distinct())
        {
            var current = disrupted.ToolCounts.TryGetValue(group, out var c) ? c : model.Tools.Count(t => t.ToolGroupId == group);
            if (current < Scenario.MaxToolsPerGroup)
                options.Add(($"{group} 장비 1대 지원", $"다른 라인 지원이나 임대로 {group} 그룹에 장비 1대를 더 넣고 재계획",
                    disrupted with { ToolCounts = new Dictionary<string, int>(disrupted.ToolCounts) { [group] = current + 1 } }));
        }

        var basePlan = ExperimentRunner.Simulate(model, baseline);
        var baseKpis = KpiSet.From(basePlan);
        var frozen = fence > TimeSpan.Zero ? FrozenPlan.From(basePlan, fence) : null;

        (KpiSet, PlanChange) Replan(Scenario s)
        {
            var plan = ExperimentRunner.Simulate(model, s, frozen);
            return (KpiSet.From(plan), PlanComparison.Compare(basePlan, plan, fence));
        }

        var results = new ResponseResult[options.Count];
        Parallel.For(0, options.Count, i =>
        {
            var (name, description, scenario) = options[i];
            var (kpis, change) = Replan(scenario);
            results[i] = new ResponseResult(name, description, scenario, kpis, objective.Score(kpis, baseKpis), change);
        });

        var (disruptedKpis, noneChange) = Replan(disrupted);
        var none = new ResponseResult("대응 없음", "규칙과 장비를 바꾸지 않고 그대로 진행", disrupted, disruptedKpis, objective.Score(disruptedKpis, baseKpis), noneChange);
        return new DisruptionAnalysis(baseKpis, none, results.OrderBy(r => r.Score).ToList(), fence);
    }

    /// <summary>장비 반납·장기 정지 : from 시각부터 계획 끝까지 쓸 수 없게 한다 (계획 정지로 처리 → 미리 알고 배정).</summary>
    public static Downtime Removal(string toolId, TimeSpan from) =>
        new(toolId, from, TimeSpan.FromDays(60), DowntimeKind.Scheduled, "반납");
}
