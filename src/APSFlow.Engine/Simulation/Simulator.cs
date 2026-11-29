using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;

namespace APSFlow.Engine.Simulation;

/// <summary>
/// 이산 사건 시뮬레이션(DES) 엔진.
/// 시간을 1분씩 흘리는 대신, "일이 일어나는 시각(이벤트)"으로만 건너뛰며 진행한다.
///
/// 이벤트 종류
///   - LotArrived  : Lot이 현재 Step의 장비 그룹 대기열에 도착 (투입 시, 이전 Step 완료 시)
///   - ToolFinished: 장비가 Lot 처리를 마침
///
/// 같은 시각의 이벤트를 모두 처리한 뒤 디스패칭해서, 규칙이 그 시각의 대기열 전체를 보고 고를 수 있게 한다.
/// </summary>
public sealed class Simulator
{
    private abstract record SimEvent;
    private sealed record LotArrived(Lot Lot) : SimEvent;
    private sealed record ToolFinished(Tool Tool, Lot Lot, TimeSpan QueueEntered, TimeSpan Start) : SimEvent;

    private readonly FabModel _model;
    private readonly IDispatchRule _rule;

    public Simulator(FabModel model, IDispatchRule rule)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _rule = rule ?? throw new ArgumentNullException(nameof(rule));
    }

    public SimulationResult Run()
    {
        var errors = _model.Validate();
        if (errors.Count > 0)
            throw new InvalidOperationException("모델 오류:" + Environment.NewLine + string.Join(Environment.NewLine, errors));

        // 원본 모델의 Lot 상태를 바꾸지 않도록 시뮬레이션용 복사본을 쓴다 (여러 번 실행 가능).
        var lots = _model.Lots.Select(l => new Lot(l.Id, l.Route, l.ReleaseTime, l.Priority)).ToList();

        var queues = _model.ToolGroups.ToDictionary(g => g.Id, _ => new List<QueuedLot>());
        var idleTools = _model.ToolGroups.ToDictionary(g => g.Id,
            g => _model.Tools.Where(t => t.ToolGroupId == g.Id).ToList());

        var events = new PriorityQueue<SimEvent, (TimeSpan Time, long Seq)>();
        long seq = 0; // 같은 시각이면 먼저 예약된 이벤트부터
        void Schedule(TimeSpan time, SimEvent e) => events.Enqueue(e, (time, seq++));

        var operations = new List<OperationRecord>();
        var lotResults = new List<LotResult>();
        var waitTotals = lots.ToDictionary(l => l.Id, _ => TimeSpan.Zero);
        var qTimeViolations = new List<QTimeViolation>();

        // Lot별로 각 Step이 끝난 시각 (Q-time 계산용)
        var stepEndTimes = lots.ToDictionary(l => l.Id, _ => new Dictionary<string, TimeSpan>());

        // 이 Lot이 현재 Step을 언제까지 시작해야 하는지 (걸린 Q-time 제약 중 가장 이른 마감)
        TimeSpan? QTimeDeadline(Lot lot)
        {
            var ends = stepEndTimes[lot.Id];
            var deadlines = lot.Route.QTimes
                .Where(q => q.ToStepId == lot.CurrentStep!.Id && ends.ContainsKey(q.FromStepId))
                .Select(q => ends[q.FromStepId] + q.Limit)
                .ToList();
            return deadlines.Count == 0 ? null : deadlines.Min();
        }

        foreach (var lot in lots)
            Schedule(lot.ReleaseTime, new LotArrived(lot));

        while (events.TryPeek(out _, out var next))
        {
            var now = next.Time;
            var touchedGroups = new HashSet<string>();

            // 1) 현재 시각의 이벤트를 모두 처리
            while (events.TryPeek(out _, out var key) && key.Time == now)
            {
                switch (events.Dequeue())
                {
                    case LotArrived(var lot):
                        var groupId = lot.CurrentStep!.ToolGroupId;
                        queues[groupId].Add(new QueuedLot(lot, now, QTimeDeadline(lot)));
                        touchedGroups.Add(groupId);
                        break;

                    case ToolFinished(var tool, var lot, var queueEntered, var start):
                        var step = lot.CurrentStep!;
                        operations.Add(new OperationRecord(lot.Id, step.Id, tool.ToolGroupId, tool.Id, queueEntered, start, now));
                        waitTotals[lot.Id] += start - queueEntered;
                        stepEndTimes[lot.Id][step.Id] = now;

                        idleTools[tool.ToolGroupId].Add(tool);
                        touchedGroups.Add(tool.ToolGroupId);

                        lot.CompleteStep();
                        if (lot.Status == LotStatus.Completed)
                            lotResults.Add(new LotResult(lot.Id, lot.Priority, lot.ReleaseTime, now, waitTotals[lot.Id]));
                        else
                            Schedule(now, new LotArrived(lot)); // 같은 시각에 다음 Step 대기열로 이동
                        break;
                }
            }

            // 2) 변화가 있었던 장비 그룹만 디스패칭 (모델에 등록된 순서대로 → 결과가 항상 같음)
            foreach (var group in _model.ToolGroups.Where(g => touchedGroups.Contains(g.Id)))
                Dispatch(group.Id, now);
        }

        return new SimulationResult(_rule.Name, operations, lotResults,
            _model.Tools.Select(t => (t.Id, t.ToolGroupId)), qTimeViolations);

        void Dispatch(string groupId, TimeSpan now)
        {
            var queue = queues[groupId];
            var idle = idleTools[groupId];

            while (queue.Count > 0 && idle.Count > 0)
            {
                var picked = _rule.Select(queue, now);
                queue.Remove(picked);

                var tool = idle.MinBy(t => t.Id, StringComparer.Ordinal)!; // 빈 장비 중 Id가 빠른 장비
                idle.Remove(tool);

                RecordQTimeViolations(picked.Lot, now);
                picked.Lot.StartProcessing();
                Schedule(now + picked.Lot.CurrentStep!.ProcessTime,
                    new ToolFinished(tool, picked.Lot, picked.ArrivalTime, now));
            }
        }

        // Step을 시작하는 순간, 이 Step에서 끝나는 Q-time 제약을 지켰는지 확인
        void RecordQTimeViolations(Lot lot, TimeSpan start)
        {
            var ends = stepEndTimes[lot.Id];
            foreach (var q in lot.Route.QTimes.Where(q => q.ToStepId == lot.CurrentStep!.Id))
            {
                var actual = start - ends[q.FromStepId];
                if (actual > q.Limit)
                    qTimeViolations.Add(new QTimeViolation(lot.Id, q.FromStepId, q.ToStepId, q.Limit, actual));
            }
        }
    }
}
