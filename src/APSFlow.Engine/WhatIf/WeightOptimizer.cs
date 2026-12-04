using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;

namespace APSFlow.Engine.WhatIf;

/// <summary>최적화 한 라운드의 기록 (수렴 그래프용).</summary>
public sealed record OptimizationRound(int Round, int Evaluations, double RoundBestScore, double BestScoreSoFar);

public sealed record OptimizationResult(
    IReadOnlyDictionary<string, double> BestWeights, double BestScore, KpiSet BestKpis,
    KpiSet Baseline, double InitialScore, IReadOnlyList<OptimizationRound> History);

/// <summary>
/// 시뮬레이션 기반 가중치 최적화 (Simulation Optimization) :
/// 가중합 규칙의 가중치를 바꿔 가며 시뮬레이션을 돌리고, 종합 지표가 가장 좋은 가중치를 찾는다.
/// 한 라운드마다 후보 가중치 여러 개를 병렬로 평가하고, 그 결과로 다음 탐색 지점을 정한다.
///   - 절반 : 지금까지의 최선 가중치 주변을 조금씩 흔든 후보 (국소 탐색, 점점 좁힘)
///   - 절반 : 전체 범위에서 무작위로 뽑은 후보 (다른 영역 탐색)
/// 같은 seed면 항상 같은 결과가 나온다.
/// </summary>
public static class WeightOptimizer
{
    public const double MaxWeight = 5;

    public static OptimizationResult Optimize(FabModel baseModel, Scenario baseScenario, Objective objective,
        int rounds = 10, int batchSize = 8, int seed = 42, CancellationToken cancellationToken = default)
    {
        var baseline = ExperimentRunner.Evaluate(baseModel, baseScenario);
        var factorIds = DispatchFactors.All.Select(f => f.Id).ToArray();

        // 출발점 : 기준 시나리오의 가중치 (WEIGHTED가 아니면 기본 가중치)
        var start = factorIds.Select(id => (baseScenario.Weights ?? WeightedRule.DefaultWeights).GetValueOrDefault(id)).ToArray();
        var (best, bestScore, bestKpis) = Evaluate(start);
        var initialScore = bestScore;

        var random = new Random(seed);
        var history = new List<OptimizationRound>();
        var evaluations = 1;
        var sigma = 1.5;

        for (var round = 1; round <= rounds; round++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 후보 생성은 순차(난수 순서 고정), 평가는 병렬
            var candidates = Enumerable.Range(0, batchSize).Select(i => i % 2 == 0
                    ? best.Select(w => Math.Clamp(w + Gaussian(random) * sigma, 0, MaxWeight)).ToArray()
                    : factorIds.Select(_ => Math.Round(random.NextDouble() * MaxWeight, 2)).ToArray())
                .Select(c => c.Select(w => Math.Round(w, 2)).ToArray())
                .ToArray();

            var results = new (double[] W, double Score, KpiSet Kpis)[candidates.Length];
            Parallel.For(0, candidates.Length, new ParallelOptions { CancellationToken = cancellationToken },
                i => results[i] = Evaluate(candidates[i]));
            evaluations += candidates.Length;

            var roundBest = results.MinBy(r => r.Score);
            if (roundBest.Score < bestScore)
                (best, bestScore, bestKpis) = roundBest;
            else
                sigma = Math.Max(0.2, sigma * 0.7); // 개선이 없으면 탐색 폭을 줄인다

            history.Add(new OptimizationRound(round, evaluations, roundBest.Score, bestScore));
        }

        return new OptimizationResult(ToWeights(best), bestScore, bestKpis, baseline, initialScore, history);

        (double[] W, double Score, KpiSet Kpis) Evaluate(double[] w)
        {
            var kpis = ExperimentRunner.Evaluate(baseModel, baseScenario with { RuleName = "WEIGHTED", Weights = ToWeights(w) });
            return (w, objective.Score(kpis, baseline), kpis);
        }

        IReadOnlyDictionary<string, double> ToWeights(double[] w) =>
            factorIds.Select((id, i) => (id, w[i])).ToDictionary(x => x.id, x => x.Item2);
    }

    private static double Gaussian(Random r) =>
        Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
}
