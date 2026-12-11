export function partitionTerrain(vertexBytes, indexBytes) {
  const steps=partitionSteps(vertexBytes,indexBytes);
  let step;
  do { step=steps.next(); } while(!step.done);
  return step.value;
}

export async function partitionAhead(vertices,indices) {
  const steps=partitionSteps(vertices,indices);
  let budget=performance.now()+3;
  for (;;) {
    const step=steps.next();
    if(step.done) return step.value;
    if(performance.now()<budget) continue;
    await new Promise(resolve=>setTimeout(resolve,0));
    budget=performance.now()+3;
  }
}

function* partitionSteps(vertexBytes,indexBytes) {
  const vertices=new Float32Array(vertexBytes.buffer,vertexBytes.byteOffset,vertexBytes.byteLength/4);
  const indices=new Uint32Array(indexBytes.buffer,indexBytes.byteOffset,indexBytes.byteLength/4);
  const cells=new Map();
  for(let i=0;i<indices.length;i+=3) {
    if(i%3072===0) yield;
    const first=indices[i]*13;
    const x=Math.floor(vertices[first]/32), z=Math.floor(vertices[first+2]/32);
    const key=x+z*1024;
    let cell=cells.get(key);
    if(!cell) {
      cell={min:[Infinity,Infinity,Infinity],max:[-Infinity,-Infinity,-Infinity],triangles:[]};
      cells.set(key,cell);
    }
    for(let j=i;j<i+3;j++) {
      const index=indices[j];
      cell.triangles.push(index);
      for(let axis=0;axis<3;axis++) {
        const value=vertices[index*13+axis];
        cell.min[axis]=Math.min(cell.min[axis],value);
        cell.max[axis]=Math.max(cell.max[axis],value);
      }
    }
  }
  const elements=new Uint32Array(indices.length), ranges=[];
  let offset=0;
  for(const {min,max,triangles} of cells.values()) {
    elements.set(triangles,offset);
    ranges.push({offset:offset*4,count:triangles.length,min,max});
    offset+=triangles.length;
  }
  return {elements,ranges};
}

function plane(x,y,z,d) { return [x,y,z,d]; }

export function cameraPlanes(x,y,z,dx,dz,cp,sp,aspect) {
  const fx=dx*cp, fz=dz*cp;
  const throughEye=(a,b,c)=>plane(a,b,c,-a*x-b*y-c*z);
  return [
    throughEye(fx+dz*1.6/aspect,sp,fz-dx*1.6/aspect),
    throughEye(fx-dz*1.6/aspect,sp,fz+dx*1.6/aspect),
    throughEye(fx-dx*sp*1.6,sp+cp*1.6,fz-dz*sp*1.6),
    throughEye(fx+dx*sp*1.6,sp-cp*1.6,fz+dz*sp*1.6)
  ];
}

export function lightPlanes(sx,sy,sz,x,y,radius) {
  const length=Math.hypot(sx,sz), rx=sz/length, rz=-sx/length;
  const ux=sy*rz, uy=sz*rx-sx*rz, uz=-sy*rx;
  return [plane(rx,0,rz,radius-x),plane(-rx,0,-rz,radius+x),
          plane(ux,uy,uz,radius-y),plane(-ux,-uy,-uz,radius+y)];
}

export function terrainBatches(gl) {
  const multi=gl.getExtension('WEBGL_multi_draw');
  let ranges=[], counts, offsets;
  return {
    prepare(vertices,indices,partition=partitionTerrain(vertices,indices)) {
      ranges=partition.ranges;
      counts=new Int32Array(ranges.length);
      offsets=new Int32Array(ranges.length);
      return partition.elements;
    },
    draw(planes,total) {
      if(!planes) { gl.drawElements(gl.TRIANGLES,total,gl.UNSIGNED_INT,0); return; }
      let n=0;
      for(const {min,max,offset,count} of ranges) {
        let visible=true;
        for(const [a,b,c,d] of planes) {
          if(a*(a<0?min[0]:max[0])+b*(b<0?min[1]:max[1])+c*(c<0?min[2]:max[2])+d<-.01) {
            visible=false; break;
          }
        }
        if(!visible) continue;
        if(n && offsets[n-1]+counts[n-1]*4===offset) counts[n-1]+=count;
        else { offsets[n]=offset; counts[n]=count; n++; }
      }
      if(!n) return;
      if(multi) multi.multiDrawElementsWEBGL(gl.TRIANGLES,counts,0,gl.UNSIGNED_INT,offsets,0,n);
      else for(let i=0;i<n;i++) gl.drawElements(gl.TRIANGLES,counts[i],gl.UNSIGNED_INT,offsets[i]);
    }
  };
}
