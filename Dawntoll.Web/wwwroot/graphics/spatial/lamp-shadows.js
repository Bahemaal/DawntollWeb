import { createShadowTarget } from './shadow-map.js';

const capacity=24;

export function lampShadows(gl,scene,depth,preview) {
  const faceSize=preview || gl.canvas.clientWidth<600 ? 96 : 160;
  const atlas=createShadowTarget(gl,faceSize*12);
  const uniform=(program,name)=>gl.getUniformLocation(program,name);
  const pass=uniform(depth,'lampPass'), source=uniform(depth,'shadowLamp');
  const positions=uniform(scene,'lamps[0]'), powers=uniform(scene,'lampPower[0]'), count=uniform(scene,'lampCount');
  gl.useProgram(scene);
  gl.uniform1i(uniform(scene,'lampDepths'),7);
  const lights=new Float32Array(capacity*4), energy=new Float32Array(capacity);
  const last=new Float64Array(capacity).fill(-Infinity), sampled=new Float32Array(capacity*3);
  let entries=[], length=0;
  function update(eyeX,eyeY,eyeZ,blend,departure,now,changed,draw) {
    if(changed) last.fill(-Infinity);
    let next=-1, best=0;
    for(let i=0;i<length;i++) {
      const start=i*9, slot=i*4;
      const x=entries[start]+entries[start+3]*blend, y=entries[start+1]+entries[start+4]*blend;
      const z=entries[start+2]+entries[start+5]*blend+departure*entries[start+8];
      const range=entries[start+6], power=entries[start+7];
      lights[slot]=x; lights[slot+1]=y; lights[slot+2]=z; lights[slot+3]=range;
      energy[i]=power;
      if(power<=0) continue;
      const dist=Math.hypot(x-eyeX,y-eyeY,z-eyeZ);
      const movement=Math.hypot(x-sampled[i*3],y-sampled[i*3+1],z-sampled[i*3+2]);
      const interval=dist<range+9 ? 55 : Math.min(1500,dist*10);
      const priority=last[i]===-Infinity ? 1e6/(1+dist) : (now-last[i])/interval+Math.min(5,movement*5);
      if(priority>=1 && priority>best) { next=i; best=priority; }
    }
    if(next>=0) {
      const k=next*4, x=lights[k],y=lights[k+1],z=lights[k+2],r=lights[k+3];
      const planes=[[1,0,0,r-x],[-1,0,0,r+x],[0,1,0,r-y],[0,-1,0,r+y],[0,0,1,r-z],[0,0,-1,r+z]];
      atlas.begin(false);
      gl.enable(gl.SCISSOR_TEST);
      gl.uniform4f(source,x,y,z,r);
      for(let face=0;face<6;face++) {
        const col=(next%4)*3+face%3, row=Math.floor(next/4)*2+Math.floor(face/3);
        gl.viewport(col*faceSize,row*faceSize,faceSize,faceSize);
        gl.scissor(col*faceSize,row*faceSize,faceSize,faceSize);
        gl.clear(gl.DEPTH_BUFFER_BIT);
        gl.uniform1i(pass,face+1);
        draw(planes,face,x,y,z,r);
      }
      gl.disable(gl.SCISSOR_TEST);
      gl.uniform1i(pass,0);
      atlas.end();
      last[next]=now;
      sampled.set([x,y,z],next*3);
    }
    for(let i=0;i<length;i++) if(last[i]===-Infinity) energy[i]=0;
  }
  return {
    upload(data) {
      entries=data;
      length=data.length/9;
      if(length>capacity) throw Error('Превышено число источников света.');
    },
    update,
    bind() {
      atlas.bind(7);
      gl.uniform1i(count,length);
      gl.uniform4fv(positions,lights);
      gl.uniform1fv(powers,energy);
    },
    dispose:atlas.dispose
  };
}
