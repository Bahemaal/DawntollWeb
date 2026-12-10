export function lampCasters(gl,makeBatch,drawInstances,stride) {
  const layers=new Map();
  function prepare(source,x,y,z,radius,blend) {
    let caster=layers.get(source);
    if(!caster) {
      caster=makeBatch(false,source.rounded,source.distant);
      layers.set(source,caster);
    }
    caster.count=0;
    if(!source.count) return;
    const data=source.instances;
    if(!caster.staging || caster.staging.length<data.length) caster.staging=new Float32Array(data.length);
    for(let i=0;i<data.length;i+=stride) {
      const dx=data[i]+blend*data[i+3]-x, dy=data[i+1]+blend*data[i+4]-y, dz=data[i+2]+blend*data[i+5]-z;
      const extent=data[i+6]+data[i+7]+data[i+8];
      const reach=radius+extent*Math.max(1,data[i+13])+Math.abs(data[i+15])*data[i+6];
      if(dx*dx+dy*dy+dz*dz>reach*reach) continue;
      caster.staging.set(data.subarray(i,i+stride),caster.count++*stride);
    }
    if(caster.count) {
      gl.bindBuffer(gl.ARRAY_BUFFER,caster.data);
      gl.bufferData(gl.ARRAY_BUFFER,caster.staging,gl.STREAM_DRAW,0,caster.count*stride);
    }
  }
  return {
    prepare,
    draw(source) { drawInstances(layers.get(source)); },
    dispose() {
      for(const caster of layers.values()) {
        gl.deleteBuffer(caster.data);
        gl.deleteVertexArray(caster.vao);
      }
    }
  };
}
