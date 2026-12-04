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
//   APSFlow.ConsoleRunner admin 이메일 : 관리자 계정 만들기 (없으면 새로, 있으면 관리자로 올림). 비밀번호는 화면에 보이지 않게 입력
//   APSFlow.ConsoleRunner members    : 회원 목록 보기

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
        foreach (var (table, backup, pub) in new SchemaManager(conn!).MigrationReport())
            Console.WriteLine($"  {table,-18} 공개 데이터 {pub,5}" + (backup is { } b ? $"  (백업 {b,5}{(b == pub ? "" : "  ← 다름")})" : ""));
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

    case "admin":
        return CreateAdmin(conn!, args.ElementAtOrDefault(1));

    case "members":
        new SchemaManager(conn!).EnsureCreated();
        Console.WriteLine("번호  상태       권한   구분  아이디                              성함          가입일");
        foreach (var m in new MemberRepository(conn!).List())
            Console.WriteLine($"{m.Id,4}  {m.Status,-9}  {m.Role,-5}  {(m.Type == MemberType.Corp ? "기업" : "개인")}  {m.Email,-34}  {m.Name,-12}  {m.CreatedAt:yyyy-MM-dd}");
        break;

    case "runs":
        Console.WriteLine($"{"RUN_ID",6}  {"실행 시각",-19}  {"규칙",-9} {"Makespan",8} {"평균CT",7} {"셋업",5} {"Q-time",6}");
        foreach (var run in new ResultRepository(conn!).ListRuns())
            Console.WriteLine($"{run.RunId,6}  {run.RunAt:yyyy-MM-dd HH:mm:ss}  {run.RuleName,-9} {run.MakespanMin,8:0} {run.AvgCycleTimeMin,7:0} {run.SetupCount,5} {run.QTimeViolations,6}");
        break;

    default:
        Console.WriteLine($"알 수 없는 명령 : {command} (sample | operating | init-db | migrate | seed | db-run | runs)");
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

    Console.WriteLine("=== 디스패칭 규칙 비교 (단위 : min) ===");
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

// 관리자 계정 만들기 : 비밀번호는 화면에 보이지 않게 두 번 입력받는다 (명령줄 인자로 받지 않아 기록에 남지 않음)
static int CreateAdmin(string conn, string? email)
{
    if (email is null || !InquiryValidation.IsEmail(email.Trim()))
    {
        Console.WriteLine("사용법 : admin 이메일   (예 : admin admin@example.com)");
        return 1;
    }
    if (Console.IsInputRedirected)
    {
        Console.WriteLine("비밀번호는 터미널에서 직접 입력해야 합니다.");
        return 1;
    }

    Console.WriteLine("비밀번호 규칙 : 8~64자, 영문 · 숫자 · 특수문자 포함");
    var password = ReadHidden("비밀번호 : ");
    if (InquiryValidation.CheckPassword(password) is { } error)
    {
        Console.WriteLine(error);
        return 1;
    }
    if (ReadHidden("비밀번호 확인 : ") != password)
    {
        Console.WriteLine("비밀번호가 서로 다릅니다.");
        return 1;
    }

    new SchemaManager(conn).EnsureCreated();
    var members = new MemberRepository(conn);
    var (id, created) = members.EnsureAdmin(email, password, "CONSOLE", "CONSOLE");
    var tenant = Tenants.OfMember(id);
    var tenants = new TenantRepository(conn);
    if (tenants.CountLots(tenant) == 0)
        tenants.CopyPublicTo(tenant); // 처음이면 공개 데이터를 복사해 관리자의 데이터 공간을 만든다
    members.Log(null, "CREATE_ADMIN", $"member:{id}", created ? "콘솔에서 관리자 계정 생성" : "콘솔에서 관리자로 지정 · 비밀번호 재설정");
    Console.WriteLine(created
        ? $"관리자 계정을 만들었습니다 (회원 #{id}, 데이터 공간 {tenant})."
        : $"기존 회원 #{id}을(를) 관리자로 지정하고 비밀번호를 바꿨습니다.");
    return 0;
}

static string ReadHidden(string prompt)
{
    Console.Write(prompt);
    var chars = new List<char>();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace)
        {
            if (chars.Count > 0) { chars.RemoveAt(chars.Count - 1); Console.Write("\b \b"); }
            continue;
        }
        if (!char.IsControl(key.KeyChar))
        {
            chars.Add(key.KeyChar);
            Console.Write('*');
        }
    }
    Console.WriteLine();
    return new string(chars.ToArray());
}
