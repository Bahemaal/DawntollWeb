import { createShadowTarget } from './shadow-map.js';

const capacity=24;
const lightStride=10;

export function lampFacePlanes(face,x,y,z,radius) {
  const axis=Math.floor(face/2), direction=face%2===0 ? 1 : -1;
  const planes=[[1,0,0,radius-x],[-1,0,0,radius+x],[0,1,0,radius-y],[0,-1,0,radius+y],[0,0,1,radius-z],[0,0,-1,radius+z]];
  for(let side=0;side<3;side++) {
    if(side===axis) continue;
    for(const sign of [-1,1]) {
      const normal=[0,0,0];
      normal[axis]=direction;
      normal[side]=sign;
      planes.push([...normal,-normal[0]*x-normal[1]*y-normal[2]*z]);
    }
  }
  return planes;
}

export function lampShadows(gl,scene,depth,preview) {
  const faceSize=preview || gl.canvas.clientWidth<600 ? 96 : 160;
  const atlas=createShadowTarget(gl,faceSize*12);
  const uniform=(program,name)=>gl.getUniformLocation(program,name);
  const pass=uniform(depth,'lampPass'), source=uniform(depth,'shadowLamp');
  const positions=uniform(scene,'lamps[0]'), powers=uniform(scene,'lampPower[0]'), count=uniform(scene,'lampCount');
  const slots=uniform(scene,'lampSlots[0]'), visibleSlots=new Int32Array(capacity);
  const motion=uniform(scene,'flameMotion[0]'), shadowOrigins=uniform(scene,'lampShadowOrigins[0]');
  gl.useProgram(scene);
  gl.uniform1i(uniform(scene,'lampDepths'),7);
  const lights=new Float32Array(capacity*4), energy=new Float32Array(capacity);
  const flameMotion=new Float32Array(capacity*3);
  const last=new Float64Array(capacity).fill(-Infinity), sampled=new Float32Array(capacity*3);
  let entries=[], length=0, visibleCount=0;
  function update(eyeX,eyeY,eyeZ,blend,departure,time,hand,now,changed,frustum,draw) {
    if(changed) last.fill(-Infinity);
    visibleCount=0;
    const planeLengths=frustum.map(([a,b,c])=>Math.hypot(a,b,c));
    let next=-1, best=0, movingHand=-1;
    for(let i=0;i<length;i++) {
      const start=i*lightStride, slot=i*4, space=entries[start+8], h=entries[start+9];
      let x=entries[start]+entries[start+3]*blend, y=entries[start+1]+entries[start+4]*blend;
      let z=entries[start+2]+entries[start+5]*blend;
      const range=entries[start+6], power=entries[start+7];
      let flutter=1;
      if(h>0) {
        const phase=time+i*2.39;
        const sway=Math.sin(phase*4.3), gust=Math.sin(phase*7.7+.8), pulse=Math.sin(phase*10.1);
        flameMotion[i*3]=h*(.14*sway+.07*gust);
        flameMotion[i*3+1]=h*(.075*pulse+.035*gust);
        flameMotion[i*3+2]=h*(.09*gust-.07*pulse);
        x+=flameMotion[i*3];
        y+=flameMotion[i*3+1];
        z+=flameMotion[i*3+2];
        flutter=.97+.025*pulse+.015*gust;
      }
      if(space===1) z+=departure;
      if(space===2) {
        const px=x, py=y, pz=z;
        x=hand[0]*px+hand[4]*py+hand[8]*pz+hand[12];
        y=hand[1]*px+hand[5]*py+hand[9]*pz+hand[13];
        z=hand[2]*px+hand[6]*py+hand[10]*pz+hand[14];
      }
      lights[slot]=x; lights[slot+1]=y; lights[slot+2]=z; lights[slot+3]=range;
      energy[i]=power*flutter;
      if(power<=0) continue;
      if(frustum.some(([a,b,c,d],j)=>a*x+b*y+c*z+d < -range*planeLengths[j])) continue;
      visibleSlots[visibleCount++]=i;
      const dist=Math.hypot(x-eyeX,y-eyeY,z-eyeZ);
      const movement=Math.hypot(x-sampled[i*3],y-sampled[i*3+1],z-sampled[i*3+2]);
      const interval=dist<range+9 ? 55 : Math.min(1500,dist*10);
      const priority=last[i]===-Infinity ? 1e6/(1+dist) : (now-last[i])/interval+Math.min(5,movement*5);
      if(space===2 && movement>.045) movingHand=i;
      else if(priority>=1 && priority>best) { next=i; best=priority; }
    }
    function renderShadow(index) {
      const k=index*4, x=lights[k],y=lights[k+1],z=lights[k+2],r=lights[k+3];
      atlas.begin(false);
      gl.enable(gl.SCISSOR_TEST);
      gl.uniform4f(source,x,y,z,r);
      for(let face=0;face<6;face++) {
        const col=(index%4)*3+face%3, row=Math.floor(index/4)*2+Math.floor(face/3);
        gl.viewport(col*faceSize,row*faceSize,faceSize,faceSize);
        gl.scissor(col*faceSize,row*faceSize,faceSize,faceSize);
        gl.clear(gl.DEPTH_BUFFER_BIT);
        gl.uniform1i(pass,face+1);
        draw(lampFacePlanes(face,x,y,z,r),face,x,y,z,r);
      }
      gl.disable(gl.SCISSOR_TEST);
      gl.uniform1i(pass,0);
      atlas.end();
      last[index]=now;
      sampled.set([x,y,z],index*3);
    }
    if(movingHand>=0) renderShadow(movingHand);
    if(next>=0) renderShadow(next);
    for(let i=0;i<length;i++) if(last[i]===-Infinity) energy[i]=0;
  }
  return {
    upload(data) {
      entries=data;
      length=data.length/lightStride;
      if(length>capacity) throw Error('Превышено число источников света.');
    },
    update,
    bind() {
      atlas.bind(7);
      gl.uniform1i(count,visibleCount);
      if(visibleCount) gl.uniform1iv(slots,visibleSlots,0,visibleCount);
      gl.uniform4fv(positions,lights);
      gl.uniform1fv(powers,energy);
      gl.uniform3fv(motion,flameMotion);
      gl.uniform3fv(shadowOrigins,sampled);
    },
    dispose:atlas.dispose
  };
}
