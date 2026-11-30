using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;

namespace APSFlow.Engine.Simulation;

/// <summary>
/// 이산 사건 시뮬레이션(DES) 엔진.
/// 시간을 1분씩 흘리는 대신, "일이 일어나는 시각(이벤트)"으로만 건너뛰며 진행한다.
///
/// 이벤트 종류
///   - LotArrived  : Lot이 현재 Step의 장비 그룹 대기열에 도착 (투입 시, 이전 Step 완료 시)
///   - ToolFinished: 장비가 Lot 처리를 마침 (셋업이 필요했다면 셋업 + 처리)
///
/// 같은 시각의 이벤트를 모두 처리한 뒤 디스패칭해서, 규칙이 그 시각의 대기열 전체를 보고 고를 수 있게 한다.
/// </summary>
public sealed class Simulator
{
    private abstract record SimEvent;
    private sealed record LotArrived(Lot Lot) : SimEvent;
    private sealed record ToolFinished(Tool Tool, Lot Lot, TimeSpan QueueEntered, TimeSpan Start, TimeSpan SetupTime, DispatchReason? Reason, TimeSpan Interrupted) : SimEvent;
    private sealed record ToolUp(Tool Tool) : SimEvent;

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
        var lots = _model.Lots.Select(l => l.Clone()).ToList();

        var groups = _model.ToolGroups.ToDictionary(g => g.Id);
        var queues = _model.ToolGroups.ToDictionary(g => g.Id, _ => new List<QueuedLot>());
        var currentSetup = _model.Tools.ToDictionary(t => t.Id, _ => (string?)null); // 처음엔 셋업 없음
        var idleTools = _model.ToolGroups.ToDictionary(g => g.Id,
            g => _model.Tools.Where(t => t.ToolGroupId == g.Id).ToList());
        var idleSince = _model.Tools.ToDictionary(t => t.Id, _ => TimeSpan.Zero); // 장비가 마지막으로 비게 된 시각

        // 장비별 정지 구간 (시작 순)
        var downtimes = _model.Tools.ToDictionary(t => t.Id,
            t => _model.Downtimes.Where(d => d.ToolId == t.Id).OrderBy(d => d.Start).ToList());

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
        foreach (var d in _model.Downtimes)
            Schedule(d.End, new ToolUp(_model.Tools.First(t => t.Id == d.ToolId)));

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

                    case ToolUp(var upTool):
                        touchedGroups.Add(upTool.ToolGroupId);
                        break;

                    case ToolFinished(var tool, var lot, var queueEntered, var start, var setupTime, var reason, var interrupted):
                        var step = lot.CurrentStep!;
                        operations.Add(new OperationRecord(lot.Id, step.Id, tool.ToolGroupId, tool.Id, queueEntered, start, now, setupTime, reason, interrupted));
                        waitTotals[lot.Id] += start - queueEntered;
                        stepEndTimes[lot.Id][step.Id] = now;

                        idleTools[tool.ToolGroupId].Add(tool);
                        idleSince[tool.Id] = now;
                        touchedGroups.Add(tool.ToolGroupId);

                        lot.CompleteStep();
                        if (lot.Status == LotStatus.Completed)
                            lotResults.Add(new LotResult(lot.Id, lot.Priority, lot.ReleaseTime, now, waitTotals[lot.Id], lot.DueTime, lot.Route.Id, lot.StartStepIndex));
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
            _model.Tools.Select(t => (t.Id, t.ToolGroupId)), qTimeViolations, _model.Downtimes);

        // 빈 장비가 하나씩 규칙에게 "내가 다음에 처리할 Lot"을 묻는다.
        // 가장 오래 쉰 장비부터 묻는다 (같으면 Id 순) → 같은 그룹 장비들에 일이 고르게 나뉜다.
        void Dispatch(string groupId, TimeSpan now)
        {
            var group = groups[groupId];
            var queue = queues[groupId];
            var idle = idleTools[groupId];

            foreach (var tool in idle.OrderBy(t => idleSince[t.Id]).ThenBy(t => t.Id, StringComparer.Ordinal).ToList())
            {
                if (queue.Count == 0)
                    break;

                var windows = downtimes[tool.Id];
                if (windows.Any(w => w.Start <= now && now < w.End))
                    continue; // 정지 중 → ToolUp 이벤트 때 다시 디스패칭

                // 다가오는 PM 전에 끝낼 수 있는 Lot만 후보 (PM은 미리 알고 있는 계획 정지)
                IReadOnlyList<QueuedLot> candidates = queue;
                var nextPm = windows.FirstOrDefault(w => w.Kind == DowntimeKind.Scheduled && w.Start >= now);
                if (nextPm is not null)
                {
                    candidates = queue.Where(q => now + SetupFor(q.Lot, tool) + q.Lot.CurrentStep!.ProcessTime <= nextPm.Start).ToList();
                    if (candidates.Count == 0)
                        continue;
                }

                var context = new DispatchContext(now, tool, currentSetup[tool.Id]);
                DispatchReason? reason = null;
                QueuedLot picked;
                if (_rule is IExplainingDispatchRule explaining)
                    (picked, reason) = explaining.SelectWithReason(candidates, context);
                else
                    picked = _rule.Select(candidates, context);
                queue.Remove(picked);
                idle.Remove(tool);

                var step = picked.Lot.CurrentStep!;
                var setupTime = SetupFor(picked.Lot, tool);
                if (step.SetupKey is not null)
                    currentSetup[tool.Id] = step.SetupKey;

                // 고장(비계획 정지)이 끼면 그만큼 멈췄다가 이어서 처리
                var breakdowns = windows.Where(w => w.Kind == DowntimeKind.Unscheduled).ToList();
                var processStart = Advance(now, setupTime, breakdowns);
                var finish = Advance(now, setupTime + step.ProcessTime, breakdowns);
                var interrupted = finish - now - setupTime - step.ProcessTime;

                // 셋업이 끝난 뒤 실제 공정이 시작되는 시각 기준으로 Q-time을 확인
                RecordQTimeViolations(picked.Lot, processStart);
                picked.Lot.StartProcessing();
                Schedule(finish, new ToolFinished(tool, picked.Lot, picked.ArrivalTime, now, setupTime, reason, interrupted));
            }
        }

        TimeSpan SetupFor(Lot lot, Tool tool)
        {
            var key = lot.CurrentStep!.SetupKey;
            return key is not null && key != currentSetup[tool.Id] ? groups[tool.ToolGroupId].SetupTime : TimeSpan.Zero;
        }

        // Step을 시작하는 순간, 이 Step에서 끝나는 Q-time 제약을 지켰는지 확인
        // (재공 Lot이 계획 시작 전에 끝낸 Step에서 시작하는 Q-time은 끝난 시각을 모르므로 확인하지 않는다)
        void RecordQTimeViolations(Lot lot, TimeSpan start)
        {
            var ends = stepEndTimes[lot.Id];
            foreach (var q in lot.Route.QTimes.Where(q => q.ToStepId == lot.CurrentStep!.Id && ends.ContainsKey(q.FromStepId)))
            {
                var actual = start - ends[q.FromStepId];
                if (actual > q.Limit)
                    qTimeViolations.Add(new QTimeViolation(lot.Id, q.FromStepId, q.ToStepId, q.Limit, actual));
            }
        }
    }

    /// <summary>
    /// start부터 work만큼 일했을 때 끝나는 시각. 고장 구간 동안에는 일이 멈춘다.
    /// (예: 10분에 시작, 일 30분, 20~35분 고장 → 10~20분 일하고 35분부터 나머지 20분 → 55분)
    /// </summary>
    internal static TimeSpan Advance(TimeSpan start, TimeSpan work, IReadOnlyList<Downtime> breakdowns)
    {
        var cursor = start;
        var remaining = work;
        foreach (var w in breakdowns.Where(w => w.End > start).OrderBy(w => w.Start))
        {
            if (w.Start >= cursor + remaining)
                break;
            if (w.Start > cursor)
                remaining -= w.Start - cursor;
            cursor = w.End > cursor ? w.End : cursor;
        }
        return cursor + remaining;
    }
}
