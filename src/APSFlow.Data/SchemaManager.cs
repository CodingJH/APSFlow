using System.Reflection;
using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>
/// 프로젝트에 포함된 SQL 스크립트(Sql/*.sql)로 테이블을 만들거나 지운다.
/// 스크립트는 세미콜론(;)으로 끝나는 문장 단위로 나눠 하나씩 실행한다.
/// </summary>
public sealed class SchemaManager(string connectionString)
{
    /// <summary>테이블이 없으면 만든다 (있으면 그대로 둔다).</summary>
    public void EnsureCreated()
    {
        RunScript("schema.sql");
        Migrate();
    }

    /// <summary>예전 스키마로 만든 DB에 새 컬럼을 추가한다 (데이터는 유지).</summary>
    private void Migrate()
    {
        using var c = new OracleConnection(connectionString);
        c.Open();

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
            ("SUPPORT_INQUIRY", "PHONE_REGION", "CHAR(2) DEFAULT 'KR' NOT NULL"),
            ("SUPPORT_INQUIRY", "PHONE_COUNTRY_CODE", "VARCHAR2(6) DEFAULT '+82' NOT NULL"),
        ];

        foreach (var (table, column, definition) in added)
        {
            var exists = Db.Query(c,
                "SELECT COUNT(*) AS N FROM USER_TAB_COLUMNS WHERE TABLE_NAME = :p_table AND COLUMN_NAME = :p_column",
                r => r.Int("N"), ("p_table", table), ("p_column", column)).Single() > 0;
            if (!exists)
                Db.Execute(c, null, $"ALTER TABLE {table} ADD ({column} {definition})");
        }
    }

    /// <summary>모든 테이블을 지우고 새로 만든다. 데이터가 모두 사라진다.</summary>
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
