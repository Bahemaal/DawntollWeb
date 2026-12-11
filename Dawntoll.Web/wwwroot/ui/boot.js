import '../graphics/timing/display-cadence.js';

async function openDawntoll() {
  try {
    await Blazor.start();
  } catch {
    document.querySelector('.boot .rail-loading')?.remove();
    document.getElementById('blazor-error-ui').style.display='block';
  }
}

openDawntoll();

document.addEventListener('click',event=>{
  if (!event.target.closest('#solo-start,#solo-continue,#solo-replace,#start-game') || document.fullscreenElement) return;
  const viewport=document.getElementById('game-viewport');
  if (!viewport || viewport.classList.contains('immersive')) return;
  viewport.classList.add('immersive');
  const events=new AbortController();
  let playing=!!viewport.querySelector('.game-screen');
  let captureAllowed=true;
  function leave() {
    captureAllowed=false;
    viewport.classList.remove('immersive');
    if (viewport.contains(document.pointerLockElement)) document.exitPointerLock();
    events.abort();
    watch.disconnect();
    if(document.fullscreenElement===viewport) document.exitFullscreen().catch(()=>{});
  }
  const watch=new MutationObserver(()=>{
    if (viewport.querySelector('.game-screen')) playing=true;
    else if (playing || document.querySelector('.notice.error')?.textContent.trim()) leave();
  });
  watch.observe(document.querySelector('main'),{childList:true,subtree:true});
  document.addEventListener('fullscreenchange',()=>{
    if (!document.fullscreenElement) leave();
  },{signal:events.signal});
  document.addEventListener('keydown',key=>{
    if (key.key==='Escape') leave();
  },{signal:events.signal,capture:true});
  viewport.addEventListener('click',click=>{
    if(document.fullscreenElement || !click.target.closest('.screen-toggle')) return;
    click.stopPropagation();
    leave();
  },{signal:events.signal,capture:true});
  if (viewport.requestFullscreen && document.fullscreenEnabled) {
    if (event.pointerType !== 'touch' && matchMedia('(any-pointer: fine)').matches) {
      try {
        viewport.requestPointerLock?.()?.then(()=>{
          if (!captureAllowed && viewport.contains(document.pointerLockElement)) document.exitPointerLock();
        }).catch(()=>{});
      } catch {}
    }
    viewport.requestFullscreen().catch(()=>{
      captureAllowed=false;
      if (viewport.contains(document.pointerLockElement)) document.exitPointerLock();
    });
  }
},true);
