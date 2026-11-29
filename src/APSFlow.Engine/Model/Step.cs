namespace APSFlow.Engine.Model;

/// <summary>
/// Route 안의 공정 단계 하나. "어느 장비 그룹에서, 얼마 동안 처리하는가"를 정의한다.
/// </summary>
public sealed class Step
{
    public Step(string id, string toolGroupId, TimeSpan processTime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolGroupId);
        if (processTime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(processTime), "처리 시간은 0보다 커야 합니다.");

        Id = id;
        ToolGroupId = toolGroupId;
        ProcessTime = processTime;
    }

    public string Id { get; }

    /// <summary>이 단계를 처리할 수 있는 ToolGroup의 Id.</summary>
    public string ToolGroupId { get; }

    /// <summary>Lot 하나를 처리하는 데 걸리는 시간.</summary>
    public TimeSpan ProcessTime { get; }

    public override string ToString() => $"{Id} @ {ToolGroupId} ({ProcessTime.TotalMinutes:0} min)";
}
