export function partitionInstances(gl, source, create, stride) {
  const cells=new Map(), data=source.instances;
  for(let offset=0;offset<data.length;offset+=stride) {
    const x=data[offset], z=data[offset+2];
    const key=Math.floor(x/24)+','+Math.floor(z/24);
    let cell=cells.get(key);
    if(!cell) {
      cell={min:[Infinity,Infinity,Infinity],max:[-Infinity,-Infinity,-Infinity],offsets:[]};
      cells.set(key,cell);
    }
    cell.offsets.push(offset);
    const reach=(data[offset+6]+data[offset+7]+data[offset+8])*Math.max(1,Math.abs(data[offset+13]))+
      Math.abs(data[offset+15])*data[offset+6];
    for(let axis=0;axis<3;axis++) {
      const position=data[offset+axis], travel=data[offset+axis+3];
      cell.min[axis]=Math.min(cell.min[axis],position-reach,position+travel-reach);
      cell.max[axis]=Math.max(cell.max[axis],position+reach,position+travel+reach);
    }
  }
  return Array.from(cells.values(),cell=>{
    const layer=create(false,source.rounded,source.distant);
    const packed=new Float32Array(cell.offsets.length*stride);
    for(let i=0;i<cell.offsets.length;i++) packed.set(data.subarray(cell.offsets[i],cell.offsets[i]+stride),i*stride);
    gl.bindBuffer(gl.ARRAY_BUFFER,layer.data);
    gl.bufferData(gl.ARRAY_BUFFER,packed,gl.STATIC_DRAW);
    layer.count=cell.offsets.length;
    layer.min=cell.min;
    layer.max=cell.max;
    return layer;
  });
}

export function drawInstances(gl, layer, planes) {
  if(!layer.count) return;
  if(planes && layer.groups) {
    for(const group of layer.groups) {
      const {min,max}=group;
      if(planes.some(([a,b,c,d])=>a*(a<0?min[0]:max[0])+b*(b<0?min[1]:max[1])+c*(c<0?min[2]:max[2])+d<0)) continue;
      drawInstances(gl,group);
    }
    return;
  }
  gl.bindVertexArray(layer.vao);
  if(layer.rounded) gl.drawElementsInstanced(gl.TRIANGLES,layer.vertices,gl.UNSIGNED_BYTE,0,layer.count);
  else gl.drawArraysInstanced(gl.TRIANGLES,0,layer.vertices,layer.count);
}
