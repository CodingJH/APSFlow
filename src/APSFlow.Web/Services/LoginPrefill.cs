namespace APSFlow.Web.Services;

/// <summary>
/// 가입 신청을 마친 아이디를 로그인 화면의 아이디 칸에 미리 넣기 위한 전달 상자 (같은 화면 연결 안에서만, 주소에 개인정보를 싣지 않는다).
/// 로그인 화면이 한 번 꺼내 쓰면 비운다.
/// </summary>
public sealed class LoginPrefill
{
    private string? _email;

    public void Set(string email) => _email = email;

    public string? Take()
    {
        var email = _email;
        _email = null;
        return email;
    }
}
