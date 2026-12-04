namespace APSFlow.Engine.Model;

public enum LotStatus
{
    /// <summary>현재 Step의 장비를 기다리는 중.</summary>
    Waiting,

    /// <summary>장비에서 처리 중.</summary>
    Processing,

    /// <summary>모든 Step을 마침.</summary>
    Completed,
}

/// <summary>
/// 함께 이동하는 웨이퍼 묶음. 시뮬레이션 중 Route를 따라 한 Step씩 진행한다.
/// 시간은 시뮬레이션 시작 시점부터의 경과 시간(TimeSpan)으로 표현한다.
/// </summary>
public sealed class Lot
{
    /// <param name="startStepIndex">
    /// 이미 공장 안에서 진행 중인 Lot(MES 재공, WIP)이면 지금 기다리고 있는 Step의 순번(0부터).
    /// 새로 투입하는 Lot은 0. 시뮬레이션은 이 Step부터 남은 공정만 진행한다.
    /// </param>
    public Lot(string id, Route route, TimeSpan releaseTime, int priority = 0, TimeSpan? dueTime = null, int startStepIndex = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(route);
        if (releaseTime < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(releaseTime), "투입 시간은 0 이상이어야 합니다.");
        if (dueTime < releaseTime)
            throw new ArgumentOutOfRangeException(nameof(dueTime), "납기는 투입 시간 이후여야 합니다.");
        if (startStepIndex < 0 || startStepIndex >= route.Steps.Count)
            throw new ArgumentOutOfRangeException(nameof(startStepIndex), "시작 Step 순번이 Route 범위를 벗어났습니다.");

        Id = id;
        Route = route;
        ReleaseTime = releaseTime;
        Priority = priority;
        DueTime = dueTime;
        StartStepIndex = startStepIndex;
        CurrentStepIndex = startStepIndex;
    }

    public string Id { get; }
    public Route Route { get; }

    /// <summary>계획 시작 시점에 Lot이 기다리고 있는 Step 순번 (새 Lot은 0).</summary>
    public int StartStepIndex { get; }

    /// <summary>계획 시작 전에 이미 공장 안에서 진행 중이던 Lot(재공)인지.</summary>
    public bool IsWip => StartStepIndex > 0;

    /// <summary>시뮬레이션용 새 복사본 (처음 상태 : 시작 Step에서 대기).</summary>
    public Lot Clone() => new(Id, Route, ReleaseTime, Priority, DueTime, StartStepIndex);

    /// <summary>Lot이 공장에 투입되는 시각 (재공 Lot은 계획 시작 시각 0).</summary>
    public TimeSpan ReleaseTime { get; }

    /// <summary>값이 클수록 우선순위가 높다.</summary>
    public int Priority { get; }

    /// <summary>납기 (완료해야 하는 시각). null이면 납기 없음.</summary>
    public TimeSpan? DueTime { get; }

    /// <summary>모든 Step의 처리 시간 합 (대기 없이 흘렀을 때의 최소 Cycle Time, Raw Process Time).</summary>
    public TimeSpan RawProcessTime => Route.Steps.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.ProcessTime);

    /// <summary>현재 Step을 포함해 남은 처리 시간 합.</summary>
    public TimeSpan RemainingProcessTime => Status == LotStatus.Completed
        ? TimeSpan.Zero
        : Route.Steps.Skip(CurrentStepIndex).Aggregate(TimeSpan.Zero, (sum, s) => sum + s.ProcessTime);

    public int CurrentStepIndex { get; private set; }
    public LotStatus Status { get; private set; } = LotStatus.Waiting;

    /// <summary>현재 진행할 Step. 완료된 Lot이면 null.</summary>
    public Step? CurrentStep => Status == LotStatus.Completed ? null : Route.Steps[CurrentStepIndex];

    /// <summary>현재 Step의 처리를 시작한다.</summary>
    public void StartProcessing()
    {
        if (Status != LotStatus.Waiting)
            throw new InvalidOperationException($"Lot {Id}은(는) {Status} 상태라 처리를 시작할 수 없습니다.");
        Status = LotStatus.Processing;
    }

    /// <summary>현재 Step을 마치고 다음 Step으로 넘어간다. 마지막 Step이면 Completed가 된다.</summary>
    public void CompleteStep()
    {
        if (Status != LotStatus.Processing)
            throw new InvalidOperationException($"Lot {Id}은(는) {Status} 상태라 Step을 완료할 수 없습니다.");

        CurrentStepIndex++;
        Status = CurrentStepIndex >= Route.Steps.Count ? LotStatus.Completed : LotStatus.Waiting;
    }

    public override string ToString() => $"{Id} [{Status}, step {CurrentStepIndex + 1}/{Route.Steps.Count}]";
}
