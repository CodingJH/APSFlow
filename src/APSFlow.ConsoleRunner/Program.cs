using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Simulation;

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

// 시뮬레이션 실행
var result = new Simulator(fab, new FifoRule()).Run();

Console.WriteLine();
Console.WriteLine($"=== 시뮬레이션 결과 ({result.RuleName}) ===");
Console.WriteLine($"{"Lot",-7} {"Step",-5} {"Tool",-5} {"대기",5} {"시작",5} {"종료",5}");
foreach (var op in result.Operations.OrderBy(o => o.Start).ThenBy(o => o.ToolId))
    Console.WriteLine($"{op.LotId,-7} {op.StepId,-5} {op.ToolId,-5} {M(op.WaitTime),5} {M(op.Start),5} {M(op.End),5}");

Console.WriteLine();
Console.WriteLine("Lot별 결과");
foreach (var lot in result.Lots)
    Console.WriteLine($"  {lot.LotId}: 투입 {M(lot.ReleaseTime)}, 완료 {M(lot.CompletionTime)}, " +
                      $"Cycle Time {M(lot.CycleTime)}, 총 대기 {M(lot.TotalWaitTime)} min");

Console.WriteLine();
Console.WriteLine("장비 가동률");
foreach (var tool in result.Tools)
    Console.WriteLine($"  {tool.ToolId,-5} [{tool.ToolGroupId,-5}] 가동 {M(tool.BusyTime),4} min  {tool.Utilization,6:P1}");

Console.WriteLine();
Console.WriteLine($"Makespan {M(result.Makespan)} min, 평균 Cycle Time {M(result.AverageCycleTime)} min");

static string M(TimeSpan t) => t.TotalMinutes.ToString("0");
