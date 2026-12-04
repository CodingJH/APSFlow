// 숫자 입력칸 ▲▼ 버튼 (Shared/StepButtons.razor).
// 증감량은 감싼 .stepper의 data-step (없으면 입력칸의 step, 그것도 없으면 1).
// 값은 증감량의 배수에 맞추고 min~max 안으로 자른다. 비어 있으면 placeholder(기준값)에서 시작한다.
document.addEventListener('click', function (e) {
    const btn = e.target.closest('.stepper [data-dir]');
    if (!btn) return;
    const box = btn.closest('.stepper');
    const input = box.querySelector('input');
    if (!input || input.disabled || input.readOnly) return;

    const step = parseFloat(box.dataset.step || input.step) || 1;
    const min = input.min === '' ? -Infinity : parseFloat(input.min);
    const max = input.max === '' ? Infinity : parseFloat(input.max);
    const dir = btn.dataset.dir === 'up' ? 1 : -1;

    let v = parseFloat(input.value);
    if (isNaN(v)) v = parseFloat(input.placeholder);
    if (isNaN(v)) v = isFinite(min) ? min : 0;

    // 배수에 맞춘 다음 칸으로 (예 : 증감량 10에서 125 → ▲ 130, ▼ 120)
    const q = v / step;
    const near = Math.round(q);
    let next = Math.abs(q - near) < 1e-9 ? (near + dir) * step
        : (dir > 0 ? Math.ceil(q) : Math.floor(q)) * step;
    next = Math.min(max, Math.max(min, next));
    next = Math.round(next * 1e6) / 1e6;
    if (String(next) === input.value) return;

    input.value = String(next);
    input.dispatchEvent(new Event('input', { bubbles: true }));
    input.dispatchEvent(new Event('change', { bubbles: true }));
});
