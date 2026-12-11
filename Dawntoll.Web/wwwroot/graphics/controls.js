import { touchControls } from './touch.js';

export function controls(canvas, screen, toggle, receiver) {
  const keys = new Set();
  const events = new AbortController();
  const listen = (element, kind, handler) => element.addEventListener(kind, handler, {signal:events.signal});
  const viewport=screen.closest('#game-viewport');
  function inheritPointerLock() {
    if (!viewport || document.pointerLockElement !== viewport) return;
    canvas.focus({preventScroll:true});
    canvas.requestPointerLock?.()?.catch(()=>{});
  }
  listen(document,'pointerlockchange',inheritPointerLock);
  inheritPointerLock();
  let mouseX=0, mouseY=0, interact=false, strike=false, jump=false, animation;
  const touch=touchControls(canvas,screen,events.signal,(dx,dy)=>{mouseX+=dx;mouseY+=dy;},action=>{
    if(action==='interact') interact=true;
    if(action==='strike') strike=true;
  });
  toggle.disabled = !document.fullscreenEnabled;
  listen(toggle, 'click', async () => {
    try {
      if (document.fullscreenElement === screen) await document.exitFullscreen();
      else await screen.requestFullscreen();
      canvas.focus();
    } catch { toggle.title = 'Браузер отклонил полноэкранный режим'; }
  });
  listen(document, 'fullscreenchange', () => toggle.setAttribute('aria-pressed', String(document.fullscreenElement === screen)));
  listen(canvas,'contextmenu',event=>event.preventDefault());
  listen(canvas,'pointerdown',event=>{
    if (event.pointerType === 'touch') return;
    if (event.button !== 0 && event.button !== 2) return;
    if (event.button === 0) strike=true;
    else { event.preventDefault(); interact=true; }
    canvas.focus();
    if (document.pointerLockElement !== canvas) canvas.requestPointerLock?.()?.catch(()=>{});
  });
  listen(canvas,'keydown',event=>{
    if (['Tab','Escape'].includes(event.code)) return;
    if (['Space','KeyW','KeyA','KeyS','KeyD'].includes(event.code)) event.preventDefault();
    keys.add(event.code);
    if (event.repeat) return;
    if (event.code === 'Space') jump = true;
  });
  listen(window,'keyup',event=>keys.delete(event.code));
  listen(canvas,'blur',()=>{keys.clear();interact=strike=jump=false;});
  listen(window,'mousemove',event=>{
    if (document.pointerLockElement === canvas) {
      mouseX += event.movementX;
      mouseY += event.movementY;
    }
  });
  const control = () => {
    if (document.activeElement?.matches('input,textarea,select') || document.hidden) return null;
    return Array.from(navigator.getGamepads?.() ?? []).find(Boolean);
  };
  const axis = value => Math.abs(value??0)>.16 ? value : 0;
  const previousButtons = [false,false,false];
  function sampleButtons(pad) {
    for (const [slot,button] of [0,2,1].entries()) {
      const pressed=!!pad?.buttons[button]?.pressed;
      if (pressed && !previousButtons[slot]) {
        if (slot===0) interact=true;
        if (slot===1) strike=true;
        if (slot===2) jump=true;
      }
      previousButtons[slot]=pressed;
    }
  }
  const render = now => {
    animation=requestAnimationFrame(render);
    const pad=control();
    sampleButtons(pad);
    receiver.invokeMethod('RenderFrame',now,mouseX,mouseY,axis(pad?.axes[2]),axis(pad?.axes[3]));
    mouseX=mouseY=0;
  };
  animation=requestAnimationFrame(render);
  return {
    input(heading,pitch) {
      touch.resetIfHidden();
      const pad=control();
      sampleButtons(pad);
      const forward=Number(keys.has('KeyW'))-Number(keys.has('KeyS'))-axis(pad?.axes[1])+touch.axes.forward;
      const side=Number(keys.has('KeyD'))-Number(keys.has('KeyA'))+axis(pad?.axes[0])+touch.axes.side;
      const order={forward:Math.round(Math.max(-1,Math.min(1,forward))*100),side:Math.round(Math.max(-1,Math.min(1,side))*100),
        heading,pitch,sprint:keys.has('ShiftLeft')||keys.has('ShiftRight')||!!pad?.buttons[10]?.pressed||!!pad?.buttons[11]?.pressed,use:interact,attack:strike,jump};
      interact=strike=jump=false;
      return order;
    },
    dispose() {
      cancelAnimationFrame(animation);
      events.abort();
      if(document.pointerLockElement===canvas) document.exitPointerLock();
    }
  };
}

