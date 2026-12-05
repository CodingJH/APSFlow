using System.Globalization;



using APSFlow.Data;
using Microsoft.AspNetCore.Components;

namespace APSFlow.Web.Services;

/// <summary>
/// 홈페이지 관리에서 바꾼 화면 문구를 코드의 기본 문구(<see cref="AppMenu"/>, 각 화면) 위에 덮어쓴다.
/// 키 규칙 :
/// <list type="bullet">
/// <item><c>menu.{href}.title | visible | order</c> 메뉴 이름 · 표시(Y/N) · 모듈 안 순서</item>
/// <item><c>page.{href}.sub | note</c> 화면 제목 아래 설명 · 안내 상자</item>
/// <item><c>help.{href}.text | tips | terms</c> 도움말 패널 (tips는 줄마다 하나, terms는 "용어 | 뜻")</item>
/// <item><c>notice.text | kind | from | to</c> 공지 배너 (kind = info/warn, 날짜 yyyy-MM-dd)</item>
/// <item><c>welcome.title | lead</c> 첫 화면 큰 제목 · 소개 문구</item>
/// </list>
/// 문구는 일반 텍스트입니다. **굵게**와 줄바꿈만 서식으로 바꾸고 나머지는 HTML 이스케이프합니다.
/// </summary>
public sealed class SiteContent(IConfiguration config, ILogger<SiteContent> logger)
{
    /// <summary>홈(첫 화면)의 Href. 키에서는 "home"으로 쓴다.</summary>
    public const string HomeKey = "home";

    /// <summary>첫 화면 기본 문구.</summary>
    public const string WelcomeTagline = "주문에서 생산까지, 흐름을 계획합니다";
    public const string WelcomeSub = "반도체 Fab 계획 · 스케줄링 시뮬레이터 (Advanced Planning & Scheduling)";

    private readonly string? _conn = Db.ConnectionStringFromEnvironment() ?? config.GetConnectionString("Oracle");
    private volatile IReadOnlyDictionary<string, string>? _overrides;
    private volatile IReadOnlyList<MenuItem>? _items;
    private readonly Lock _gate = new();

    /// <summary>문구가 바뀌면 알린다 (열려 있는 화면이 다시 그린다).</summary>
    public event Action? Changed;

    public bool CanEdit => _conn is not null;

    /// <summary>저장된 덮어쓰기 전체.</summary>
    public IReadOnlyDictionary<string, string> Overrides
    {
        get
        {
            if (_overrides is { } o) return o;
            lock (_gate)
            {
                if (_overrides is null)
                {
                    try { _overrides = _conn is null ? new Dictionary<string, string>() : new ContentRepository(_conn).LoadAll(); }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "화면 문구를 읽지 못해 기본 문구를 씁니다");
                        _overrides = new Dictionary<string, string>();
                    }
                }
                return _overrides;
            }
        }
    }

    public string? Get(string key) => Overrides.TryGetValue(key, out var v) ? v : null;

    public static string KeyOf(string href) => href.Length == 0 ? HomeKey : href;

    /// <summary>문구 저장. 값이 비었거나 기본값과 같으면 덮어쓰기를 지운다.</summary>
    public void Set(string key, string? value, string? defaultValue, long? adminId)
    {
        var repo = new ContentRepository(_conn ?? throw new InvalidOperationException("DB 연결 정보가 없습니다."));
        var v = value?.Replace("\r\n", "\n").Trim() ?? "";
        if (v.Length == 0 || v == (defaultValue?.Replace("\r\n", "\n").Trim() ?? ""))
            repo.Remove(key);
        else
            repo.Set(key, v, adminId);
        Refresh();
    }

    /// <summary>기본값으로 되돌린다 (prefix면 그 아래 키 전부).</summary>
    public void Reset(string key, bool prefix = false)
    {
        new ContentRepository(_conn ?? throw new InvalidOperationException("DB 연결 정보가 없습니다.")).Remove(key, prefix);
        Refresh();
    }

    public void Refresh()
    {
        _overrides = null;
        _items = null;
        Changed?.Invoke();
    }

    // ───────── 메뉴 · 도움말 ─────────

    /// <summary>덮어쓰기를 적용한 메뉴 항목 (숨긴 항목 포함). 모듈 순서는 그대로, 모듈 안에서는 순서 값으로 정렬.</summary>
    public IReadOnlyList<MenuItem> AllItems => _items ??= BuildItems();

    /// <summary>메뉴에 보이는 항목.</summary>
    public IEnumerable<MenuItem> VisibleItems => AllItems.Where(IsVisible);

    public bool IsVisible(MenuItem item) => Get($"menu.{KeyOf(item.Href)}.visible") != "N";

    /// <summary>권한으로 메뉴 모듈을 볼 수 있는가.</summary>
    public static bool CanSee(MenuItem item, CurrentUser user) => item.Module switch
    {
        AppMenu.AdminModule => user.IsAdmin,
        AppMenu.DevModule => user.IsDeveloper,
        _ => true,
    };

    public MenuItem? ByHref(string href) => AllItems.FirstOrDefault(i => i.Href == href);

    public MenuItem? Find(string relativePath) => ByHref(relativePath.Split('?', '#')[0].Trim('/'));

    /// <summary>메뉴 찾기. 개발자 메뉴는 개발자 · 관리자에게, 관리자 메뉴는 관리자에게만 보인다.</summary>
    public IEnumerable<MenuItem> Search(string query, CurrentUser user) =>
        VisibleItems.Where(i => CanSee(i, user))
            .Where(i => string.IsNullOrWhiteSpace(query)
                || $"{i.Module} {i.Title} {i.Keywords} {i.Help}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));

    private List<MenuItem> BuildItems()
    {
        var modules = AppMenu.Items.Select(i => i.Module).Distinct().ToList();
        return AppMenu.Items
            .Select((item, index) => (Item: Apply(item), Index: index))
            .OrderBy(x => modules.IndexOf(x.Item.Module))
            .ThenBy(x => int.TryParse(Get($"menu.{KeyOf(x.Item.Href)}.order"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var o) ? o : x.Index)
            .ThenBy(x => x.Index)
            .Select(x => x.Item)
            .ToList();
    }

    private MenuItem Apply(MenuItem m)
    {
        var k = KeyOf(m.Href);
        return m with
        {
            Title = Get($"menu.{k}.title") ?? m.Title,
            Help = Get($"help.{k}.text") ?? m.Help,
            Tips = Get($"help.{k}.tips") is { } tips ? Lines(tips) : m.Tips,
            Terms = Get($"help.{k}.terms") is { } terms ? ParseTerms(terms) : m.Terms,
        };
    }

    /// <summary>모듈 안 기본 순서 (1부터).</summary>
    public static int DefaultOrder(MenuItem item) =>
        AppMenu.Items.Where(i => i.Module == item.Module).Select((i, n) => (i.Href, n)).First(x => x.Href == item.Href).n + 1;

    public static string[] Lines(string text) =>
        text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();

    public static (string Term, string Meaning)[] ParseTerms(string text) =>
        Lines(text).Select(l => l.Split('|', 2) is [var t, var m] ? (t.Trim(), m.Trim()) : (l, "")).ToArray();

    public static string FormatTerms((string Term, string Meaning)[] terms) => string.Join("\n", terms.Select(t => $"{t.Term} | {t.Meaning}"));

    // ───────── 화면 문구 · 공지 ─────────

    /// <summary>공지 배너 (기간 안이고 문구가 있을 때만).</summary>
    public (string Text, string Kind)? Notice
    {
        get
        {
            if (Get("notice.text") is not { Length: > 0 } text) return null;
            var today = DateTime.Today;
            if (ParseDate(Get("notice.from")) is { } from && today < from) return null;
            if (ParseDate(Get("notice.to")) is { } to && today > to) return null;
            return (text, Get("notice.kind") == "warn" ? "warn" : "info");
        }
    }

    public static DateTime? ParseDate(string? s) =>
        DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>
    /// 일반 텍스트를 화면용 HTML로 : HTML 이스케이프 → **굵게** → 줄바꿈.
    /// 관리자가 입력한 문구에 스크립트나 태그가 있어도 글자로만 보인다.
    /// </summary>
    public static MarkupString Render(string? text) => new(ContentText.ToHtml(text));
}
