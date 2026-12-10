import { ambientBuffer, soundBuffer } from './synthesis.js';

const audibleRadius=8;

function position(node,x,y,z) {
  if(node.positionX) {
    node.positionX.value=x;
    node.positionY.value=y;
    node.positionZ.value=-z;
  } else node.setPosition(x,y,-z);
}

function mixer(ctx) {
  const master=ctx.createGain(), limiter=ctx.createDynamicsCompressor();
  master.gain.value=.58;
  limiter.threshold.value=-12;
  limiter.ratio.value=5;
  master.connect(limiter).connect(ctx.destination);
  const sounds=new Map(), voices=new Set();
  const ear=ctx.listener;
  const air=ctx.createBiquadFilter();
  air.type='lowpass';
  air.frequency.value=9000;
  air.connect(master);
  let eyeX=0,eyeY=0,eyeZ=0,lastTick=-1,lastJoint=0;
  const panner=()=>{
    const pan=ctx.createPanner();
    pan.panningModel='equalpower';
    pan.distanceModel='linear';
    pan.refDistance=1;
    pan.maxDistance=audibleRadius;
    pan.rolloffFactor=1;
    return pan;
  };
  function loop(kind,spatial) {
    const source=ctx.createBufferSource(), gain=ctx.createGain();
    gain.gain.value=0;
    source.buffer=ambientBuffer(ctx,kind,kind==='water'?17281:9301);
    source.loop=true;
    source.connect(gain);
    const pan=spatial?panner():null;
    if(pan) { pan.rolloffFactor=0; gain.connect(pan).connect(air); }
    else gain.connect(air);
    source.start();
    return {gain:gain.gain,pan};
  }
  const wind=loop('wind',false), river=loop('water',true);
  function play(kind,x,y,z,level,seed) {
    if(voices.size>=36 || Math.hypot(x-eyeX,y-eyeY,z-eyeZ)>=audibleRadius) return;
    const variant=(seed>>>0)%4, key=kind+variant;
    if(!sounds.has(key)) sounds.set(key,soundBuffer(ctx,kind,variant));
    const source=ctx.createBufferSource(), gain=ctx.createGain(), pan=panner();
    source.buffer=sounds.get(key);
    source.playbackRate.value=.95+((seed>>>3)%101)*.001;
    gain.gain.value=level;
    position(pan,x,y,z);
    source.connect(gain).connect(pan).connect(master);
    voices.add(source);
    source.onended=()=>{
      voices.delete(source);
      source.disconnect(); gain.disconnect(); pan.disconnect();
    };
    source.start();
  }
  return {
    listen(x,y,z,dx,dz,cp,sp,departure) {
      eyeX=x; eyeY=y; eyeZ=z;
      position(ear,x,y,z);
      const joint=Math.floor(departure/1.6);
      if(joint>lastJoint) play('wheels',x,y-1.6,z,.82,joint);
      lastJoint=joint;
      if(ear.forwardX) {
        ear.forwardX.value=dx*cp; ear.forwardY.value=sp; ear.forwardZ.value=-dz*cp;
        ear.upX.value=-dx*sp; ear.upY.value=cp; ear.upZ.value=dz*sp;
      } else ear.setOrientation(dx*cp,sp,-dz*cp,-dx*sp,cp,dz*sp);
    },
    ambience(x,z,inside,departed,tick,seed) {
      const time=ctx.currentTime;
      const distance=Math.hypot(x-eyeX,.18-eyeY,z-eyeZ);
      const near=Math.max(0,1-distance/audibleRadius);
      position(river.pan,x,.18,z);
      air.frequency.setTargetAtTime(inside ? 1350 : 9000,time,.23);
      river.gain.setTargetAtTime(.47*near*near*(3-2*near)*(inside ? .42 : 1),time,.16);
      const gust=.66+.19*Math.sin(tick*.037+seed%59)+.15*Math.sin(tick*.079);
      wind.gain.setTargetAtTime((inside ? .07 : .23)*gust,time,.42);
      if(tick!==lastTick && lastTick>=0) {
        if(!departed && (tick+(seed>>>0)%109)%109===0) play('metalHit',0,1,-5,.34,tick);
        if(tick>880 && (tick+(seed>>>0)%71)%71===0) {
          const angle=seed%31+Math.floor(tick/71)*2.4;
          play('bird',eyeX+Math.cos(angle)*5,eyeY+3,eyeZ+Math.sin(angle)*5,inside ? .14 : .28,tick);
        }
      }
      lastTick=tick;
    },
    playSounds(names,points,tick) {
      names.forEach((name,i)=>{
        const k=i*4;
        play(name,points[k],points[k+1],points[k+2],points[k+3],tick*71+i*13+Math.round(points[k]*17));
      });
    }
  };
}

export function valleyAudio(screen) {
  const toggle=screen.closest('.game').querySelector('[data-game-sound]');
  const events=new AbortController();
  const options={signal:events.signal};
  let ctx, bus, disposed=false;
  try { toggle.checked=localStorage.getItem('dawntoll.sound')!=='off'; } catch {}
  const Audio=window.AudioContext??window.webkitAudioContext;
  toggle.disabled=!Audio;
  function enable() {
    if(toggle.disabled || disposed || !toggle.checked || document.hidden) return;
    if(!ctx) {
      try { ctx=new Audio(); bus=mixer(ctx); }
      catch {
        ctx?.close().catch(()=>{});
        ctx=null;
        toggle.disabled=true;
        toggle.checked=false;
        return;
      }
    }
    if(ctx.state!=='running') ctx.resume().catch(()=>{});
  }
  function sync() {
    if(document.hidden || !toggle.checked) { if(ctx) ctx.suspend().catch(()=>{}); }
    else enable();
  }
  toggle.addEventListener('change',()=>{
    try { localStorage.setItem('dawntoll.sound',toggle.checked?'on':'off'); } catch {}
    sync();
  },options);
  for(const name of ['pointerup','keydown']) screen.addEventListener(name,enable,options);
  document.addEventListener('visibilitychange',sync,options);
  if(navigator.userActivation?.hasBeenActive) enable();
  function active() { return ctx?.state==='running' && toggle.checked && !document.hidden; }
  return {
    listen(x,y,z,dx,dz,cp,sp,departure) { if(active()) bus.listen(x,y,z,dx,dz,cp,sp,departure); },
    ambience(...state) { if(active()) bus.ambience(...state); },
    playSounds(...batch) { if(active()) bus.playSounds(...batch); },
    dispose() {
      disposed=true;
      events.abort();
      if(ctx) ctx.close().catch(()=>{});
    }
  };
}
