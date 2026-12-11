export class DisplayCadence {
  frameMs=1000/60;
  samples=[];
  previous=null;
  fastest=Infinity;

  reset() {
    this.previous=null;
    this.samples.length=0;
    this.fastest=Infinity;
  }

  observe(time) {
    const delta=this.previous===null ? 0 : time-this.previous;
    this.previous=time;
    if(delta<1 || delta>50) return;
    this.samples.push(delta);
    if(this.samples.length<48) return;
    this.samples.sort((a,b)=>a-b);
    const interval=this.samples[2];
    this.samples.length=0;
    if(interval>=this.fastest) return;
    this.fastest=interval;
    const measured=1000/interval;
    const standard=[30,50,60,75,90,100,120,144,165,240].find(rate=>Math.abs(rate-measured)<2);
    this.frameMs=1000/Math.max(30,Math.min(120,standard ?? Math.round(measured)));
  }
}

export const displayCadence=new DisplayCadence();

if(typeof document!=='undefined') {
  const reset=()=>displayCadence.reset();
  document.addEventListener('visibilitychange',reset);
  document.addEventListener('fullscreenchange',reset);
  window.addEventListener('resize',reset);
  function observe(time) {
    if(!document.hidden) displayCadence.observe(time);
    requestAnimationFrame(observe);
  }
  requestAnimationFrame(observe);
}
