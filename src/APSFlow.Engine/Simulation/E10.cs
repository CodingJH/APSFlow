namespace APSFlow.Engine.Simulation;

/// <summary>
/// SEMI E10 장비 상태 6분류. 장비의 모든 시간은 이 중 하나에 속한다.
/// </summary>
public enum E10State
{
    /// <summary>생산 : 실제로 Lot을 처리하는 시간.</summary>
    Productive,

    /// <summary>대기 : 장비는 쓸 수 있지만 처리할 Lot(WIP)이 없는 시간.</summary>
    Standby,

    /// <summary>엔지니어링 : 공정 개발·평가 등 비생산 작업 시간.</summary>
    Engineering,

    /// <summary>계획 정지 : 셋업(레시피/레티클 교체), PM 등 계획된 정지 시간.</summary>
    ScheduledDown,

    /// <summary>비계획 정지 : 고장 등 예상하지 못한 정지 시간.</summary>
    UnscheduledDown,

    /// <summary>비가동 계획 : 애초에 가동하기로 하지 않은 시간 (휴무 등). 가동률 분모에서 빠진다.</summary>
    NonScheduled,
}

/// <summary>
/// 장비(또는 장비 묶음)의 시간을 E10 상태별로 나눈 결과와 지표.
/// 엔진은 생산 · 대기 · 계획 정지(셋업 · PM) · 비계획 정지(고장)를 채우고, 엔지니어링 · 비가동 계획은 모델링하지 않아 0이다.
/// </summary>
public sealed record E10Breakdown(
    TimeSpan Productive,
    TimeSpan Standby,
    TimeSpan Engineering,
    TimeSpan ScheduledDown,
    TimeSpan UnscheduledDown,
    TimeSpan NonScheduled)
{
    public static readonly E10Breakdown Zero = new(default, default, default, default, default, default);

    /// <summary>전체 시간 (6개 상태의 합 = 관측 기간).</summary>
    public TimeSpan Total => Productive + Standby + Engineering + ScheduledDown + UnscheduledDown + NonScheduled;

    /// <summary>운영 시간 = 전체 − 비가동 계획.</summary>
    public TimeSpan OperationsTime => Total - NonScheduled;

    /// <summary>가동 가능 시간 (Uptime) = 생산 + 대기 + 엔지니어링.</summary>
    public TimeSpan Uptime => Productive + Standby + Engineering;

    /// <summary>정지 시간 (Downtime) = 계획 정지 + 비계획 정지.</summary>
    public TimeSpan Downtime => ScheduledDown + UnscheduledDown;

    /// <summary>가용률 (Operational Uptime) = Uptime / 운영 시간. 장비가 "쓸 수 있는 상태"였던 비율.</summary>
    public double UptimeRatio => Ratio(Uptime, OperationsTime);

    /// <summary>운영 가동률 (Operational Utilization) = 생산 / 운영 시간.</summary>
    public double OperationalUtilization => Ratio(Productive, OperationsTime);

    /// <summary>전체 가동률 (Total Utilization) = 생산 / 전체 시간.</summary>
    public double TotalUtilization => Ratio(Productive, Total);

    /// <summary>
    /// 가용 시간 대비 가동률 = 생산 / Uptime. 장비가 쓸 수 있었던 시간 중 실제로 생산한 비율.
    /// 낮으면 장비가 아니라 WIP 공급(앞 공정)이 문제라는 뜻.
    /// </summary>
    public double UtilizationOfUptime => Ratio(Productive, Uptime);

    /// <summary>상태 하나의 시간.</summary>
    public TimeSpan this[E10State state] => state switch
    {
        E10State.Productive => Productive,
        E10State.Standby => Standby,
        E10State.Engineering => Engineering,
        E10State.ScheduledDown => ScheduledDown,
        E10State.UnscheduledDown => UnscheduledDown,
        E10State.NonScheduled => NonScheduled,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    /// <summary>상태 하나가 전체 시간에서 차지하는 비율.</summary>
    public double Share(E10State state) => Ratio(this[state], Total);

    public static E10Breakdown operator +(E10Breakdown a, E10Breakdown b) => new(
        a.Productive + b.Productive, a.Standby + b.Standby, a.Engineering + b.Engineering,
        a.ScheduledDown + b.ScheduledDown, a.UnscheduledDown + b.UnscheduledDown, a.NonScheduled + b.NonScheduled);

    private static double Ratio(TimeSpan x, TimeSpan total) => total <= TimeSpan.Zero ? 0 : x / total;
}
