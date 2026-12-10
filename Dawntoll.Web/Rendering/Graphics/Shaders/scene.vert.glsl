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
uniform bool inHand;
uniform mat4 handToWorld;
uniform vec3 flameMotion[24];
uniform vec3 nearWindow;
uniform vec3 farKeyDirection;
out vec3 world;
out vec3 material;
out vec3 modelPoint;
out vec3 localShape;
flat out int surface;
flat out float coating;
out vec3 terrainNormal;
out vec3 shadowCoord;
out vec3 nearCoord;
out float distanceToEye;
void main() {
    if(coveredDetail(int(finish.x))) { gl_Position=vec4(2.,2.,2.,1.); return; }
    localShape=vertex;
    vec3 f=vec3(rotation.x*rotation.z,rotation.w,rotation.y*rotation.z);
    vec3 r=vec3(rotation.y,0,-rotation.x);
    vec3 u=cross(f,r);
    world=position();
    if(int(finish.x)==SURFACE_Flame) {
        float height=vertex.y+1.;
        world+=flameMotion[int(finish.y)]*vec3(height*height,height,height*height);
    }
    if(inHand) world=(handToWorld*vec4(world,1)).xyz;
    vec3 p=world-camera;
    float depth=dot(p,f);
    gl_Position=vec4(dot(p,r)*1.6/lens.x,dot(p,u)*1.6,depth*1.00045-.15,depth);
    material=pigment*mix(.92,1.,light);
    terrainNormal=surfaceNormal;
    ballast=trackWeight;
    sprigUV=cardUV;
    organicNormal=dot(roundNormal,roundNormal)>.1 ? normalize(rotateModel(roundNormal/max(scale,vec3(.001)))) : vec3(0);
    if(inHand) organicNormal=mat3(handToWorld)*organicNormal/.59;
    surface=int(finish.x);
    coating=fract(finish.x);
    modelPoint=vertex*scale;
    if(surface==SURFACE_Timber || surface==SURFACE_Cladding) {
        if(scale.y>max(scale.x,scale.z)) modelPoint=modelPoint.yxz;
        else if(scale.z>scale.x) modelPoint=modelPoint.zyx;
    }
    if(dot(roundNormal,roundNormal)<.1)
        modelPoint+=fract(dot(scale,vec3(3.13,7.71,2.41)))*7.;
    shadowCoord=lightClip(world,vec3(0,0,160),farKeyDirection)*.5+.5;
    nearCoord=lightClip(world,nearWindow,keyDirection)*.5+.5;
    distanceToEye=depth;
}
