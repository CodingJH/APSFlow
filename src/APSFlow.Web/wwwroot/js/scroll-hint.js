// 가로로 스크롤되는 표(.scroll-x)에 더 볼 내용이 있다는 표시를 붙인다.
// 넘치면 scrollable(안내 문구), 가려진 쪽이 있으면 more-left / more-right(가장자리 흐림) 클래스를 단다.
// Blazor가 화면을 바꿔도 동작하도록 DOM 변경 · 크기 변경 · 스크롤 때마다 다시 확인한다 (DOM은 건드리지 않고 클래스만 바꿈).
(function () {
    let queued = false;

    function mark(el) {
        const max = el.scrollWidth - el.clientWidth;
        el.classList.toggle('scrollable', max > 2);
        el.classList.toggle('more-left', el.scrollLeft > 2);
        el.classList.toggle('more-right', el.scrollLeft < max - 2);
    }

    function update() {
        queued = false;
        document.querySelectorAll('.scroll-x').forEach(mark);
    }

    function schedule() {
        if (queued) return;
        queued = true;
        setTimeout(update, 50);
    }

    document.addEventListener('scroll', e => {
        if (e.target instanceof Element && e.target.classList.contains('scroll-x')) mark(e.target);
    }, true);
    window.addEventListener('resize', schedule);
    new MutationObserver(schedule).observe(document.documentElement, { childList: true, subtree: true });
    schedule();
})();
