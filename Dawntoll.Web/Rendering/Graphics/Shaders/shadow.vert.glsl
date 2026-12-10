#version 300 es
#include "surface-ids"
#include "Shared/geometry.glsl"
uniform vec3 shadowWindow;
void main() {
    gl_Position=vec4(lightClip(position(),shadowWindow),1.);
}
