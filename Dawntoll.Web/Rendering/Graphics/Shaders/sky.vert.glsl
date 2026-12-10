#version 300 es
out vec2 screen;
void main() {
    screen=vec2((gl_VertexID<<1)&2,gl_VertexID&2)*2.-1.;
    gl_Position=vec4(screen,1.,1.);
}
