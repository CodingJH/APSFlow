using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Simulation;

// 샘플 공장: 장비 그룹 3개, 제품 2종(재진입 Route), Lot 10개 (그중 Hot Lot 2개)
// PHOTO는 제품/레이어마다 레티클이 달라서, 다른 레티클의 Lot을 처리하려면 셋업 20분이 든다.
var fab = new FabModel();
fab.ToolGroups.AddRange(
[
    new ToolGroup("PHOTO", "Photolithography", setupTime: TimeSpan.FromMinutes(20)), // 레티클 교체
    new ToolGroup("ETCH", "Etch"),
    new ToolGroup("DEPO", "Deposition"),
]);
fab.Tools.AddRange(
[
    new Tool("PH01", "PHOTO"),
    new Tool("ET01", "ETCH"), new Tool("ET02", "ETCH"),
    new Tool("DP01", "DEPO"),
]);

var logic = new Route("LOGIC-A",
[
    new Step("S10", "DEPO", TimeSpan.FromMinutes(40)),
    new Step("S20", "PHOTO", TimeSpan.FromMinutes(30), "RET-A1"),
    new Step("S30", "ETCH", TimeSpan.FromMinutes(50)),
    new Step("S40", "DEPO", TimeSpan.FromMinutes(40)),
    new Step("S50", "PHOTO", TimeSpan.FromMinutes(30), "RET-A2"),
    new Step("S60", "ETCH", TimeSpan.FromMinutes(50)),
],
[
    new QTimeConstraint("S30", "S40", TimeSpan.FromMinutes(60)), // 식각 후 60분 안에 증착
]);
var memory = new Route("MEM-B",
[
    new Step("S10", "DEPO", TimeSpan.FromMinutes(15)),
    new Step("S20", "PHOTO", TimeSpan.FromMinutes(20), "RET-B1"),
    new Step("S30", "ETCH", TimeSpan.FromMinutes(25)),
    new Step("S40", "DEPO", TimeSpan.FromMinutes(15)),
    new Step("S50", "PHOTO", TimeSpan.FromMinutes(20), "RET-B2"),
],
[
    new QTimeConstraint("S30", "S40", TimeSpan.FromMinutes(45)),
]);
fab.Routes.AddRange([logic, memory]);

const int HotPriority = 10;
for (var i = 1; i <= 10; i++)
{
    var route = i % 2 == 1 ? logic : memory;
    var priority = i is 6 or 9 ? HotPriority : 0;
    fab.Lots.Add(new Lot($"LOT{i:000}", route, TimeSpan.FromMinutes((i - 1) * 15), priority));
}

Console.WriteLine($"Lot {fab.Lots.Count}개 (Hot Lot {fab.Lots.Count(l => l.Priority == HotPriority)}개), " +
                  $"제품 {fab.Routes.Count}종, 장비 {fab.Tools.Count}대");
Console.WriteLine();

// 같은 공장을 규칙만 바꿔서 실행하고 비교
IDispatchRule[] rules = [new FifoRule(), new PriorityRule(), new SptRule(), new QTimeRule(), new SetupRule()];
var results = rules.Select(r => new Simulator(fab, r).Run()).ToList();

Console.WriteLine("=== 디스패칭 규칙 비교 (단위: min) ===");
Console.WriteLine($"{"규칙",-9} {"Makespan",8} {"평균CT",7} {"HotLot CT",9} {"일반 CT",8} {"최대 CT",8} {"DEPO 가동률",10} {"PHOTO 가동률",11} {"PHOTO 셋업",10} {"셋업 횟수",8} {"Q-time 위반",10}");
foreach (var r in results)
{
    var hot = SimulationResult.Average(r.Lots.Where(l => l.Priority == HotPriority));
    var normal = SimulationResult.Average(r.Lots.Where(l => l.Priority != HotPriority));
    var maxCt = r.Lots.Max(l => l.CycleTime);
    var depo = r.Tools.Single(t => t.ToolId == "DP01").Utilization;
    var photo = r.Tools.Single(t => t.ToolId == "PH01");
    Console.WriteLine($"{r.RuleName,-9} {M(r.Makespan),8} {M(r.AverageCycleTime),7} {M(hot),9} {M(normal),8} {M(maxCt),8} {depo,10:P1} {photo.Utilization,11:P1} {photo.SetupRatio,10:P1} {r.TotalSetupCount,8} {r.QTimeViolations.Count,10}");
}

Console.WriteLine();
Console.WriteLine("CT = Cycle Time (투입 ~ 완료), 가동률 = 실제 공정 시간 / Makespan, 셋업 = 셋업 시간 / Makespan");

static string M(TimeSpan t) => t.TotalMinutes.ToString("0");
