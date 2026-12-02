// 사용자 가이드 · 개발 명세의 목차(.guide-toc)에서 지금 보고 있는 장을 표시한다.
// 기준선(상단 바 아래 + 여유) 위로 올라온 마지막 장이 현재 장이고, 페이지 끝에 닿으면 마지막 장.
// Blazor가 화면을 바꿔도 동작하도록 이벤트는 document에 한 번만 걸고 매번 DOM에서 찾는다.
(function () {
    let queued = false;

    function update() {
        queued = false;
        const toc = document.querySelector('.guide-toc');
        if (!toc) return;
        const links = [...toc.querySelectorAll('a[href*="#"]')];
        const items = links
            .map(a => ({ a, sec: document.getElementById(a.getAttribute('href').split('#')[1]) }))
            .filter(x => x.sec);
        if (items.length === 0) return;

        const topbar = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--topbar-h')) || 52;
        const line = topbar + 120;
        let current = items[0];
        for (const x of items) {
            if (x.sec.getBoundingClientRect().top <= line) current = x;
        }
        const doc = document.documentElement;
        if (window.innerHeight + window.scrollY >= doc.scrollHeight - 4) current = items[items.length - 1];

        for (const x of items) {
            const on = x === current;
            x.a.classList.toggle('on', on);
            if (on) x.a.setAttribute('aria-current', 'location'); else x.a.removeAttribute('aria-current');
        }
    }

    function schedule() {
        if (!queued) { queued = true; requestAnimationFrame(update); }
    }

    window.addEventListener('scroll', schedule, { passive: true });
    window.addEventListener('resize', schedule);
    window.addEventListener('hashchange', schedule);
    // 화면 전환(enhanced navigation)이나 늦게 그려진 본문에도 반영
    new MutationObserver(schedule).observe(document.documentElement, { childList: true, subtree: true });
    document.addEventListener('DOMContentLoaded', schedule);
})();
