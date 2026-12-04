using APSFlow.Data;
using APSFlow.Engine.Samples;

namespace APSFlow.Web.Services;

/// <summary>
/// 서버 배포용 : 설정 Database:InitializeOnStartup=true이면 시작할 때
/// 테이블이 없으면 만들고, 기준 정보가 비어 있으면 샘플 데이터를 넣는다.
/// DB 컨테이너가 막 시작된 직후일 수 있으므로 몇 번 재시도한다.
/// </summary>
public static class DatabaseInitializer
{
    public static void InitializeIfConfigured(IConfiguration config, ILogger logger)
    {
        if (!config.GetValue<bool>("Database:InitializeOnStartup"))
            return;

        var conn = Db.ConnectionStringFromEnvironment() ?? config.GetConnectionString("Oracle");
        if (conn is null)
        {
            logger.LogWarning("Database:InitializeOnStartup이 켜져 있지만 연결 문자열이 없습니다.");
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                new SchemaManager(conn).EnsureCreated();
                var repo = new FabRepository(conn);
                if (repo.Load().Lots.Count == 0)
                {
                    var (fab, ent) = OperatingFab.Create();
                    repo.ReplaceAll(fab, ent);
                    logger.LogInformation("기준 정보가 비어 있어 운영 데이터를 넣었습니다.");
                }
                logger.LogInformation("DB 초기화 확인 완료.");
                return;
            }
            catch (Exception ex) when (attempt < 10)
            {
                logger.LogWarning("DB 초기화 실패 ({Attempt}/10), 10초 후 재시도 : {Message}", attempt, ex.Message);
                Thread.Sleep(TimeSpan.FromSeconds(10));
            }
        }
    }
}
