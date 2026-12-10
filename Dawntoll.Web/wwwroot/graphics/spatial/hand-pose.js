export function writeHandPose(matrix,x,y,z,dx,dz,cp,sp,aspect,swing) {
  const c=Math.cos(swing*.85), s=Math.sin(swing*.85);
  const side=(.235-.06*swing)*aspect, up=-.32+.045*swing;
  const right=[dz,0,-dx], above=[-dx*sp,cp,-dz*sp], forward=[dx*cp,sp,dz*cp];
  for(let i=0;i<3;i++) {
    matrix[i]=.59*(right[i]*c+above[i]*s);
    matrix[4+i]=.59*(above[i]*c-right[i]*s);
    matrix[8+i]=.59*forward[i];
    matrix[12+i]=right[i]*side+above[i]*up+forward[i]*.79;
  }
  matrix[12]+=x; matrix[13]+=y; matrix[14]+=z;
  matrix[15]=1;
}
