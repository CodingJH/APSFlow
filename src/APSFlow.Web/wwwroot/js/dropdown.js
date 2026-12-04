// 펼침 선택 상자(Dropdown) 위치 계산 : 버튼의 화면 좌표와 위·아래 남은 공간을 돌려준다.
// 목록은 position: fixed로 그려서 표·가로 스크롤 영역 안에 있어도 잘리지 않는다.
window.apsDropdownRect = function (el) {
    if (!el) return null;
    const r = el.getBoundingClientRect();
    const vw = document.documentElement.clientWidth;
    const vh = window.innerHeight;
    return { left: r.left, top: r.top, bottom: r.bottom, width: r.width, viewportWidth: vw, viewportHeight: vh };
};
