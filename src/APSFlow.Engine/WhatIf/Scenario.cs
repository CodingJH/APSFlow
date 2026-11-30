using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;

namespace APSFlow.Engine.WhatIf;

/// <summary>
/// What-if 시나리오: 기준 모델(기준 정보)에서 무엇을 바꿔 볼지. null인 항목은 기준 모델 그대로.
/// 기준 모델 자체는 바꾸지 않고, <see cref="Build"/>가 변경을 적용한 새 모델을 만든다 (버전 분리).
/// </summary>
public sealed record Scenario
{
    public string Name { get; init; } = "기준";

    /// <summary>디스패칭 규칙 이름 (<see cref="DispatchRules.Names"/>).</summary>
    public string RuleName { get; init; } = "WEIGHTED";

    /// <summary>WEIGHTED 규칙의 가중치 (null이면 기본 가중치).</summary>
    public IReadOnlyDictionary<string, double>? Weights { get; init; }

    /// <summary>장비 그룹 Id → 장비 대수.</summary>
    public IReadOnlyDictionary<string, int> ToolCounts { get; init; } = new Dictionary<string, int>();

    /// <summary>장비 그룹 Id → 셋업 시간(분).</summary>
    public IReadOnlyDictionary<string, double> SetupMinutes { get; init; } = new Dictionary<string, double>();

    /// <summary>투입 Lot 수 (수요). 기준보다 많으면 기준 Lot들을 같은 제품 구성으로 반복 투입.</summary>
    public int? LotCount { get; init; }

    /// <summary>Lot 투입 간격(분). 지정하면 모든 Lot을 이 간격으로 투입.</summary>
    public double? ReleaseIntervalMinutes { get; init; }

    /// <summary>추가할 장비 정지 구간 (PM, 고장). 설비 유지보수 계획이 생산에 주는 영향을 볼 때 사용.</summary>
    public IReadOnlyList<Downtime> Downtimes { get; init; } = [];

    // 입력 상한: 지나치게 큰 값으로 메모리·CPU를 다 쓰지 않게 한다.
    public const int MaxToolsPerGroup = 20;
    public const int MaxLots = 200;
    public const double MaxSetupMinutes = 1440;
    public const double MaxReleaseIntervalMinutes = 10_000;
    public const int MaxDowntimes = 20;

    private void CheckLimits()
    {
        if (ToolCounts.Values.Any(c => c > MaxToolsPerGroup))
            throw new ArgumentOutOfRangeException(nameof(ToolCounts), $"장비 수는 {MaxToolsPerGroup}대 이하여야 합니다.");
        if (SetupMinutes.Values.Any(m => !(m >= 0 && m <= MaxSetupMinutes)))
            throw new ArgumentOutOfRangeException(nameof(SetupMinutes), $"셋업 시간은 0~{MaxSetupMinutes}분이어야 합니다.");
        if (LotCount > MaxLots)
            throw new ArgumentOutOfRangeException(nameof(LotCount), $"Lot 수는 {MaxLots}개 이하여야 합니다.");
        if (ReleaseIntervalMinutes is { } i && !(i >= 0 && i <= MaxReleaseIntervalMinutes))
            throw new ArgumentOutOfRangeException(nameof(ReleaseIntervalMinutes), $"투입 간격은 0~{MaxReleaseIntervalMinutes}분이어야 합니다.");
        if (Downtimes.Count > MaxDowntimes)
            throw new ArgumentOutOfRangeException(nameof(Downtimes), $"설비 정지는 {MaxDowntimes}건 이하여야 합니다.");
    }

    public IDispatchRule CreateRule() => DispatchRules.Create(RuleName, Weights);

    /// <summary>기준 모델에 이 시나리오를 적용한 새 모델.</summary>
    public FabModel Build(FabModel baseModel)
    {
        CheckLimits();
        var fab = new FabModel();

        foreach (var g in baseModel.ToolGroups)
            fab.ToolGroups.Add(SetupMinutes.TryGetValue(g.Id, out var setup)
                ? new ToolGroup(g.Id, g.Name, TimeSpan.FromMinutes(setup))
                : g);

        foreach (var g in baseModel.ToolGroups)
        {
            var tools = baseModel.Tools.Where(t => t.ToolGroupId == g.Id).ToList();
            if (!ToolCounts.TryGetValue(g.Id, out var count))
            {
                fab.Tools.AddRange(tools);
                continue;
            }
            if (count < 1)
                throw new ArgumentOutOfRangeException(nameof(ToolCounts), $"{g.Id} 장비 수는 1 이상이어야 합니다.");

            fab.Tools.AddRange(tools.Take(count));
            var prefix = tools.Count > 0 ? tools[0].Id.TrimEnd("0123456789".ToCharArray()) : g.Id;
            for (var n = tools.Count + 1; fab.Tools.Count(t => t.ToolGroupId == g.Id) < count; n++)
            {
                var id = $"{prefix}{n:00}";
                if (baseModel.Tools.All(t => t.Id != id))
                    fab.Tools.Add(new Tool(id, g.Id));
            }
        }

        fab.Routes.AddRange(baseModel.Routes);
        fab.Lots.AddRange(BuildLots(baseModel.Lots));

        // 기준 정지 구간 중 남아 있는 장비의 것 + 시나리오 정지 구간
        var toolIds = fab.Tools.Select(t => t.Id).ToHashSet();
        fab.Downtimes.AddRange(baseModel.Downtimes.Concat(Downtimes).Where(d => toolIds.Contains(d.ToolId)));
        return fab;
    }

    private IEnumerable<Lot> BuildLots(List<Lot> baseLots)
    {
        if (LotCount is null && ReleaseIntervalMinutes is null)
            return baseLots;
        if (baseLots.Count == 0)
            return [];

        var templates = baseLots.OrderBy(l => l.ReleaseTime).ThenBy(l => l.Id, StringComparer.Ordinal).ToList();
        var count = LotCount ?? templates.Count;
        if (count < 1)
            throw new ArgumentOutOfRangeException(nameof(LotCount), "Lot 수는 1 이상이어야 합니다.");

        // 기준 Lot들의 투입 패턴을 반복 (또는 지정 간격으로 균등 투입)
        var first = templates[0].ReleaseTime;
        var span = templates[^1].ReleaseTime - first;
        var gap = templates.Count > 1 ? span / (templates.Count - 1) : TimeSpan.FromMinutes(15);

        return Enumerable.Range(0, count).Select(i =>
        {
            var t = templates[i % templates.Count];
            var release = ReleaseIntervalMinutes is { } interval
                ? first + TimeSpan.FromMinutes(interval * i)
                : t.ReleaseTime + (span + gap) * (i / templates.Count);
            var due = t.DueTime is { } d ? release + (d - t.ReleaseTime) : (TimeSpan?)null;
            var id = i < templates.Count ? t.Id : $"LOT{i + 1:000}";
            return new Lot(id, t.Route, release, t.Priority, due);
        }).ToList();
    }
}
