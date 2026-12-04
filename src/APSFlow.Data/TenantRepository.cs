using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>
/// 회원별 데이터 공간(테넌트)을 만들고 지운다.
/// 승인된 회원은 공개 데이터(PUBLIC)를 복사한 자기 공간에서 기준 정보 · 수주 · 재공 · 실행 이력을 따로 쌓는다.
/// </summary>
public sealed class TenantRepository(string connectionString)
{
    /// <summary>
    /// 공개 데이터를 tenant 공간으로 복사한다 (그 공간의 기준 정보 · 연계 이력은 먼저 지운다). 실행 이력은 복사하지 않는다.
    /// </summary>
    public void CopyPublicTo(string tenant)
    {
        if (tenant == Tenants.Public)
            throw new ArgumentException("공개 데이터 공간으로는 복사할 수 없습니다.", nameof(tenant));

        using var c = new OracleConnection(connectionString);
        c.Open();
        using var tx = c.BeginTransaction();
        DeleteMaster(c, tx, tenant);
        foreach (var table in SchemaManager.TenantTables.Append("IF_LOG"))
        {
            var list = string.Join(", ", CopyColumns(c, table));
            Db.Execute(c, tx, $"INSERT INTO {table} (TENANT_ID, {list}) SELECT :p_tenant, {list} FROM {table} WHERE TENANT_ID = :p_public " +
                              (table == "IF_LOG" ? "ORDER BY IF_ID" : ""),
                ("p_tenant", tenant), ("p_public", Tenants.Public));
        }
        tx.Commit();
    }

    /// <summary>내 데이터 초기화 : 실행 이력까지 지우고 공개 데이터로 다시 채운다.</summary>
    public void Reset(string tenant)
    {
        DeleteRuns(tenant);
        CopyPublicTo(tenant);
    }

    /// <summary>tenant 공간의 모든 데이터를 지운다 (회원 삭제 때).</summary>
    public void Delete(string tenant)
    {
        if (tenant == Tenants.Public)
            throw new ArgumentException("공개 데이터 공간은 지울 수 없습니다.", nameof(tenant));
        using var c = new OracleConnection(connectionString);
        c.Open();
        using var tx = c.BeginTransaction();
        DeleteMaster(c, tx, tenant);
        Db.Execute(c, tx, "DELETE FROM SIM_RUN WHERE TENANT_ID = :p_tenant", ("p_tenant", tenant));
        tx.Commit();
    }

    /// <summary>tenant 공간의 기준 정보 행 수 (복사 확인용).</summary>
    public int CountLots(string tenant)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        return Db.Query(c, "SELECT COUNT(*) AS N FROM LOT WHERE TENANT_ID = :p_tenant", r => r.Int("N"), ("p_tenant", tenant)).Single();
    }

    private void DeleteRuns(string tenant)
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        Db.Execute(c, null, "DELETE FROM SIM_RUN WHERE TENANT_ID = :p_tenant", ("p_tenant", tenant));
    }

    private static void DeleteMaster(OracleConnection c, OracleTransaction tx, string tenant)
    {
        foreach (var table in SchemaManager.TenantTables.Reverse().Append("IF_LOG"))
            Db.Execute(c, tx, $"DELETE FROM {table} WHERE TENANT_ID = :p_tenant", ("p_tenant", tenant));
    }

    /// <summary>복사할 컬럼 : TENANT_ID와 자동 번호(identity) 컬럼을 뺀 나머지.</summary>
    private static List<string> CopyColumns(OracleConnection c, string table) =>
        Db.Query(c,
            "SELECT COLUMN_NAME FROM USER_TAB_COLUMNS WHERE TABLE_NAME = :p_table AND COLUMN_NAME <> 'TENANT_ID' " +
            "AND IDENTITY_COLUMN = 'NO' ORDER BY COLUMN_ID",
            r => r.Str("COLUMN_NAME"), ("p_table", table));
}
