#version 300 es
precision highp float;
in vec2 screen;
uniform vec4 rotation;
uniform vec4 sky;
uniform vec3 sunlight;
#include "Shared/environment.glsl"
out vec4 pixel;
#include "Procedural/clouds.glsl"
void main() {
    vec3 f=vec3(rotation.x*rotation.z,rotation.w,rotation.y*rotation.z);
    vec3 right=vec3(rotation.y,0,-rotation.x);
    vec3 up=cross(f,right);
    vec3 ray=normalize(f+(right*screen.x*sky.x+up*screen.y)/1.6);
    float dawn=sky.y;
    float glow=max(dot(ray,sunlight),0.);
    if(skySource.z>.5) {
        vec3 photo=environmentColor(ray,0.);
        pixel=vec4(solarGlow(dawnAir(photo,ray,dawn),ray),1.);
        return;
    }
    vec3 zenith=mix(vec3(.79,.70,.51),vec3(.98,.91,.62),dawn);
    vec3 horizon=mix(vec3(.92,.64,.27),vec3(1.,.86,.42),glow*glow);
    vec3 color=mix(horizon,zenith,smoothstep(-.04,.72,ray.y));
    color=dawnClouds(color,ray,sky.z,sky.w,glow);
    pixel=vec4(solarGlow(dawnAir(color,ray,dawn),ray),1.);
}
