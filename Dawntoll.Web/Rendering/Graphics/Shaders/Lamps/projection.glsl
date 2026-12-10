vec3 lampFace(vec3 p,int face) {
    if(face==0) return vec3(-p.z,p.y,p.x);
    if(face==1) return vec3(p.z,p.y,-p.x);
    if(face==2) return vec3(p.x,-p.z,p.y);
    if(face==3) return vec3(p.x,p.z,-p.y);
    if(face==4) return vec3(p.x,p.y,p.z);
    return vec3(-p.x,p.y,-p.z);
}
vec2 lampDepth(float range) {
    float near=range>8. ? .22 : .035;
    return vec2(range+near,-2.*range*near)/(range-near);
}
