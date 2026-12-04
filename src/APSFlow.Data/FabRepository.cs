using System.Globalization;
using APSFlow.Engine.Enterprise;
using APSFlow.Engine.Model;
using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>
/// 기준 정보(장비 그룹, 장비, Route, Step, Q-time, Lot)와 연계 데이터(ERP 품목·수주, MES 재공 위치·설비 이벤트)를 DB와 주고받는다.
/// </summary>
/// <param name="tenant">데이터 공간 (기본 : 공개 데이터 <see cref="Tenants.Public"/>). 모든 조회 · 저장이 이 공간 안에서만 일어난다.</param>
public sealed class FabRepository(string connectionString, string tenant = Tenants.Public)
{
    private (string, object?) T => ("p_tenant", tenant);

    private const string PlanStartKey = "PLAN_START";
    private const string PlanStartFormat = "yyyy-MM-dd HH:mm";

    /// <summary>DB의 기준 정보 + MES 재공·설비 이벤트로 FabModel을 만든다.</summary>
    public FabModel Load()
    {
        using var c = new OracleConnection(connectionString);
        c.Open();

        var fab = new FabModel();

        fab.ToolGroups.AddRange(Db.Query(c,
            "SELECT TOOL_GROUP_ID, NAME, SETUP_MIN, BATCH_SIZE, MIN_BATCH, BATCH_WAIT_MIN FROM TOOL_GROUP WHERE TENANT_ID = :p_tenant ORDER BY SORT_ORDER, TOOL_GROUP_ID",
            r => new ToolGroup(r.Str("TOOL_GROUP_ID"), r.Str("NAME"), r.Minutes("SETUP_MIN"),
                r.Int("BATCH_SIZE"), r.Int("MIN_BATCH"), r.Minutes("BATCH_WAIT_MIN")), T));

        fab.Tools.AddRange(Db.Query(c,
            "SELECT T.TOOL_ID, T.TOOL_GROUP_ID FROM TOOL T JOIN TOOL_GROUP G ON G.TENANT_ID = T.TENANT_ID AND G.TOOL_GROUP_ID = T.TOOL_GROUP_ID " +
            "WHERE T.TENANT_ID = :p_tenant ORDER BY G.SORT_ORDER, T.TOOL_ID",
            r => new Tool(r.Str("TOOL_ID"), r.Str("TOOL_GROUP_ID")), T));

        var steps = Db.Query(c,
            "SELECT ROUTE_ID, STEP_ID, TOOL_GROUP_ID, PROCESS_MIN, SETUP_KEY FROM ROUTE_STEP WHERE TENANT_ID = :p_tenant ORDER BY ROUTE_ID, SEQ",
            r => (RouteId: r.Str("ROUTE_ID"),
                  Step: new Step(r.Str("STEP_ID"), r.Str("TOOL_GROUP_ID"), r.Minutes("PROCESS_MIN"), r.StrOrNull("SETUP_KEY"))), T)
            .ToLookup(x => x.RouteId, x => x.Step);

        var qTimes = Db.Query(c,
            "SELECT ROUTE_ID, FROM_STEP_ID, TO_STEP_ID, LIMIT_MIN FROM QTIME_CONSTRAINT WHERE TENANT_ID = :p_tenant",
            r => (RouteId: r.Str("ROUTE_ID"),
                  QTime: new QTimeConstraint(r.Str("FROM_STEP_ID"), r.Str("TO_STEP_ID"), r.Minutes("LIMIT_MIN"))), T)
            .ToLookup(x => x.RouteId, x => x.QTime);

        fab.Routes.AddRange(Db.Query(c, "SELECT ROUTE_ID FROM ROUTE WHERE TENANT_ID = :p_tenant ORDER BY ROUTE_ID", r => r.Str("ROUTE_ID"), T)
            .Select(id => new Route(id, steps[id], qTimes[id])));

        var routes = fab.Routes.ToDictionary(r => r.Id);
        fab.Lots.AddRange(Db.Query(c,
            "SELECT LOT_ID, ROUTE_ID, RELEASE_MIN, PRIORITY, DUE_MIN, START_SEQ FROM LOT WHERE TENANT_ID = :p_tenant ORDER BY RELEASE_MIN, LOT_ID",
            r => new Lot(r.Str("LOT_ID"), routes[r.Str("ROUTE_ID")], r.Minutes("RELEASE_MIN"), r.Int("PRIORITY"),
                r.MinutesOrNull("DUE_MIN"), r.Int("START_SEQ") - 1), T));

        fab.Downtimes.AddRange(Db.Query(c,
            "SELECT TOOL_ID, START_MIN, DURATION_MIN, EVENT_KIND, NOTE FROM TOOL_EVENT WHERE TENANT_ID = :p_tenant ORDER BY TOOL_ID, START_MIN",
            r => new Downtime(r.Str("TOOL_ID"), r.Minutes("START_MIN"), r.Minutes("DURATION_MIN"),
                r.Str("EVENT_KIND") == "DOWN" ? DowntimeKind.Unscheduled : DowntimeKind.Scheduled, r.StrOrNull("NOTE")), T));

        return fab;
    }

    /// <summary>ERP 품목·수주, Lot-수주 연결, 계획 시작 시각, 연계 이력(최근 200건).</summary>
    public EnterpriseData LoadEnterprise()
    {
        using var c = new OracleConnection(connectionString);
        c.Open();

        var start = Db.Query(c, "SELECT CONFIG_VALUE FROM APS_CONFIG WHERE TENANT_ID = :p_tenant AND CONFIG_KEY = :p_key", r => r.Str("CONFIG_VALUE"),
                ("p_key", PlanStartKey), T)
            .Select(v => DateTime.ParseExact(v, PlanStartFormat, CultureInfo.InvariantCulture))
            .DefaultIfEmpty(DateTime.Today.AddHours(6))
            .First();

        var ent = new EnterpriseData { PlanStart = start };
        ent.Products.AddRange(Db.Query(c, "SELECT PRODUCT_ID, NAME, FAMILY, ROUTE_ID FROM PRODUCT WHERE TENANT_ID = :p_tenant ORDER BY PRODUCT_ID",
            r => new Product(r.Str("PRODUCT_ID"), r.Str("NAME"), r.Str("FAMILY"), r.Str("ROUTE_ID")), T));
        ent.Orders.AddRange(Db.Query(c,
            "SELECT ORDER_ID, CUSTOMER, PRODUCT_ID, LOT_QTY, WAFER_QTY, DUE_MIN, ORDER_TYPE, RECEIVED_AT FROM SALES_ORDER WHERE TENANT_ID = :p_tenant ORDER BY ORDER_ID",
            r => new SalesOrder(r.Str("ORDER_ID"), r.Str("CUSTOMER"), r.Str("PRODUCT_ID"), r.Int("LOT_QTY"), r.Int("WAFER_QTY"),
                r.Minutes("DUE_MIN"), r.Str("ORDER_TYPE") == "URGENT" ? OrderType.Urgent : OrderType.Normal,
                r.GetDateTime(r.GetOrdinal("RECEIVED_AT"))), T));
        foreach (var link in Db.Query(c, "SELECT LOT_ID, ORDER_ID, WAFER_QTY, LOT_SOURCE FROM LOT WHERE TENANT_ID = :p_tenant AND ORDER_ID IS NOT NULL",
                     r => new LotLink(r.Str("LOT_ID"), r.Str("ORDER_ID"), r.Int("WAFER_QTY"),
                         r.Str("LOT_SOURCE") == "MES" ? LotSource.MesWip : LotSource.ErpPlanned), T))
            ent.Lots[link.LotId] = link;
        ent.Interfaces.AddRange(Db.Query(c,
            "SELECT RUN_AT, SYSTEM_NAME, DIRECTION, IF_NAME, RECORD_COUNT, STATUS, MESSAGE, REF_ID FROM IF_LOG WHERE TENANT_ID = :p_tenant " +
            "ORDER BY IF_ID DESC FETCH FIRST 200 ROWS ONLY",
            r => new InterfaceRecord(r.GetDateTime(r.GetOrdinal("RUN_AT")), r.Str("SYSTEM_NAME"), r.Str("DIRECTION"), r.Str("IF_NAME"),
                r.Int("RECORD_COUNT"), r.Str("STATUS"), r.StrOrNull("MESSAGE"),
                r.IsDBNull(r.GetOrdinal("REF_ID")) ? null : (long)r.GetDecimal(r.GetOrdinal("REF_ID"))), T));
        ent.Interfaces.Reverse(); // 오래된 것부터
        return ent;
    }

    /// <summary>연계 실행 기록 1건 추가 (예 : 확정한 계획을 MES로 보냄).</summary>
    public void AddInterface(InterfaceRecord record)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        InsertInterface(c, null, record, tenant);
    }

    /// <summary>
    /// 기준 정보를 모두 지우고 주어진 FabModel로 바꾼다 (하나의 트랜잭션).
    /// enterprise가 있으면 ERP 품목·수주, 계획 시작 시각, 연계 이력도 함께 바꾼다. 시뮬레이션 실행 이력과 문의는 그대로 둔다.
    /// </summary>
    public void ReplaceAll(FabModel fab, EnterpriseData? enterprise = null)
    {
        var errors = fab.Validate();
        if (errors.Count > 0)
            throw new InvalidOperationException("모델 오류 :" + Environment.NewLine + string.Join(Environment.NewLine, errors));

        using var c = new OracleConnection(connectionString);
        c.Open();
        using var tx = c.BeginTransaction();

        // FK 역순으로 삭제
        foreach (var table in new[] { "SALES_ORDER", "PRODUCT", "TOOL_EVENT", "LOT", "QTIME_CONSTRAINT", "ROUTE_STEP", "ROUTE", "TOOL", "TOOL_GROUP" })
            Db.Execute(c, tx, $"DELETE FROM {table} WHERE TENANT_ID = :p_tenant", T);
        if (enterprise is not null)
        {
            Db.Execute(c, tx, "DELETE FROM IF_LOG WHERE TENANT_ID = :p_tenant", T);
            Db.Execute(c, tx, "DELETE FROM APS_CONFIG WHERE TENANT_ID = :p_tenant", T);
        }

        for (var i = 0; i < fab.ToolGroups.Count; i++)
        {
            var g = fab.ToolGroups[i];
            Db.Execute(c, tx, "INSERT INTO TOOL_GROUP (TENANT_ID, TOOL_GROUP_ID, NAME, SETUP_MIN, SORT_ORDER, BATCH_SIZE, MIN_BATCH, BATCH_WAIT_MIN) " +
                "VALUES (:p_tenant, :p_id, :p_name, :p_setup, :p_sort, :p_batch, :p_minbatch, :p_wait)",
                ("p_id", g.Id), ("p_name", g.Name), ("p_setup", Db.ToMinutes(g.SetupTime)), ("p_sort", i + 1),
                ("p_batch", g.BatchSize), ("p_minbatch", g.MinBatchSize), ("p_wait", Db.ToMinutes(g.MaxBatchWait)), T);
        }

        foreach (var t in fab.Tools)
            Db.Execute(c, tx, "INSERT INTO TOOL (TENANT_ID, TOOL_ID, TOOL_GROUP_ID) VALUES (:p_tenant, :p_id, :grp)",
                ("p_id", t.Id), ("grp", t.ToolGroupId), T);

        foreach (var route in fab.Routes)
        {
            Db.Execute(c, tx, "INSERT INTO ROUTE (TENANT_ID, ROUTE_ID) VALUES (:p_tenant, :p_id)", ("p_id", route.Id), T);

            for (var i = 0; i < route.Steps.Count; i++)
            {
                var s = route.Steps[i];
                Db.Execute(c, tx,
                    "INSERT INTO ROUTE_STEP (TENANT_ID, ROUTE_ID, STEP_ID, SEQ, TOOL_GROUP_ID, PROCESS_MIN, SETUP_KEY) " +
                    "VALUES (:p_tenant, :route, :step, :seq, :grp, :proc, :setupKey)",
                    ("route", route.Id), ("step", s.Id), ("seq", i + 1), ("grp", s.ToolGroupId),
                    ("proc", Db.ToMinutes(s.ProcessTime)), ("setupKey", s.SetupKey), T);
            }

            foreach (var q in route.QTimes)
                Db.Execute(c, tx,
                    "INSERT INTO QTIME_CONSTRAINT (TENANT_ID, ROUTE_ID, FROM_STEP_ID, TO_STEP_ID, LIMIT_MIN) VALUES (:p_tenant, :route, :p_from, :p_to, :p_limit)",
                    ("route", route.Id), ("p_from", q.FromStepId), ("p_to", q.ToStepId), ("p_limit", Db.ToMinutes(q.Limit)), T);
        }

        foreach (var lot in fab.Lots)
        {
            var link = enterprise?.Lots.GetValueOrDefault(lot.Id);
            Db.Execute(c, tx,
                "INSERT INTO LOT (TENANT_ID, LOT_ID, ROUTE_ID, RELEASE_MIN, PRIORITY, DUE_MIN, ORDER_ID, WAFER_QTY, START_SEQ, LOT_SOURCE) " +
                "VALUES (:p_tenant, :p_id, :route, :rel, :pri, :due, :p_order, :p_wafer, :p_seq, :p_source)",
                ("p_id", lot.Id), ("route", lot.Route.Id), ("rel", Db.ToMinutes(lot.ReleaseTime)), ("pri", lot.Priority),
                ("due", lot.DueTime is { } due ? Db.ToMinutes(due) : null),
                ("p_order", link?.OrderId), ("p_wafer", link?.WaferQty ?? 25), ("p_seq", lot.StartStepIndex + 1),
                ("p_source", lot.IsWip ? "MES" : "ERP"), T);
        }

        foreach (var d in fab.Downtimes)
            Db.Execute(c, tx,
                "INSERT INTO TOOL_EVENT (TENANT_ID, TOOL_ID, START_MIN, DURATION_MIN, EVENT_KIND, NOTE) VALUES (:p_tenant, :tool, :p_start, :p_dur, :p_kind, :p_note)",
                ("tool", d.ToolId), ("p_start", Db.ToMinutes(d.Start)), ("p_dur", Db.ToMinutes(d.Duration)),
                ("p_kind", d.Kind == DowntimeKind.Unscheduled ? "DOWN" : "PM"), ("p_note", d.Note), T);

        if (enterprise is not null)
        {
            foreach (var p in enterprise.Products)
                Db.Execute(c, tx, "INSERT INTO PRODUCT (TENANT_ID, PRODUCT_ID, NAME, FAMILY, ROUTE_ID) VALUES (:p_tenant, :p_id, :p_name, :p_family, :route)",
                    ("p_id", p.Id), ("p_name", p.Name), ("p_family", p.Family), ("route", p.RouteId), T);

            foreach (var o in enterprise.Orders)
                Db.Execute(c, tx,
                    "INSERT INTO SALES_ORDER (TENANT_ID, ORDER_ID, CUSTOMER, PRODUCT_ID, LOT_QTY, WAFER_QTY, DUE_MIN, ORDER_TYPE, RECEIVED_AT) " +
                    "VALUES (:p_tenant, :p_id, :p_customer, :p_product, :p_lots, :p_wafers, :due, :p_type, :p_received)",
                    ("p_id", o.Id), ("p_customer", o.Customer), ("p_product", o.ProductId), ("p_lots", o.LotQty), ("p_wafers", o.WaferQty),
                    ("due", Db.ToMinutes(o.Due)), ("p_type", o.Type == OrderType.Urgent ? "URGENT" : "NORMAL"), ("p_received", o.ReceivedAt), T);

            Db.Execute(c, tx, "INSERT INTO APS_CONFIG (TENANT_ID, CONFIG_KEY, CONFIG_VALUE) VALUES (:p_tenant, :p_key, :p_value)",
                ("p_key", PlanStartKey), ("p_value", enterprise.PlanStart.ToString(PlanStartFormat, CultureInfo.InvariantCulture)), T);

            foreach (var r in enterprise.Interfaces)
                InsertInterface(c, tx, r, tenant);
        }

        tx.Commit();
    }

    private static void InsertInterface(OracleConnection c, OracleTransaction? tx, InterfaceRecord r, string tenant) =>
        Db.Execute(c, tx,
            "INSERT INTO IF_LOG (TENANT_ID, RUN_AT, SYSTEM_NAME, DIRECTION, IF_NAME, RECORD_COUNT, STATUS, MESSAGE, REF_ID) " +
            "VALUES (:p_tenant, :p_at, :p_system, :p_dir, :p_name, :p_count, :p_status, :p_message, :p_ref)",
            ("p_at", r.At), ("p_system", r.System), ("p_dir", r.Direction), ("p_name", r.Name), ("p_count", r.Records),
            ("p_status", r.Status), ("p_message", r.Message), ("p_ref", r.RefId), ("p_tenant", tenant));
}
