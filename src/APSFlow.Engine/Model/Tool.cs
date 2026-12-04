namespace APSFlow.Engine.Model;

/// <summary>
/// 실제 장비 1대. 한 번에 Lot 하나를 처리한다 (배치 그룹의 장비는 같은 레시피의 Lot 여러 개를 함께 처리).
/// </summary>
public sealed class Tool
{
    public Tool(string id, string toolGroupId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolGroupId);
        Id = id;
        ToolGroupId = toolGroupId;
    }

    public string Id { get; }

    /// <summary>이 장비가 속한 ToolGroup의 Id.</summary>
    public string ToolGroupId { get; }

    public override string ToString() => $"{Id} [{ToolGroupId}]";
}
