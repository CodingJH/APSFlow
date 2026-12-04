namespace APSFlow.Engine.Dispatching;

/// <summary>
/// 디스패칭 요인(Factor) : 대기열의 각 Lot에 0~1 점수를 매긴다 (1에 가까울수록 먼저 처리하고 싶은 Lot).
/// 가중합 규칙(<see cref="WeightedRule"/>)은 요인 점수 × 가중치의 합이 가장 큰 Lot을 고른다.
/// 점수를 0~1로 맞춰 두면 서로 단위가 다른 기준(분, 우선순위, 셋업 여부)을 한 식으로 더할 수 있다.
/// </summary>
public interface IDispatchFactor
{
    /// <summary>짧은 영문 코드 (사유 코드, 가중치 키로 사용).</summary>
    string Id { get; }

    /// <summary>화면 표시용 이름.</summary>
    string Name { get; }

    /// <summary>대기열 각 Lot의 점수 (queue와 같은 순서, 0~1).</summary>
    double[] Score(IReadOnlyList<QueuedLot> queue, DispatchContext context);
}

/// <summary>기본 제공 요인 모음.</summary>
public static class DispatchFactors
{
    public static readonly IDispatchFactor Wait = new WaitFactor();
    public static readonly IDispatchFactor Priority = new PriorityFactor();
    public static readonly IDispatchFactor Setup = new SetupFactor();
    public static readonly IDispatchFactor QTime = new QTimeFactor();
    public static readonly IDispatchFactor ShortProcess = new ShortProcessFactor();
    public static readonly IDispatchFactor DueDate = new DueDateFactor();

    public static IReadOnlyList<IDispatchFactor> All { get; } = [Wait, Priority, Setup, QTime, ShortProcess, DueDate];

    public static IDispatchFactor Get(string id) =>
        All.FirstOrDefault(f => f.Id == id) ?? throw new ArgumentException($"알 수 없는 요인 : {id}", nameof(id));

    /// <summary>오래 기다린 Lot일수록 높음 (FIFO 성향). 대기열 안에서 가장 오래 기다린 Lot = 1.</summary>
    private sealed class WaitFactor : IDispatchFactor
    {
        public string Id => "WAIT";
        public string Name => "대기 시간";

        public double[] Score(IReadOnlyList<QueuedLot> queue, DispatchContext ctx)
        {
            var waits = queue.Select(q => (ctx.Now - q.ArrivalTime).TotalMinutes).ToArray();
            var max = waits.Max();
            return waits.Select(w => max <= 0 ? 1.0 : w / max).ToArray();
        }
    }

    /// <summary>우선순위가 높을수록 높음 (Hot Lot = 1).</summary>
    private sealed class PriorityFactor : IDispatchFactor
    {
        public string Id => "PRIORITY";
        public string Name => "우선순위";

        public double[] Score(IReadOnlyList<QueuedLot> queue, DispatchContext ctx)
        {
            var max = queue.Max(q => q.Lot.Priority);
            return queue.Select(q => max <= 0 ? 0.0 : Math.Max(0, q.Lot.Priority) / (double)max).ToArray();
        }
    }

    /// <summary>장비의 현재 셋업 그대로 처리할 수 있으면 1 (셋업 교체 회피).</summary>
    private sealed class SetupFactor : IDispatchFactor
    {
        public string Id => "SETUP";
        public string Name => "동일 셋업";

        public double[] Score(IReadOnlyList<QueuedLot> queue, DispatchContext ctx) =>
            queue.Select(q =>
            {
                var key = q.Lot.CurrentStep!.SetupKey;
                return key is null || key == ctx.CurrentSetupKey ? 1.0 : 0.0;
            }).ToArray();
    }

    /// <summary>
    /// Q-time 마감이 임박할수록 높음. 남은 여유가 0 이하면 1, Horizon 이상이면 0, 그 사이는 선형.
    /// Q-time 제약이 없는 Lot은 0.
    /// </summary>
    private sealed class QTimeFactor : IDispatchFactor
    {
        private static readonly TimeSpan Horizon = TimeSpan.FromMinutes(60);
        public string Id => "QTIME";
        public string Name => "Q-time 임박";

        public double[] Score(IReadOnlyList<QueuedLot> queue, DispatchContext ctx) =>
            queue.Select(q => q.QTimeDeadline is { } d ? Urgency(d - ctx.Now, Horizon) : 0.0).ToArray();
    }

    /// <summary>이번 Step 처리 시간이 짧을수록 높음 (SPT 성향). 가장 짧은 Lot = 1.</summary>
    private sealed class ShortProcessFactor : IDispatchFactor
    {
        public string Id => "SPT";
        public string Name => "짧은 공정";

        public double[] Score(IReadOnlyList<QueuedLot> queue, DispatchContext ctx)
        {
            var times = queue.Select(q => q.Lot.CurrentStep!.ProcessTime.TotalMinutes).ToArray();
            var min = times.Min();
            return times.Select(t => min / t).ToArray();
        }
    }

    /// <summary>
    /// 납기 여유(Slack)가 적을수록 높음. Slack = 납기 − 현재 − 남은 처리 시간.
    /// Slack이 0 이하(이대로면 지연)면 1, Horizon 이상이면 0. 납기가 없는 Lot은 0.
    /// </summary>
    private sealed class DueDateFactor : IDispatchFactor
    {
        private static readonly TimeSpan Horizon = TimeSpan.FromMinutes(480);
        public string Id => "DUE";
        public string Name => "납기 여유";

        public double[] Score(IReadOnlyList<QueuedLot> queue, DispatchContext ctx) =>
            queue.Select(q => q.Lot.DueTime is { } due
                ? Urgency(due - ctx.Now - q.Lot.RemainingProcessTime, Horizon)
                : 0.0).ToArray();
    }

    /// <summary>여유 시간 → 긴급도 (여유 ≤ 0 → 1, 여유 ≥ horizon → 0).</summary>
    private static double Urgency(TimeSpan slack, TimeSpan horizon) =>
        Math.Clamp(1 - slack / horizon, 0, 1);
}
