namespace APSFlow.Engine.Model;

/// <summary>
/// 같은 공정을 수행할 수 있는 장비들의 묶음 (예: 포토 장비 그룹).
/// Step은 특정 장비가 아니라 ToolGroup을 지정하고, 그 그룹의 장비 중 하나가 Lot을 처리한다.
/// </summary>
public sealed class ToolGroup
{
    public ToolGroup(string id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name;
    }

    public string Id { get; }
    public string Name { get; }

    public override string ToString() => $"{Id} ({Name})";
}
