layout(location=0) in vec3 vertex;
layout(location=2) in vec3 origin;
layout(location=3) in vec3 travel;
layout(location=4) in vec3 scale;
layout(location=6) in vec4 shape;
layout(location=8) in vec2 finish;
uniform vec4 lens;
uniform vec3 sunlight;
vec3 rotateModel(vec3 p) {
    if(int(finish.x)==SURFACE_Roofing) return vec3(p.x,p.y+p.x*shape.w,p.z);
    float c=cos(shape.w), s=sin(shape.w);
    p.xy=vec2(p.x*c-p.y*s,p.x*s+p.y*c);
    c=cos(shape.z); s=sin(shape.z);
    p.yz=vec2(p.y*c-p.z*s,p.y*s+p.z*c);
    float yaw=shape.x+finish.y*lens.y;
    c=cos(yaw); s=sin(yaw);
    p.xz=vec2(p.x*c+p.z*s,-p.x*s+p.z*c);
    return p;
}
vec3 position() {
    vec3 p=vertex*scale;
    p.xz*=mix(1.,shape.y,vertex.y*.5+.5);
    return origin+travel*lens.y+rotateModel(p)+vec3(0,0,lens.w);
}
vec3 lightClip(vec3 p,vec3 window) {
    vec3 right=normalize(vec3(sunlight.z,0,-sunlight.x));
    vec3 up=cross(sunlight,right);
    return vec3((vec2(dot(p,right),dot(p,up))-window.xy)/window.z,-dot(p,sunlight)/200.);
}
