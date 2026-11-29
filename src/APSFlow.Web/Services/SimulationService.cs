using APSFlow.Data;
using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;

namespace APSFlow.Web.Services;

/// <summary>
/// 웹 화면이 쓰는 시뮬레이션 기능 모음 (앱 전체에서 하나만 생성).
/// 기준 정보는 DB 연결 정보가 있으면 Oracle에서, 없거나 실패하면 내장 샘플을 쓴다.
/// 연결 정보: 환경 변수 APSFLOW_ORACLE 또는 설정의 ConnectionStrings:Oracle.
/// </summary>
public sealed class SimulationService
{
    public static readonly IDispatchRule[] Rules =
        [new FifoRule(), new PriorityRule(), new SptRule(), new QTimeRule(), new SetupRule()];

    private static readonly string[] Palette = ["#3478c6", "#2ea06e", "#d68928", "#885cc4", "#c0466b"];

    private readonly string? _conn;
    private Dictionary<string, Lot> _lots = [];
    private Dictionary<string, string> _routeColors = [];

    public SimulationService(IConfiguration config)
    {
        _conn = Db.ConnectionStringFromEnvironment() ?? config.GetConnectionString("Oracle");
        Reload();
    }

    public FabModel Fab { get; private set; } = null!;
    public string DataSource { get; private set; } = "";
    public bool HasDatabase => _conn is not null;
    public IReadOnlyDictionary<string, string> RouteColors => _routeColors;

    /// <summary>기준 정보를 다시 읽는다.</summary>
    public void Reload()
    {
        (Fab, DataSource) = LoadFab();
        _lots = Fab.Lots.ToDictionary(l => l.Id);
        _routeColors = Fab.Routes.Select((r, i) => (r.Id, Palette[i % Palette.Length])).ToDictionary(x => x.Id, x => x.Item2);
    }

    private (FabModel, string) LoadFab()
    {
        if (_conn is null)
            return (SampleFab.Create(), "내장 샘플");
        try
        {
            var fab = new FabRepository(_conn).Load();
            return fab.Lots.Count > 0 ? (fab, "Oracle DB") : (SampleFab.Create(), "내장 샘플 (DB에 Lot 없음)");
        }
        catch (Exception ex)
        {
            return (SampleFab.Create(), $"내장 샘플 (DB 연결 실패: {ex.Message})");
        }
    }

    public SimulationResult Run(string ruleName) =>
        new Simulator(Fab, Rules.FirstOrDefault(r => r.Name == ruleName) ?? Rules[0]).Run();

    public List<SimulationResult> RunAll() => Rules.Select(r => new Simulator(Fab, r).Run()).ToList();

    public long Save(SimulationResult result) =>
        new ResultRepository(_conn ?? throw new InvalidOperationException("DB 연결 정보가 없습니다.")).Save(result);

    public List<RunSummary> ListRuns() => _conn is null ? [] : new ResultRepository(_conn).ListRuns();

    // 화면 표시용 도우미
    public string ProductOf(string lotId) => _lots.TryGetValue(lotId, out var l) ? l.Route.Id : "?";
    public bool IsHot(string lotId) => _lots.TryGetValue(lotId, out var l) && l.Priority >= SampleFab.HotPriority;
    public string ColorOf(string lotId) => _routeColors.GetValueOrDefault(ProductOf(lotId), "#888");

    public static TimeSpan HotLotCycleTime(SimulationResult r) =>
        SimulationResult.Average(r.Lots.Where(l => l.Priority >= SampleFab.HotPriority));
}

public static class Fmt
{
    public static int Min(TimeSpan t) => (int)Math.Round(t.TotalMinutes);
    public static string Pct(double ratio) => ratio.ToString("P1");
    public static string Clock(TimeSpan t) => $"{(int)t.TotalHours}:{t.Minutes:00}";

    /// <summary>SVG 좌표용 숫자 (문화권과 상관없이 소수점 '.')</summary>
    public static string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
