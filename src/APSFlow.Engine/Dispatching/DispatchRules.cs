namespace APSFlow.Engine.Dispatching;

/// <summary>규칙 이름으로 디스패칭 규칙을 만드는 등록부 (화면, What-if, 콘솔에서 공통 사용).</summary>
public static class DispatchRules
{
    public static IReadOnlyList<string> Names { get; } = ["FIFO", "PRIORITY", "SPT", "QTIME", "SETUP", "WEIGHTED"];

    /// <summary>이름으로 규칙 생성. WEIGHTED는 weights(없으면 기본 가중치)를 쓴다.</summary>
    public static IDispatchRule Create(string name, IReadOnlyDictionary<string, double>? weights = null) => name switch
    {
        "FIFO" => new FifoRule(),
        "PRIORITY" => new PriorityRule(),
        "SPT" => new SptRule(),
        "QTIME" => new QTimeRule(),
        "SETUP" => new SetupRule(),
        "WEIGHTED" => new WeightedRule(weights),
        _ => throw new ArgumentException($"알 수 없는 규칙 : {name}", nameof(name)),
    };

    public static IReadOnlyList<IDispatchRule> CreateAll() => Names.Select(n => Create(n)).ToList();
}
