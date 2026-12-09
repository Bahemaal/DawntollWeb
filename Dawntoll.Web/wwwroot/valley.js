import { createShadowTarget } from './shadows.js';

export function createDevice(canvas, screen, toggle, receiver, vertexSource, fragmentSource, vertices, skyVertex, skyFragment, shadowVertex, shadowFragment) {
  const gl = canvas.getContext('webgl2', { alpha: false, antialias: true });
  if (!gl) throw Error('Для сцены требуется WebGL 2.');
  function compile(vertex, fragment) {
    const linked = gl.createProgram();
    for (const [type, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
      const shader = gl.createShader(type);
      gl.shaderSource(shader, source);
      gl.compileShader(shader);
      if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(shader));
      gl.attachShader(linked, shader);
      gl.deleteShader(shader);
    }
    gl.linkProgram(linked);
    if (!gl.getProgramParameter(linked, gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(linked));
    return linked;
  }
  const program = compile(vertexSource, fragmentSource);
  const skyProgram = compile(skyVertex, skyFragment);
  const depthProgram = compile(shadowVertex, shadowFragment);
  const shadows = createShadowTarget(gl, canvas.clientWidth < 600 ? 1024 : 2048);
  const buffer = gl.createBuffer();
  const attr = (location, size, stride, offset, divisor = 0) => {
    gl.enableVertexAttribArray(location);
    gl.vertexAttribPointer(location, size, gl.FLOAT, false, stride * 4, offset * 4);
    gl.vertexAttribDivisor(location, divisor);
  };
  gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(vertices), gl.STATIC_DRAW);
  function batch(ground) {
    const vao = gl.createVertexArray();
    const data = gl.createBuffer();
    gl.bindVertexArray(vao);
    if (ground) {
      gl.bindBuffer(gl.ARRAY_BUFFER, data);
      attr(0,3,7,0); attr(1,1,7,3); attr(5,3,7,4);
    } else {
      gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
      attr(0,3,4,0); attr(1,1,4,3);
      gl.bindBuffer(gl.ARRAY_BUFFER, data);
      for (let i=0; i<5; i++) attr(i+2, i===4 ? 4 : 3, 16, i*3, 1);
    }
    gl.bindVertexArray(null);
    return { vao, data, count: 0 };
  }
  const terrain = batch(true), scenery = batch(false), train = batch(false), actors = batch(false);
  const localBody = batch(false), heldItem = batch(false);
  function upload(target, bytes, stride, usage) {
    gl.bindBuffer(gl.ARRAY_BUFFER, target.data);
    gl.bufferData(gl.ARRAY_BUFFER, bytes, usage);
    target.count = bytes.byteLength / (4 * stride);
  }
  const camera = gl.getUniformLocation(program, 'camera');
  const rotation = gl.getUniformLocation(program, 'rotation');
  const lens = gl.getUniformLocation(program, 'lens');
  const skyRotation = gl.getUniformLocation(skyProgram, 'rotation');
  const sky = gl.getUniformLocation(skyProgram, 'sky');
  const surfaceSun = gl.getUniformLocation(program, 'sunlight');
  const skySun = gl.getUniformLocation(skyProgram, 'sunlight');
  const depthSun = gl.getUniformLocation(depthProgram, 'sunlight');
  const depthLens = gl.getUniformLocation(depthProgram, 'lens');
  const hand = gl.getUniformLocation(program, 'hand');
  function instances(layer) {
    gl.bindVertexArray(layer.vao);
    gl.drawArraysInstanced(gl.TRIANGLES, 0, vertices.length/4, layer.count);
  }
  function world(projection, aspect, blend, dawn, departure, includeLocal) {
    gl.uniform4f(projection,aspect,blend,dawn,0);
    gl.bindVertexArray(terrain.vao);
    gl.vertexAttrib3f(2,0,0,0);
    gl.vertexAttrib3f(3,0,0,0);
    gl.vertexAttrib3f(4,1,1,1);
    gl.vertexAttrib4f(6,0,1,0,0);
    gl.drawArrays(gl.TRIANGLES,0,terrain.count);
    instances(scenery);
    instances(actors);
    if (includeLocal) instances(localBody);
    gl.uniform4f(projection,aspect,blend,dawn,departure);
    instances(train);
  }
  gl.enable(gl.DEPTH_TEST);
  const keys = new Set();
  const events = new AbortController();
  const listen = (element, kind, handler) => element.addEventListener(kind, handler, {signal:events.signal});
  let previousTurn;
  let mouseX=0, mouseY=0, interact=false, strike=false, drop=false, animation;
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
    if (event.button === 0) interact=true;
    if (event.button === 2) { event.preventDefault(); canvas.focus(); strike=true; }
  });
  listen(canvas,'click',()=> { canvas.focus(); canvas.requestPointerLock?.()?.catch(()=>{}); });
  listen(canvas,'keydown',event=>{
    if (['Tab','Escape'].includes(event.code)) return;
    if (['Space','KeyW','KeyA','KeyS','KeyD','KeyE'].includes(event.code)) event.preventDefault();
    keys.add(event.code);
    if (event.repeat) return;
    if (event.code === 'KeyQ') drop = true;
    if (event.code === 'KeyE') interact = true;
    if (event.code === 'Space') strike = true;
  });
  listen(window,'keyup',event=>keys.delete(event.code));
  listen(canvas,'blur',()=>{keys.clear();interact=strike=drop=false;});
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
    for (const [slot,button] of [0,2,3].entries()) {
      const pressed=!!pad?.buttons[button]?.pressed;
      if (pressed && !previousButtons[slot]) {
        if (slot===0) interact=true;
        if (slot===1) strike=true;
        if (slot===2) drop=true;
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
    input(heading) {
      const pad=control();
      sampleButtons(pad);
      const forward=Number(keys.has('KeyW'))-Number(keys.has('KeyS'))-axis(pad?.axes[1]);
      const side=Number(keys.has('KeyD'))-Number(keys.has('KeyA'))+axis(pad?.axes[0]);
      const order={forward:Math.round(Math.max(-1,Math.min(1,forward))*100),side:Math.round(Math.max(-1,Math.min(1,side))*100),
        heading,sprint:keys.has('ShiftLeft')||keys.has('ShiftRight')||!!pad?.buttons[10]?.pressed||!!pad?.buttons[11]?.pressed,use:interact,attack:strike,drop};
      interact=strike=drop=false;
      return order;
    },
    landscape(ground, objects, rollingStock) {
      upload(terrain, ground, 7, gl.STATIC_DRAW);
      upload(scenery, objects, 16, gl.STATIC_DRAW);
      upload(train, rollingStock, 16, gl.STATIC_DRAW);
    },
    upload(bytes, body) {
      upload(actors, bytes, 16, gl.DYNAMIC_DRAW);
      upload(localBody, body, 16, gl.DYNAMIC_DRAW);
    },
    equip(bytes) { upload(heldItem, bytes, 16, gl.DYNAMIC_DRAW); },
    draw(x,y,z,dx,dz,cp,sp,blend,dawn,time,seed,turn,departure,sunX,sunY,sunZ,swing) {
      if (turn !== previousTurn) {
        screen.style.setProperty('--map-turn', turn + 'rad');
        previousTurn = turn;
      }
      const ratio=Math.min(devicePixelRatio,2);
      const width=Math.max(1,Math.round(canvas.clientWidth*ratio)),height=Math.max(1,Math.round(canvas.clientHeight*ratio));
      if(canvas.width!==width || canvas.height!==height) {canvas.width=width;canvas.height=height;}
      shadows.begin();
      gl.useProgram(depthProgram);
      gl.uniform3f(depthSun,sunX,sunY,sunZ);
      world(depthLens,width/height,blend,dawn,departure,true);
      shadows.end();
      gl.viewport(0,0,width,height);
      gl.clear(gl.DEPTH_BUFFER_BIT);
      gl.disable(gl.DEPTH_TEST);
      gl.bindVertexArray(null);
      gl.useProgram(skyProgram);
      gl.uniform3f(skySun,sunX,sunY,sunZ);
      gl.uniform4f(skyRotation,dx,dz,cp,sp);
      gl.uniform4f(sky,width/height,dawn,time,seed);
      gl.drawArrays(gl.TRIANGLES,0,3);
      gl.enable(gl.DEPTH_TEST);
      gl.useProgram(program);
      gl.uniform3f(camera,x,y,z);
      gl.uniform4f(rotation,dx,dz,cp,sp);
      gl.uniform3f(surfaceSun,sunX,sunY,sunZ);
      gl.uniform2f(hand,0,0);
      world(lens,width/height,blend,dawn,departure,false);
      if (heldItem.count) {
        gl.clear(gl.DEPTH_BUFFER_BIT);
        gl.uniform4f(lens,width/height,0,dawn,0);
        gl.uniform2f(hand,1,swing);
        instances(heldItem);
      }
    },
    dispose() {
      cancelAnimationFrame(animation);events.abort();
      if(document.pointerLockElement===canvas) document.exitPointerLock();
      for (const layer of [terrain,scenery,train,actors,localBody,heldItem]) {
        gl.deleteVertexArray(layer.vao);
        gl.deleteBuffer(layer.data);
      }
      gl.deleteBuffer(buffer);
      gl.deleteProgram(program);
      gl.deleteProgram(skyProgram);
      gl.deleteProgram(depthProgram);
      shadows.dispose();
    }
  };
}
