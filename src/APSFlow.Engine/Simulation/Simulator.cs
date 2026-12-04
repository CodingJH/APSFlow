using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;

namespace APSFlow.Engine.Simulation;

/// <summary>
/// 이산 사건 시뮬레이션(DES) 엔진.
/// 시간을 1분씩 흘리는 대신, "일이 일어나는 시각(이벤트)"으로만 건너뛰며 진행한다.
///
/// 이벤트 종류
///   - LotArrived  : Lot이 현재 Step의 장비 그룹 대기열에 도착 (투입 시, 이전 Step 완료 시)
///   - ToolFinished : 장비가 Lot(배치 장비면 Lot 묶음) 처리를 마침 (셋업이 필요했다면 셋업 + 처리)
///   - ToolUp      : 장비 정지(PM, 고장)가 끝남
///   - Wake        : 다시 배정할 시각이 됨 (배치 장비의 최소 배치 대기 마감, Frozen 작업의 계획 시작 시각)
///
/// 같은 시각의 이벤트를 모두 처리한 뒤 디스패칭해서, 규칙이 그 시각의 대기열 전체를 보고 고를 수 있게 한다.
/// Frozen 구간이 주어지면 이전 계획에서 고정한 작업은 그 장비에서 그 순서대로 먼저 처리한다.
/// </summary>
public sealed class Simulator
{
    private abstract record SimEvent;
    private sealed record LotArrived(Lot Lot) : SimEvent;
    private sealed record ToolFinished(Tool Tool, IReadOnlyList<QueuedLot> Lots, TimeSpan Start, TimeSpan SetupTime,
        DispatchReason? Reason, TimeSpan Interrupted, string? BatchId, bool Frozen) : SimEvent;
    private sealed record ToolUp(Tool Tool) : SimEvent;
    private sealed record Wake(string ToolGroupId) : SimEvent;

    /// <summary>고정된 작업 하나 (배치면 같은 장비·같은 시작의 Lot 여러 개). Start = 확정 계획의 시작 시각 (이보다 앞당기지 않음).</summary>
    private sealed record FrozenEntry(string StepId, IReadOnlyList<string> LotIds, TimeSpan Start);

    private readonly FabModel _model;
    private readonly IDispatchRule _rule;
    private readonly FrozenPlan _frozen;

    public Simulator(FabModel model, IDispatchRule rule, FrozenPlan? frozen = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _rule = rule ?? throw new ArgumentNullException(nameof(rule));
        _frozen = frozen ?? FrozenPlan.None;
    }

    public SimulationResult Run()
    {
        var errors = _model.Validate();
        if (errors.Count > 0)
            throw new InvalidOperationException("모델 오류 :" + Environment.NewLine + string.Join(Environment.NewLine, errors));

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

        var (frozenByTool, frozenKeys) = BuildFrozen(lots);

        var events = new PriorityQueue<SimEvent, (TimeSpan Time, long Seq)>();
        long seq = 0; // 같은 시각이면 먼저 예약된 이벤트부터
        void Schedule(TimeSpan time, SimEvent e) => events.Enqueue(e, (time, seq++));
        var wakes = new HashSet<(string, TimeSpan)>(); // 이미 예약한 Wake (중복 방지)
        void WakeAt(string groupId, TimeSpan at)
        {
            if (wakes.Add((groupId, at)))
                Schedule(at, new Wake(groupId));
        }
        var batchSerial = 0;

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

        var last = TimeSpan.Zero;
        while (true)
        {
            while (events.TryPeek(out _, out var next))
            {
                var now = last = next.Time;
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

                        case Wake(var wakeGroup):
                            touchedGroups.Add(wakeGroup);
                            break;

                        case ToolFinished f:
                            var tool = f.Tool;
                            foreach (var item in f.Lots)
                            {
                                var lot = item.Lot;
                                var step = lot.CurrentStep!;
                                operations.Add(new OperationRecord(lot.Id, step.Id, tool.ToolGroupId, tool.Id, item.ArrivalTime, f.Start, now,
                                    f.SetupTime, f.Reason, f.Interrupted, f.BatchId, f.Lots.Count, f.Frozen));
                                waitTotals[lot.Id] += f.Start - item.ArrivalTime;
                                stepEndTimes[lot.Id][step.Id] = now;

                                lot.CompleteStep();
                                if (lot.Status == LotStatus.Completed)
                                    lotResults.Add(new LotResult(lot.Id, lot.Priority, lot.ReleaseTime, now, waitTotals[lot.Id], lot.DueTime, lot.Route.Id, lot.StartStepIndex));
                                else
                                    Schedule(now, new LotArrived(lot)); // 같은 시각에 다음 Step 대기열로 이동
                            }

                            idleTools[tool.ToolGroupId].Add(tool);
                            idleSince[tool.Id] = now;
                            touchedGroups.Add(tool.ToolGroupId);
                            break;
                    }
                }

                // 2) 변화가 있었던 장비 그룹만 디스패칭 (모델에 등록된 순서대로 → 결과가 항상 같음)
                foreach (var group in _model.ToolGroups.Where(g => touchedGroups.Contains(g.Id)))
                    Dispatch(group.Id, now);
            }

            // 안전장치 : 고정 작업을 끝내 처리할 수 없으면 (예 : 데이터가 바뀌어 순서가 모순) 고정을 풀고 남은 일을 마저 계획한다.
            if (frozenKeys.Count == 0)
                break;
            frozenKeys.Clear();
            foreach (var q in frozenByTool.Values)
                q.Clear();
            foreach (var group in _model.ToolGroups)
                Dispatch(group.Id, last);
            if (events.Count == 0)
                break;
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

                // Frozen : 이 장비에 고정된 다음 작업이 있으면 그 Lot(들)이 모두 도착할 때까지 다른 Lot을 받지 않는다.
                // 확정 계획의 시작 시각보다 앞당기지도 않는다 (현장은 그 시각에 맞춰 준비).
                if (frozenByTool.TryGetValue(tool.Id, out var fixedQueue) && fixedQueue.Count > 0)
                {
                    var entry = fixedQueue.Peek();
                    if (now < entry.Start)
                    {
                        WakeAt(groupId, entry.Start);
                        continue;
                    }
                    var items = entry.LotIds
                        .Select(id => queue.FirstOrDefault(q => q.Lot.Id == id && q.Lot.CurrentStep!.Id == entry.StepId))
                        .ToList();
                    if (items.Any(i => i is null))
                        continue;
                    fixedQueue.Dequeue();
                    foreach (var id in entry.LotIds)
                        frozenKeys.Remove((id, entry.StepId));
                    Start(tool, group, items!, null, now, windows, frozen: true);
                    continue;
                }

                // 다른 장비에 고정된 작업은 후보에서 뺀다
                IReadOnlyList<QueuedLot> candidates = frozenKeys.Count == 0
                    ? queue
                    : queue.Where(q => !frozenKeys.Contains((q.Lot.Id, q.Lot.CurrentStep!.Id))).ToList();

                // 배치 장비 : 최소 배치가 찼거나 최대 대기 시간이 지난 레시피의 Lot만 후보
                if (group.IsBatch)
                {
                    var byRecipe = candidates.GroupBy(q => BatchKey(q.Lot)).ToList();
                    var ready = byRecipe.Where(g => g.Count() >= group.MinBatchSize || now - g.Min(q => q.ArrivalTime) >= group.MaxBatchWait).ToList();
                    foreach (var g in byRecipe.Except(ready))
                    {
                        WakeAt(groupId, g.Min(q => q.ArrivalTime) + group.MaxBatchWait);
                    }
                    candidates = ready.SelectMany(g => g).ToList();
                }

                // 다가오는 PM 전에 끝낼 수 있는 Lot만 후보 (PM은 미리 알고 있는 계획 정지)
                var nextPm = windows.FirstOrDefault(w => w.Kind == DowntimeKind.Scheduled && w.Start >= now);
                if (nextPm is not null)
                    candidates = candidates.Where(q => now + SetupFor(q.Lot, tool) + q.Lot.CurrentStep!.ProcessTime <= nextPm.Start).ToList();
                if (candidates.Count == 0)
                    continue;

                var context = new DispatchContext(now, tool, currentSetup[tool.Id]);
                var (picked, reason) = Select(candidates, context);
                var batch = new List<QueuedLot> { picked };

                // 배치 : 같은 레시피의 Lot을 규칙이 고르는 순서대로 최대 배치 크기까지 채운다
                if (group.IsBatch)
                {
                    var key = BatchKey(picked.Lot);
                    var rest = candidates.Where(q => q != picked && BatchKey(q.Lot) == key).ToList();
                    while (batch.Count < group.BatchSize && rest.Count > 0)
                    {
                        var (more, _) = Select(rest, context);
                        batch.Add(more);
                        rest.Remove(more);
                    }
                }

                Start(tool, group, batch, reason, now, windows, frozen: false);
            }
        }

        (QueuedLot, DispatchReason?) Select(IReadOnlyList<QueuedLot> candidates, DispatchContext context) =>
            _rule is IExplainingDispatchRule explaining
                ? explaining.SelectWithReason(candidates, context)
                : (_rule.Select(candidates, context), null);

        void Start(Tool tool, ToolGroup group, IReadOnlyList<QueuedLot> batch, DispatchReason? reason, TimeSpan now,
            List<Downtime> windows, bool frozen)
        {
            var lead = batch[0].Lot;
            foreach (var item in batch)
                queues[group.Id].Remove(item);
            idleTools[group.Id].Remove(tool);

            var setupTime = SetupFor(lead, tool);
            if (lead.CurrentStep!.SetupKey is { } setupKey)
                currentSetup[tool.Id] = setupKey;

            // 배치는 Lot 수와 상관없이 한 번 처리 (묶인 Lot 중 가장 긴 공정 시간)
            var processTime = batch.Max(q => q.Lot.CurrentStep!.ProcessTime);

            // 고장(비계획 정지)이 끼면 그만큼 멈췄다가 이어서 처리
            var breakdowns = windows.Where(w => w.Kind == DowntimeKind.Unscheduled).ToList();
            var processStart = Advance(now, setupTime, breakdowns);
            var finish = Advance(now, setupTime + processTime, breakdowns);
            var interrupted = finish - now - setupTime - processTime;

            // 셋업이 끝난 뒤 실제 공정이 시작되는 시각 기준으로 Q-time을 확인
            foreach (var item in batch)
            {
                RecordQTimeViolations(item.Lot, processStart);
                item.Lot.StartProcessing();
            }
            var batchId = group.IsBatch ? $"{tool.Id}-B{++batchSerial:000}" : null;
            Schedule(finish, new ToolFinished(tool, batch, now, setupTime, reason, interrupted, batchId, frozen));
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

    /// <summary>배치로 함께 넣을 수 있는 Lot인지 가르는 레시피 : Step의 SetupKey, 없으면 같은 Route의 같은 Step.</summary>
    public static string BatchKey(Lot lot) => lot.CurrentStep!.SetupKey ?? $"{lot.Route.Id}/{lot.CurrentStep.Id}";

    /// <summary>
    /// 고정 작업을 장비별 순서 큐로 만든다. 이 모델에 맞지 않는 작업(없는 Lot·장비, 이미 지난 Step, 다른 장비 그룹)은 버린다.
    /// 같은 장비·같은 시작 시각의 작업은 한 배치로 묶는다.
    /// </summary>
    private (Dictionary<string, Queue<FrozenEntry>>, HashSet<(string, string)>) BuildFrozen(IReadOnlyList<Lot> lots)
    {
        var byTool = new Dictionary<string, Queue<FrozenEntry>>();
        var keys = new HashSet<(string, string)>();
        if (_frozen.Operations.Count == 0)
            return (byTool, keys);

        var lotById = lots.ToDictionary(l => l.Id);
        var tools = _model.Tools.ToDictionary(t => t.Id);
        var valid = _frozen.Operations.Where(o =>
        {
            if (!lotById.TryGetValue(o.LotId, out var lot) || !tools.TryGetValue(o.ToolId, out var tool))
                return false;
            var index = lot.Route.Steps.ToList().FindIndex(s => s.Id == o.StepId);
            return index >= lot.StartStepIndex && lot.Route.Steps[index].ToolGroupId == tool.ToolGroupId;
        });

        foreach (var g in valid.GroupBy(o => (o.ToolId, o.Start, o.StepId)).OrderBy(g => g.Key.Start).ThenBy(g => g.Key.ToolId, StringComparer.Ordinal))
        {
            var ids = g.Select(o => o.LotId).Where(id => keys.Add((id, g.Key.StepId))).ToList();
            if (ids.Count == 0)
                continue;
            if (!byTool.TryGetValue(g.Key.ToolId, out var q))
                byTool[g.Key.ToolId] = q = new Queue<FrozenEntry>();
            q.Enqueue(new FrozenEntry(g.Key.StepId, ids, g.Key.Start));
        }
        return (byTool, keys);
    }

    /// <summary>
    /// start부터 work만큼 일했을 때 끝나는 시각. 고장 구간 동안에는 일이 멈춘다.
    /// (예 : 10분에 시작, 일 30분, 20~35분 고장 → 10~20분 일하고 35분부터 나머지 20분 → 55분)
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
