using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;

namespace APSFlow.Engine.WhatIf;

/// <summary>
/// What-if 시나리오 : 기준 모델(기준 정보)에서 무엇을 바꿔 볼지. null인 항목은 기준 모델 그대로.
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

    /// <summary>장비 그룹 Id → 최대 배치 크기 (배치 장비의 한 번에 넣는 Lot 수).</summary>
    public IReadOnlyDictionary<string, int> BatchSizes { get; init; } = new Dictionary<string, int>();

    /// <summary>투입 Lot 수 (수요). 기준보다 많으면 기준 Lot들을 같은 제품 구성으로 반복 투입.</summary>
    public int? LotCount { get; init; }

    /// <summary>Lot 투입 간격(분). 지정하면 모든 Lot을 이 간격으로 투입.</summary>
    public double? ReleaseIntervalMinutes { get; init; }

    /// <summary>추가할 장비 정지 구간 (PM, 고장). 설비 유지보수 계획이 생산에 주는 영향을 볼 때 사용.</summary>
    public IReadOnlyList<Downtime> Downtimes { get; init; } = [];

    /// <summary>추가로 투입할 Lot (예 : 긴급 주문). 기준 Route를 사용해야 한다.</summary>
    public IReadOnlyList<Lot> AddedLots { get; init; } = [];

    // 입력 상한 : 지나치게 큰 값으로 메모리·CPU를 다 쓰지 않게 한다.
    public const int MaxToolsPerGroup = 20;
    public const int MaxBatchSize = 12;
    public const int MaxLots = 200;
    public const double MaxSetupMinutes = 1440;
    public const double MaxReleaseIntervalMinutes = 10_000;
    public const int MaxDowntimes = 20;
    public const int MaxAddedLots = 50;

    private void CheckLimits()
    {
        if (ToolCounts.Values.Any(c => c > MaxToolsPerGroup))
            throw new ArgumentOutOfRangeException(nameof(ToolCounts), $"장비 수는 {MaxToolsPerGroup}대 이하여야 합니다.");
        if (BatchSizes.Values.Any(b => b < 1 || b > MaxBatchSize))
            throw new ArgumentOutOfRangeException(nameof(BatchSizes), $"배치 크기는 1~{MaxBatchSize} Lot이어야 합니다.");
        if (SetupMinutes.Values.Any(m => !(m >= 0 && m <= MaxSetupMinutes)))
            throw new ArgumentOutOfRangeException(nameof(SetupMinutes), $"셋업 시간은 0~{MaxSetupMinutes}분이어야 합니다.");
        if (LotCount > MaxLots)
            throw new ArgumentOutOfRangeException(nameof(LotCount), $"Lot 수는 {MaxLots}개 이하여야 합니다.");
        if (ReleaseIntervalMinutes is { } i && !(i >= 0 && i <= MaxReleaseIntervalMinutes))
            throw new ArgumentOutOfRangeException(nameof(ReleaseIntervalMinutes), $"투입 간격은 0~{MaxReleaseIntervalMinutes}분이어야 합니다.");
        if (Downtimes.Count > MaxDowntimes)
            throw new ArgumentOutOfRangeException(nameof(Downtimes), $"설비 정지는 {MaxDowntimes}건 이하여야 합니다.");
        if (AddedLots.Count > MaxAddedLots)
            throw new ArgumentOutOfRangeException(nameof(AddedLots), $"추가 Lot은 {MaxAddedLots}개 이하여야 합니다.");
    }

    public IDispatchRule CreateRule() => DispatchRules.Create(RuleName, Weights);

    /// <summary>기준 모델에 이 시나리오를 적용한 새 모델.</summary>
    public FabModel Build(FabModel baseModel)
    {
        CheckLimits();
        var fab = new FabModel();

        foreach (var g in baseModel.ToolGroups)
            fab.ToolGroups.Add(SetupMinutes.ContainsKey(g.Id) || BatchSizes.ContainsKey(g.Id)
                ? g.With(
                    SetupMinutes.TryGetValue(g.Id, out var setup) ? TimeSpan.FromMinutes(setup) : null,
                    BatchSizes.TryGetValue(g.Id, out var batch) ? batch : null)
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
        fab.Downtimes.AddRange(MergeOverlaps(baseModel.Downtimes.Concat(Downtimes).Where(d => toolIds.Contains(d.ToolId))));
        return fab;
    }

    /// <summary>
    /// 같은 장비의 정지 구간이 겹치면 정리한다 (예 : 반납 이후의 PM은 의미가 없음).
    /// 시작 순으로 보며, 뒤 구간이 앞 구간보다 늦게 끝나면 앞 구간을 뒤 구간 시작에서 자르고, 앞 구간 안에 들어가면 버린다.
    /// </summary>
    private static IEnumerable<Downtime> MergeOverlaps(IEnumerable<Downtime> downtimes)
    {
        foreach (var tool in downtimes.GroupBy(d => d.ToolId))
        {
            var kept = new List<Downtime>();
            foreach (var d in tool.OrderBy(d => d.Start))
            {
                var last = kept.Count > 0 ? kept[^1] : null;
                if (last is null || d.Start >= last.End)
                    kept.Add(d);
                else if (d.End > last.End)
                {
                    kept.RemoveAt(kept.Count - 1);
                    if (d.Start > last.Start)
                        kept.Add(new Downtime(last.ToolId, last.Start, d.Start - last.Start, last.Kind, last.Note));
                    kept.Add(d);
                }
            }
            foreach (var d in kept)
                yield return d;
        }
    }

    /// <summary>
    /// 투입 Lot 수 / 투입 간격 적용. 이미 공장 안에 있는 재공(WIP) Lot은 그대로 두고,
    /// 새로 투입할 Lot의 수량과 간격만 바꾼다 (재공을 다시 투입할 수는 없으므로).
    /// </summary>
    private List<Lot> BuildLots(List<Lot> baseLots)
    {
        if (LotCount is null && ReleaseIntervalMinutes is null)
            return [.. baseLots, .. AddedLots];
        if (baseLots.Count == 0)
            return [.. AddedLots];

        var count = LotCount ?? baseLots.Count;
        if (count < 1)
            throw new ArgumentOutOfRangeException(nameof(LotCount), "Lot 수는 1 이상이어야 합니다.");

        var wip = baseLots.Where(l => l.IsWip).OrderBy(l => l.Id, StringComparer.Ordinal).ToList();
        if (count <= wip.Count)
            return [.. wip.Take(count), .. AddedLots];

        // 새 투입 Lot들의 패턴(제품 구성, 투입 시각, 납기 여유)을 반복 (또는 지정 간격으로 균등 투입)
        var planned = baseLots.Where(l => !l.IsWip).OrderBy(l => l.ReleaseTime).ThenBy(l => l.Id, StringComparer.Ordinal).ToList();
        var templates = planned.Count > 0 ? planned : wip;
        var first = templates[0].ReleaseTime;
        var span = templates[^1].ReleaseTime - first;
        var gap = templates.Count > 1 && span > TimeSpan.Zero ? span / (templates.Count - 1) : TimeSpan.FromMinutes(15);
        var usedIds = baseLots.Select(l => l.Id).Concat(AddedLots.Select(l => l.Id)).ToHashSet();
        var serial = 0;

        var created = Enumerable.Range(0, count - wip.Count).Select(i =>
        {
            var t = templates[i % templates.Count];
            var release = ReleaseIntervalMinutes is { } interval
                ? first + TimeSpan.FromMinutes(interval * i)
                : t.ReleaseTime + (span + gap) * (i / templates.Count);
            // 재공 Lot을 본보기로 새로 투입하면 처음 Step부터 하므로, 납기 여유를 전체 공정 비율만큼 늘린다
            var allowance = t.DueTime - t.ReleaseTime;
            if (allowance is { } a && t.IsWip)
                allowance = a * (t.RawProcessTime / t.RemainingProcessTime);
            var id = planned.Count > 0 && i < planned.Count ? t.Id : NextId();
            return new Lot(id, t.Route, release, t.Priority, release + allowance);
        });

        return [.. wip, .. created, .. AddedLots];

        string NextId()
        {
            string id;
            do id = $"LOT{++serial:000}";
            while (!usedIds.Add(id));
            return id;
        }
    }
}
