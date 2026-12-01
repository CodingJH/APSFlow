namespace APSFlow.Web.Services;

public enum ToastKind { Info, Ok, Bad }

/// <summary>화면 아래에 잠깐 뜨는 알림 한 건.</summary>
public sealed record ToastMessage(int Id, string Text, ToastKind Kind);

/// <summary>
/// 버튼을 눌렀을 때 "무슨 일이 일어났는지"를 알려 주는 알림. 접속(Circuit)마다 하나씩 생긴다(Scoped).
/// 페이지는 Show만 부르고, 레이아웃의 ToastHost가 표시·자동 닫기를 맡는다.
/// </summary>
public sealed class ToastService
{
    private int _seq;

    public ToastMessage? Current { get; private set; }

    public event Action? Changed;

    public void Show(string text, ToastKind kind = ToastKind.Info)
    {
        Current = new ToastMessage(Interlocked.Increment(ref _seq), text, kind);
        Changed?.Invoke();
    }

    /// <summary>id가 지금 떠 있는 알림일 때만 닫는다 (그 사이 새 알림이 떴으면 그대로 둔다).</summary>
    public void Hide(int id)
    {
        if (Current?.Id != id)
            return;
        Current = null;
        Changed?.Invoke();
    }
}
