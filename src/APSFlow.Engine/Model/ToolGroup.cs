namespace APSFlow.Engine.Model;

/// <summary>
/// 같은 공정을 수행할 수 있는 장비들의 묶음 (예 : 포토 장비 그룹).
/// Step은 특정 장비가 아니라 ToolGroup을 지정하고, 그 그룹의 장비 중 하나가 Lot을 처리한다.
/// </summary>
public sealed class ToolGroup
{
    /// <param name="batchSize">배치 장비(Furnace 등)가 한 번에 넣을 수 있는 최대 Lot 수. 1이면 일반 장비 (Lot 1개씩).</param>
    /// <param name="minBatchSize">배치를 시작하는 최소 Lot 수. 모자라면 maxBatchWait까지 Lot이 더 오기를 기다린다.</param>
    /// <param name="maxBatchWait">최소 배치가 안 채워져도, 가장 먼저 온 Lot이 이만큼 기다렸으면 있는 Lot만으로 시작한다.</param>
    public ToolGroup(string id, string name, TimeSpan? setupTime = null,
        int batchSize = 1, int minBatchSize = 1, TimeSpan? maxBatchWait = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (setupTime < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(setupTime), "셋업 시간은 0 이상이어야 합니다.");
        if (batchSize < 1)
            throw new ArgumentOutOfRangeException(nameof(batchSize), "배치 크기는 1 이상이어야 합니다.");
        if (minBatchSize < 1 || minBatchSize > batchSize)
            throw new ArgumentOutOfRangeException(nameof(minBatchSize), "최소 배치는 1 이상, 최대 배치 이하여야 합니다.");
        if (maxBatchWait < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maxBatchWait), "최대 대기 시간은 0 이상이어야 합니다.");

        Id = id;
        Name = name;
        SetupTime = setupTime ?? TimeSpan.Zero;
        BatchSize = batchSize;
        MinBatchSize = minBatchSize;
        MaxBatchWait = maxBatchWait ?? TimeSpan.Zero;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>
    /// 장비의 셋업 상태(레시피, 레티클 등)를 바꿀 때 드는 시간. 0이면 셋업이 없는 그룹.
    /// </summary>
    public TimeSpan SetupTime { get; }

    /// <summary>
    /// 한 번에 처리하는 최대 Lot 수. 1보다 크면 배치 장비 : 같은 레시피(Step의 SetupKey, 없으면 같은 Route·Step)의
    /// Lot을 묶어 함께 넣고, 처리 시간은 Lot 수와 상관없이 한 번 (묶인 Lot 중 가장 긴 공정 시간).
    /// </summary>
    public int BatchSize { get; }

    /// <summary>배치를 시작하는 최소 Lot 수 (1이면 기다리지 않음).</summary>
    public int MinBatchSize { get; }

    /// <summary>최소 배치를 채우려고 기다리는 최대 시간 (가장 먼저 대기열에 온 Lot 기준).</summary>
    public TimeSpan MaxBatchWait { get; }

    public bool IsBatch => BatchSize > 1;

    /// <summary>같은 설정에 다른 이름·셋업 시간·배치 설정을 적용한 복사본 (What-if 시나리오용).</summary>
    public ToolGroup With(TimeSpan? setupTime = null, int? batchSize = null) =>
        new(Id, Name, setupTime ?? SetupTime, batchSize ?? BatchSize,
            Math.Min(MinBatchSize, batchSize ?? BatchSize), MaxBatchWait);

    public override string ToString() => $"{Id} ({Name})";
}
