import { partitionInstances, drawInstances } from './spatial/instance-batches.js';

export function createGeometry(gl, vertices, bodyVertices, bodyIndices, distantIndices) {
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

  function upload(target, bytes, stride, usage) {
    gl.bindBuffer(gl.ARRAY_BUFFER, target.data);
    gl.bufferData(gl.ARRAY_BUFFER, bytes, usage);
    target.count = bytes.byteLength / (4 * stride);
    if(stride===instanceStride) target.instances=new Float32Array(bytes.buffer,bytes.byteOffset,bytes.byteLength/4);
    if(target.groups) for(const group of target.groups) releaseLayer(group);
    target.groups=usage===gl.STATIC_DRAW && stride===instanceStride && target.count>512
      ? partitionInstances(gl,target,batch,stride) : null;
  }

  function releaseLayer(layer) {
    if(layer.groups) for(const group of layer.groups) releaseLayer(group);
    gl.deleteVertexArray(layer.vao);
    gl.deleteBuffer(layer.data);
  }

  function releaseLandscape(layers,indices) {
    for (const layer of layers) releaseLayer(layer);
    gl.deleteBuffer(indices);
  }

  return {buffer, bodyMesh, bodyElements, distantElements, instanceStride, batch, upload, releaseLandscape, releaseLayer,
    instances: (layer,planes)=>drawInstances(gl,layer,planes)};
}
