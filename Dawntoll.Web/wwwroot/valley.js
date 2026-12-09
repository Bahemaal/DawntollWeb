export function openValley(canvas, localId) {
  const gl = canvas.getContext('webgl', { alpha: false, antialias: true });
  if (!gl) throw Error('Для сцены требуется WebGL.');
  const shaders = [];
  function compile(type, source) {
    const shader = gl.createShader(type);
    gl.shaderSource(shader, source);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(shader));
    shaders.push(shader);
    return shader;
  }
  const program = gl.createProgram();
  gl.attachShader(program, compile(gl.VERTEX_SHADER, `
    attribute vec3 vertex;
    attribute float shade;
    uniform vec3 center, size, camera, color;
    uniform vec2 direction, tilt;
    uniform float aspect, turn;
    varying vec3 paint;
    void main() {
      vec3 v = vertex * size;
      vec3 p = center + vec3(v.x*cos(turn)+v.z*sin(turn), v.y, v.z*cos(turn)-v.x*sin(turn)) - camera;
      float z = dot(p.xz, direction);
      float depth = z*tilt.x + p.y*tilt.y;
      gl_Position = vec4(dot(p.xz, vec2(direction.y,-direction.x))*1.6/aspect,
        (p.y*tilt.x-z*tilt.y)*1.6, depth*1.001-0.18, depth);
      paint = mix(color * shade, vec3(.91,.79,.64), clamp(depth/130.,0.,.75));
    }`));
  gl.attachShader(program, compile(gl.FRAGMENT_SHADER, `
    precision mediump float;
    varying vec3 paint;
    void main() { gl_FragColor = vec4(paint,1.); }`));
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
  gl.useProgram(program);
  const corners = [[-1,-1,-1],[1,-1,-1],[1,1,-1],[-1,1,-1],[-1,-1,1],[1,-1,1],[1,1,1],[-1,1,1]];
  const faces = [[0,1,2,3],[5,4,7,6],[4,0,3,7],[1,5,6,2],[3,2,6,7],[4,5,1,0]];
  const vertices = [];
  for (const [face, indices] of faces.entries()) {
    for (const index of [0,1,2,0,2,3]) vertices.push(...corners[indices[index]], [.75,.8,.68,.84,1,.6][face]);
  }
  const buffer = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(vertices), gl.STATIC_DRAW);
  for (const [name,n,offset] of [['vertex',3,0],['shade',1,12]]) {
    const attr = gl.getAttribLocation(program,name);
    gl.enableVertexAttribArray(attr);
    gl.vertexAttribPointer(attr,n,gl.FLOAT,false,16,offset);
  }
  const uniforms = Object.fromEntries(['center','size','camera','color','direction','tilt','aspect','turn'].map(k=>[k,gl.getUniformLocation(program,k)]));
  const box = (x,y,z,w,h,d,color,angle=0) => {
    gl.uniform3f(uniforms.center,x,y,z);
    gl.uniform3f(uniforms.size,w,h,d);
    gl.uniform3fv(uniforms.color,color);
    gl.uniform1f(uniforms.turn,angle);
    gl.drawArrays(gl.TRIANGLES,0,36);
  };
  const keys = new Set();
  const events = new AbortController();
  const listen = (element, kind, handler) => element.addEventListener(kind,handler,{signal:events.signal});
  let yaw = Math.PI, pitch = -.15, frame, lastFrame, arrived = 0, animation, clock = performance.now();
  let interact = false, strike = false;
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
      yaw += event.movementX*.003;
      pitch = Math.max(-1,Math.min(.8,pitch-event.movementY*.003));
    }
  });
  const control = () => {
    if (document.activeElement?.matches('input,textarea,select') || document.hidden) return null;
    return Array.from(navigator.getGamepads?.() ?? []).find(Boolean);
  };
  const axis = value => Math.abs(value??0)>.16 ? value : 0;
  function input() {
    const pad = control();
    const forward = Number(keys.has('KeyW'))-Number(keys.has('KeyS'))-axis(pad?.axes[1]);
    const side = Number(keys.has('KeyD'))-Number(keys.has('KeyA'))+axis(pad?.axes[0]);
    const order = {forward:Math.round(Math.max(-1,Math.min(1,forward))*100),side:Math.round(Math.max(-1,Math.min(1,side))*100),
      heading:((Math.round(yaw*180/Math.PI)%360)+360)%360,use:interact||keys.has('KeyE')||!!pad?.buttons[0]?.pressed,
      attack:strike||keys.has('Space')||!!pad?.buttons[2]?.pressed};
    interact=strike=false;
    return order;
  }
  const grass=[.47,.53,.36], iron=[.16,.22,.21], coat=[.29,.43,.63], skin=[.84,.68,.48];
  const draw = now => {
    animation=requestAnimationFrame(draw);
    const dt=Math.min(.05,(now-clock)/1000);
    clock=now;
    const pad=control();
    yaw+=axis(pad?.axes[2])*dt*2.7;
    pitch=Math.max(-1,Math.min(.8,pitch-axis(pad?.axes[3])*dt*2));
    if (!frame) return;
    const amount=Math.max(0,Math.min(1,(now-arrived)/100));
    const position=(entity,older)=>{
      const old=older?.find(v=>v.id===entity.id)?.position??entity.position;
      return [(old.x+(entity.position.x-old.x)*amount)/100,(old.z+(entity.position.z-old.z)*amount)/100];
    };
    const player=frame.players.find(p=>p.id===localId);
    if (!player) return;
    const [x,z]=position(player,lastFrame?.players);
    const ratio=Math.min(devicePixelRatio,2);
    const width=Math.max(1,Math.round(canvas.clientWidth*ratio)),height=Math.max(1,Math.round(canvas.clientHeight*ratio));
    if (canvas.width!==width||canvas.height!==height) {canvas.width=width;canvas.height=height;}
    gl.viewport(0,0,width,height);
    const dawn=Math.min(1,frame.tick/1200);
    gl.clearColor(.38+dawn*.58,.4+dawn*.36,.51+dawn*.11,1);
    gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.DEPTH_TEST);
    gl.uniform1f(uniforms.aspect,width/height);
    gl.uniform3f(uniforms.camera,x,1.65,z);
    gl.uniform2f(uniforms.direction,Math.sin(yaw),Math.cos(yaw));
    gl.uniform2f(uniforms.tilt,Math.cos(pitch),Math.sin(pitch));
    box(0,-.3,0,90,.3,90,grass);
    for(let i=0;i<32;i++){
      const a=i*Math.PI/16, h=4+3*Math.sin(i*12.3);
      box(39*Math.sin(a),h*.5,39*Math.cos(a),4,h,4,[.38,.37,.36],a);
    }
    const departure=frame.departed?18:0;
    for(const rail of [-.65,.65]) box(rail,.06,0,.06,.06,34,iron);
    for(const carriage of [0,-5,-10]){
      box(0,1.08,carriage+departure,1,.86,2.1,iron);
      box(0,1.7,carriage+departure,.84,.23,1.8,[.83,.56,.27]);
    }
    box(5,1.3,6,1.9,1.3,1.5,[.53,.36,.25]);
    box(5,2.72,6,2.2,.22,1.78,iron);
    for(const s of frame.supplies) if(s.available) box(s.position.x/100,.34,s.position.z/100,.45,.34,.45,[.98,.65,.16]);
    const figure=(px,pz,color,head,turn)=>{
      box(px,.7,pz,.27,.54,.18,color,turn);
      box(px,1.52,pz,.21,.23,.2,head,turn);
    };
    for(const p of frame.players) if(p.id!==localId) figure(...position(p,lastFrame?.players),coat,skin,p.heading*Math.PI/180);
    for(const w of frame.walkers) if(w.health>0) figure(...position(w,lastFrame?.walkers),[.36,.2,.17],[.48,.57,.35],0);
  };
  animation=requestAnimationFrame(draw);
  return {input,update(value){if(value.tick!==frame?.tick){lastFrame=frame;frame=value;arrived=performance.now();}},dispose(){
    cancelAnimationFrame(animation);events.abort();
    if(document.pointerLockElement===canvas) document.exitPointerLock();
    gl.deleteBuffer(buffer);gl.deleteProgram(program);shaders.forEach(shader=>gl.deleteShader(shader));
  }};
}
