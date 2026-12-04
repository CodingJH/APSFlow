using APSFlow.Engine.Model;

namespace APSFlow.Engine.Analysis;

public enum CapacityStatus { Ok, Tight, Short }

/// <summary>장비 그룹 하나의 부하 vs 능력.</summary>
/// <param name="ProcessLoad">투입 Lot들이 이 그룹에서 필요로 하는 공정 시간 합 (배치 장비는 같은 레시피를 꽉 채워 묶었을 때의 실행 시간 합).</param>
/// <param name="SetupLoadMin">셋업 부하 하한 : 셋업 종류(레티클 등)마다 한 번씩만 바꾸는 경우.</param>
/// <param name="SetupLoadMax">셋업 부하 상한 : 셋업이 필요한 Step마다 매번 바꾸는 경우.</param>
/// <param name="Available">가용 시간 = 장비 수 × 기간 − 정지(PM, 고장) 시간.</param>
public sealed record GroupCapacity(
    string ToolGroupId, int ToolCount, TimeSpan Horizon,
    TimeSpan ProcessLoad, TimeSpan SetupLoadMin, TimeSpan SetupLoadMax, TimeSpan Available,
    double TargetUtilization)
{
    /// <summary>예상 부하 (셋업은 상한·하한의 중간으로 가정).</summary>
    public TimeSpan ExpectedLoad => ProcessLoad + (SetupLoadMin + SetupLoadMax) / 2;

    public double LoadRatio => Available > TimeSpan.Zero ? ExpectedLoad / Available : double.PositiveInfinity;
    public double LoadRatioMin => Available > TimeSpan.Zero ? (ProcessLoad + SetupLoadMin) / Available : double.PositiveInfinity;
    public double LoadRatioMax => Available > TimeSpan.Zero ? (ProcessLoad + SetupLoadMax) / Available : double.PositiveInfinity;

    public CapacityStatus Status =>
        LoadRatio > 1 ? CapacityStatus.Short : LoadRatio > TargetUtilization ? CapacityStatus.Tight : CapacityStatus.Ok;

    /// <summary>목표 가동률을 넘지 않으려면 필요한 장비 수.</summary>
    public int RequiredTools
    {
        get
        {
            var downPerTool = ToolCount > 0 ? (Horizon * ToolCount - Available) / ToolCount : TimeSpan.Zero;
            var perTool = (Horizon - downPerTool) * TargetUtilization;
            return perTool <= TimeSpan.Zero ? int.MaxValue : (int)Math.Ceiling(ExpectedLoad / perTool);
        }
    }

    /// <summary>부족(또는 빠듯)할 때 고려할 대응안.</summary>
    public IReadOnlyList<string> Actions
    {
        get
        {
            if (Status == CapacityStatus.Ok)
                return [];
            var list = new List<string>();
            var excess = ExpectedLoad - Available * TargetUtilization;
            if (RequiredTools > ToolCount)
                list.Add($"장비 +{RequiredTools - ToolCount}대 (총 {RequiredTools}대)");
            if (ToolCount > 0 && excess > TimeSpan.Zero)
                list.Add($"장비당 가동 {excess.TotalHours / ToolCount / TargetUtilization:0.#}시간 연장 (Shift 추가)");
            if (SetupLoadMax > SetupLoadMin)
                list.Add($"셋업 묶음 처리로 최대 {(SetupLoadMax - SetupLoadMin).TotalMinutes / 2:0}분 절감");
            list.Add("투입 시점 분산 또는 다른 라인/외주로 물량 이동");
            return list;
        }
    }
}

/// <summary>
/// Capacity 점검 (Rough-Cut Capacity Planning) : 시뮬레이션 없이 "수요(Lot) × 공정 시간"과
/// "장비 수 × 기간"을 비교해 그룹별 부하율과 부족 여부를 빠르게 본다.
/// 대기·순서 효과는 모르므로, 부하율이 100% 미만이어도 실제(시뮬레이션)로는 지연이 날 수 있다
/// → 1차 점검은 Capacity로, 상세 검증은 시뮬레이션으로 하는 이유.
/// </summary>
public static class CapacityAnalysis
{
    public static IReadOnlyList<GroupCapacity> Analyze(FabModel model, TimeSpan horizon, double targetUtilization = 0.85)
    {
        if (horizon <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(horizon));

        // 계획 기간 안에 투입되는 Lot의 남은 Step (재공 Lot은 지금 기다리는 Step부터)
        var steps = model.Lots.Where(l => l.ReleaseTime < horizon)
            .SelectMany(l => l.Route.Steps.Skip(l.StartStepIndex).Select(s => (Route: l.Route, Step: s))).ToList();

        return model.ToolGroups.Select(g =>
        {
            var tools = model.Tools.Where(t => t.ToolGroupId == g.Id).Select(t => t.Id).ToHashSet();
            var mine = steps.Where(x => x.Step.ToolGroupId == g.Id).Select(x => x.Step).ToList();

            // 배치 장비는 같은 레시피를 최대 배치로 꽉 채워 묶는다고 보고 (실행 횟수 × 공정 시간), 일반 장비는 Lot마다 한 번
            var processLoad = g.IsBatch
                ? steps.Where(x => x.Step.ToolGroupId == g.Id)
                    .GroupBy(x => x.Step.SetupKey ?? $"{x.Route.Id}/{x.Step.Id}")
                    .Aggregate(TimeSpan.Zero, (s, r) => s + r.Max(x => x.Step.ProcessTime) * Math.Ceiling(r.Count() / (double)g.BatchSize))
                : mine.Aggregate(TimeSpan.Zero, (s, x) => s + x.ProcessTime);
            var keyed = mine.Where(s => s.SetupKey is not null).ToList();

            var down = model.Downtimes
                .Where(d => tools.Contains(d.ToolId) && d.Start < horizon)
                .Aggregate(TimeSpan.Zero, (s, d) => s + ((d.End < horizon ? d.End : horizon) - d.Start));

            return new GroupCapacity(
                g.Id, tools.Count, horizon,
                ProcessLoad: processLoad,
                SetupLoadMin: g.SetupTime * keyed.Select(s => s.SetupKey).Distinct().Count(),
                SetupLoadMax: g.SetupTime * keyed.Count,
                Available: horizon * tools.Count - down,
                targetUtilization);
        }).ToList();
    }
}
