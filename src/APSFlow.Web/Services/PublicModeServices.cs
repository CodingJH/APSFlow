namespace APSFlow.Web.Services;

/// <summary>
/// 공개 모드(설정 PublicMode=true): 누구나 접속할 수 있는 상태로 실행할 때 켠다.
/// DB 결과 저장을 끄고, 내부 오류 내용을 화면에 보이지 않으며, 문의 등록 횟수를 제한한다.
/// </summary>
public static class PublicMode
{
    public static bool IsOn(IConfiguration config) => config.GetValue<bool>("PublicMode");
}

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

/// <summary>일정 시간 안의 횟수 제한 (방문자 전체 합산). 한도를 넘으면 false.</summary>
public sealed class SlidingWindowLimit(params (int Max, TimeSpan Window)[] rules)
{
    private readonly List<DateTime> _hits = [];
    private readonly TimeSpan _longest = rules.Max(r => r.Window);

    public bool TryAcquire(DateTime now)
    {
        lock (_hits)
        {
            _hits.RemoveAll(t => now - t >= _longest);
            if (rules.Any(r => _hits.Count(t => now - t < r.Window) >= r.Max))
                return false;
            _hits.Add(now);
            return true;
        }
    }
}
