using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Analysis;

/// <summary>Lot 한 개의 Cycle Time을 구성 요소별로 나눈 결과와 지연 원인.</summary>
/// <param name="WaitByGroup">장비 그룹별 대기 시간 (대기열에 들어와서 장비를 받기까지).</param>
/// <param name="History">이 Lot이 거친 Step 기록 (시간 순) = Lot 이력.</param>
public sealed record LotDelay(
    LotResult Lot,
    TimeSpan Process, TimeSpan Setup, TimeSpan Wait, TimeSpan Interrupted,
    IReadOnlyDictionary<string, TimeSpan> WaitByGroup,
    IReadOnlyList<OperationRecord> History,
    IReadOnlyList<QTimeViolation> QTimeViolations)
{
    /// <summary>가장 오래 기다린 장비 그룹 (대기가 없으면 null).</summary>
    public string? MainWaitGroup => WaitByGroup.Where(kv => kv.Value > TimeSpan.Zero)
        .OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault();

    /// <summary>대기가 Cycle Time에서 차지하는 비율.</summary>
    public double WaitShare => Lot.CycleTime > TimeSpan.Zero ? Wait / Lot.CycleTime : 0;

    /// <summary>사람이 읽는 원인 설명. 예 : "DEPO 대기 420분 (CT의 41%) · 셋업 40분".</summary>
    public string Cause
    {
        get
        {
            var parts = new List<string>();
            if (MainWaitGroup is { } g)
                parts.Add($"{g} 대기 {WaitByGroup[g].TotalMinutes:0}분 (CT의 {WaitByGroup[g] / Lot.CycleTime:0%})");
            if (Setup > TimeSpan.Zero)
                parts.Add($"셋업 {Setup.TotalMinutes:0}분");
            if (Interrupted > TimeSpan.Zero)
                parts.Add($"고장 정지 {Interrupted.TotalMinutes:0}분");
            if (QTimeViolations.Count > 0)
                parts.Add($"Q-time 위반 {QTimeViolations.Count}건");
            return parts.Count == 0 ? "대기 없음" : string.Join(" · ", parts);
        }
    }
}

/// <summary>
/// 납기 지연 원인 분석 : 각 Lot의 Cycle Time = 공정 + 셋업 + 대기 + 고장 정지 로 나누고,
/// 대기를 장비 그룹별로 쪼개 "어디서 기다리느라 늦었는지"를 찾는다.
/// 지연 Lot들의 그룹별 대기를 합치면 납기 지연에 가장 크게 기여한 병목이 보인다.
/// </summary>
public sealed class DelayAnalysis
{
    private DelayAnalysis(IReadOnlyList<LotDelay> lots, IReadOnlyList<string> groups)
    {
        Lots = lots;
        Groups = groups;
    }

    public IReadOnlyList<LotDelay> Lots { get; }
    public IReadOnlyList<string> Groups { get; }

    public IEnumerable<LotDelay> LateLots => Lots.Where(l => l.Lot.OnTime == false).OrderByDescending(l => l.Lot.Tardiness);

    /// <summary>지연 Lot들의 그룹별 대기 시간 합 (큰 순서) = 지연 기여도.</summary>
    public IReadOnlyList<(string Group, TimeSpan Wait, double Share)> LateWaitByGroup
    {
        get
        {
            var totals = Groups.Select(g => (g, LateLots.Aggregate(TimeSpan.Zero, (s, l) => s + l.WaitByGroup[g]))).ToList();
            var all = totals.Aggregate(TimeSpan.Zero, (s, x) => s + x.Item2);
            return totals.OrderByDescending(x => x.Item2)
                .Select(x => (x.g, x.Item2, all > TimeSpan.Zero ? x.Item2 / all : 0))
                .ToList();
        }
    }

    public static DelayAnalysis From(SimulationResult result)
    {
        var groups = result.Tools.Select(t => t.ToolGroupId).Distinct().ToList();
        var opsByLot = result.Operations.ToLookup(o => o.LotId);
        var violationsByLot = result.QTimeViolations.ToLookup(v => v.LotId);

        var lots = result.Lots.Select(l =>
        {
            var ops = opsByLot[l.LotId].OrderBy(o => o.Start).ToList();
            TimeSpan Sum(Func<OperationRecord, TimeSpan> f) => ops.Aggregate(TimeSpan.Zero, (s, o) => s + f(o));
            return new LotDelay(l,
                Sum(o => o.ProcessTime), Sum(o => o.SetupTime), Sum(o => o.WaitTime), Sum(o => o.Interrupted),
                groups.ToDictionary(g => g, g => ops.Where(o => o.ToolGroupId == g).Aggregate(TimeSpan.Zero, (s, o) => s + o.WaitTime)),
                ops, violationsByLot[l.LotId].ToList());
        }).ToList();

        return new DelayAnalysis(lots, groups);
    }
}
