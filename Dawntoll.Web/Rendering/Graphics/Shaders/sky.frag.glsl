#version 300 es
precision highp float;
in vec2 screen;
uniform vec4 rotation;
uniform vec4 sky;
uniform vec3 sunlight;
#include "Shared/environment.glsl"
out vec4 pixel;
float randomAt(vec2 p) { return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5453); }
float noise(vec2 p) {
    vec2 i=floor(p),f=fract(p);
    f=f*f*(3.-2.*f);
    return mix(mix(randomAt(i),randomAt(i+vec2(1,0)),f.x),
               mix(randomAt(i+vec2(0,1)),randomAt(i+vec2(1)),f.x),f.y);
}
void main() {
    vec3 f=vec3(rotation.x*rotation.z,rotation.w,rotation.y*rotation.z);
    vec3 right=vec3(rotation.y,0,-rotation.x);
    vec3 up=cross(f,right);
    vec3 ray=normalize(f+(right*screen.x*sky.x+up*screen.y)/1.6);
    float dawn=sky.y;
    float glow=max(dot(ray,sunlight),0.);
    if(skySource.z>.5) {
        vec3 photo=environmentColor(ray,0.);
        float dusk=1.-dawn;
        photo*=mix(vec3(1.),vec3(.98,.89,.86),dusk*.56);
        float disk=smoothstep(.999969,.999987,glow);
        pixel=vec4(mix(photo,vec3(1.,.945,.79),disk*.92),1.);
        return;
    }
    float belt=exp(-pow((ray.y-.105)/.19,2.));
    vec3 zenith=mix(vec3(.23,.26,.47),vec3(.30,.48,.71),dawn);
    vec3 horizon=mix(vec3(.85,.45,.43),vec3(.99,.68,.44),dawn);
    vec3 color=mix(horizon,zenith,smoothstep(-.05,.78,ray.y));
    color=mix(color,vec3(.91,.51,.55),.32*belt*(1.-pow(glow,3.)));
    color=mix(color,vec3(1.,.62,.29),.66*pow(glow,8.));
    color+=vec3(.29,.22,.11)*pow(glow,68.);
    color=mix(color,vec3(1.,.94,.72),smoothstep(.9988,.99915,glow));
    if(ray.y>.006) {
        vec2 p=ray.xz/(ray.y+.16)*vec2(1.5,2.8)+vec2(sky.z*.015+sky.w,sky.w*.47);
        float cloud=noise(p)*.59+noise(p*2.7)*.28+noise(p*6.2)*.13;
        float density=smoothstep(.49,.72,cloud)*smoothstep(.006,.13,ray.y);
        float rim=1.-smoothstep(.49,.65,cloud);
        vec3 vapor=mix(vec3(.56,.48,.61),vec3(1.,.72,.51),.27+.54*glow+.19*dawn);
        vapor+=vec3(.28,.18,.10)*rim*pow(glow,3.);
        color=mix(color,vapor,density*.83);
    }
    pixel=vec4(color,1);
}
