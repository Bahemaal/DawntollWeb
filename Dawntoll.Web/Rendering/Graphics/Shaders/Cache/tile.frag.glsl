#version 300 es
precision highp float;
in vec2 screen;
out vec4 pixel;
#include "Cache/grain.glsl"
#include "Procedural/detail.glsl"
#include "Procedural/litter.glsl"
#include "Cache/cloud-noise.glsl"

vec4 sampleField(vec2 uv) {
    vec2 p=uv*4.;
    return vec4(meadowColor(p,soilGrain(p*.35)),cloudMass(uv*32.));
}

void main() {
    vec2 uv=screen*.5+.5;
    vec2 edge=smoothstep(.88,1.,uv);
    pixel=sampleField(uv);
    if(uv.x>.88) pixel=mix(pixel,sampleField(uv-vec2(1.,0.)),edge.x);
    if(uv.y>.88) {
        vec4 row=sampleField(uv-vec2(0.,1.));
        if(uv.x>.88) row=mix(row,sampleField(uv-1.),edge.x);
        pixel=mix(pixel,row,edge.y);
    }
}
