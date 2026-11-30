using APSFlow.Data;
using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;

// 사용법
//   APSFlow.ConsoleRunner            : 소형 샘플 데이터로 규칙 비교 (DB 사용 안 함)
//   APSFlow.ConsoleRunner operating  : 운영 데이터(ERP·MES 연계)로 규칙 비교 (DB 사용 안 함)
//   APSFlow.ConsoleRunner init-db    : 테이블을 새로 만들고 운영 데이터를 DB에 넣음 (기존 데이터 모두 삭제)
//   APSFlow.ConsoleRunner migrate    : 테이블·컬럼을 최신 스키마로 맞춤 (데이터 유지)
//   APSFlow.ConsoleRunner seed       : 스키마를 최신으로 맞추고 기준 정보·연계 데이터만 운영 데이터로 교체 (실행 이력·문의 유지)
//   APSFlow.ConsoleRunner db-run     : DB 기준 정보로 규칙 비교 후 결과를 DB에 저장
//   APSFlow.ConsoleRunner runs       : DB에 저장된 실행 이력 보기

var command = args.FirstOrDefault() ?? "sample";
var conn = Db.ConnectionStringFromEnvironment();

if (command is not ("sample" or "operating") && conn is null)
{
    Console.WriteLine($"환경 변수 {Db.ConnectionEnvVar}가 없습니다. Oracle 연결 문자열을 설정하세요.");
    return 1;
}

switch (command)
{
    case "sample":
        Compare(SampleFab.Create(), save: null);
        break;

    case "operating":
        Compare(OperatingFab.Create().Fab, save: null);
        break;

    case "init-db":
        new SchemaManager(conn!).Recreate();
        { var (opFab, opEnt) = OperatingFab.Create(); new FabRepository(conn!).ReplaceAll(opFab, opEnt); }
        Console.WriteLine("테이블을 새로 만들고 운영 데이터(기준 정보 + ERP·MES 연계)를 넣었습니다.");
        break;

    case "migrate":
        new SchemaManager(conn!).EnsureCreated();
        Console.WriteLine("스키마를 최신으로 맞췄습니다 (데이터는 그대로).");
        break;

    case "seed":
        new SchemaManager(conn!).EnsureCreated();
        { var (opFab, opEnt) = OperatingFab.Create(); new FabRepository(conn!).ReplaceAll(opFab, opEnt); }
        Console.WriteLine("스키마를 확인하고 기준 정보·ERP·MES 연계 데이터를 운영 데이터로 교체했습니다 (실행 이력·문의는 유지).");
        break;

    case "db-run":
        var fab = new FabRepository(conn!).Load();
        var repo = new ResultRepository(conn!);
        Compare(fab, save: r => repo.Save(r));
        break;

    case "runs":
        Console.WriteLine($"{"RUN_ID",6}  {"실행 시각",-19}  {"규칙",-9} {"Makespan",8} {"평균CT",7} {"셋업",5} {"Q-time",6}");
        foreach (var run in new ResultRepository(conn!).ListRuns())
            Console.WriteLine($"{run.RunId,6}  {run.RunAt:yyyy-MM-dd HH:mm:ss}  {run.RuleName,-9} {run.MakespanMin,8:0} {run.AvgCycleTimeMin,7:0} {run.SetupCount,5} {run.QTimeViolations,6}");
        break;

    default:
        Console.WriteLine($"알 수 없는 명령: {command} (sample | operating | init-db | migrate | seed | db-run | runs)");
        return 1;
}
return 0;

static void Compare(FabModel fab, Func<SimulationResult, long>? save)
{
    var hotPriority = fab.Lots.Count == 0 ? 0 : fab.Lots.Max(l => l.Priority); // Hot Lot = 최고 우선순위
    Console.WriteLine($"Lot {fab.Lots.Count}개 (Hot Lot {fab.Lots.Count(l => l.Priority == hotPriority)}개), " +
                      $"제품 {fab.Routes.Count}종, 장비 {fab.Tools.Count}대");
    Console.WriteLine();
    if (fab.Lots.Count == 0)
    {
        Console.WriteLine("Lot이 없습니다. 먼저 seed로 기준 정보를 넣으세요.");
        return;
    }

    // 같은 공장을 규칙만 바꿔서 실행하고 비교
    var rules = DispatchRules.CreateAll();
    var results = rules.Select(r => new Simulator(fab, r).Run()).ToList();

    Console.WriteLine("=== 디스패칭 규칙 비교 (단위: min) ===");
    Console.WriteLine($"{"규칙",-9} {"Makespan",8} {"평균CT",7} {"HotLot CT",9} {"일반 CT",8} {"최대 CT",8} {"셋업 횟수",8} {"Q-time 위반",10} {"납기준수",8} {"지연(분)",8}{(save is null ? "" : "  RUN_ID")}");
    foreach (var r in results)
    {
        var hot = SimulationResult.Average(r.Lots.Where(l => l.Priority == hotPriority));
        var normal = SimulationResult.Average(r.Lots.Where(l => l.Priority != hotPriority));
        var maxCt = r.Lots.Max(l => l.CycleTime);
        var runId = save is null ? "" : $"  {save(r)}";
        Console.WriteLine($"{r.RuleName,-9} {M(r.Makespan),8} {M(r.AverageCycleTime),7} {M(hot),9} {M(normal),8} {M(maxCt),8} {r.TotalSetupCount,8} {r.QTimeViolations.Count,10} {r.OnTimeRate,8:P0} {M(r.TotalTardiness),8}{runId}");
    }

    Console.WriteLine();
    Console.WriteLine("CT = Cycle Time (투입 ~ 완료)" + (save is null ? "" : " · 결과를 DB에 저장했습니다."));
}

static string M(TimeSpan t) => t.TotalMinutes.ToString("0");
