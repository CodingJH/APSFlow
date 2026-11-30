using System.Globalization;
using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.WhatIf;

/// <summary>
/// 실험 요인(Factor): 시나리오의 한 항목을 숫자 수준(Level)으로 바꾼다.
/// 예: "ETCH 장비 수" 요인의 수준 1, 2, 3.
/// </summary>
public sealed record WhatIfFactor(string Id, string Name, string Unit, Func<Scenario, double, Scenario> Apply)
{
    /// <summary>기준 모델에서 바꿔 볼 수 있는 요인 목록.</summary>
    public static IReadOnlyList<WhatIfFactor> Catalog(FabModel model)
    {
        var list = new List<WhatIfFactor>();
        foreach (var g in model.ToolGroups)
        {
            list.Add(new($"TOOLS:{g.Id}", $"{g.Id} 장비 수", "대",
                (s, v) => s with { ToolCounts = With(s.ToolCounts, g.Id, (int)Math.Round(v)) }));
            list.Add(new($"SETUP:{g.Id}", $"{g.Id} 셋업 시간", "분",
                (s, v) => s with { SetupMinutes = With(s.SetupMinutes, g.Id, v) }));
        }
        list.Add(new("LOTS", "투입 Lot 수", "개", (s, v) => s with { LotCount = (int)Math.Round(v) }));
        list.Add(new("INTERVAL", "투입 간격", "분", (s, v) => s with { ReleaseIntervalMinutes = v }));
        foreach (var f in DispatchFactors.All)
            list.Add(new($"W:{f.Id}", $"가중치 {f.Id} ({f.Name})", "",
                (s, v) => s with
                {
                    RuleName = "WEIGHTED",
                    Weights = With(s.Weights ?? WeightedRule.DefaultWeights, f.Id, v),
                }));
        return list;
    }

    private static Dictionary<string, T> With<T>(IReadOnlyDictionary<string, T> source, string key, T value) =>
        new(source) { [key] = value };
}

/// <summary>요인의 수준 지정: 값 목록(List) 또는 최소~최대를 일정 간격으로(Range).</summary>
public abstract record LevelSpec
{
    public abstract IReadOnlyList<double> Values { get; }

    public sealed record List(IReadOnlyList<double> Items) : LevelSpec
    {
        public override IReadOnlyList<double> Values => Items.Distinct().ToList();
    }

    public sealed record Range(double Min, double Max, double Step) : LevelSpec
    {
        public override IReadOnlyList<double> Values
        {
            get
            {
                if (Step <= 0 || Max < Min)
                    throw new ArgumentException("Range는 Min ≤ Max, Step > 0 이어야 합니다.");
                // 목록을 만들기 전에 개수를 검사한다 (아주 작은 간격이면 메모리를 다 쓸 수 있다)
                var steps = Math.Floor((Max - Min) / Step + 1e-9);
                if (!(steps < ExperimentDesign.MaxRuns))
                    throw new ArgumentException($"수준이 너무 많습니다 (최대 {ExperimentDesign.MaxRuns}개).");
                var n = (int)steps;
                return Enumerable.Range(0, n + 1).Select(i => Math.Round(Min + i * Step, 6)).ToList();
            }
        }
    }

    /// <summary>"1, 2, 3" → List, "10~40:10" → Range(10, 40, 10).</summary>
    public static LevelSpec Parse(string text)
    {
        text = text.Trim();
        static double D(string s) => double.Parse(s.Trim(), CultureInfo.InvariantCulture);

        if (text.Contains('~'))
        {
            var parts = text.Split('~', ':');
            if (parts.Length != 3)
                throw new FormatException("Range 형식: 최소~최대:간격 (예: 10~40:10)");
            return new Range(D(parts[0]), D(parts[1]), D(parts[2]));
        }
        var items = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(D).ToList();
        if (items.Count == 0)
            throw new FormatException("수준 값을 하나 이상 입력하세요 (예: 1, 2, 3).");
        return new List(items);
    }
}

/// <summary>실험 설계: 기준 시나리오 + (요인, 수준) 목록. 모든 수준 조합을 실행한다 (Full Factorial).</summary>
public sealed record ExperimentDesign(Scenario Base, IReadOnlyList<(WhatIfFactor Factor, LevelSpec Levels)> Factors)
{
    public const int MaxRuns = 500;

    /// <summary>조합 수. 정수 범위를 넘으면 int.MaxValue (넘침으로 상한 검사를 통과하지 않게).</summary>
    public int RunCount => Factors.Aggregate(1, (n, f) => (int)Math.Min(int.MaxValue, (long)n * f.Levels.Values.Count));

    /// <summary>모든 수준 조합 (요인 순서대로의 수준 값 배열).</summary>
    public IEnumerable<double[]> Combinations()
    {
        IEnumerable<double[]> combos = [[]];
        foreach (var (_, levels) in Factors)
            combos = combos.SelectMany(c => levels.Values.Select(v => c.Append(v).ToArray()));
        return combos;
    }
}

/// <summary>실험 1회 (한 수준 조합)의 결과.</summary>
public sealed record ExperimentRun(int Index, IReadOnlyList<double> Levels, KpiSet Kpis, double Score);

/// <summary>요인 하나의 수준별 평균 (주효과, Main Effect).</summary>
public sealed record MainEffect(WhatIfFactor Factor, IReadOnlyList<(double Level, double AvgScore, IReadOnlyDictionary<KpiId, double> AvgKpis)> Levels)
{
    /// <summary>수준에 따라 종합 점수가 움직인 폭 (클수록 영향이 큰 요인).</summary>
    public double Range => Levels.Max(l => l.AvgScore) - Levels.Min(l => l.AvgScore);
}

public sealed record ExperimentResult(
    ExperimentDesign Design, KpiSet Baseline, IReadOnlyList<ExperimentRun> Runs, IReadOnlyList<MainEffect> MainEffects)
{
    public ExperimentRun Best => Runs.MinBy(r => r.Score)!;
}

/// <summary>실험 설계의 모든 조합을 병렬로 시뮬레이션하고 결과를 분석한다.</summary>
public static class ExperimentRunner
{
    public static ExperimentResult Run(FabModel baseModel, ExperimentDesign design, Objective objective,
        CancellationToken cancellationToken = default)
    {
        if (design.RunCount > ExperimentDesign.MaxRuns)
            throw new InvalidOperationException($"조합이 {design.RunCount}개로 너무 많습니다 (최대 {ExperimentDesign.MaxRuns}개).");

        var baseline = Evaluate(baseModel, design.Base);
        var combos = design.Combinations().ToArray();
        var runs = new ExperimentRun[combos.Length];

        // 실험끼리는 서로 독립이므로 병렬 실행 (결과는 조합 순서 그대로 저장 → 항상 같은 결과)
        Parallel.For(0, combos.Length, new ParallelOptions { CancellationToken = cancellationToken }, i =>
        {
            var scenario = design.Base;
            for (var k = 0; k < combos[i].Length; k++)
                scenario = design.Factors[k].Factor.Apply(scenario, combos[i][k]);
            var kpis = Evaluate(baseModel, scenario);
            runs[i] = new ExperimentRun(i, combos[i], kpis, objective.Score(kpis, baseline));
        });

        var effects = design.Factors.Select((f, k) => new MainEffect(f.Factor,
            f.Levels.Values.Select(level =>
            {
                var group = runs.Where(r => r.Levels[k] == level).ToList();
                return (level, group.Average(r => r.Score),
                    (IReadOnlyDictionary<KpiId, double>)Kpis.All.ToDictionary(id => id, id => group.Average(r => r.Kpis[id])));
            }).ToList())).ToList();

        return new ExperimentResult(design, baseline, runs, effects);
    }

    public static KpiSet Evaluate(FabModel baseModel, Scenario scenario) =>
        KpiSet.From(new Simulator(scenario.Build(baseModel), scenario.CreateRule()).Run());
}
