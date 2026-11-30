namespace APSFlow.Web.Services;

/// <summary>CPU를 많이 쓰는 실행(실험 설계, 가중치 최적화)은 앱 전체에서 한 번에 하나만.</summary>
public sealed class HeavyRunGate
{
    private int _running;

    public async Task<T> RunAsync<T>(Func<T> work)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            throw new InvalidOperationException("다른 실험이나 최적화가 실행 중입니다. 잠시 후 다시 시도해 주세요.");
        try { return await Task.Run(work); }
        finally { Volatile.Write(ref _running, 0); }
    }
}
