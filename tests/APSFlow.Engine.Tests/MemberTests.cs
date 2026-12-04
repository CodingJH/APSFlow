using APSFlow.Data;
using APSFlow.Engine.Samples;

namespace APSFlow.Engine.Tests;

public class PasswordHasherTests
{
    [Fact]
    public void Hash_HasVersionIterationsSaltAndHash_AndVerifies()
    {
        var stored = PasswordHasher.Hash("Secret#123");

        var parts = stored.Split('$');
        Assert.Equal(4, parts.Length);
        Assert.Equal("v1", parts[0]);
        Assert.Equal("210000", parts[1]);
        Assert.Equal(16, Convert.FromBase64String(parts[2]).Length);
        Assert.Equal(64, Convert.FromBase64String(parts[3]).Length);
        Assert.DoesNotContain("Secret#123", stored);
        Assert.True(PasswordHasher.Verify("Secret#123", stored));
        Assert.False(PasswordHasher.Verify("Secret#124", stored));
    }

    [Fact]
    public void Hash_UsesNewSaltEveryTime()
    {
        Assert.NotEqual(PasswordHasher.Hash("Same#Pass1"), PasswordHasher.Hash("Same#Pass1"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain")]
    [InlineData("v1$abc$def$ghi")]
    [InlineData("v2$210000$AAAA$AAAA")]
    public void Verify_RejectsMalformedOrForeignFormats(string stored)
    {
        Assert.False(PasswordHasher.Verify("anything", stored));
    }

    [Fact]
    public void Verify_DetectsTamperedHash()
    {
        var parts = PasswordHasher.Hash("Secret#123").Split('$');
        var hash = Convert.FromBase64String(parts[3]);
        hash[0] ^= 0xFF;
        parts[3] = Convert.ToBase64String(hash);

        Assert.False(PasswordHasher.Verify("Secret#123", string.Join('$', parts)));
    }

    [Fact]
    public void NewTemporary_FollowsPasswordRule()
    {
        for (var i = 0; i < 50; i++)
        {
            var temp = PasswordHasher.NewTemporary();
            Assert.Equal(12, temp.Length);
            Assert.Null(InquiryValidation.CheckPassword(temp));
        }
    }
}

public class MemberValidationTests
{
    [Theory]
    [InlineData("1248100998", true)]    // 체크섬이 맞는 번호
    [InlineData("1248100990", false)]   // 마지막 자리 틀림
    [InlineData("124810099", false)]    // 9자리
    [InlineData("124-81-00998", false)] // 하이픈 포함 (숫자만 받는다)
    [InlineData(null, false)]
    public void IsBizNo_ChecksLengthDigitsAndChecksum(string? bizNo, bool expected)
    {
        Assert.Equal(expected, InquiryValidation.IsBizNo(bizNo));
    }

    [Theory]
    [InlineData("Abcdef1!", true)]
    [InlineData("abcdefg1", false)]   // 특수문자 없음
    [InlineData("abcdefg!", false)]   // 숫자 없음
    [InlineData("1234567!", false)]   // 영문 없음
    [InlineData("Ab1!", false)]       // 짧음
    [InlineData("Abc def1!", false)]  // 공백
    public void CheckPassword_RequiresLengthLettersDigitsAndSpecial(string password, bool ok)
    {
        Assert.Equal(ok, InquiryValidation.CheckPassword(password) is null);
    }

    [Theory]
    [InlineData("abcdef@domain.com", "ab****@do****.com")]
    [InlineData("a@b.kr", "a*@b*.kr")]
    [InlineData("kim@company.co.kr", "ki*@co********.kr")]
    public void MaskEmail_HidesMostOfIdAndDomain(string email, string masked)
    {
        Assert.Equal(masked, InquiryValidation.MaskEmail(email));
    }

    [Fact]
    public void Validate_CorpNeedsCompanyFields_PersonalNeedsAffiliation()
    {
        var personal = new MemberSignup(MemberType.Personal, "kim@example.com", "Abcdef1!", "김철수", null,
            "KR", "+82", "01012345678", null, null, null, null, null, null, "t", "p");
        Assert.Contains(MemberRepository.Validate(personal), e => e.Contains("소속"));
        Assert.Empty(MemberRepository.Validate(personal with { Affiliation = "연구소" }));

        var corp = personal with { Type = MemberType.Corp };
        var errors = MemberRepository.Validate(corp);
        Assert.Contains(errors, e => e.Contains("사업자등록번호"));
        Assert.Contains(errors, e => e.Contains("상호"));
        Assert.Empty(MemberRepository.Validate(corp with
        {
            BizNo = "1248100998", CompanyName = "에이피에스", CeoName = "이대표",
            CompanyPhoneRegion = "KR", CompanyPhoneCountryCode = "+82", CompanyPhone = "0212345678",
        }));
    }
}

/// <summary>회원 · 데이터 공간 저장소 (테스트 전용 스키마에서만).</summary>
[Collection("Oracle")]
public class MemberRepositoryTests
{
    private static string Conn => TestDb.Required;

    [OracleFact]
    public void Register_Login_Lock_Approve_And_TenantCopy()
    {
        new SchemaManager(Conn).EnsureCreated();
        var (fab, ent) = OperatingFab.Create();
        new FabRepository(Conn).ReplaceAll(fab, ent);

        var members = new MemberRepository(Conn);
        var email = $"test-{Guid.NewGuid():N}@example.com";
        var password = PasswordHasher.NewTemporary();
        var id = members.Register(new MemberSignup(MemberType.Personal, email.ToUpperInvariant(), password, "테스트", "QA",
            "KR", "+82", "01012345678", null, null, null, null, null, null, "t1", "p1"));
        try
        {
            // 승인 전 : 비밀번호가 맞으면 승인 대기, 틀리면 구분 없이 실패
            Assert.Equal(LoginOutcome.Pending, members.Authenticate(email, password).Outcome);
            Assert.Equal(LoginOutcome.Invalid, members.Authenticate(email, "Wrong#123").Outcome);
            Assert.Equal(LoginOutcome.Invalid, members.Authenticate("nobody-" + email, password).Outcome);

            var tenant = members.Approve(id, null);
            new TenantRepository(Conn).CopyPublicTo(tenant);
            var (outcome, member) = members.Authenticate(email, password);
            Assert.Equal(LoginOutcome.Ok, outcome);
            Assert.Equal(tenant, member!.DataTenant);

            // 회원 공간은 공개 데이터와 같은 내용으로 시작하고, 바꿔도 공개 데이터에는 영향이 없다
            var mine = new FabRepository(Conn, tenant);
            Assert.Equal(fab.Lots.Count, mine.Load().Lots.Count);
            var smaller = OperatingFab.Create().Fab;
            smaller.Lots.RemoveAt(0);
            mine.ReplaceAll(smaller);
            Assert.Equal(fab.Lots.Count - 1, mine.Load().Lots.Count);
            Assert.Equal(fab.Lots.Count, new FabRepository(Conn).Load().Lots.Count);

            // 5회 실패 → 잠금 (맞는 비밀번호도 거부)
            for (var i = 0; i < MemberRepository.MaxFailures; i++)
                members.Authenticate(email, "Wrong#123");
            Assert.Equal(LoginOutcome.Locked, members.Authenticate(email, password).Outcome);
        }
        finally
        {
            members.Delete(id);
        }
        Assert.Equal(0, new TenantRepository(Conn).CountLots(Tenants.OfMember(id)));
    }
}

public class ContentTextTests
{
    [Fact]
    public void ToHtml_EscapesTags_AndKeepsBoldAndLineBreaks()
    {
        var html = ContentText.ToHtml("<script>alert(1)</script> **점검**\n둘째 줄");

        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("<b>점검</b>", html);
        Assert.Contains("<br />둘째 줄", html);
    }

    [Fact]
    public void ToHtml_DoesNotLetBoldMarkersInjectAttributes()
    {
        var html = ContentText.ToHtml("**\" onmouseover=\"x**");
        Assert.Equal("<b>&quot; onmouseover=&quot;x</b>", html);
    }
}
