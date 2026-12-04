// 숫자만 받는 입력칸 : <input data-digits-only>
// 숫자가 아닌 입력은 화면에 나타나지 않고, 이미 입력한 숫자는 절대 지우지 않는다.
//  - 키보드 입력·붙여넣기 : 숫자가 아닌 글자가 있으면 입력 자체를 취소한다 (beforeinput).
//  - 한글 등 입력기(IME) 조합 : 브라우저는 조합을 시작 단계에서 취소할 방법을 주지 않고,
//    조합 중에 값을 바꾸면 입력기가 엉뚱한 위치의 숫자를 덮어쓴다.
//    그래서 조합하는 동안에는 입력칸 위에 "그 순간의 숫자"만 똑같은 위치·글꼴로 덮어 보여 주고
//    (실제 입력칸의 글자와 커서는 투명), 조합이 끝나면 숫자가 아닌 글자를 빼고 덮개를 걷는다.
// composition 이벤트는 HTML 속성으로 연결할 수 없어서 문서 전체에서 받아 처리한다
// (Blazor가 입력칸을 다시 그려도 계속 동작한다).
(() => {
    const isTarget = el => el instanceof HTMLInputElement && el.hasAttribute('data-digits-only');
    const digitsOf = s => s.replace(/\D/g, '');

    const clean = el => {
        if (!/\D/.test(el.value)) return;
        const caret = el.selectionStart ?? el.value.length;
        const digitsBeforeCaret = digitsOf(el.value.slice(0, caret)).length;
        el.value = digitsOf(el.value);
        el.setSelectionRange(digitsBeforeCaret, digitsBeforeCaret);
    };

    // 입력칸과 같은 자리에 숫자만 보여 주는 덮개
    const showMask = el => {
        const host = el.offsetParent ?? el.parentElement;
        let mask = el.__digitsMask;
        if (!mask) {
            mask = el.__digitsMask = document.createElement('span');
            mask.className = 'digits-mask';
            mask.setAttribute('aria-hidden', 'true');
        }
        if (mask.parentElement !== host) host.appendChild(mask);
        // 글자색·배경색은 가리기 전(첫 조합 시작) 값을 쓴다. 이미 가린 뒤에는 입력칸 글자색이 투명이기 때문.
        if (!el.classList.contains('ime-masked')) {
            const cs = getComputedStyle(el);
            let bg = cs.backgroundColor, node = el;
            while (bg === 'rgba(0, 0, 0, 0)' && (node = node.parentElement)) bg = getComputedStyle(node).backgroundColor;
            Object.assign(mask.style, {
                paddingLeft: cs.paddingLeft, paddingRight: cs.paddingRight,
                font: cs.font, letterSpacing: cs.letterSpacing,
                color: cs.color,
                background: bg, // 덮개가 브라우저의 조합 표시(밑줄·하이라이트)까지 가린다
                borderRadius: cs.borderRadius,
            });
        }
        Object.assign(mask.style, {
            left: el.offsetLeft + 'px', top: el.offsetTop + 'px',
            width: el.offsetWidth + 'px', height: el.offsetHeight + 'px',
        });
        // 숫자 + 조합 시작 위치에 깜빡이는 커서 (실제 커서는 조합 글자 뒤로 가므로 가리고 대신 보여 준다)
        const digits = digitsOf(el.value);
        const at = Math.min(el.__caretDigits ?? digits.length, digits.length);
        const caret = document.createElement('i');
        caret.className = 'mask-caret';
        mask.replaceChildren(digits.slice(0, at), caret, digits.slice(at));
        mask.style.display = 'flex';
        el.classList.add('ime-masked');
    };

    const hideMask = el => {
        el.classList.remove('ime-masked');
        if (el.__digitsMask) el.__digitsMask.style.display = 'none';
    };

    document.addEventListener('beforeinput', e => {
        if (isTarget(e.target) && !e.isComposing && e.cancelable && e.data && /\D/.test(e.data))
            e.preventDefault();
    }, true);

    document.addEventListener('compositionstart', e => {
        const el = e.target;
        if (!isTarget(el)) return;
        // 조합 글자가 들어가기 전의 커서 위치(숫자 몇 개 뒤인지)를 기억해 덮개의 커서를 그 자리에 둔다
        el.__caretDigits = digitsOf(el.value.slice(0, el.selectionStart ?? el.value.length)).length;
        showMask(el);
    }, true);

    document.addEventListener('input', e => {
        if (!isTarget(e.target)) return;
        if (e.isComposing) showMask(e.target); // 조합 중 : 덮개만 갱신 (값은 건드리지 않음)
        else clean(e.target);
    }, true);

    document.addEventListener('compositionend', e => {
        if (!isTarget(e.target)) return;
        clean(e.target);
        hideMask(e.target);
    }, true);

    // 조합 중에 포커스가 빠져도 덮개가 남지 않게
    document.addEventListener('blur', e => {
        if (isTarget(e.target)) { clean(e.target); hideMask(e.target); }
    }, true);
})();
