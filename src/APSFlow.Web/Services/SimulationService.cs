using APSFlow.Data;
using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Enterprise;
using APSFlow.Engine.Model;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;

namespace APSFlow.Web.Services;

/// <summary>
/// 웹 화면이 쓰는 시뮬레이션 기능 모음 (데이터 공간마다 하나 : 공개 데이터 PUBLIC, 승인 회원별 M{번호}). <see cref="TenantRegistry"/>가 만든다.
/// 기준 정보와 ERP·MES 연계 데이터는 DB 연결 정보가 있으면 Oracle에서, 없거나 실패하면 내장 운영 데이터를 쓴다.
/// 연결 정보 : 환경 변수 APSFLOW_ORACLE 또는 설정의 ConnectionStrings:Oracle.
/// </summary>
public sealed class SimulationService
{
    public static IReadOnlyList<string> RuleNames => DispatchRules.Names;

    private static readonly string[] Palette = ["#3478c6", "#2ea06e", "#d68928", "#885cc4", "#c0466b"];

    private readonly string? _conn;

    /// <summary>데이터 스냅샷. Reload 시 통째로 교체해서, 읽는 쪽이 항상 일관된 묶음을 보게 한다.</summary>
    private sealed record Snapshot(FabModel Fab, EnterpriseData Enterprise, string Source, DateTime LoadedAt,
        IReadOnlyDictionary<string, string> RouteColors);

    private volatile Snapshot _snapshot = null!;

    /// <param name="conn">Oracle 연결 문자열 (없으면 내장 데이터).</param>
    /// <param name="tenant">데이터 공간.</param>
    public SimulationService(string? conn, string tenant)
    {
        _conn = conn;
        Tenant = tenant;
        Reload();
    }

    /// <summary>이 인스턴스가 보는 데이터 공간.</summary>
    public string Tenant { get; }

    /// <summary>공개 데이터(손님 · 승인 전 회원이 보는 데모 데이터)인가.</summary>
    public bool IsPublic => Tenant == Tenants.Public;

    public FabModel Fab => _snapshot.Fab;
    public EnterpriseData Enterprise => _snapshot.Enterprise;
    public string DataSource => _snapshot.Source;

    /// <summary>데이터를 마지막으로 읽은 시각.</summary>
    public DateTime LoadedAt => _snapshot.LoadedAt;
    public bool HasDatabase => _conn is not null;
    public IReadOnlyDictionary<string, string> RouteColors => _snapshot.RouteColors;

    /// <summary>규칙 선택 상자(Dropdown)용 (값, 표시) 목록.</summary>
    public static IReadOnlyList<(string, string)> RuleOptions { get; } = RuleNames.Select(r => (r, r)).ToList();

    /// <summary>지금 읽어 둔 데이터 요약 (알림 문구용).</summary>
    public string DataSummary =>
        $"수주 {Enterprise.Orders.Count}건 · Lot {Fab.Lots.Count}개(재공 {Fab.Lots.Count(l => l.IsWip)}) · 설비 이벤트 {Fab.Downtimes.Count}건";

    /// <summary>다시 읽고 결과를 알림 문구로 돌려준다. 실패하면 이전 데이터를 그대로 쓴다.</summary>
    public (bool Ok, string Message) ReloadWithSummary()
    {
        try
        {
            Reload();
            return (true, $"{DataSource}에서 다시 읽었습니다 ({LoadedAt:HH:mm:ss}) · {DataSummary}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[APSFlow] 다시 읽기 실패 ({Tenant}) : {ex}"); // 상세 내용은 서버 콘솔에만
            return (false, "다시 읽지 못했습니다 (이전 데이터 유지). 잠시 후 다시 시도해 주세요.");
        }
    }

    /// <summary>기준 정보와 연계 데이터(ERP 수주, MES 재공·설비 상태)를 다시 읽는다.</summary>
    public void Reload()
    {
        var (fab, enterprise, source) = Load();
        var colors = fab.Routes.Select((r, i) => (r.Id, Palette[i % Palette.Length])).ToDictionary(x => x.Id, x => x.Item2);
        Fmt.PlanStart = enterprise.PlanStart;
        _snapshot = new Snapshot(fab, enterprise, source, DateTime.Now, colors);
    }

    private (FabModel, EnterpriseData, string) Load()
    {
        if (_conn is null)
            return Builtin("내장 운영 데이터");
        try
        {
            var repo = new FabRepository(_conn, Tenant);
            var fab = repo.Load();
            return fab.Lots.Count > 0 ? (fab, repo.LoadEnterprise(), "Oracle DB") : Builtin("내장 운영 데이터 (DB에 Lot 없음)");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[APSFlow] DB 읽기 실패 ({Tenant}) : {ex}"); // 상세 내용은 서버 콘솔에만
            return Builtin("내장 운영 데이터 (DB 연결 실패)");
        }

        static (FabModel, EnterpriseData, string) Builtin(string source)
        {
            var (fab, ent) = OperatingFab.Create();
            return (fab, ent, source);
        }
    }

    /// <param name="frozen">Frozen 구간 : 확정 계획에서 고정할 작업 (null이면 고정 없음).</param>
    public SimulationResult Run(string ruleName, IReadOnlyDictionary<string, double>? weights = null, FrozenPlan? frozen = null) =>
        new Simulator(Fab, DispatchRules.Create(RuleNames.Contains(ruleName) ? ruleName : RuleNames[0], weights), frozen).Run();

    /// <summary>Frozen 구간 선택지 (시간). 0 = 고정 없음.</summary>
    public static IReadOnlyList<(int, string)> FenceOptions { get; } =
        [(0, "없음"), (2, "2시간"), (4, "4시간"), (8, "8시간"), (12, "12시간"), (24, "24시간")];

    private (long RunId, IReadOnlyList<FrozenOperation> Ops)? _releasedOps;

    /// <summary>가장 최근에 확정한 계획의 작업 목록 (DB에서 한 번 읽어 둔다). 확정한 계획이 없으면 null.</summary>
    public (long RunId, IReadOnlyList<FrozenOperation> Ops)? ReleasedOperations()
    {
        if (_conn is null || LastReleased?.RefId is not { } runId)
            return null;
        if (_releasedOps is { } cached && cached.RunId == runId)
            return cached;
        try
        {
            var ops = new ResultRepository(_conn, Tenant).LoadOperations(runId);
            _releasedOps = ops.Count == 0 ? null : (runId, ops);
        }
        catch
        {
            _releasedOps = null;
        }
        return _releasedOps;
    }

    public List<SimulationResult> RunAll() => DispatchRules.CreateAll().Select(r => new Simulator(Fab, r).Run()).ToList();

    /// <summary>
    /// 계획 확정 : 결과를 실행 이력(SIM_RUN 등)에 저장하고, 작업 지시(Dispatch List)를 MES로 보낸 기록을 연계 이력(IF_LOG)에 남긴다.
    /// 돌려주는 값은 RUN_ID.
    /// </summary>
    public long ReleasePlan(SimulationResult result)
    {
        var conn = _conn ?? throw new InvalidOperationException("DB 연결 정보가 없습니다.");
        if (IsPublic)
            throw new InvalidOperationException("공개 데이터는 확정할 수 없습니다. 승인된 회원으로 로그인해 주세요.");
        var runId = new ResultRepository(conn, Tenant).Save(result);
        _releasedOps = (runId, result.Operations.Select(o => new FrozenOperation(o.LotId, o.StepId, o.ToolId, o.Start)).ToList());
        var record = new InterfaceRecord(DateTime.Now, "MES", "OUT", "작업 지시(Dispatch List) 배포", result.Operations.Count, "OK",
            $"계획 #{runId} 확정 ({result.RuleName}) · 납기 준수 {result.OnTimeRate:P0}", runId);
        var repo = new FabRepository(conn, Tenant);
        repo.AddInterface(record);
        _snapshot = _snapshot with { Enterprise = repo.LoadEnterprise() };
        return runId;
    }

    /// <summary>가장 최근에 확정해 MES로 보낸 계획 (없으면 null).</summary>
    public InterfaceRecord? LastReleased => Enterprise.Interfaces.LastOrDefault(r => r.Direction == "OUT" && r.RefId is not null);

    public List<RunSummary> ListRuns() => _conn is null ? [] : new ResultRepository(_conn, Tenant).ListRuns();

    // 화면 표시용 도우미
    public string ColorOfRoute(string routeId) => RouteColors.GetValueOrDefault(routeId, "#888");

    /// <summary>Lot의 수주 정보 "고객 · 주문번호" (연결된 수주가 없으면 null).</summary>
    public SalesOrder? OrderOf(string lotId) => Enterprise.OrderOfLot(lotId);

    /// <summary>Hot Lot = 결과 안에서 우선순위가 가장 높은(> 0) Lot.</summary>
    public static bool IsHot(SimulationResult r, LotResult lot) => lot.Priority > 0 && lot.Priority == MaxPriority(r);

    public static TimeSpan HotLotCycleTime(SimulationResult r) =>
        SimulationResult.Average(r.Lots.Where(l => IsHot(r, l)));

    private static int MaxPriority(SimulationResult r) => r.Lots.Count == 0 ? 0 : r.Lots.Max(l => l.Priority);
}

/// <summary>
/// 화면 표시 형식. 엔진의 시간은 "계획 시작부터 경과 시간"이므로
///   - 시점은 At() : 계획 시작 시각을 더한 실제 날짜·시각 (예 : 12/01 14:30)
///   - 기간은 Dur() : 단위를 붙인 길이 (예 : 45분, 3시간 20분)
/// </summary>
public static class Fmt
{
    /// <summary>계획 시작 시각 (기준 데이터를 읽을 때 SimulationService가 설정).</summary>
    public static DateTime PlanStart { get; set; } = DateTime.Today.AddHours(6);

    public static int Min(TimeSpan t) => (int)R0(t.TotalMinutes);
    public static string Pct(double ratio) => ratio.ToString("P1");

    /// <summary>시점 : 계획 시작 + t → "MM'/'dd HH:mm".</summary>
    public static string At(TimeSpan t) => (PlanStart + t).ToString("MM'/'dd HH:mm");

    /// <summary>짧은 시점 표시 (축 눈금용) : 자정이면 날짜, 아니면 시각.</summary>
    public static string Tick(TimeSpan t) => (PlanStart + t) is var d && d.TimeOfDay == TimeSpan.Zero ? d.ToString("MM'/'dd") : d.ToString("HH:mm");

    /// <summary>기간 : "45분", "3시간 20분", "27시간" (음수는 절대값).</summary>
    public static string Dur(TimeSpan t)
    {
        var m = Math.Abs(Min(t));
        return m < 60 ? $"{m}분" : m % 60 == 0 ? $"{m / 60}시간" : $"{m / 60}시간 {m % 60}분";
    }

    /// <summary>시간 단위 숫자 (소수 1자리). KPI 카드처럼 단위를 따로 붙일 때. 반올림은 R1과 같다.</summary>
    public static string Hours(TimeSpan t) => R1(t.TotalHours).ToString("0.0");

    /// <summary>화면 표시용 소수 1자리 반올림 (0.5는 올림). 모든 화면이 같은 값을 보이도록 Math.Round 기본값(은행가 반올림) 대신 이것을 쓴다.</summary>
    public static double R1(double v) => Math.Round(v, 1, MidpointRounding.AwayFromZero);

    /// <summary>화면 표시용 정수 반올림 (0.5는 올림).</summary>
    public static double R0(double v) => Math.Round(v, MidpointRounding.AwayFromZero);

    /// <summary>SVG 좌표용 숫자 (문화권과 상관없이 소수점 '.')</summary>
    public static string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
