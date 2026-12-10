#version 300 es
#include "surface-ids"
#include "Shared/geometry.glsl"
layout(location=1) in float light;
layout(location=5) in vec3 pigment;
layout(location=7) in vec3 surfaceNormal;
layout(location=9) in vec3 roundNormal;
layout(location=10) in float trackWeight;
layout(location=11) in vec2 cardUV;
out vec2 sprigUV;
out float ballast;
out vec3 organicNormal;
uniform vec3 camera;
uniform vec4 rotation;
uniform vec2 hand;
uniform vec3 nearWindow;
out vec3 world;
out vec3 material;
out vec3 modelPoint;
out vec3 localShape;
flat out int surface;
flat out float coating;
out vec3 terrainNormal;
out vec3 shadowCoord;
out vec2 nearCoord;
out float distanceToEye;
void main() {
    if(coveredDetail(int(finish.x))) { gl_Position=vec4(2.,2.,2.,1.); return; }
    localShape=vertex;
    vec3 f=vec3(rotation.x*rotation.z,rotation.w,rotation.y*rotation.z);
    vec3 r=vec3(rotation.y,0,-rotation.x);
    vec3 u=cross(f,r);
    world=position();
    if(hand.x>.5) {
        vec3 model=world*.59;
        float a=hand.y*.85;
        model.xy=mat2(cos(a),sin(a),-sin(a),cos(a))*model.xy;
        model+=vec3((.235-.06*hand.y)*lens.x,-.32+.045*hand.y,.79);
        world=camera+r*model.x+u*model.y+f*model.z;
    }
    vec3 p=world-camera;
    float depth=dot(p,f);
    gl_Position=vec4(dot(p,r)*1.6/lens.x,dot(p,u)*1.6,depth*1.00045-.15,depth);
    material=pigment*mix(.92,1.,light);
    terrainNormal=surfaceNormal;
    ballast=trackWeight;
    sprigUV=cardUV;
    organicNormal=dot(roundNormal,roundNormal)>.1 ? normalize(rotateModel(roundNormal/max(scale,vec3(.001)))) : vec3(0);
    surface=int(finish.x);
    coating=fract(finish.x);
    modelPoint=vertex*scale;
    if(surface==SURFACE_Timber || surface==SURFACE_Cladding) {
        if(scale.y>max(scale.x,scale.z)) modelPoint=modelPoint.yxz;
        else if(scale.z>scale.x) modelPoint=modelPoint.zyx;
    }
    if(dot(roundNormal,roundNormal)<.1)
        modelPoint+=fract(dot(scale,vec3(3.13,7.71,2.41)))*7.;
    shadowCoord=lightClip(world,vec3(0,0,160))*.5+.5;
    nearCoord=((shadowCoord.xy-.5)*320.-nearWindow.xy)/(2.*nearWindow.z)+.5;
    distanceToEye=depth;
}
