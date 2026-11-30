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
/// 실제 Oracle에 접속한다. 기준 정보·연계 데이터를 운영 데이터(OperatingFab)로 다시 쓰므로 개발용 DB에서만 실행할 것.
/// (테스트가 끝나면 DB는 seed 명령을 실행한 것과 같은 상태가 된다)
/// 같은 DB를 쓰는 테스트끼리 동시에 돌지 않도록 하나의 컬렉션으로 묶는다.
/// </summary>
[Collection("Oracle")]
public class OracleIntegrationTests
{
    private static string Conn => Db.ConnectionStringFromEnvironment()!;

    [OracleFact]
    public void OperatingFab_RoundTrip_KeepsWipDowntimesOrdersAndSimulationResult()
    {
        new SchemaManager(Conn).EnsureCreated();
        var repo = new FabRepository(Conn);
        var (fab, ent) = OperatingFab.Create();
        repo.ReplaceAll(fab, ent);

        var fromDb = repo.Load();
        var entFromDb = repo.LoadEnterprise();
        Assert.Empty(fromDb.Validate());
        Assert.Equal(fab.Lots.Select(l => (l.Id, l.StartStepIndex)).Order(), fromDb.Lots.Select(l => (l.Id, l.StartStepIndex)).Order());
        Assert.Equal(fab.Downtimes.Count, fromDb.Downtimes.Count);
        Assert.Equal(ent.PlanStart, entFromDb.PlanStart);
        Assert.Equal(ent.Orders.Count, entFromDb.Orders.Count);
        Assert.Equal(ent.Lots.Count, entFromDb.Lots.Count);
        Assert.Equal(ent.Interfaces.Count, entFromDb.Interfaces.Count);

        foreach (IDispatchRule rule in new IDispatchRule[] { new FifoRule(), new SetupRule(), new QTimeRule() })
        {
            var expected = new Simulator(fab, rule).Run();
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
        try
        {
            var run = Assert.Single(results.ListRuns(), r => r.RunId == runId);
            Assert.Equal("FIFO", run.RuleName);
            Assert.Equal(result.Makespan.TotalMinutes, run.MakespanMin);
            Assert.Equal(result.QTimeViolations.Count, run.QTimeViolations);
            Assert.Equal(result.Operations.Count, results.CountOperations(runId));
        }
        finally
        {
            results.Delete(runId); // 테스트 결과가 실행 이력에 남지 않게
        }
    }
}

[Collection("Oracle")]
public class SupportRepositoryTests
{
    private static string Conn => Db.ConnectionStringFromEnvironment()!;

    private static SupportInquiry Sample(bool agreed = true) =>
        new("테스트", "APSFlow QA", "KR", "+82", "01000000000", "qa@example.com", "통합 테스트용 문의입니다.", agreed, agreed, "test");

    [OracleFact]
    public void Save_StoresInquiry_AndMailStatusCanBeUpdated()
    {
        var repo = new SupportRepository(Conn);
        var id = repo.Save(Sample());
        try
        {
            Assert.Equal("PENDING", repo.GetMailStatus(id));
            Assert.Equal(("KR", "+82", "01000000000"), repo.GetPhone(id));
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

public class InquiryValidationTests
{
    [Theory]
    [InlineData("홍길동")]
    [InlineData("김 민")]
    [InlineData("John Smith")]
    [InlineData("O'Brien")]
    public void Name_Valid(string name) => Assert.Null(InquiryValidation.CheckName(name));

    [Theory]
    [InlineData("ㅋㅋㅋ")]        // 자음만
    [InlineData("ㅏㅑㅓ")]        // 모음만
    [InlineData("ㄱㅏ")]          // 자음+모음 낱자
    [InlineData("홍ㄱ동")]        // 낱자가 섞임
    [InlineData("홍길동1")]       // 숫자
    [InlineData("a")]             // 너무 짧음
    [InlineData("   ")]
    public void Name_Invalid(string name) => Assert.NotNull(InquiryValidation.CheckName(name));

    [Theory]
    [InlineData("01012345678", true)]
    [InlineData("010-1234-5678", false)]  // 하이픈 불가
    [InlineData("1234567", true)]         // 최소 7자리
    [InlineData("123456", false)]         // 6자리는 짧음
    [InlineData("1234567890123456", false)] // 16자리
    public void PhoneDigits(string phone, bool ok) => Assert.Equal(ok, InquiryValidation.IsPhoneDigits(phone));

    [Theory]
    [InlineData("name@example.com", true)]
    [InlineData("first.last+tag@mail.co.kr", true)]
    [InlineData("a@b.io", true)]
    [InlineData("name@example", false)]       // 최상위 도메인 없음
    [InlineData("name.example.com", false)]    // @ 없음
    [InlineData("name@@example.com", false)]
    [InlineData("name@example..com", false)]  // 점 연속
    [InlineData(".name@example.com", false)]  // 점으로 시작
    [InlineData("name@-example.com", false)]  // 도메인이 하이픈으로 시작
    [InlineData("이름@example.com", false)]   // 아이디에 한글
    [InlineData("name@example.c", false)]     // 최상위 도메인 1자
    public void Email(string email, bool ok) => Assert.Equal(ok, InquiryValidation.IsEmail(email));

    [Theory]
    [InlineData("+82", true)]
    [InlineData("+1", true)]
    [InlineData("82", false)]
    [InlineData("+82345", false)]
    public void DialCode(string code, bool ok) => Assert.Equal(ok, InquiryValidation.IsDialCode(code));

    [Fact]
    public void Repository_RejectsJamoNameBeforeTouchingDb()
    {
        var repo = new SupportRepository("Data Source=unused");
        var q = new SupportInquiry("ㅋㅋㅋ", null, "KR", "+82", "01012345678", "a@b.com", "내용입니다 열 자 이상", true, true, "v");
        Assert.Throws<ArgumentException>(() => repo.Save(q));
    }
}
