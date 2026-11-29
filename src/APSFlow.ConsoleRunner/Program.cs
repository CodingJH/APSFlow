using APSFlow.Engine.Model;

// 작은 샘플 공장: 장비 그룹 3개, 재진입 Route 1개, Lot 3개
var fab = new FabModel();
fab.ToolGroups.AddRange(
[
    new ToolGroup("PHOTO", "Photolithography"),
    new ToolGroup("ETCH", "Etch"),
    new ToolGroup("DEPO", "Deposition"),
]);
fab.Tools.AddRange(
[
    new Tool("PH01", "PHOTO"),
    new Tool("ET01", "ETCH"), new Tool("ET02", "ETCH"),
    new Tool("DP01", "DEPO"),
]);

var route = new Route("LOGIC-A",
[
    new Step("S10", "DEPO", TimeSpan.FromMinutes(40)),
    new Step("S20", "PHOTO", TimeSpan.FromMinutes(30)),
    new Step("S30", "ETCH", TimeSpan.FromMinutes(50)),
    new Step("S40", "DEPO", TimeSpan.FromMinutes(40)),
    new Step("S50", "PHOTO", TimeSpan.FromMinutes(30)),
    new Step("S60", "ETCH", TimeSpan.FromMinutes(50)),
]);
fab.Routes.Add(route);

for (var i = 1; i <= 3; i++)
    fab.Lots.Add(new Lot($"LOT{i:000}", route, TimeSpan.FromMinutes((i - 1) * 20)));

var errors = fab.Validate();
if (errors.Count > 0)
{
    Console.WriteLine("모델 오류:");
    errors.ToList().ForEach(e => Console.WriteLine($"  - {e}"));
    return;
}

Console.WriteLine($"Route {route}, 총 처리 시간 {route.TotalProcessTime.TotalMinutes} min");
foreach (var step in route.Steps)
    Console.WriteLine($"  {step}");

Console.WriteLine();
foreach (var group in fab.ToolGroups)
    Console.WriteLine($"{group}: {string.Join(", ", fab.Tools.Where(t => t.ToolGroupId == group.Id).Select(t => t.Id))}");

Console.WriteLine();
foreach (var lot in fab.Lots)
    Console.WriteLine($"{lot}, 투입 {lot.ReleaseTime.TotalMinutes} min");
