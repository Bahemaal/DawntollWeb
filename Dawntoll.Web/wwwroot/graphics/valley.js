import { createShadowTarget } from './spatial/shadow-map.js';
import { lampShadows } from './spatial/lamp-shadows.js';
import { lampCasters } from './spatial/lamp-casters.js';
import { writeHandPose } from './spatial/hand-pose.js';
import { valleyAudio } from '../audio/valley-audio.js';
import { bakeTile } from './materials/procedural-texture.js';
import { cameraPlanes, lightPlanes, partitionAhead, terrainBatches } from './spatial/terrain.js';
import { frameBudget } from './spatial/frame-budget.js';
import { touchControls } from './touch.js';
import { materialDevice } from './materials/device.js';
import { environmentDevice } from './materials/environment.js';
import { linkPrograms } from './programs.js';

async function createPipeline(canvas, screen, preview, sound, vertexSource, fragmentSource, vertices, skyVertex, skyFragment, shadowVertex, shadowFragment, bodyVertices, bodyIndices, distantIndices, tileSource, starsSource) {
  const gl = canvas.getContext('webgl2', { alpha: false, antialias: true, preserveDrawingBuffer: preview });
  if (!gl) throw Error('Для сцены требуется WebGL 2.');
  const [program,skyProgram,depthProgram,tileProgram,starsProgram]=await linkPrograms(gl,[
    [vertexSource,fragmentSource],[skyVertex,skyFragment],[shadowVertex,shadowFragment],
    [skyVertex,tileSource],[skyVertex,starsSource]
  ]);
  const proceduralTile=bakeTile(gl,tileProgram,[skyProgram,program],'proceduralTile',5,1024,1024);
  const starField=bakeTile(gl,starsProgram,[skyProgram],'starField',6,2048,1024);
  const shadows = createShadowTarget(gl, preview || canvas.clientWidth < 600 ? 1024 : 2048);
  const nearShadows = createShadowTarget(gl, 1024);
  const lamps=lampShadows(gl,program,depthProgram,preview);
  const budget = frameBudget(gl, preview);
  gl.useProgram(program);
  const materials = materialDevice(gl, program, depthProgram, preview);
  const environment = environmentDevice(gl, program, skyProgram, preview);
  gl.uniform1i(gl.getUniformLocation(program, 'nearMap'),1);
  const nearWindow = gl.getUniformLocation(program,'nearWindow');
  const shadowWindow = gl.getUniformLocation(depthProgram,'shadowWindow');
  const buffer = gl.createBuffer();
  const attr = (location, size, stride, offset, divisor = 0) => {
    gl.enableVertexAttribArray(location);
    gl.vertexAttribPointer(location, size, gl.FLOAT, false, stride * 4, offset * 4);
    gl.vertexAttribDivisor(location, divisor);
  };
  gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(vertices), gl.STATIC_DRAW);
  const bodyMesh = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER,bodyMesh);
  gl.bufferData(gl.ARRAY_BUFFER,new Float32Array(bodyVertices),gl.STATIC_DRAW);
  function indexBuffer(indices) {
    const buffer=gl.createBuffer();
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,buffer);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,indices,gl.STATIC_DRAW);
    return buffer;
  }
  const bodyElements=indexBuffer(bodyIndices), distantElements=indexBuffer(distantIndices);
  const instanceStride = 18;
  function batch(ground, rounded=false, distant=false) {
    const vao = gl.createVertexArray();
    const data = gl.createBuffer();
    gl.bindVertexArray(vao);
    if (ground) {
      gl.bindBuffer(gl.ARRAY_BUFFER, data);
      attr(0,3,13,0); attr(7,3,13,3); attr(5,3,13,6); attr(8,1,13,9); attr(10,1,13,10); attr(11,2,13,11);
    } else {
      gl.bindBuffer(gl.ARRAY_BUFFER, rounded ? bodyMesh : buffer);
      const stride=rounded ? 7 : 4;
      attr(0,3,stride,0);
      attr(1,1,stride,3);
      if (rounded) { attr(9,3,stride,4); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,distant ? distantElements : bodyElements); }
      gl.bindBuffer(gl.ARRAY_BUFFER, data);
      for (let i=0; i<5; i++) attr(i+2, i===4 ? 4 : 3, instanceStride, i*3, 1);
      attr(8,2,instanceStride,16,1);
    }
    gl.bindVertexArray(null);
    return { vao, data, count: 0, rounded, distant, vertices: rounded ? (distant ? distantIndices.length : bodyIndices.length) : vertices.length/4 };
  }
  let terrain = batch(true), scenery = batch(false), train = batch(false);
  const actors = batch(false);
  const figures=batch(false,true), self=batch(false,true), distant=batch(false,true,true);
  let foundation=batch(false), groundBatches=terrainBatches(gl), groundIndices=gl.createBuffer();
  let staged=null;
  function releaseLandscape(layers,indices) {
    for (const layer of layers) { gl.deleteVertexArray(layer.vao); gl.deleteBuffer(layer.data); }
    gl.deleteBuffer(indices);
  }
  const localBody = batch(false), heldItem = batch(false), freight = batch(false);
  const candles=batch(false,true), heldCandle=batch(false,true), freightCandles=batch(false,true);
  function upload(target, bytes, stride, usage) {
    gl.bindBuffer(gl.ARRAY_BUFFER, target.data);
    gl.bufferData(gl.ARRAY_BUFFER, bytes, usage);
    target.count = bytes.byteLength / (4 * stride);
    if(stride===instanceStride) target.instances=new Float32Array(bytes.buffer,bytes.byteOffset,bytes.byteLength/4);
  }
  const camera = gl.getUniformLocation(program, 'camera');
  const rotation = gl.getUniformLocation(program, 'rotation');
  const lens = gl.getUniformLocation(program, 'lens');
  const skyRotation = gl.getUniformLocation(skyProgram, 'rotation');
  const sky = gl.getUniformLocation(skyProgram, 'sky');
  const streamTime = gl.getUniformLocation(program, 'streamTime');
  const surfaceKey = gl.getUniformLocation(program, 'keyDirection');
  const farKey = gl.getUniformLocation(program, 'farKeyDirection');
  function skyUniforms(target) {
    return ['solarDirection','lunarDirection','skyPhase'].map(name=>gl.getUniformLocation(target,name));
  }
  const skyLighting=skyUniforms(skyProgram), surfaceLighting=skyUniforms(program);
  const depthKey = gl.getUniformLocation(depthProgram, 'keyDirection');
  const depthLens = gl.getUniformLocation(depthProgram, 'lens');
  const hand = gl.getUniformLocation(program,'inHand');
  const handTransform=gl.getUniformLocation(program,'handToWorld');
  const shadowHand=gl.getUniformLocation(depthProgram,'inHand');
  const shadowHandTransform=gl.getUniformLocation(depthProgram,'handToWorld');
  const handPose=new Float32Array(16);
  function instances(layer) {
    if (!layer.count) return;
    gl.bindVertexArray(layer.vao);
    if (layer.rounded) gl.drawElementsInstanced(gl.TRIANGLES,layer.vertices,gl.UNSIGNED_BYTE,0,layer.count);
    else gl.drawArraysInstanced(gl.TRIANGLES, 0, layer.vertices, layer.count);
  }
  const casters=lampCasters(gl,batch,instances,instanceStride);
  function world(projection, aspect, blend, dawn, departure, includeLocal, planes=null,draw=instances,fpv=false) {
    gl.uniform4f(projection,aspect,blend,dawn,0);
    gl.vertexAttrib3f(7,0,0,0);
    gl.vertexAttrib3f(9,0,0,0);
    if (!includeLocal) { gl.enable(gl.CULL_FACE); gl.frontFace(gl.CCW); }
    draw(actors);
    if (!includeLocal) gl.frontFace(gl.CW);
    draw(candles);
    draw(figures);
    draw(distant);
    if (includeLocal || fpv) { draw(localBody); draw(self); }
    if (includeLocal && !fpv && heldCandle.count) {
      gl.uniform1i(shadowHand,1);
      instances(heldCandle);
      gl.uniform1i(shadowHand,0);
    }
    gl.vertexAttrib3f(9,0,0,0);
    gl.uniform4f(projection,aspect,blend,dawn,departure);
    draw(freightCandles);
    if (!includeLocal) gl.frontFace(gl.CCW);
    draw(train);
    draw(freight);
    gl.uniform4f(projection,aspect,blend,dawn,0);
    draw(scenery);
    if (!includeLocal) gl.disable(gl.CULL_FACE);
    gl.bindVertexArray(terrain.vao);
    gl.vertexAttrib3f(2,0,0,0);
    gl.vertexAttrib3f(3,0,0,0);
    gl.vertexAttrib3f(4,1,1,1);
    gl.vertexAttrib4f(6,0,1,0,0);
    gl.vertexAttrib1f(1,1);
    gl.vertexAttrib2f(8,0,0);
    groundBatches.draw(planes,terrain.count);
    gl.vertexAttrib3f(7,0,0,0);
    draw(foundation);
  }
  gl.enable(gl.DEPTH_TEST);
  let lastFarShadow=-Infinity;
  const farDirection=new Float32Array(3);
  let previousTurn;
  let anchors = [];
  const labels = new Map();
  return {
    async stageLandscape(seed,ground,indices,objects,rollingStock,base) {
      const partition=await partitionAhead(ground,indices);
      const floor=batch(true), walls=batch(false), cars=batch(false), slab=batch(false);
      const batches=terrainBatches(gl), elements=gl.createBuffer();
      gl.bindBuffer(gl.ARRAY_BUFFER,floor.data);
      gl.bufferData(gl.ARRAY_BUFFER,ground.byteLength,gl.STATIC_DRAW);
      const chunk=2*1024*1024;
      for (let offset=0;offset<ground.length;offset+=chunk) {
        gl.bindBuffer(gl.ARRAY_BUFFER,floor.data);
        gl.bufferSubData(gl.ARRAY_BUFFER,offset,ground.subarray(offset,offset+chunk));
        await new Promise(resolve=>setTimeout(resolve,0));
      }
      gl.bindVertexArray(floor.vao);
      gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,elements);
      gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,batches.prepare(ground,indices,partition),gl.STATIC_DRAW);
      gl.bindVertexArray(null);
      floor.count=partition.elements.length;
      upload(walls,objects,instanceStride,gl.STATIC_DRAW);
      upload(cars,rollingStock,instanceStride,gl.STATIC_DRAW);
      upload(slab,base,instanceStride,gl.STATIC_DRAW);
      if(staged) releaseLandscape(staged.layers,staged.elements);
      staged={seed,layers:[floor,walls,cars,slab],batches,elements};
    },
    activateLandscape(seed) {
      if(staged?.seed!==seed) throw Error('Сцена ещё загружается');
      releaseLandscape([terrain,scenery,train,foundation],groundIndices);
      [terrain,scenery,train,foundation]=staged.layers;
      groundBatches=staged.batches;
      groundIndices=staged.elements;
      staged=null;
      lastFarShadow=-Infinity;
    },
    landscape(ground, indices, objects, rollingStock, base) {
      upload(foundation,base,instanceStride,gl.STATIC_DRAW);
      upload(terrain, ground, 13, gl.STATIC_DRAW);
      gl.bindVertexArray(terrain.vao);
      gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, groundIndices);
      gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, groundBatches.prepare(ground, indices), gl.STATIC_DRAW);
      terrain.count = indices.byteLength / 4;
      gl.bindVertexArray(null);
      upload(scenery, objects, instanceStride, gl.STATIC_DRAW);
      upload(train, rollingStock, instanceStride, gl.STATIC_DRAW);
    },
    upload(bytes, body, cargo) {
      upload(actors, bytes, instanceStride, gl.DYNAMIC_DRAW);
      upload(localBody, body, instanceStride, gl.DYNAMIC_DRAW);
      upload(freight, cargo, instanceStride, gl.DYNAMIC_DRAW);
    },
    markers(points) {
      anchors = points;
      for (let i=0; i<points.length; i+=7) {
        const id=points[i];
        if (!labels.get(id)?.isConnected)
          labels.set(id,screen.querySelector('[data-crewmate="'+id+'"]'));
      }
    },
    poses(others, local, far) {
      upload(distant,far,instanceStride,gl.DYNAMIC_DRAW);
      upload(figures,others,instanceStride,gl.DYNAMIC_DRAW);
      upload(self,local,instanceStride,gl.DYNAMIC_DRAW);
    },
    equip(bytes) { upload(heldItem, bytes, instanceStride, gl.DYNAMIC_DRAW); },
    lamplight(lights,world,hand,rolling) {
      lamps.upload(lights);
      upload(candles,world,instanceStride,gl.DYNAMIC_DRAW);
      upload(heldCandle,hand,instanceStride,gl.DYNAMIC_DRAW);
      upload(freightCandles,rolling,instanceStride,gl.DYNAMIC_DRAW);
    },
    draw(x,y,z,dx,dz,cp,sp,blend,dawn,time,seed,turn,departure,lightX,lightY,lightZ,swing,shadowX,shadowY,radius,
         solarX,solarY,solarZ,moonX,moonY,moonZ,daylight,gold,sunPower,moonPower,fpv,wheelDistance,speed) {
      sound?.listen(x,y,z,dx,dz,cp,sp,departure,wheelDistance,speed);
      function setSky([sun,moon,phase]) {
        gl.uniform3f(sun,solarX,solarY,solarZ);
        gl.uniform3f(moon,moonX,moonY,moonZ);
        gl.uniform4f(phase,daylight,gold,sunPower,moonPower);
      }
      if (screen && turn !== previousTurn) {
        screen.style.setProperty('--map-turn', turn + 'rad');
        previousTurn = turn;
      }
      const ratio=Math.min(devicePixelRatio,preview ? 1 : 2)*budget.begin();
      const width=Math.max(1,Math.round(canvas.clientWidth*ratio)),height=Math.max(1,Math.round(canvas.clientHeight*ratio));
      writeHandPose(handPose,x,y,z,dx,dz,cp,sp,width/height,swing);
      if(canvas.width!==width || canvas.height!==height) {canvas.width=width;canvas.height=height;}
      for (let i=0; i<anchors.length; i+=7) {
        const label=labels.get(anchors[i]);
        if (!label) continue;
        const px=anchors[i+1]+anchors[i+4]*blend-x, py=anchors[i+2]+anchors[i+5]*blend-y;
        const pz=anchors[i+3]+anchors[i+6]*blend-z, forward=px*dx+pz*dz;
        const depth=forward*cp+py*sp;
        const nx=(px*dz-pz*dx)*1.6*height/(width*depth);
        const ny=(py*cp-forward*sp)*1.6/depth;
        const visible=depth>.15 && Math.abs(nx)<1 && Math.abs(ny)<1 && (anchors[i]>=0 || Math.hypot(px,py,pz)<18);
        label.style.visibility=visible ? 'visible' : 'hidden';
        if (visible) {
          label.style.left=(50+50*nx)+'%';
          label.style.top=(50-50*ny)+'%';
        }
      }
      gl.useProgram(depthProgram);
      gl.uniformMatrix4fv(shadowHandTransform,false,handPose);
      const foliageChanged=materials.bindDepth();
      gl.uniform3f(depthKey,lightX,lightY,lightZ);
      const now=performance.now();
      const directionAgreement=farDirection[0]*lightX+farDirection[1]*lightY+farDirection[2]*lightZ;
      if(foliageChanged || now-lastFarShadow>=100 || directionAgreement<.999) {
        shadows.begin();
        gl.uniform3f(shadowWindow,0,0,160);
        world(depthLens,width/height,blend,dawn,departure,true);
        shadows.end();
        farDirection[0]=lightX; farDirection[1]=lightY; farDirection[2]=lightZ;
        lastFarShadow=now;
      }
      nearShadows.begin();
      gl.uniform3f(shadowWindow,shadowX,shadowY,radius);
      world(depthLens,width/height,blend,dawn,departure,true,lightPlanes(lightX,lightY,lightZ,shadowX,shadowY,radius));
      nearShadows.end();
      const frustum=cameraPlanes(x,y,z,dx,dz,cp,sp,width/height);
      lamps.update(x,y,z,blend,departure,time,handPose,now,foliageChanged,frustum,(planes,face,lx,ly,lz,range)=>{
        if(face===0) {
          for(const layer of [actors,candles,figures,distant,localBody,self,scenery,foundation])
            casters.prepare(layer,lx,ly,lz,range,blend);
          for(const layer of [train,freight,freightCandles]) casters.prepare(layer,lx,ly,lz-departure,range,blend);
        }
        world(depthLens,1,blend,dawn,departure,true,planes,casters.draw);
      });
      shadows.bind(0);
      nearShadows.bind(1);
      gl.viewport(0,0,width,height);
      gl.clear(gl.DEPTH_BUFFER_BIT);
      gl.useProgram(program);
      materials.bind();
      lamps.bind();
      environment.bind(program);
      gl.uniform3f(camera,x,y,z);
      gl.uniform4f(rotation,dx,dz,cp,sp);
      gl.uniform1f(streamTime,time);
      gl.uniform3f(surfaceKey,lightX,lightY,lightZ);
      gl.uniform3fv(farKey,farDirection);
      setSky(surfaceLighting);
      gl.uniform3f(nearWindow,shadowX,shadowY,radius);
      gl.uniformMatrix4fv(handTransform,false,handPose);
      gl.uniform1i(hand,0);
      world(lens,width/height,blend,dawn,departure,false,frustum,instances,fpv);
      gl.depthFunc(gl.LEQUAL);
      gl.depthMask(false);
      gl.bindVertexArray(null);
      gl.useProgram(skyProgram);
      environment.bind(skyProgram);
      setSky(skyLighting);
      gl.uniform4f(skyRotation,dx,dz,cp,sp);
      gl.uniform4f(sky,width/height,dawn,time,seed);
      gl.drawArrays(gl.TRIANGLES,0,3);
      gl.depthMask(true);
      gl.depthFunc(gl.LESS);
      if (!fpv && (heldItem.count || heldCandle.count)) {
        gl.useProgram(program);
        gl.clear(gl.DEPTH_BUFFER_BIT);
        gl.uniform4f(lens,width/height,0,dawn,0);
        gl.uniform1i(hand,1);
        instances(heldItem);
        instances(heldCandle);
      }
      budget.end();
    },
    dispose() {
      if(staged) releaseLandscape(staged.layers,staged.elements);
      for (const layer of [terrain,foundation,scenery,train,actors,localBody,heldItem,freight,figures,self,distant,candles,heldCandle,freightCandles]) {
        gl.deleteVertexArray(layer.vao);
        gl.deleteBuffer(layer.data);
      }
      gl.deleteBuffer(buffer);
      budget.dispose();
      gl.deleteTexture(proceduralTile);
      gl.deleteTexture(starField);
      gl.deleteBuffer(distantElements);
      gl.deleteBuffer(bodyElements);
      gl.deleteBuffer(bodyMesh);
      gl.deleteBuffer(groundIndices);
      materials.dispose();
      environment.dispose();
      gl.deleteProgram(program);
      gl.deleteProgram(skyProgram);
      gl.deleteProgram(depthProgram);
      shadows.dispose();
      nearShadows.dispose();
      lamps.dispose();
      casters.dispose();
    }
  };
}

function controls(canvas, screen, toggle, receiver) {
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

export async function createDevice(canvas, screen, toggle, receiver, ...shaders) {
  const sound=valleyAudio(screen);
  try {
    const gpu = await createPipeline(canvas,screen,false,sound,...shaders);
    const input = controls(canvas,screen,toggle,receiver);
    return {...gpu, ambience:sound.ambience, playSounds:sound.playSounds, input:input.input,
      dispose() { sound.dispose(); input.dispose(); gpu.dispose(); }};
  } catch(error) { sound.dispose(); throw error; }
}

export async function createFlyover(canvas, still, receiver, ...shaders) {
  canvas.hidden = false;
  still.hidden = true;
  const gpu = await createPipeline(canvas,null,true,null,...shaders);
  let frame = null, last = -Infinity, visible = false, frozen = false;
  const render = now => {
    frame = requestAnimationFrame(render);
    if (now-last < 1000/24) return;
    last = now;
    receiver.invokeMethod('Fly',now);
  };
  function updatePlayback() {
    if (visible && !document.hidden && !frozen) {
      if (frame === null) frame = requestAnimationFrame(render);
    } else {
      cancelAnimationFrame(frame);
      frame = null;
      last = -Infinity;
    }
  }
  const observer = new IntersectionObserver(entries => {
    visible = entries[entries.length-1].isIntersecting;
    updatePlayback();
  });
  observer.observe(canvas);
  document.addEventListener('visibilitychange',updatePlayback);
  return {...gpu, freeze() {
    frozen = true;
    updatePlayback();
    observer.disconnect();
    document.removeEventListener('visibilitychange',updatePlayback);
    still.width=canvas.width; still.height=canvas.height;
    still.getContext('2d').drawImage(canvas,0,0);
    still.hidden=false; canvas.hidden=true;
    gpu.dispose();
  }};
}
