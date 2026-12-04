namespace APSFlow.Engine.Model;

public enum DowntimeKind
{
    /// <summary>계획 정지 (PM, 예방 정비). 미리 알고 있으므로 PM 전에 끝낼 수 없는 Lot은 시작하지 않는다.</summary>
    Scheduled,

    /// <summary>비계획 정지 (고장). 예측할 수 없으므로 처리 중이던 Lot은 고장 동안 멈췄다가 이어서 처리된다.</summary>
    Unscheduled,
}

/// <summary>
/// 장비 정지 구간 : 장비 ToolId가 Start부터 Duration 동안 Lot을 처리할 수 없다.
/// E10 상태로는 Scheduled → 계획 정지, Unscheduled → 비계획 정지로 집계된다.
/// </summary>
public sealed record Downtime
{
    /// <param name="note">정지 사유 (예 : "반납", "MES 고장 보고"). 화면 표시용이며 계산에는 쓰지 않는다.</param>
    public Downtime(string toolId, TimeSpan start, TimeSpan duration, DowntimeKind kind = DowntimeKind.Scheduled, string? note = null)
    {
        Note = string.IsNullOrWhiteSpace(note) ? null : note;
        ArgumentException.ThrowIfNullOrWhiteSpace(toolId);
        if (start < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(start), "정지 시작은 0 이상이어야 합니다.");
        if (duration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration), "정지 시간은 0보다 커야 합니다.");

        ToolId = toolId;
        Start = start;
        Duration = duration;
        Kind = kind;
    }

    public string ToolId { get; }
    public TimeSpan Start { get; }
    public TimeSpan Duration { get; }
    public DowntimeKind Kind { get; }
    public TimeSpan End => Start + Duration;
    public string? Note { get; }

    /// <summary>짧은 표시 이름 (Gantt 막대 글자).</summary>
    public string ShortLabel => Note ?? (Kind == DowntimeKind.Scheduled ? "PM" : "고장");

    public string Label => (Kind == DowntimeKind.Scheduled ? "PM (계획 정지)" : "고장 (비계획 정지)") + (Note is null ? "" : $" · {Note}");
}
