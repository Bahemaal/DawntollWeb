export function createDevice(canvas, screen, toggle, receiver, vertexSource, fragmentSource, vertices) {
  const gl = canvas.getContext('webgl2', { alpha: false, antialias: true });
  if (!gl) throw Error('Для сцены требуется WebGL 2.');
  const program = gl.createProgram();
  for (const [type, source] of [[gl.VERTEX_SHADER, vertexSource], [gl.FRAGMENT_SHADER, fragmentSource]]) {
    const shader = gl.createShader(type);
    gl.shaderSource(shader, source);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(shader));
    gl.attachShader(program, shader);
    gl.deleteShader(shader);
  }
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
  gl.useProgram(program);
  const buffer = gl.createBuffer();
  const instances = gl.createBuffer();
  const attr = (location, size, stride, offset, divisor) => {
    gl.enableVertexAttribArray(location);
    gl.vertexAttribPointer(location, size, gl.FLOAT, false, stride * 4, offset * 4);
    gl.vertexAttribDivisor(location, divisor);
  };
  gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(vertices), gl.STATIC_DRAW);
  attr(0, 3, 4, 0, 0);
  attr(1, 1, 4, 3, 0);
  gl.bindBuffer(gl.ARRAY_BUFFER, instances);
  for (let i=0; i<5; i++) attr(i+2, i===4 ? 2 : 3, 14, i*3, 1);
  const camera = gl.getUniformLocation(program, 'camera');
  const rotation = gl.getUniformLocation(program, 'rotation');
  const lens = gl.getUniformLocation(program, 'lens');
  gl.enable(gl.DEPTH_TEST);
  const keys = new Set();
  const events = new AbortController();
  const listen = (element, kind, handler) => element.addEventListener(kind, handler, {signal:events.signal});
  let mouseX=0, mouseY=0, interact=false, strike=false, animation, count=0;
  toggle.disabled = !document.fullscreenEnabled;
  listen(toggle, 'click', async () => {
    try {
      if (document.fullscreenElement === screen) await document.exitFullscreen();
      else await screen.requestFullscreen();
      canvas.focus();
    } catch { toggle.title = 'Браузер отклонил полноэкранный режим'; }
  });
  listen(document, 'fullscreenchange', () => toggle.setAttribute('aria-pressed', String(document.fullscreenElement === screen)));
  listen(canvas,'click',()=> { canvas.focus(); canvas.requestPointerLock?.()?.catch(()=>{}); });
  listen(canvas,'keydown',event=>{
    if (['Tab','Escape'].includes(event.code)) return;
    if (['Space','KeyW','KeyA','KeyS','KeyD','KeyE'].includes(event.code)) event.preventDefault();
    keys.add(event.code);
    if (event.code === 'KeyE') interact = true;
    if (event.code === 'Space') strike = true;
  });
  listen(window,'keyup',event=>keys.delete(event.code));
  listen(canvas,'blur',()=>{keys.clear();interact=strike=false;});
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
  const render = now => {
    animation=requestAnimationFrame(render);
    const pad=control();
    receiver.invokeMethod('RenderFrame',now,mouseX,mouseY,axis(pad?.axes[2]),axis(pad?.axes[3]));
    mouseX=mouseY=0;
  };
  animation=requestAnimationFrame(render);
  return {
    input(heading) {
      const pad=control();
      const forward=Number(keys.has('KeyW'))-Number(keys.has('KeyS'))-axis(pad?.axes[1]);
      const side=Number(keys.has('KeyD'))-Number(keys.has('KeyA'))+axis(pad?.axes[0]);
      const order={forward:Math.round(Math.max(-1,Math.min(1,forward))*100),side:Math.round(Math.max(-1,Math.min(1,side))*100),
        heading,sprint:keys.has('ShiftLeft')||keys.has('ShiftRight')||!!pad?.buttons[10]?.pressed,use:interact||keys.has('KeyE')||!!pad?.buttons[0]?.pressed,attack:strike||keys.has('Space')||!!pad?.buttons[2]?.pressed};
      interact=strike=false;
      return order;
    },
    upload(bytes) {
      gl.bufferData(gl.ARRAY_BUFFER, bytes, gl.DYNAMIC_DRAW);
      count=bytes.byteLength/(14*4);
    },
    draw(x,y,z,dx,dz,cp,sp,blend,dawn,r,g,b) {
      const ratio=Math.min(devicePixelRatio,2);
      const width=Math.max(1,Math.round(canvas.clientWidth*ratio)),height=Math.max(1,Math.round(canvas.clientHeight*ratio));
      if(canvas.width!==width || canvas.height!==height) {canvas.width=width;canvas.height=height;}
      gl.viewport(0,0,width,height);
      gl.clearColor(r,g,b,1);
      gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
      gl.uniform3f(camera,x,y,z);
      gl.uniform4f(rotation,dx,dz,cp,sp);
      gl.uniform4f(lens,width/height,blend,dawn,0);
      gl.drawArraysInstanced(gl.TRIANGLES,0,vertices.length/4,count);
    },
    dispose() {
      cancelAnimationFrame(animation);events.abort();
      if(document.pointerLockElement===canvas) document.exitPointerLock();
      gl.deleteBuffer(instances);gl.deleteBuffer(buffer);gl.deleteProgram(program);
    }
  };
}
