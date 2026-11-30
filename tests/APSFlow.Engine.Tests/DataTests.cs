using APSFlow.Data;
using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;

namespace APSFlow.Engine.Tests;

/// <summary>
/// 환경 변수 APSFLOW_ORACLE이 있을 때만 실행되는 DB 통합 테스트.
/// (없으면 "건너뜀"으로 표시되어 DB 없는 PC에서도 테스트가 깨지지 않는다)
/// </summary>
public sealed class OracleFactAttribute : FactAttribute
{
    public OracleFactAttribute()
    {
        if (Db.ConnectionStringFromEnvironment() is null)
            Skip = $"환경 변수 {Db.ConnectionEnvVar}가 없어 DB 테스트를 건너뜁니다.";
    }
}

public class SchemaScriptTests
{
    [Fact]
    public void SplitStatements_IgnoresCommentsAndBlanks()
    {
        var script = "-- comment\nCREATE TABLE A (X NUMBER);\n\n-- another\nCREATE TABLE B (Y NUMBER);\n";

        var statements = SchemaManager.SplitStatements(script).ToList();

        Assert.Equal(["CREATE TABLE A (X NUMBER)", "CREATE TABLE B (Y NUMBER)"], statements);
    }
}

/// <summary>
/// 실제 Oracle에 접속한다. 기준 정보를 샘플 데이터로 덮어쓰므로 개발용 DB에서만 실행할 것.
/// 같은 DB를 쓰는 테스트끼리 동시에 돌지 않도록 하나의 컬렉션으로 묶는다.
/// </summary>
[Collection("Oracle")]
public class OracleIntegrationTests
{
    private static string Conn => Db.ConnectionStringFromEnvironment()!;

    [OracleFact]
    public void SampleFab_RoundTrip_GivesSameSimulationResult()
    {
        new SchemaManager(Conn).EnsureCreated();
        var repo = new FabRepository(Conn);
        repo.ReplaceAll(SampleFab.Create());

        var fromDb = repo.Load();
        Assert.Empty(fromDb.Validate());

        foreach (IDispatchRule rule in new IDispatchRule[] { new FifoRule(), new SetupRule(), new QTimeRule() })
        {
            var expected = new Simulator(SampleFab.Create(), rule).Run();
            var actual = new Simulator(fromDb, rule).Run();

            Assert.Equal(expected.Makespan, actual.Makespan);
            Assert.Equal(expected.AverageCycleTime, actual.AverageCycleTime);
            Assert.Equal(expected.TotalSetupCount, actual.TotalSetupCount);
            Assert.Equal(expected.QTimeViolations.Count, actual.QTimeViolations.Count);
        }
    }

    [OracleFact]
    public void SaveResult_CanBeListed()
    {
        new SchemaManager(Conn).EnsureCreated();
        var result = new Simulator(SampleFab.Create(), new FifoRule()).Run();
        var results = new ResultRepository(Conn);

        var runId = results.Save(result);

        var run = Assert.Single(results.ListRuns(), r => r.RunId == runId);
        Assert.Equal("FIFO", run.RuleName);
        Assert.Equal(result.Makespan.TotalMinutes, run.MakespanMin);
        Assert.Equal(result.QTimeViolations.Count, run.QTimeViolations);
        Assert.Equal(result.Operations.Count, results.CountOperations(runId));
    }
}

[Collection("Oracle")]
public class SupportRepositoryTests
{
    private static string Conn => Db.ConnectionStringFromEnvironment()!;

    private static SupportInquiry Sample(bool agreed = true) =>
        new("테스트", "APSFlow QA", "010-0000-0000", "qa@example.com", "통합 테스트용 문의입니다.", agreed, agreed, "test");

    [OracleFact]
    public void Save_StoresInquiry_AndMailStatusCanBeUpdated()
    {
        var repo = new SupportRepository(Conn);
        var id = repo.Save(Sample());
        try
        {
            Assert.Equal("PENDING", repo.GetMailStatus(id));
            repo.UpdateMailStatus(id, MailStatus.Skipped);
            Assert.Equal("SKIPPED", repo.GetMailStatus(id));
        }
        finally
        {
            repo.Delete(id);
        }
        Assert.Null(repo.GetMailStatus(id));
    }

    [Fact]
    public void Save_WithoutConsent_IsRejectedBeforeTouchingDb()
    {
        var repo = new SupportRepository("Data Source=unused"); // DB에 가기 전에 거절되어야 한다
        Assert.Throws<InvalidOperationException>(() => repo.Save(Sample(agreed: false)));
    }
}
