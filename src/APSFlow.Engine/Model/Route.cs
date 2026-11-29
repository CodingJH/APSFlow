namespace APSFlow.Engine.Model;

/// <summary>
/// 제품이 거치는 공정 순서.
/// 반도체는 같은 ToolGroup을 여러 번 방문하는 재진입(re-entrant) 흐름이 일반적이므로
/// 같은 ToolGroupId가 여러 Step에 나와도 된다. 단, Step Id는 Route 안에서 고유해야 한다.
/// </summary>
public sealed class Route
{
    public Route(string id, IEnumerable<Step> steps, IEnumerable<QTimeConstraint>? qTimes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(steps);

        var list = steps.ToList();
        if (list.Count == 0)
            throw new ArgumentException("Route에는 Step이 최소 1개 있어야 합니다.", nameof(steps));

        var duplicate = list.GroupBy(s => s.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new ArgumentException($"Step Id '{duplicate.Key}'가 중복되었습니다.", nameof(steps));

        var qTimeList = qTimes?.ToList() ?? [];
        foreach (var q in qTimeList)
        {
            var from = list.FindIndex(s => s.Id == q.FromStepId);
            var to = list.FindIndex(s => s.Id == q.ToStepId);
            if (from < 0 || to < 0)
                throw new ArgumentException($"Q-time ({q})이 Route에 없는 Step을 참조합니다.", nameof(qTimes));
            if (from >= to)
                throw new ArgumentException($"Q-time ({q})의 시작 Step이 끝 Step보다 앞에 있어야 합니다.", nameof(qTimes));
        }

        Id = id;
        Steps = list.AsReadOnly();
        QTimes = qTimeList.AsReadOnly();
    }

    public string Id { get; }
    public IReadOnlyList<Step> Steps { get; }

    /// <summary>이 Route의 Q-time 제약 목록 (없으면 빈 목록).</summary>
    public IReadOnlyList<QTimeConstraint> QTimes { get; }

    /// <summary>모든 Step의 처리 시간 합계 (대기 시간 제외한 이론상 최소 소요 시간).</summary>
    public TimeSpan TotalProcessTime => Steps.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.ProcessTime);

    public override string ToString() => $"{Id} ({Steps.Count} steps)";
}
