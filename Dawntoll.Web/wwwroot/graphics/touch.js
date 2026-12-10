export function touchControls(canvas, screen, signal, look, act) {
  const panel = screen.querySelector('.touch-controls');
  const stick = panel.querySelector('.walk-stick');
  const thumb = stick.firstElementChild;
  const axes = { side: 0, forward: 0 };
  let walkId, lookId, lastX, lastY;
  const listen = (element, name, handler) => element.addEventListener(name, handler, { signal });
  screen.toggleAttribute('data-touch', navigator.maxTouchPoints > 0);

  function center() {
    walkId = undefined;
    axes.side = axes.forward = 0;
    thumb.style.removeProperty('transform');
  }
  function moveStick(event) {
    const box = stick.getBoundingClientRect();
    const radius = (box.width - thumb.offsetWidth) / 2;
    if (radius <= 0) return;
    const x = event.clientX - box.left - box.width / 2;
    const y = event.clientY - box.top - box.height / 2;
    const length = Math.max(radius, Math.hypot(x, y));
    axes.side = x / length;
    axes.forward = -y / length;
    thumb.style.transform = `translate(${axes.side * radius}px,${-axes.forward * radius}px)`;
  }
  function reset() { center(); lookId = undefined; }
  listen(screen, 'pointerdown', event => {
    const button = event.target.closest('.touch-actions button');
    if (button && !panel.hidden && event.button === 0) {
      act(button.dataset.action);
      event.preventDefault();
      canvas.focus({ preventScroll: true });
      return;
    }
    if (event.pointerType !== 'touch') return;
    screen.setAttribute('data-touch', '');
    if (panel.hidden) return;
    const target = event.target;
    if (target.closest('.walk-stick') && walkId === undefined) {
      walkId = event.pointerId;
      stick.setPointerCapture(walkId);
      moveStick(event);
    } else if (target === canvas && lookId === undefined) {
      lookId = event.pointerId;
      lastX = event.clientX;
      lastY = event.clientY;
      canvas.setPointerCapture(lookId);
    } else return;
    event.preventDefault();
    canvas.focus({ preventScroll: true });
  });
  listen(screen, 'pointermove', event => {
    if (event.pointerId === walkId) moveStick(event);
    if (event.pointerId === lookId) {
      look(event.clientX - lastX, event.clientY - lastY);
      lastX = event.clientX;
      lastY = event.clientY;
    }
  });
  function release(event) {
    if (event.pointerId === walkId) center();
    if (event.pointerId === lookId) lookId = undefined;
  }
  for (const kind of ['pointerup', 'pointercancel', 'lostpointercapture']) listen(screen, kind, release);
  listen(panel, 'click', event => {
    const button = event.target.closest('button');
    if (button && event.detail === 0 && !event.pointerType) act(button.dataset.action);
  });
  listen(window, 'blur', reset);
  listen(document, 'visibilitychange', () => { if (document.hidden) reset(); });
  return { axes, resetIfHidden() { if (panel.hidden && (walkId !== undefined || lookId !== undefined)) reset(); } };
}
