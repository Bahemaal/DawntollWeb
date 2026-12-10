#version 300 es
precision highp float;
#include "surface-ids"
#include "Shared/canopy.glsl"
flat in int surface;
void main() {
    if(surface==SURFACE_Needles) trimBough();
}
