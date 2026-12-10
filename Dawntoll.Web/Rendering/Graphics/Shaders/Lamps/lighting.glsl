#include "Lamps/projection.glsl"
uniform highp sampler2DShadow lampDepths;
const int lampCapacity=24;
uniform int lampCount;
uniform vec4 lamps[lampCapacity];
uniform float lampPower[lampCapacity];
uniform vec3 lampShadowOrigins[lampCapacity];

float lampVisibility(int index,vec3 delta,float radius,float cosine) {
    vec3 a=abs(delta);
    int face=a.x>=max(a.y,a.z) ? (delta.x>=0. ? 0 : 1) :
             a.y>=a.z ? (delta.y>=0. ? 2 : 3) : (delta.z>=0. ? 4 : 5);
    vec3 p=lampFace(delta,face);
    vec2 cell=vec2((index%4)*3+face%3,(index/4)*2+face/3);
    float width=float(textureSize(lampDepths,0).x)/12.;
    vec2 uv=.5+.5*p.xy/p.z;
    float bias=max(.009,p.z/width*(1.4-.9*cosine));
    float depth=dot(lampDepth(radius),vec2(1,1./max(.035,p.z-bias)))*.5+.5;
    float sum=0.;
    for(int tap=0;tap<4;tap++) {
        vec2 shift=vec2(tap%2,tap/2)*2.-1.;
        vec2 sampleUV=clamp(uv+shift*.78/width,vec2(.5/width),vec2(1.-.5/width));
        sum+=texture(lampDepths,vec3((cell+sampleUV)/12.,depth));
    }
    return sum*.25;
}
vec3 lamplight(vec3 n,vec3 diffuse,vec3 eye,float sheen) {
    vec3 sum=vec3(0);
    for(int i=0;i<lampCount;i++) {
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
        sum+=(diffuse+reflection)*vec3(1.,.386,.105)*facing*flux*lampVisibility(i,world-lampShadowOrigins[i],radius,facing);
    }
    return sum;
}
