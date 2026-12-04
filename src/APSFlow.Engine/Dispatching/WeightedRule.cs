namespace APSFlow.Engine.Dispatching;

/// <summary>요인 하나가 선택된 Lot에 준 점수와 가중치 (사유 코드의 한 항목).</summary>
public sealed record FactorScore(string FactorId, double Score, double Weight)
{
    public double Contribution => Score * Weight;
}

/// <summary>
/// 디스패칭 의사결정 사유 : 왜 이 Lot을 골랐는지 (요인별 점수, 총점, 경쟁 후보 수).
/// 결과 분석 시 "이 Lot이 왜 먼저 처리됐나"를 설명하는 근거가 된다.
/// </summary>
public sealed record DispatchReason(double TotalScore, int CandidateCount, IReadOnlyList<FactorScore> Factors)
{
    /// <summary>예 : "PRIORITY 1.00×3 + DUE 0.40×2 = 3.80 (후보 4)"</summary>
    public override string ToString() =>
        string.Join(" + ", Factors.Where(f => f.Weight != 0).Select(f => $"{f.FactorId} {f.Score:0.00}×{f.Weight:0.##}"))
        + $" = {TotalScore:0.00} (후보 {CandidateCount})";
}

/// <summary>선택과 함께 그 사유를 돌려줄 수 있는 규칙.</summary>
public interface IExplainingDispatchRule : IDispatchRule
{
    (QueuedLot Picked, DispatchReason Reason) SelectWithReason(IReadOnlyList<QueuedLot> queue, DispatchContext context);
}

/// <summary>
/// 가중합(Weighted Sum) 디스패칭 규칙 : 여러 요인의 점수 × 가중치 합이 가장 큰 Lot을 고른다.
/// 단일 규칙(FIFO, SPT 등)은 가중치 하나만 1인 특수한 경우이고,
/// 가중치를 바꾸는 것만으로 목표(납기, 셋업, Q-time 등) 사이의 균형을 조절할 수 있다.
/// 총점이 같으면 먼저 도착한 Lot부터 (FIFO).
/// </summary>
public sealed class WeightedRule : IExplainingDispatchRule
{
    /// <summary>기본 가중치 : 우선순위와 Q-time을 크게, 납기·셋업을 그다음으로.</summary>
    public static IReadOnlyDictionary<string, double> DefaultWeights { get; } = new Dictionary<string, double>
    {
        ["WAIT"] = 1, ["PRIORITY"] = 3, ["SETUP"] = 1, ["QTIME"] = 3, ["SPT"] = 0, ["DUE"] = 2,
    };

    private readonly (IDispatchFactor Factor, double Weight)[] _terms;

    public WeightedRule(IReadOnlyDictionary<string, double>? weights = null, string name = "WEIGHTED")
    {
        weights ??= DefaultWeights;
        foreach (var (id, w) in weights)
        {
            DispatchFactors.Get(id); // 없는 요인이면 예외
            if (w < 0 || double.IsNaN(w))
                throw new ArgumentOutOfRangeException(nameof(weights), $"가중치는 0 이상이어야 합니다 : {id}={w}");
        }

        _terms = DispatchFactors.All.Select(f => (f, weights.GetValueOrDefault(f.Id))).ToArray();
        Weights = _terms.ToDictionary(t => t.Factor.Id, t => t.Weight);
        Name = name;
    }

    public string Name { get; }

    /// <summary>요인 Id → 가중치 (모든 요인 포함, 미지정은 0).</summary>
    public IReadOnlyDictionary<string, double> Weights { get; }

    public QueuedLot Select(IReadOnlyList<QueuedLot> queue, DispatchContext context) =>
        SelectWithReason(queue, context).Picked;

    public (QueuedLot Picked, DispatchReason Reason) SelectWithReason(IReadOnlyList<QueuedLot> queue, DispatchContext context)
    {
        var scores = _terms.Select(t => t.Weight == 0 ? new double[queue.Count] : t.Factor.Score(queue, context)).ToArray();

        var best = -1;
        var bestTotal = double.NegativeInfinity;
        for (var i = 0; i < queue.Count; i++)
        {
            var total = 0.0;
            for (var k = 0; k < _terms.Length; k++)
                total += scores[k][i] * _terms[k].Weight;

            // 동점이면 먼저 도착한 Lot (부동소수 오차는 무시)
            if (total > bestTotal + 1e-9 ||
                (Math.Abs(total - bestTotal) <= 1e-9 && queue[i].ArrivalTime < queue[best].ArrivalTime))
            {
                best = i;
                bestTotal = total;
            }
        }

        var reason = new DispatchReason(bestTotal, queue.Count,
            _terms.Select((t, k) => new FactorScore(t.Factor.Id, scores[k][best], t.Weight)).ToList());
        return (queue[best], reason);
    }
}
