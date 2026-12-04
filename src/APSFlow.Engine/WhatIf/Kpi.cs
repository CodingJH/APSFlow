using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.WhatIf;

/// <summary>What-if 비교에 쓰는 성능 지표. 모두 "작을수록 좋음"으로 정의한다.</summary>
public enum KpiId
{
    AvgCycleTime,
    HotCycleTime,
    Tardiness,
    LateLots,
    QTimeViolations,
    SetupCount,
    Makespan,
}

public static class Kpis
{
    public static IReadOnlyList<KpiId> All { get; } = Enum.GetValues<KpiId>();

    public static string Label(KpiId id) => id switch
    {
        KpiId.AvgCycleTime => "평균 CT",
        KpiId.HotCycleTime => "Hot Lot CT",
        KpiId.Tardiness => "납기 지연 합계",
        KpiId.LateLots => "지연 Lot",
        KpiId.QTimeViolations => "Q-time 위반",
        KpiId.SetupCount => "셋업 횟수",
        KpiId.Makespan => "Makespan",
        _ => id.ToString(),
    };

    /// <summary>시간 지표인지 (값은 분 단위로 저장, 화면에는 시간 단위로 표시).</summary>
    public static bool IsTime(KpiId id) => id is KpiId.AvgCycleTime or KpiId.HotCycleTime or KpiId.Tardiness or KpiId.Makespan;

    /// <summary>화면 표시 단위.</summary>
    public static string DisplayUnit(KpiId id) => id switch
    {
        _ when IsTime(id) => "시간",
        KpiId.LateLots => "Lot",
        KpiId.SetupCount => "회",
        _ => "건",
    };

    /// <summary>화면 표시 값 (시간 지표는 분 → 시간, 소수 1자리).</summary>
    public static double Display(KpiId id, double value) => IsTime(id) ? Math.Round(value / 60, 1, MidpointRounding.AwayFromZero) : Math.Round(value, MidpointRounding.AwayFromZero);

    /// <summary>"평균 CT (시간)"처럼 단위를 붙인 이름.</summary>
    public static string LabelWithUnit(KpiId id) => $"{Label(id)} ({DisplayUnit(id)})";

    /// <summary>지표 값을 비율로 비교할 때 0 나눗셈을 피하기 위한 최소 단위 (분 지표 10분, 건수 지표 1건).</summary>
    internal static double Unit(KpiId id) => id is KpiId.LateLots or KpiId.QTimeViolations or KpiId.SetupCount ? 1 : 10;
}

/// <summary>시뮬레이션 1회의 지표 묶음.</summary>
public sealed record KpiSet(IReadOnlyDictionary<KpiId, double> Values, double OnTimeRate, double BottleneckUtilization, int CompletedLots)
{
    public double this[KpiId id] => Values[id];

    public static KpiSet From(SimulationResult r)
    {
        // Hot Lot = 최고 우선순위(> 0) Lot
        var maxPriority = r.Lots.Count == 0 ? 0 : r.Lots.Max(l => l.Priority);
        var hot = maxPriority > 0 ? r.Lots.Where(l => l.Priority == maxPriority) : [];

        return new KpiSet(new Dictionary<KpiId, double>
        {
            [KpiId.AvgCycleTime] = r.AverageCycleTime.TotalMinutes,
            [KpiId.HotCycleTime] = SimulationResult.Average(hot).TotalMinutes,
            [KpiId.Tardiness] = r.TotalTardiness.TotalMinutes,
            [KpiId.LateLots] = r.LateLotCount,
            [KpiId.QTimeViolations] = r.QTimeViolations.Count,
            [KpiId.SetupCount] = r.TotalSetupCount,
            [KpiId.Makespan] = r.Makespan.TotalMinutes,
        },
        r.OnTimeRate,
        r.Tools.Count == 0 ? 0 : r.Tools.Max(t => t.E10.OperationalUtilization),
        r.Lots.Count);
    }
}

/// <summary>
/// 종합 지표 : 지표별 가중치로 여러 KPI를 하나의 점수로 합친다.
/// 각 지표를 기준 결과 대비 비율로 바꾼 뒤 가중 평균 → 100이면 기준과 같고, 낮을수록 좋다.
/// (예 : 90 = 가중치를 고려했을 때 기준보다 10% 좋음)
/// </summary>
public sealed record Objective(IReadOnlyDictionary<KpiId, double> Weights)
{
    /// <summary>납기와 Hot Lot을 중시하고, Q-time·평균 CT·셋업을 함께 보는 기본 목표.</summary>
    public static Objective Default { get; } = new(new Dictionary<KpiId, double>
    {
        [KpiId.Tardiness] = 3, [KpiId.HotCycleTime] = 2, [KpiId.AvgCycleTime] = 2,
        [KpiId.QTimeViolations] = 2, [KpiId.SetupCount] = 1,
    });

    public double Score(KpiSet kpis, KpiSet baseline)
    {
        var total = Weights.Values.Where(w => w > 0).Sum();
        if (total <= 0)
            return 100;

        var sum = 0.0;
        foreach (var (id, w) in Weights.Where(x => x.Value > 0))
        {
            var unit = Kpis.Unit(id);
            sum += w * (kpis[id] + unit) / (baseline[id] + unit);
        }
        return 100 * sum / total;
    }
}
