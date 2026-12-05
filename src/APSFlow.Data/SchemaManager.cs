using System.Reflection;
using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>
/// 프로젝트에 포함된 SQL 스크립트(Sql/*.sql)로 테이블을 만들거나 지운다.
/// 스크립트는 세미콜론(;)으로 끝나는 문장 단위로 나눠 하나씩 실행한다.
/// </summary>
public sealed class SchemaManager(string connectionString)
{
    /// <summary>회원별 데이터 공간(TENANT_ID)을 키에 넣는 기준 정보 · 연계 테이블 (FK 순서 : 부모 먼저).</summary>
    internal static readonly string[] TenantTables =
        ["TOOL_GROUP", "TOOL", "ROUTE", "ROUTE_STEP", "QTIME_CONSTRAINT", "LOT", "PRODUCT", "SALES_ORDER", "TOOL_EVENT", "APS_CONFIG"];

    private const string TenantMigration = "TENANT_V1";
    private const string RoleMigration = "ROLE_DEVELOPER_V1";

    /// <summary>테이블이 없으면 만들고, 예전 스키마로 만든 DB는 데이터를 유지한 채 새 구조로 바꾼다.</summary>
    public void EnsureCreated()
    {
        using var c = new OracleConnection(connectionString);
        c.Open();

        // 1) TENANT_ID가 없는 예전 기준 정보 테이블 : 백업(*_BAK) 후 지운다 → 아래 스크립트가 새 구조로 다시 만든다
        if (TableExists(c, "TOOL_GROUP") && !ColumnExists(c, "TOOL_GROUP", "TENANT_ID"))
        {
            foreach (var table in TenantTables)
                if (TableExists(c, table) && !TableExists(c, table + "_BAK"))
                    Db.Execute(c, null, $"CREATE TABLE {table}_BAK AS SELECT * FROM {table}");
            foreach (var table in TenantTables.Reverse())
                Db.Execute(c, null, $"DROP TABLE IF EXISTS {table} CASCADE CONSTRAINTS");
        }

        // 2) 나중에 추가된 컬럼 (인덱스가 이 컬럼을 쓰므로 스크립트보다 먼저)
        AddColumns(c);

        // 3) 없는 테이블 · 인덱스 만들기
        foreach (var statement in SplitStatements(ReadScript("schema.sql")))
            Db.Execute(c, null, statement);
        AddColumns(c);

        // 4) 백업한 예전 데이터를 공개 데이터 공간(PUBLIC)으로 옮긴다 (한 번만)
        if (!MigrationDone(c, TenantMigration))
        {
            using var tx = c.BeginTransaction();
            foreach (var table in TenantTables)
            {
                if (!TableExists(c, table + "_BAK"))
                    continue;
                var columns = Db.Query(c,
                    "SELECT COLUMN_NAME FROM USER_TAB_COLUMNS WHERE TABLE_NAME = :p_table ORDER BY COLUMN_ID",
                    r => r.Str("COLUMN_NAME"), ("p_table", table + "_BAK"));
                var list = string.Join(", ", columns);
                Db.Execute(c, tx, $"INSERT INTO {table} (TENANT_ID, {list}) SELECT '{Tenants.Public}', {list} FROM {table}_BAK");
            }
            Db.Execute(c, tx, "INSERT INTO SCHEMA_MIGRATION (NAME) VALUES (:p_name)", ("p_name", TenantMigration));
            tx.Commit();
        }

        // 5) 권한에 개발자(DEVELOPER) 추가 : 예전 DB의 CHECK 제약을 새 값 목록으로 바꾼다 (한 번만)
        if (!MigrationDone(c, RoleMigration))
        {
            Db.Execute(c, null, "ALTER TABLE MEMBER DROP CONSTRAINT CK_MEMBER_ROLE");
            Db.Execute(c, null, "ALTER TABLE MEMBER ADD CONSTRAINT CK_MEMBER_ROLE CHECK (ROLE IN ('USER', 'DEVELOPER', 'ADMIN'))");
            Db.Execute(c, null, "INSERT INTO SCHEMA_MIGRATION (NAME) VALUES (:p_name)", ("p_name", RoleMigration));
        }
    }

    /// <summary>마이그레이션 확인용 : 테이블별 (백업 행 수, 공개 데이터 행 수). 백업이 없으면 백업 행 수는 null.</summary>
    public List<(string Table, int? Backup, int Public)> MigrationReport()
    {
        using var c = new OracleConnection(connectionString);
        c.Open();
        return TenantTables.Select(t => (t,
            TableExists(c, t + "_BAK") ? Db.Query(c, $"SELECT COUNT(*) AS N FROM {t}_BAK", r => r.Int("N")).Single() : (int?)null,
            Db.Query(c, $"SELECT COUNT(*) AS N FROM {t} WHERE TENANT_ID = :p_t", r => r.Int("N"), ("p_t", Tenants.Public)).Single())).ToList();
    }

    private static void AddColumns(OracleConnection c)
    {
        // (테이블, 컬럼, 추가할 정의) — 나중에 추가된 컬럼만 적는다
        (string Table, string Column, string Definition)[] added =
        [
            ("TOOL_GROUP", "SORT_ORDER", "NUMBER(3) DEFAULT 0 NOT NULL"),
            ("TOOL_GROUP", "BATCH_SIZE", "NUMBER(3) DEFAULT 1 NOT NULL"),
            ("TOOL_GROUP", "MIN_BATCH", "NUMBER(3) DEFAULT 1 NOT NULL"),
            ("TOOL_GROUP", "BATCH_WAIT_MIN", "NUMBER(10,2) DEFAULT 0 NOT NULL"),
            ("LOT", "DUE_MIN", "NUMBER(10,2)"),
            ("LOT", "ORDER_ID", "VARCHAR2(30)"),
            ("LOT", "WAFER_QTY", "NUMBER(3) DEFAULT 25 NOT NULL"),
            ("LOT", "START_SEQ", "NUMBER(5) DEFAULT 1 NOT NULL"),
            ("LOT", "LOT_SOURCE", "VARCHAR2(10) DEFAULT 'ERP' NOT NULL"),
            ("IF_LOG", "TENANT_ID", "VARCHAR2(20) DEFAULT 'PUBLIC' NOT NULL"),
            ("SIM_RUN", "TENANT_ID", "VARCHAR2(20) DEFAULT 'PUBLIC' NOT NULL"),
            ("SUPPORT_INQUIRY", "PHONE_REGION", "CHAR(2) DEFAULT 'KR' NOT NULL"),
            ("SUPPORT_INQUIRY", "PHONE_COUNTRY_CODE", "VARCHAR2(6) DEFAULT '+82' NOT NULL"),
            ("SUPPORT_INQUIRY", "MEMBER_ID", "NUMBER"),
            ("SUPPORT_INQUIRY", "ADMIN_MEMO", "VARCHAR2(2000 CHAR)"),
            ("SUPPORT_INQUIRY", "HANDLED_AT", "TIMESTAMP"),
            ("SUPPORT_INQUIRY", "HANDLED_BY", "NUMBER"),
        ];

        foreach (var (table, column, definition) in added)
            if (TableExists(c, table) && !ColumnExists(c, table, column))
                Db.Execute(c, null, $"ALTER TABLE {table} ADD ({column} {definition})");
    }

    private static bool TableExists(OracleConnection c, string table) =>
        Db.Query(c, "SELECT COUNT(*) AS N FROM USER_TABLES WHERE TABLE_NAME = :p_table", r => r.Int("N"), ("p_table", table)).Single() > 0;

    private static bool ColumnExists(OracleConnection c, string table, string column) =>
        Db.Query(c, "SELECT COUNT(*) AS N FROM USER_TAB_COLUMNS WHERE TABLE_NAME = :p_table AND COLUMN_NAME = :p_column",
            r => r.Int("N"), ("p_table", table), ("p_column", column)).Single() > 0;

    private static bool MigrationDone(OracleConnection c, string name) =>
        Db.Query(c, "SELECT COUNT(*) AS N FROM SCHEMA_MIGRATION WHERE NAME = :p_name", r => r.Int("N"), ("p_name", name)).Single() > 0;

    /// <summary>모든 테이블을 지우고 새로 만든다. 데이터가 모두 사라진다 (회원 포함).</summary>
    public void Recreate()
    {
        RunScript("drop.sql");
        RunScript("schema.sql");
    }

    private void RunScript(string name)
    {
        using var connection = new OracleConnection(connectionString);
        connection.Open();
        foreach (var statement in SplitStatements(ReadScript(name)))
            Db.Execute(connection, null, statement);
    }

    private static string ReadScript(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("." + name, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static IEnumerable<string> SplitStatements(string script)
    {
        var lines = script.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => !l.TrimStart().StartsWith("--", StringComparison.Ordinal));

        return string.Join('\n', lines)
            .Split(';')
            .Select(s => s.Trim())
            .Where(s => s.Length > 0);
    }
}

/// <summary>데이터 공간(테넌트) 이름 규칙.</summary>
public static class Tenants
{
    /// <summary>손님 · 승인 전 회원이 보는 공개 데모 데이터.</summary>
    public const string Public = "PUBLIC";

    /// <summary>승인된 회원의 데이터 공간.</summary>
    public static string OfMember(long memberId) => $"M{memberId}";
}
