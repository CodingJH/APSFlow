using APSFlow.Engine.Model;
using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>기준 정보(장비 그룹, 장비, Route, Step, Q-time, Lot)를 DB와 주고받는다.</summary>
public sealed class FabRepository(string connectionString)
{
    /// <summary>DB의 기준 정보로 FabModel을 만든다.</summary>
    public FabModel Load()
    {
        using var c = new OracleConnection(connectionString);
        c.Open();

        var fab = new FabModel();

        fab.ToolGroups.AddRange(Db.Query(c,
            "SELECT TOOL_GROUP_ID, NAME, SETUP_MIN FROM TOOL_GROUP ORDER BY TOOL_GROUP_ID",
            r => new ToolGroup(r.Str("TOOL_GROUP_ID"), r.Str("NAME"), r.Minutes("SETUP_MIN"))));

        fab.Tools.AddRange(Db.Query(c,
            "SELECT TOOL_ID, TOOL_GROUP_ID FROM TOOL ORDER BY TOOL_ID",
            r => new Tool(r.Str("TOOL_ID"), r.Str("TOOL_GROUP_ID"))));

        var steps = Db.Query(c,
            "SELECT ROUTE_ID, STEP_ID, TOOL_GROUP_ID, PROCESS_MIN, SETUP_KEY FROM ROUTE_STEP ORDER BY ROUTE_ID, SEQ",
            r => (RouteId: r.Str("ROUTE_ID"),
                  Step: new Step(r.Str("STEP_ID"), r.Str("TOOL_GROUP_ID"), r.Minutes("PROCESS_MIN"), r.StrOrNull("SETUP_KEY"))))
            .ToLookup(x => x.RouteId, x => x.Step);

        var qTimes = Db.Query(c,
            "SELECT ROUTE_ID, FROM_STEP_ID, TO_STEP_ID, LIMIT_MIN FROM QTIME_CONSTRAINT",
            r => (RouteId: r.Str("ROUTE_ID"),
                  QTime: new QTimeConstraint(r.Str("FROM_STEP_ID"), r.Str("TO_STEP_ID"), r.Minutes("LIMIT_MIN"))))
            .ToLookup(x => x.RouteId, x => x.QTime);

        fab.Routes.AddRange(Db.Query(c, "SELECT ROUTE_ID FROM ROUTE ORDER BY ROUTE_ID", r => r.Str("ROUTE_ID"))
            .Select(id => new Route(id, steps[id], qTimes[id])));

        var routes = fab.Routes.ToDictionary(r => r.Id);
        fab.Lots.AddRange(Db.Query(c,
            "SELECT LOT_ID, ROUTE_ID, RELEASE_MIN, PRIORITY, DUE_MIN FROM LOT ORDER BY RELEASE_MIN, LOT_ID",
            r => new Lot(r.Str("LOT_ID"), routes[r.Str("ROUTE_ID")], r.Minutes("RELEASE_MIN"), r.Int("PRIORITY"), r.MinutesOrNull("DUE_MIN"))));

        return fab;
    }

    /// <summary>기준 정보를 모두 지우고 주어진 FabModel로 바꾼다 (하나의 트랜잭션).</summary>
    public void ReplaceAll(FabModel fab)
    {
        var errors = fab.Validate();
        if (errors.Count > 0)
            throw new InvalidOperationException("모델 오류:" + Environment.NewLine + string.Join(Environment.NewLine, errors));

        using var c = new OracleConnection(connectionString);
        c.Open();
        using var tx = c.BeginTransaction();

        // FK 역순으로 삭제
        foreach (var table in new[] { "LOT", "QTIME_CONSTRAINT", "ROUTE_STEP", "ROUTE", "TOOL", "TOOL_GROUP" })
            Db.Execute(c, tx, $"DELETE FROM {table}");

        foreach (var g in fab.ToolGroups)
            Db.Execute(c, tx, "INSERT INTO TOOL_GROUP (TOOL_GROUP_ID, NAME, SETUP_MIN) VALUES (:p_id, :p_name, :p_setup)",
                ("p_id", g.Id), ("p_name", g.Name), ("p_setup", Db.ToMinutes(g.SetupTime)));

        foreach (var t in fab.Tools)
            Db.Execute(c, tx, "INSERT INTO TOOL (TOOL_ID, TOOL_GROUP_ID) VALUES (:p_id, :grp)",
                ("p_id", t.Id), ("grp", t.ToolGroupId));

        foreach (var route in fab.Routes)
        {
            Db.Execute(c, tx, "INSERT INTO ROUTE (ROUTE_ID) VALUES (:p_id)", ("p_id", route.Id));

            for (var i = 0; i < route.Steps.Count; i++)
            {
                var s = route.Steps[i];
                Db.Execute(c, tx,
                    "INSERT INTO ROUTE_STEP (ROUTE_ID, STEP_ID, SEQ, TOOL_GROUP_ID, PROCESS_MIN, SETUP_KEY) " +
                    "VALUES (:route, :step, :seq, :grp, :proc, :setupKey)",
                    ("route", route.Id), ("step", s.Id), ("seq", i + 1), ("grp", s.ToolGroupId),
                    ("proc", Db.ToMinutes(s.ProcessTime)), ("setupKey", s.SetupKey));
            }

            foreach (var q in route.QTimes)
                Db.Execute(c, tx,
                    "INSERT INTO QTIME_CONSTRAINT (ROUTE_ID, FROM_STEP_ID, TO_STEP_ID, LIMIT_MIN) VALUES (:route, :p_from, :p_to, :p_limit)",
                    ("route", route.Id), ("p_from", q.FromStepId), ("p_to", q.ToStepId), ("p_limit", Db.ToMinutes(q.Limit)));
        }

        foreach (var lot in fab.Lots)
            Db.Execute(c, tx, "INSERT INTO LOT (LOT_ID, ROUTE_ID, RELEASE_MIN, PRIORITY, DUE_MIN) VALUES (:p_id, :route, :rel, :pri, :due)",
                ("p_id", lot.Id), ("route", lot.Route.Id), ("rel", Db.ToMinutes(lot.ReleaseTime)), ("pri", lot.Priority),
                ("due", lot.DueTime is { } due ? Db.ToMinutes(due) : null));

        tx.Commit();
    }
}
