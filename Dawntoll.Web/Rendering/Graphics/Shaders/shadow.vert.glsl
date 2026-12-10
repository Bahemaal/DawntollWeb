#version 300 es
#include "surface-ids"
#include "Shared/geometry.glsl"
uniform vec3 shadowWindow;
layout(location=11) in vec2 cardUV;
out vec2 sprigUV;
flat out int surface;
void main() {
    if(coveredDetail(int(finish.x))) { gl_Position=vec4(2.,2.,2.,1.); return; }
    surface=int(finish.x);
    sprigUV=cardUV;
    gl_Position=vec4(lightClip(position(),shadowWindow),1.);
}
