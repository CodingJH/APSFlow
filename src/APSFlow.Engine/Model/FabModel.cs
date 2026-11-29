namespace APSFlow.Engine.Model;

/// <summary>
/// 시뮬레이션에 필요한 공장 데이터 전체 (장비 그룹, 장비, Route, Lot).
/// Validate()로 서로의 참조가 올바른지 시뮬레이션 전에 확인한다.
/// </summary>
public sealed class FabModel
{
    public List<ToolGroup> ToolGroups { get; } = [];
    public List<Tool> Tools { get; } = [];
    public List<Route> Routes { get; } = [];
    public List<Lot> Lots { get; } = [];

    /// <summary>문제 목록을 돌려준다. 비어 있으면 정상.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        AddDuplicateErrors(errors, "ToolGroup", ToolGroups.Select(g => g.Id));
        AddDuplicateErrors(errors, "Tool", Tools.Select(t => t.Id));
        AddDuplicateErrors(errors, "Route", Routes.Select(r => r.Id));
        AddDuplicateErrors(errors, "Lot", Lots.Select(l => l.Id));

        var groupIds = ToolGroups.Select(g => g.Id).ToHashSet();

        foreach (var tool in Tools.Where(t => !groupIds.Contains(t.ToolGroupId)))
            errors.Add($"Tool '{tool.Id}'의 ToolGroup '{tool.ToolGroupId}'이(가) 없습니다.");

        foreach (var group in ToolGroups.Where(g => Tools.All(t => t.ToolGroupId != g.Id)))
            errors.Add($"ToolGroup '{group.Id}'에 장비가 한 대도 없습니다.");

        foreach (var route in Routes)
        foreach (var step in route.Steps.Where(s => !groupIds.Contains(s.ToolGroupId)))
            errors.Add($"Route '{route.Id}'의 Step '{step.Id}'이(가) 없는 ToolGroup '{step.ToolGroupId}'을(를) 참조합니다.");

        foreach (var lot in Lots.Where(l => !Routes.Contains(l.Route)))
            errors.Add($"Lot '{lot.Id}'의 Route '{lot.Route.Id}'이(가) 모델에 등록되지 않았습니다.");

        return errors;
    }

    private static void AddDuplicateErrors(List<string> errors, string kind, IEnumerable<string> ids)
    {
        foreach (var id in ids.GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key))
            errors.Add($"{kind} Id '{id}'가 중복되었습니다.");
    }
}
