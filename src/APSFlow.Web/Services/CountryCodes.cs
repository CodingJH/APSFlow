namespace APSFlow.Web.Services;

/// <summary>국가와 국제전화 국가번호 (ITU-T E.164).</summary>
/// <param name="Iso">ISO 3166-1 alpha-2 국가 코드 (예 : KR).</param>
/// <param name="Dial">국가번호 (예 : +82).</param>
public sealed record Country(string Iso, string NameKo, string NameEn, string Dial)
{
    public string Label => $"{Iso} {Dial}";

    /// <summary>국가명(한글·영문), 국가 코드, 국가번호(+ 생략 가능) 중 하나에 포함되면 일치.</summary>
    public bool Matches(string query)
    {
        var q = query.Trim();
        if (q.Length == 0) return true;
        return NameKo.Contains(q, StringComparison.OrdinalIgnoreCase)
            || NameEn.Contains(q, StringComparison.OrdinalIgnoreCase)
            || Iso.Equals(q, StringComparison.OrdinalIgnoreCase)
            || Dial.TrimStart('+').StartsWith(q.TrimStart('+'), StringComparison.Ordinal);
    }
}

/// <summary>연락처 입력용 국가번호 목록. 한국을 기본값으로 맨 앞에 두고, 나머지는 한글 이름 순.</summary>
public static class CountryCodes
{
    private const string Data = """
        KR|대한민국|South Korea|82
        US|미국|United States|1
        CA|캐나다|Canada|1
        JP|일본|Japan|81
        CN|중국|China|86
        TW|대만|Taiwan|886
        HK|홍콩|Hong Kong|852
        MO|마카오|Macau|853
        MN|몽골|Mongolia|976
        VN|베트남|Vietnam|84
        TH|태국|Thailand|66
        PH|필리핀|Philippines|63
        MY|말레이시아|Malaysia|60
        SG|싱가포르|Singapore|65
        ID|인도네시아|Indonesia|62
        KH|캄보디아|Cambodia|855
        LA|라오스|Laos|856
        MM|미얀마|Myanmar|95
        BN|브루나이|Brunei|673
        IN|인도|India|91
        PK|파키스탄|Pakistan|92
        BD|방글라데시|Bangladesh|880
        LK|스리랑카|Sri Lanka|94
        NP|네팔|Nepal|977
        MV|몰디브|Maldives|960
        KZ|카자흐스탄|Kazakhstan|7
        UZ|우즈베키스탄|Uzbekistan|998
        KG|키르기스스탄|Kyrgyzstan|996
        RU|러시아|Russia|7
        AU|호주|Australia|61
        NZ|뉴질랜드|New Zealand|64
        FJ|피지|Fiji|679
        PG|파푸아뉴기니|Papua New Guinea|675
        GB|영국|United Kingdom|44
        IE|아일랜드|Ireland|353
        FR|프랑스|France|33
        DE|독일|Germany|49
        NL|네덜란드|Netherlands|31
        BE|벨기에|Belgium|32
        LU|룩셈부르크|Luxembourg|352
        CH|스위스|Switzerland|41
        AT|오스트리아|Austria|43
        IT|이탈리아|Italy|39
        ES|스페인|Spain|34
        PT|포르투갈|Portugal|351
        SE|스웨덴|Sweden|46
        NO|노르웨이|Norway|47
        DK|덴마크|Denmark|45
        FI|핀란드|Finland|358
        IS|아이슬란드|Iceland|354
        PL|폴란드|Poland|48
        CZ|체코|Czechia|420
        SK|슬로바키아|Slovakia|421
        HU|헝가리|Hungary|36
        RO|루마니아|Romania|40
        BG|불가리아|Bulgaria|359
        GR|그리스|Greece|30
        HR|크로아티아|Croatia|385
        SI|슬로베니아|Slovenia|386
        RS|세르비아|Serbia|381
        UA|우크라이나|Ukraine|380
        BY|벨라루스|Belarus|375
        LT|리투아니아|Lithuania|370
        LV|라트비아|Latvia|371
        EE|에스토니아|Estonia|372
        CY|키프로스|Cyprus|357
        MT|몰타|Malta|356
        GE|조지아|Georgia|995
        AM|아르메니아|Armenia|374
        AZ|아제르바이잔|Azerbaijan|994
        TR|튀르키예|Türkiye|90
        IL|이스라엘|Israel|972
        AE|아랍에미리트|United Arab Emirates|971
        SA|사우디아라비아|Saudi Arabia|966
        QA|카타르|Qatar|974
        KW|쿠웨이트|Kuwait|965
        BH|바레인|Bahrain|973
        OM|오만|Oman|968
        JO|요르단|Jordan|962
        LB|레바논|Lebanon|961
        IR|이란|Iran|98
        IQ|이라크|Iraq|964
        EG|이집트|Egypt|20
        MA|모로코|Morocco|212
        DZ|알제리|Algeria|213
        TN|튀니지|Tunisia|216
        NG|나이지리아|Nigeria|234
        GH|가나|Ghana|233
        KE|케냐|Kenya|254
        ET|에티오피아|Ethiopia|251
        TZ|탄자니아|Tanzania|255
        UG|우간다|Uganda|256
        ZA|남아프리카공화국|South Africa|27
        MX|멕시코|Mexico|52
        GT|과테말라|Guatemala|502
        CR|코스타리카|Costa Rica|506
        PA|파나마|Panama|507
        CU|쿠바|Cuba|53
        BR|브라질|Brazil|55
        AR|아르헨티나|Argentina|54
        CL|칠레|Chile|56
        CO|콜롬비아|Colombia|57
        PE|페루|Peru|51
        VE|베네수엘라|Venezuela|58
        EC|에콰도르|Ecuador|593
        BO|볼리비아|Bolivia|591
        PY|파라과이|Paraguay|595
        UY|우루과이|Uruguay|598
        """;

    public static IReadOnlyList<Country> All { get; } = Build();

    /// <summary>기본 국가 : 한국(KR) +82.</summary>
    public static Country Default => All[0];

    public static Country? Find(string iso) => All.FirstOrDefault(c => c.Iso == iso);

    private static List<Country> Build()
    {
        var list = Data.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('|'))
            .Select(p => new Country(p[0], p[1], p[2], "+" + p[3]))
            .ToList();
        var korea = list.First(c => c.Iso == "KR");
        return [korea, .. list.Where(c => c != korea).OrderBy(c => c.NameKo, StringComparer.Ordinal)] /* 한글 음절은 유니코드 순서 = 가나다순 */;
    }
}
