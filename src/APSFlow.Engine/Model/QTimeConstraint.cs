namespace APSFlow.Engine.Model;

/// <summary>
/// Q-time(Queue time) 제약 : FromStep이 끝난 뒤 ToStep을 시작하기까지 허용되는 최대 시간.
/// 예) 세정 후 일정 시간 안에 증착하지 않으면 웨이퍼 표면이 산화되어 불량이 될 수 있다.
/// FromStep과 ToStep 사이에 다른 Step이 있어도 된다.
/// </summary>
public sealed class QTimeConstraint
{
    public QTimeConstraint(string fromStepId, string toStepId, TimeSpan limit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fromStepId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toStepId);
        if (limit <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(limit), "Q-time 제한은 0보다 커야 합니다.");

        FromStepId = fromStepId;
        ToStepId = toStepId;
        Limit = limit;
    }

    public string FromStepId { get; }
    public string ToStepId { get; }
    public TimeSpan Limit { get; }

    public override string ToString() => $"{FromStepId} 종료 → {ToStepId} 시작 ≤ {Limit.TotalMinutes:0} min";
}
