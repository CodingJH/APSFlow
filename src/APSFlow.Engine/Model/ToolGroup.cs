namespace APSFlow.Engine.Model;

/// <summary>
/// 같은 공정을 수행할 수 있는 장비들의 묶음 (예: 포토 장비 그룹).
/// Step은 특정 장비가 아니라 ToolGroup을 지정하고, 그 그룹의 장비 중 하나가 Lot을 처리한다.
/// </summary>
public sealed class ToolGroup
{
    public ToolGroup(string id, string name, TimeSpan? setupTime = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (setupTime < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(setupTime), "셋업 시간은 0 이상이어야 합니다.");

        Id = id;
        Name = name;
        SetupTime = setupTime ?? TimeSpan.Zero;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>
    /// 장비의 셋업 상태(레시피, 레티클 등)를 바꿀 때 드는 시간. 0이면 셋업이 없는 그룹.
    /// </summary>
    public TimeSpan SetupTime { get; }

    public override string ToString() => $"{Id} ({Name})";
}
