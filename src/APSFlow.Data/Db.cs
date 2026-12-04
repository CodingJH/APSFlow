using Oracle.ManagedDataAccess.Client;

namespace APSFlow.Data;

/// <summary>
/// Oracle 연결과 SQL 실행을 돕는 작은 도우미.
/// 연결 문자열은 코드에 넣지 않고 환경 변수 APSFLOW_ORACLE에서 읽는다
/// (예 : User Id=apsflow;Password=...;Data Source=localhost:1521/FREEPDB1).
/// </summary>
public static class Db
{
    public const string ConnectionEnvVar = "APSFLOW_ORACLE";

    /// <summary>환경 변수에 설정된 연결 문자열. 없으면 null.</summary>
    public static string? ConnectionStringFromEnvironment()
    {
        var value = Environment.GetEnvironmentVariable(ConnectionEnvVar);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    internal static OracleCommand Command(OracleConnection connection, string sql, OracleTransaction? tx = null,
        params (string Name, object? Value)[] parameters)
    {
        var cmd = new OracleCommand(sql, connection) { BindByName = true, Transaction = tx };
        foreach (var (name, value) in parameters)
            cmd.Parameters.Add(new OracleParameter(name, value ?? DBNull.Value));
        return cmd;
    }

    internal static int Execute(OracleConnection connection, OracleTransaction? tx, string sql,
        params (string Name, object? Value)[] parameters)
    {
        using var cmd = Command(connection, sql, tx, parameters);
        return cmd.ExecuteNonQuery();
    }

    internal static List<T> Query<T>(OracleConnection connection, string sql, Func<OracleDataReader, T> map,
        params (string Name, object? Value)[] parameters)
    {
        using var cmd = Command(connection, sql, null, parameters);
        using var reader = cmd.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
            rows.Add(map(reader));
        return rows;
    }

    // 분 단위 NUMBER <-> TimeSpan 변환
    internal static TimeSpan Minutes(this OracleDataReader r, string column) =>
        TimeSpan.FromMinutes((double)r.GetDecimal(r.GetOrdinal(column)));

    internal static TimeSpan? MinutesOrNull(this OracleDataReader r, string column)
    {
        var i = r.GetOrdinal(column);
        return r.IsDBNull(i) ? null : TimeSpan.FromMinutes((double)r.GetDecimal(i));
    }

    internal static decimal ToMinutes(TimeSpan t) => Math.Round((decimal)t.TotalMinutes, 2);

    internal static string Str(this OracleDataReader r, string column) => r.GetString(r.GetOrdinal(column));

    internal static string? StrOrNull(this OracleDataReader r, string column)
    {
        var i = r.GetOrdinal(column);
        return r.IsDBNull(i) ? null : r.GetString(i);
    }

    internal static DateTime? DateOrNull(this OracleDataReader r, string column)
    {
        var i = r.GetOrdinal(column);
        return r.IsDBNull(i) ? null : r.GetDateTime(i);
    }

    internal static int Int(this OracleDataReader r, string column) => (int)r.GetDecimal(r.GetOrdinal(column));
}
