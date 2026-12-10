#version 300 es
precision highp float;
in vec2 screen;
uniform vec4 rotation;
uniform vec4 sky;
uniform sampler2D starField;
#include "Shared/environment.glsl"
out vec4 pixel;
#include "Procedural/clouds.glsl"
vec3 nightObjects(vec3 ray) {
    float yaw=atan(ray.x,ray.z)*.15915494+sky.y*.037;
    vec2 uv=vec2(.5+yaw,.5+asin(clamp(ray.y,-1.,1.))*.31830989);
    float q=max(0.,1.-dot(ray,lunarDirection));
    vec3 stars=texture(starField,uv).rgb*smoothstep(-.01,.14,ray.y);
    vec3 halo=vec3(.13,.21,.38)*exp(-q*85.)*skyPhase.w;
    vec3 color=stars*(1.-.78*exp(-q*50.))+halo;
    if(q<.0005 && lunarDirection.y>-.025) {
        vec3 right=normalize(vec3(lunarDirection.z,0,-lunarDirection.x));
        vec2 p=vec2(dot(ray,right),dot(ray,cross(lunarDirection,right)))/.023;
        float r=dot(p,p);
        float mask=1.-smoothstep(.87,1.03,r);
        float relief=cloudMass(p*2.7+17.);
        float phase=clamp(.19+.84*sqrt(max(0.,1.-r))-.34*p.x,.08,1.);
        color=mix(color,vec3(.97,1.,1.08)*phase*(.84+.32*relief),mask*smoothstep(-.02,.04,lunarDirection.y));
    }
    return color;
}
void main() {
    vec3 f=vec3(rotation.x*rotation.z,rotation.w,rotation.y*rotation.z);
    vec3 right=vec3(rotation.y,0,-rotation.x);
    vec3 up=cross(f,right);
    vec3 ray=normalize(f+(right*screen.x*sky.x+up*screen.y)/1.6);
    float dawn=sky.y;
    float glow=max(dot(ray,solarDirection),0.);
    float photo=skySource.z>.5 ? smoothstep(.15,.95,skyPhase.x) : 0.;
    vec3 color;
    if(photo<1.) {
        color=dawnAir(clearDawnSky(ray,glow,dawn),ray,dawn);
        if(skyPhase.x<1.) color+=nightObjects(ray)*(1.-skyPhase.x);
        color=dawnClouds(color,ray,sky.z,sky.w,glow);
    }
    if(photo>0.) {
        vec3 panoramaSky=dawnAir(environmentColor(ray,0.),ray,dawn);
        if(photo>=1.) color=panoramaSky;
        else color=mix(color,panoramaSky,photo);
    }
    pixel=vec4(solarGlow(color,ray),1.);
}
