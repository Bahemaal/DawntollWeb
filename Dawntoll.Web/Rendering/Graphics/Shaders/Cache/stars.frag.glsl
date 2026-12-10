#version 300 es
precision highp float;
in vec2 screen;
out vec4 pixel;
#include "Cache/cloud-noise.glsl"

vec3 stars(vec2 uv,float cells,float density,float latitude) {
    vec2 grid=vec2(fract(uv.x),uv.y)*vec2(cells,cells*.5);
    vec2 cell=floor(grid);
    float chance=cloudHash(cell+7.);
    if(chance>density*max(.015,cos(latitude))) return vec3(0.);
    vec2 offset=vec2(cloudHash(cell+17.),cloudHash(cell+53.));
    vec2 delta=(fract(grid)-.23-.54*offset)*vec2(max(.3,cos(latitude)),1.);
    float d=dot(delta,delta);
    float brightness=cloudHash(cell+83.);
    vec3 tint=mix(vec3(.64,.79,1.),vec3(1.,.85,.69),offset.x);
    return tint*(.27+.73*brightness)*(exp(-d*160.)+.12*exp(-d*28.));
}

void main() {
    vec2 uv=screen*.5+.5;
    float lon=(uv.x-.5)*6.2831853, lat=(uv.y-.5)*3.14159265;
    vec3 dir=vec3(sin(lon)*cos(lat),sin(lat),cos(lon)*cos(lat));
    float latitude=dot(dir,normalize(vec3(.42,.87,.24)));
    vec2 dustUV=vec2(dot(dir,normalize(vec3(.87,-.42,0.))),latitude)*vec2(7.5,12.);
    float dust=cloudMass(dustUV), knots=cloudMass(dustUV*3.1+8.);
    float lane=latitude+(dust-.5)*.24;
    float band=exp(-22.*latitude*latitude);
    float rift=1.-.84*exp(-490.*lane*lane);
    vec3 mist=mix(vec3(.11,.15,.25),vec3(.37,.26,.23),knots);
    vec3 color=mist*band*rift*smoothstep(.22,.74,dust*.62+knots*.38);
    color+=stars(uv,320.,.065+.28*band,lat);
    color+=stars(uv+vec2(.17,0.),656.,.04+.22*band,lat)*.64;
    pixel=vec4(color,1.);
}
