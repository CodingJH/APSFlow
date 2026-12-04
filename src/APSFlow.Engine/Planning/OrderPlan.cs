using APSFlow.Engine.Enterprise;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Planning;

/// <summary>수주 하나의 납기 약속 : 그 주문의 Lot이 모두 끝나는 예상 시각과 납기를 비교한다.</summary>
public sealed record OrderCommit(SalesOrder Order, string ProductName, int Lots, int WipLots, int LateLots, TimeSpan ExpectedCompletion)
{
    /// <summary>납기 대비 여유 (양수 = 여유, 음수 = 지연).</summary>
    public TimeSpan Margin => Order.Due - ExpectedCompletion;
    public bool OnTime => Margin >= TimeSpan.Zero;
}

/// <summary>시뮬레이션 결과를 ERP 수주 단위로 묶어 본다 (영업·고객 관점의 납기 약속).</summary>
public static class OrderPlan
{
    public static IReadOnlyList<OrderCommit> From(SimulationResult result, EnterpriseData enterprise)
    {
        var lots = result.Lots.ToDictionary(l => l.LotId);
        return enterprise.Orders
            .Select(o =>
            {
                var mine = enterprise.Lots.Values.Where(x => x.OrderId == o.Id && lots.ContainsKey(x.LotId))
                    .Select(x => lots[x.LotId]).ToList();
                var product = enterprise.Products.FirstOrDefault(p => p.Id == o.ProductId)?.Name ?? o.ProductId;
                return mine.Count == 0
                    ? null
                    : new OrderCommit(o, product, mine.Count, mine.Count(l => l.IsWip), mine.Count(l => l.OnTime == false),
                        mine.Max(l => l.CompletionTime));
            })
            .OfType<OrderCommit>()
            .OrderBy(c => c.Margin)
            .ToList();
    }
}
