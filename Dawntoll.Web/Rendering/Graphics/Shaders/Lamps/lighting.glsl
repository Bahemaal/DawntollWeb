#include "Lamps/projection.glsl"
uniform highp sampler2DShadow lampDepths;
const int lampCapacity=24;
uniform int lampCount;
uniform int lampSlots[lampCapacity];
uniform vec4 lamps[lampCapacity];
uniform float lampPower[lampCapacity];
uniform vec3 lampShadowOrigins[lampCapacity];

float lampTap(int index,vec3 ray,vec3 normal,float planeDistance,vec2 projection,float width) {
    vec3 a=abs(ray);
    int face=a.x>=max(a.y,a.z) ? (ray.x>=0. ? 0 : 1) :
             a.y>=a.z ? (ray.y>=0. ? 2 : 3) : (ray.z>=0. ? 4 : 5);
    vec3 p=lampFace(ray,face);
    vec3 n=lampFace(normal,face);
    vec2 cell=vec2((index%4)*3+face%3,(index/4)*2+face/3);
    vec2 uv=clamp(.5+.5*p.xy/p.z,vec2(.5/width),vec2(1.-.5/width));
    float inverseZ=dot(n,vec3(2.*uv-1.,1))/planeDistance;
    float depth=.5+.5*dot(projection,vec2(1,inverseZ));
    float footprint=abs(projection.y/planeDistance)*(abs(n.x)+abs(n.y))/width;
    return texture(lampDepths,vec3((cell+uv)/12.,depth-footprint-.000002));
}
float lampVisibility(int index,vec3 delta,float radius,vec3 normal) {
    float planeDistance=dot(normal,delta);
    if(abs(planeDistance)<.0001) return 1.;
    vec3 ray=normalize(delta);
    float side=ray.z>=0. ? 1. : -1.;
    float k=-1./(side+ray.z);
    vec3 along=vec3(1.+side*k*ray.x*ray.x,side*k*ray.x*ray.y,-side*ray.x);
    vec3 across=cross(ray,along);
    float width=float(textureSize(lampDepths,0).x)/12.;
    vec2 projection=lampDepth(radius);
    along*=1.6/width;
    across*=1.6/width;
    return .25*(lampTap(index,ray+along,normal,planeDistance,projection,width)
               +lampTap(index,ray-along,normal,planeDistance,projection,width)
               +lampTap(index,ray+across,normal,planeDistance,projection,width)
               +lampTap(index,ray-across,normal,planeDistance,projection,width));
}
vec3 lamplight(vec3 n,vec3 receiverNormal,vec3 diffuse,vec3 eye,float sheen) {
    vec3 sum=vec3(0);
    for(int slot=0;slot<lampCount;slot++) {
        int i=lampSlots[slot];
        vec3 delta=lamps[i].xyz-world;
        float distance2=dot(delta,delta);
        float radius=lamps[i].w;
        if(lampPower[i]<=0. || distance2>=radius*radius || distance2<.0001) continue;
        vec3 direction=delta*inversesqrt(distance2);
        float facing=max(dot(n,direction),0.);
        if(facing<=0.) continue;
        float edge=1.-distance2/(radius*radius);
        float flux=lampPower[i]*edge*edge/(.85+distance2);
        if(radius>8.) flux*=mix(1.,.28,smoothstep(.22,.85,-direction.y));
        float reflection=pow(max(dot(n,normalize(direction+eye)),0.),32.)*sheen;
        sum+=(diffuse+reflection)*vec3(1.,.386,.105)*facing*flux*lampVisibility(i,world-lampShadowOrigins[i],radius,receiverNormal);
    }
    return sum;
}
