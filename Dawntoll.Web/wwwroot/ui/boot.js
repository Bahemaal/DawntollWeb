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
  if (!viewport?.requestFullscreen || !document.fullscreenEnabled) return;
  viewport.requestFullscreen().then(()=>{
    let playing=!!viewport.querySelector('.game-screen');
    const watch=new MutationObserver(()=>{
      if (viewport.querySelector('.game-screen')) playing=true;
      else if (playing && document.fullscreenElement===viewport) document.exitFullscreen().catch(()=>{});
    });
    watch.observe(viewport,{childList:true,subtree:true});
    document.addEventListener('fullscreenchange',()=>watch.disconnect(),{once:true});
    setTimeout(()=>{
      if (!playing && document.fullscreenElement===viewport) document.exitFullscreen().catch(()=>{});
    },10000);
  }).catch(()=>{});
},true);
