namespace APSFlow.Engine.Enterprise;

/// <summary>수주 구분.</summary>
public enum OrderType
{
    Normal,

    /// <summary>긴급 주문 (Hot Lot으로 투입).</summary>
    Urgent,
}

/// <summary>Lot 정보의 출처.</summary>
public enum LotSource
{
    /// <summary>MES 재공 : 계획 시작 시점에 이미 공장 안에서 진행 중인 Lot.</summary>
    MesWip,

    /// <summary>ERP 수주에서 만든 투입 예정 Lot (APS가 투입 시점을 계획).</summary>
    ErpPlanned,
}

/// <summary>ERP 품목 : 제품과 그 제품을 만드는 공정 흐름(Route).</summary>
public sealed record Product(string Id, string Name, string Family, string RouteId);

/// <summary>ERP 수주. Due는 계획 시작부터의 경과 시간.</summary>
public sealed record SalesOrder(
    string Id, string Customer, string ProductId, int LotQty, int WaferQty, TimeSpan Due, OrderType Type, DateTime ReceivedAt);

/// <summary>Lot과 수주의 연결 (어느 주문을 위해 만드는 Lot인지).</summary>
public sealed record LotLink(string LotId, string OrderId, int WaferQty, LotSource Source);

/// <summary>시스템 간 연계(인터페이스) 실행 기록.</summary>
/// <param name="System">상대 시스템 (ERP / MES).</param>
/// <param name="Direction">IN = APS가 받음, OUT = APS가 보냄.</param>
/// <param name="Status">OK / WARN / FAIL.</param>
/// <param name="RefId">관련 번호 (예 : 확정한 계획의 RUN_ID).</param>
public sealed record InterfaceRecord(
    DateTime At, string System, string Direction, string Name, int Records, string Status, string? Message = null, long? RefId = null);

/// <summary>
/// APS가 다른 시스템에서 받아 쓰는 업무 데이터 묶음.
/// ERP : 품목, 수주 → 무엇을 언제까지 만들어야 하는가 (수요, 납기)
/// MES : 재공 Lot 위치, 설비 상태(고장·PM) → 지금 공장이 어떤 상태인가 (FabModel의 Lot·Downtime으로 반영)
/// APS : 둘을 합쳐 계획을 만들고, 확정한 계획(작업 지시)을 MES로 보낸다.
/// 시간 값은 모두 PlanStart(계획 시작 시각)부터의 경과 시간이다.
/// </summary>
public sealed class EnterpriseData
{
    public DateTime PlanStart { get; init; } = DateTime.Today.AddHours(6);
    public List<Product> Products { get; } = [];
    public List<SalesOrder> Orders { get; } = [];
    public Dictionary<string, LotLink> Lots { get; } = [];
    public List<InterfaceRecord> Interfaces { get; } = [];

    public Product? ProductOfRoute(string routeId) => Products.FirstOrDefault(p => p.RouteId == routeId);

    public SalesOrder? OrderOfLot(string lotId) =>
        Lots.TryGetValue(lotId, out var link) ? Orders.FirstOrDefault(o => o.Id == link.OrderId) : null;
}
