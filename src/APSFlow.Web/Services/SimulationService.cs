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
    public static IReadOnlyList<string> RuleNames => DispatchRules.Names;

    private static readonly string[] Palette = ["#3478c6", "#2ea06e", "#d68928", "#885cc4", "#c0466b"];

    private readonly string? _conn;

    /// <summary>기준 정보 스냅샷. Reload 시 통째로 교체해서, 읽는 쪽이 항상 일관된 묶음을 보게 한다.</summary>
    private sealed record Snapshot(FabModel Fab, string Source, IReadOnlyDictionary<string, string> RouteColors);

    private volatile Snapshot _snapshot = null!;

    public SimulationService(IConfiguration config)
    {
        IsPublic = PublicMode.IsOn(config);
        _conn = Db.ConnectionStringFromEnvironment() ?? config.GetConnectionString("Oracle");
        Reload();
    }

    public FabModel Fab => _snapshot.Fab;
    public string DataSource => _snapshot.Source;
    public bool HasDatabase => _conn is not null;
    public bool IsPublic { get; }
    public bool CanSave => HasDatabase && !IsPublic;
    public IReadOnlyDictionary<string, string> RouteColors => _snapshot.RouteColors;

    /// <summary>기준 정보를 다시 읽는다.</summary>
    public void Reload()
    {
        var (fab, source) = LoadFab();
        var colors = fab.Routes.Select((r, i) => (r.Id, Palette[i % Palette.Length])).ToDictionary(x => x.Id, x => x.Item2);
        _snapshot = new Snapshot(fab, source, colors);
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
            return (SampleFab.Create(), IsPublic ? "내장 샘플 (DB 연결 실패)" : $"내장 샘플 (DB 연결 실패: {ex.Message})");
        }
    }

    public SimulationResult Run(string ruleName, IReadOnlyDictionary<string, double>? weights = null) =>
        new Simulator(Fab, DispatchRules.Create(RuleNames.Contains(ruleName) ? ruleName : RuleNames[0], weights)).Run();

    public List<SimulationResult> RunAll() => DispatchRules.CreateAll().Select(r => new Simulator(Fab, r).Run()).ToList();

    public long Save(SimulationResult result) =>
        IsPublic
            ? throw new InvalidOperationException("공개 모드에서는 결과를 저장하지 않습니다.")
            : new ResultRepository(_conn ?? throw new InvalidOperationException("DB 연결 정보가 없습니다.")).Save(result);

    public List<RunSummary> ListRuns() => _conn is null ? [] : new ResultRepository(_conn).ListRuns();

    // 화면 표시용 도우미
    public string ColorOfRoute(string routeId) => RouteColors.GetValueOrDefault(routeId, "#888");

    /// <summary>Hot Lot = 결과 안에서 우선순위가 가장 높은(> 0) Lot.</summary>
    public static bool IsHot(SimulationResult r, LotResult lot) => lot.Priority > 0 && lot.Priority == MaxPriority(r);

    public static TimeSpan HotLotCycleTime(SimulationResult r) =>
        SimulationResult.Average(r.Lots.Where(l => IsHot(r, l)));

    private static int MaxPriority(SimulationResult r) => r.Lots.Count == 0 ? 0 : r.Lots.Max(l => l.Priority);
}

public static class Fmt
{
    public static int Min(TimeSpan t) => (int)Math.Round(t.TotalMinutes);
    public static string Pct(double ratio) => ratio.ToString("P1");
    public static string Clock(TimeSpan t) => $"{(int)t.TotalHours}:{t.Minutes:00}";

    /// <summary>SVG 좌표용 숫자 (문화권과 상관없이 소수점 '.')</summary>
    public static string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
