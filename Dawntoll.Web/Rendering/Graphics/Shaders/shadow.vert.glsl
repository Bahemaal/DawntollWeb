#version 300 es
#include "surface-ids"
#include "Shared/geometry.glsl"
uniform vec3 shadowWindow;
#include "Lamps/projection.glsl"
uniform int lampPass;
uniform vec4 shadowLamp;
layout(location=11) in vec2 cardUV;
out vec2 sprigUV;
flat out int surface;
void main() {
    if(coveredDetail(int(finish.x))) { gl_Position=vec4(2.,2.,2.,1.); return; }
    surface=int(finish.x);
    sprigUV=cardUV;
    if(lampPass>0) {
        if(surface==SURFACE_LanternGlass || surface==SURFACE_Flame) { gl_Position=vec4(2.,2.,2.,1.); return; }
        vec3 p=lampFace(position()-shadowLamp.xyz,lampPass-1);
        gl_Position=vec4(p.xy,dot(lampDepth(shadowLamp.w),vec2(p.z,1)),p.z);
        return;
    }
    gl_Position=vec4(lightClip(position(),shadowWindow),1.);
}
