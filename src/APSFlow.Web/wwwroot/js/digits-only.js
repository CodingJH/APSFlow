// 숫자만 받는 입력칸: <input data-digits-only>
// 숫자가 아닌 입력은 무시하고, 이미 입력한 숫자는 절대 지우지 않는다.
//  - 키보드 입력·붙여넣기: 숫자가 아닌 글자가 있으면 입력 자체를 취소 (beforeinput)
//  - 한글 등 입력기(IME) 조합: 조합 중에 값을 바꾸면 입력기가 엉뚱한 위치의 숫자를 덮어쓰므로
//    조합 중에는 건드리지 않고, 조합이 끝난 뒤(compositionend) 숫자가 아닌 글자만 빼낸다 (커서 위치 유지)
// compositionend는 HTML 속성(oncompositionend)으로 연결할 수 없어서 문서 전체에서 이벤트를 받아 처리한다.
// (Blazor가 입력칸을 다시 그려도 계속 동작한다)
(() => {
    const isTarget = el => el instanceof HTMLInputElement && el.hasAttribute('data-digits-only');

    const clean = el => {
        if (!/\D/.test(el.value)) return;
        const caret = el.selectionStart ?? el.value.length;
        const digitsBeforeCaret = el.value.slice(0, caret).replace(/\D/g, '').length;
        el.value = el.value.replace(/\D/g, '');
        el.setSelectionRange(digitsBeforeCaret, digitsBeforeCaret);
    };

    document.addEventListener('beforeinput', e => {
        if (isTarget(e.target) && !e.isComposing && e.cancelable && e.data && /\D/.test(e.data))
            e.preventDefault();
    }, true);

    document.addEventListener('input', e => {
        if (isTarget(e.target) && !e.isComposing) clean(e.target);
    }, true);

    document.addEventListener('compositionend', e => {
        if (isTarget(e.target)) clean(e.target);
    }, true);
})();
