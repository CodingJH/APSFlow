namespace APSFlow.Web.Services;

/// <summary>사용자 가이드 목차 (GuideContent의 장 id와 제목).</summary>
public static class GuideToc
{
    public static IReadOnlyList<(string Id, string Title)> Chapters { get; } =
    [
        ("g1", "1. APSFlow 소개"),
        ("g2", "2. 화면 구성"),
        ("g3", "3. 핵심 개념과 용어"),
        ("g4", "4. 메뉴별 사용법"),
        ("g5", "5. 결과 읽는 법"),
        ("g6", "6. 업무 흐름으로 따라 하기"),
        ("g7", "7. 자주 묻는 질문"),
        ("g8", "8. 고객지원"),
    ];
}

/// <summary>배포되는 가이드 PDF (tools/build-guide-pdf.ps1로 생성).</summary>
public static class GuidePdf
{
    public const string FileName = "APSFlow-User-Guide.pdf";
    public const string Path = "guide/" + FileName;
    public const string Version = "1.1";
}

/// <summary>개발 명세 목차 (DevSpecContent의 장 id와 제목).</summary>
public static class DevSpecToc
{
    public static IReadOnlyList<(string Id, string Title)> Chapters { get; } =
    [
        ("d1", "1. APS Flow Architecture"),
        ("d2", "2. APS Flow DB ERD"),
        ("d3", "3. Front-End Logic / UI Component"),
        ("d4", "4. Back-End Logic"),
        ("d5", "5. 품질 · 빌드 · 운영"),
    ];
}

/// <summary>VMS솔루션스 실무면접 준비 목차 (Interview 페이지의 장 id와 제목).</summary>
public static class InterviewToc
{
    public const string Slides = "interview/slides.html";

    public static IReadOnlyList<(string Id, string Title)> Chapters { get; } =
    [
        ("i1", "1. 슬라이드 보기"),
        ("i2", "2. 핵심 메시지 · 면접 흐름"),
        ("i3", "3. APSFlow 어필 포인트"),
        ("i4", "4. 예상 질문과 답변"),
        ("i5", "5. 3분 시연 시나리오"),
        ("i6", "6. 당일 체크리스트"),
        ("i7", "7. 성과 정리 · 1분 자기소개"),
    ];
}

/// <summary>배포되는 개발 명세 PDF (tools/build-guide-pdf.ps1로 생성).</summary>
public static class DevSpecPdf
{
    public const string FileName = "APSFlow-Dev-Spec.pdf";
    public const string Path = "dev/" + FileName;
    public const string Version = "1.0";
}
