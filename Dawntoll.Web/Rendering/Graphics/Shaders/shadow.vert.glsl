#version 300 es
#include "surface-ids"
#include "Shared/geometry.glsl"
uniform vec3 shadowWindow;
#include "Lamps/projection.glsl"
uniform int lampPass;
uniform vec4 shadowLamp;
uniform bool inHand;
uniform mat4 handToWorld;
layout(location=11) in vec2 cardUV;
out vec2 sprigUV;
flat out int surface;
void main() {
    if(coveredDetail(int(finish.x))) { gl_Position=vec4(2.,2.,2.,1.); return; }
    surface=int(finish.x);
    sprigUV=cardUV;
    if(surface==SURFACE_Flame) { gl_Position=vec4(2.,2.,2.,1.); return; }
    vec3 world=position();
    if(inHand) world=(handToWorld*vec4(world,1)).xyz;
    if(lampPass>0) {
        if(surface==SURFACE_LanternGlass) { gl_Position=vec4(2.,2.,2.,1.); return; }
        vec3 p=lampFace(world-shadowLamp.xyz,lampPass-1);
        gl_Position=vec4(p.xy,dot(lampDepth(shadowLamp.w),vec2(p.z,1)),p.z);
        return;
    }
    gl_Position=vec4(lightClip(world,shadowWindow,keyDirection),1.);
}
