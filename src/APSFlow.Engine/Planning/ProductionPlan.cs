using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Planning;

/// <summary>구간(버킷) 하나의 계획 수치.</summary>
/// <param name="In">이 구간에 투입되는 Lot 수.</param>
/// <param name="Out">이 구간에 완료(출하)되는 Lot 수.</param>
/// <param name="Moves">이 구간에 끝나는 Step 수 (공정 진행량, Move).</param>
/// <param name="WipAtEnd">구간이 끝나는 시점의 재공(WIP) : 투입됐지만 아직 완료되지 않은 Lot 수.</param>
/// <param name="MovesByGroup">장비 그룹별 Move.</param>
public sealed record PlanBucket(
    int Index, TimeSpan Start, TimeSpan End,
    int In, int Out, int Moves, int WipAtEnd,
    IReadOnlyDictionary<string, int> MovesByGroup);

/// <summary>Lot 하나의 납기 약속(Commit) : 예상 완료 시각과 납기를 비교한다.</summary>
public sealed record LotCommit(string LotId, string RouteId, int Priority, TimeSpan Release, TimeSpan? Due, TimeSpan ExpectedCompletion)
{
    /// <summary>납기 대비 여유 (양수 = 여유, 음수 = 지연). 납기가 없으면 null.</summary>
    public TimeSpan? Margin => Due - ExpectedCompletion;
}

/// <summary>
/// 동기화된 계획(Synchronized Plan) : 하나의 시뮬레이션 결과에서
///   - 작업 계획 (설비별 Lot 작업 순서 = Gantt, <see cref="SimulationResult.Operations"/>)
///   - 생산 계획 (구간별 투입/산출/재공, 그룹별 Move)
///   - 납기 약속 (Lot별 예상 완료 vs 납기)
/// 을 함께 만든다. 계획과 작업 일정이 같은 모델·같은 실행에서 나오므로 서로 어긋나지 않는다.
/// </summary>
public sealed class ProductionPlan
{
    private ProductionPlan(TimeSpan bucketSize, IReadOnlyList<PlanBucket> buckets, IReadOnlyList<LotCommit> commits)
    {
        BucketSize = bucketSize;
        Buckets = buckets;
        Commits = commits;
    }

    public TimeSpan BucketSize { get; }
    public IReadOnlyList<PlanBucket> Buckets { get; }

    /// <summary>계획 시작 시점의 재공(이미 공장 안에 있던 Lot 수).</summary>
    public int InitialWip { get; private init; }
    public IReadOnlyList<LotCommit> Commits { get; }

    /// <summary>시뮬레이션 결과를 bucketSize(예 : 4시간 = 반 Shift) 단위 계획으로 묶는다.</summary>
    public static ProductionPlan From(SimulationResult result, TimeSpan bucketSize)
    {
        if (bucketSize <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(bucketSize));

        var count = Math.Max(1, (int)Math.Ceiling(result.Makespan / bucketSize));
        int BucketOf(TimeSpan t) => Math.Min(count - 1, (int)(t / bucketSize));
        var groups = result.Tools.Select(t => t.ToolGroupId).Distinct().ToList();

        var buckets = new List<PlanBucket>();
        for (var b = 0; b < count; b++)
        {
            var start = bucketSize * b;
            var end = bucketSize * (b + 1);
            var ops = result.Operations.Where(o => BucketOf(o.End) == b).ToList();
            buckets.Add(new PlanBucket(
                b, start, end,
                In: result.Lots.Count(l => !l.IsWip && BucketOf(l.ReleaseTime) == b), // 재공 Lot은 이미 투입된 상태
                Out: result.Lots.Count(l => BucketOf(l.CompletionTime) == b),
                Moves: ops.Count,
                WipAtEnd: result.Lots.Count(l => l.ReleaseTime < end && l.CompletionTime > end),
                MovesByGroup: groups.ToDictionary(g => g, g => ops.Count(o => o.ToolGroupId == g))));
        }

        var commits = result.Lots
            .OrderBy(l => l.ReleaseTime).ThenBy(l => l.LotId, StringComparer.Ordinal)
            .Select(l => new LotCommit(l.LotId, l.RouteId, l.Priority, l.ReleaseTime, l.DueTime, l.CompletionTime))
            .ToList();

        return new ProductionPlan(bucketSize, buckets, commits) { InitialWip = result.Lots.Count(l => l.IsWip) };
    }
}
