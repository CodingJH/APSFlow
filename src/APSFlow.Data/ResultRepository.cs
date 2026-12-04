using System.Data;
using APSFlow.Engine.Simulation;
using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>저장된 시뮬레이션 실행 1건의 요약.</summary>
public sealed record RunSummary(
    long RunId, string RuleName, DateTime RunAt, int LotCount,
    double MakespanMin, double AvgCycleTimeMin, int SetupCount, int QTimeViolations);

/// <summary>시뮬레이션 결과를 DB에 저장하고 이력을 조회한다.</summary>
/// <param name="tenant">데이터 공간. 이력 조회 · 삭제는 이 공간의 실행만 다룬다.</param>
public sealed class ResultRepository(string connectionString, string tenant = Tenants.Public)
{
    private (string, object?) T => ("p_tenant", tenant);

    /// <summary>결과 전체(요약 + 작업 + Lot + 장비 + Q-time 위반)를 저장하고 새 RUN_ID를 돌려준다.</summary>
    public long Save(SimulationResult result)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        using var tx = c.BeginTransaction();

        long runId;
        using (var cmd = Db.Command(c,
                   "INSERT INTO SIM_RUN (TENANT_ID, RULE_NAME, LOT_COUNT, MAKESPAN_MIN, AVG_CT_MIN, SETUP_COUNT, QTIME_VIOLATIONS) " +
                   "VALUES (:p_tenant, :p_rule, :p_lots, :makespan, :avgct, :setups, :qtime) RETURNING RUN_ID INTO :runId",
                   tx,
                   ("p_rule", result.RuleName), ("p_lots", result.Lots.Count),
                   ("makespan", Db.ToMinutes(result.Makespan)), ("avgct", Db.ToMinutes(result.AverageCycleTime)),
                   ("setups", result.TotalSetupCount), ("qtime", result.QTimeViolations.Count), T))
        {
            var idParam = new OracleParameter("runId", OracleDbType.Int64, ParameterDirection.Output);
            cmd.Parameters.Add(idParam);
            cmd.ExecuteNonQuery();
            runId = long.Parse(idParam.Value!.ToString()!);
        }

        foreach (var o in result.Operations)
            Db.Execute(c, tx,
                "INSERT INTO SIM_OPERATION (RUN_ID, LOT_ID, STEP_ID, TOOL_GROUP_ID, TOOL_ID, QUEUE_MIN, START_MIN, SETUP_MIN, END_MIN) " +
                "VALUES (:run, :lot, :step, :grp, :tool, :p_queue, :p_start, :p_setup, :p_end)",
                ("run", runId), ("lot", o.LotId), ("step", o.StepId), ("grp", o.ToolGroupId), ("tool", o.ToolId),
                ("p_queue", Db.ToMinutes(o.QueueEntered)), ("p_start", Db.ToMinutes(o.Start)),
                ("p_setup", Db.ToMinutes(o.SetupTime)), ("p_end", Db.ToMinutes(o.End)));

        foreach (var l in result.Lots)
            Db.Execute(c, tx,
                "INSERT INTO SIM_LOT_RESULT (RUN_ID, LOT_ID, PRIORITY, RELEASE_MIN, COMPLETION_MIN, WAIT_MIN) " +
                "VALUES (:run, :lot, :pri, :rel, :comp, :wait)",
                ("run", runId), ("lot", l.LotId), ("pri", l.Priority), ("rel", Db.ToMinutes(l.ReleaseTime)),
                ("comp", Db.ToMinutes(l.CompletionTime)), ("wait", Db.ToMinutes(l.TotalWaitTime)));

        foreach (var t in result.Tools)
            Db.Execute(c, tx,
                "INSERT INTO SIM_TOOL_RESULT (RUN_ID, TOOL_ID, TOOL_GROUP_ID, BUSY_MIN, SETUP_MIN, SETUP_COUNT, UTILIZATION, SETUP_RATIO) " +
                "VALUES (:run, :tool, :grp, :busy, :p_setup, :cnt, :util, :ratio)",
                ("run", runId), ("tool", t.ToolId), ("grp", t.ToolGroupId), ("busy", Db.ToMinutes(t.BusyTime)),
                ("p_setup", Db.ToMinutes(t.SetupTime)), ("cnt", t.SetupCount),
                ("util", Math.Round((decimal)t.Utilization, 6)), ("ratio", Math.Round((decimal)t.SetupRatio, 6)));

        foreach (var v in result.QTimeViolations)
            Db.Execute(c, tx,
                "INSERT INTO SIM_QTIME_VIOLATION (RUN_ID, LOT_ID, FROM_STEP_ID, TO_STEP_ID, LIMIT_MIN, ACTUAL_MIN) " +
                "VALUES (:run, :lot, :p_from, :p_to, :p_limit, :p_actual)",
                ("run", runId), ("lot", v.LotId), ("p_from", v.FromStepId), ("p_to", v.ToStepId),
                ("p_limit", Db.ToMinutes(v.Limit)), ("p_actual", Db.ToMinutes(v.Actual)));

        tx.Commit();
        return runId;
    }

    /// <summary>최근 실행 이력 (최신순).</summary>
    public List<RunSummary> ListRuns(int max = 100)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        return Db.Query(c,
            "SELECT RUN_ID, RULE_NAME, RUN_AT, LOT_COUNT, MAKESPAN_MIN, AVG_CT_MIN, SETUP_COUNT, QTIME_VIOLATIONS " +
            "FROM SIM_RUN WHERE TENANT_ID = :p_tenant ORDER BY RUN_ID DESC FETCH FIRST :p_max ROWS ONLY",
            r => new RunSummary(
                (long)r.GetDecimal(r.GetOrdinal("RUN_ID")),
                r.Str("RULE_NAME"),
                r.GetDateTime(r.GetOrdinal("RUN_AT")),
                r.Int("LOT_COUNT"),
                r.Minutes("MAKESPAN_MIN").TotalMinutes,
                r.Minutes("AVG_CT_MIN").TotalMinutes,
                r.Int("SETUP_COUNT"),
                r.Int("QTIME_VIOLATIONS")),
            ("p_max", max), T);
    }

    /// <summary>저장된 실행 1건의 작업 기록 수 (검증용).</summary>
    public int CountOperations(long runId)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        return Db.Query(c, "SELECT COUNT(*) AS CNT FROM SIM_OPERATION O JOIN SIM_RUN R ON R.RUN_ID = O.RUN_ID WHERE O.RUN_ID = :run AND R.TENANT_ID = :p_tenant",
            r => r.Int("CNT"), ("run", runId), T).Single();
    }

    /// <summary>저장된 실행 1건의 작업 기록 (Frozen 구간 재계획용 : 확정한 계획에서 고정할 작업).</summary>
    public List<FrozenOperation> LoadOperations(long runId)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        return Db.Query(c, "SELECT O.LOT_ID, O.STEP_ID, O.TOOL_ID, O.START_MIN FROM SIM_OPERATION O JOIN SIM_RUN R ON R.RUN_ID = O.RUN_ID " +
            "WHERE O.RUN_ID = :run AND R.TENANT_ID = :p_tenant ORDER BY O.START_MIN, O.TOOL_ID",
            r => new FrozenOperation(r.Str("LOT_ID"), r.Str("STEP_ID"), r.Str("TOOL_ID"), r.Minutes("START_MIN")), ("run", runId), T);
    }

    /// <summary>실행 1건 삭제 (작업·Lot·장비·Q-time 결과는 FK ON DELETE CASCADE로 함께 삭제).</summary>
    public void Delete(long runId)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        Db.Execute(c, null, "DELETE FROM SIM_RUN WHERE RUN_ID = :run AND TENANT_ID = :p_tenant", ("run", runId), T);
    }
}
