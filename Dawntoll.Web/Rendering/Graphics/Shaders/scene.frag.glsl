#version 300 es
precision highp float;
precision highp sampler2D;
in vec3 world;
in vec3 material;
in vec3 modelPoint;
flat in int surface;
flat in float coating;
in vec3 terrainNormal;
in vec3 organicNormal;
in vec3 shadowCoord;
in vec2 nearCoord;
in float distanceToEye;
uniform highp sampler2DShadow shadowMap;
uniform highp sampler2DShadow nearMap;
uniform vec3 nearWindow;
uniform vec3 camera;
uniform vec3 keyDirection;
#include "Shared/environment.glsl"
uniform vec4 lens;
out vec4 pixel;
#include "Cache/grain.glsl"
#include "surface-ids"
#include "Procedural/detail.glsl"
#include "Shared/materials.glsl"
#include "Shared/canopy.glsl"
#include "Shared/scans.glsl"
#include "Procedural/ground.glsl"
#include "Procedural/pebbles.glsl"
#include "Procedural/structures.glsl"
#include "Lamps/lighting.glsl"
#include "Water/river.glsl"
float filteredShadow(highp sampler2DShadow depths,vec2 uv,vec2 slope) {
    vec2 offset=.54/vec2(textureSize(depths,0));
    vec2 diagonal=vec2(offset.x,-offset.y);
    float depth=shadowCoord.z-.00012;
    return .25*(texture(depths,vec3(uv+offset,depth+dot(slope,offset)))+
                texture(depths,vec3(uv-offset,depth-dot(slope,offset)))+
                texture(depths,vec3(uv+diagonal,depth+dot(slope,diagonal)))+
                texture(depths,vec3(uv-diagonal,depth-dot(slope,diagonal))));
}
float visibility(vec3 face) {
    if(any(lessThan(shadowCoord,vec3(0))) || any(greaterThan(shadowCoord,vec3(1)))) return 1.;
    vec3 right=normalize(vec3(keyDirection.z,0,-keyDirection.x));
    vec3 up=cross(keyDirection,right);
    float incidence=dot(face,keyDirection);
    vec2 slope=vec2(dot(face,right),dot(face,up))/200.;
    slope/=abs(incidence)>.025 ? incidence : (incidence<0. ? -.025 : .025);
    vec2 border=min(nearCoord,1.-nearCoord);
    float edge=min(border.x,border.y);
    if(edge>=.06) return filteredShadow(nearMap,nearCoord,slope*nearWindow.z);
    float farLight=filteredShadow(shadowMap,shadowCoord.xy,slope*160.);
    if(edge<=0.) return farLight;
    return mix(farLight,filteredShadow(nearMap,nearCoord,slope*nearWindow.z),smoothstep(0.,.06,edge));
}
void main() {
    if(surface==SURFACE_LanternGlass || surface==SURFACE_Flame) {
        float core=surface==SURFACE_Flame ? 1.-smoothstep(-.30,.82,localShape.y) :
            1.-smoothstep(.18,1.,abs(localShape.y)*.78+min(abs(localShape.x),abs(localShape.z))*.29);
        pixel=vec4(mix(vec3(1.,.59,.18),vec3(1.,.96,.72),core),1.);
        return;
    }
    if(surface==SURFACE_Water) { pixel=vec4(riverColor(),1.); return; }
    if(surface==SURFACE_Needles) trimBough();
    vec3 face=cross(dFdx(world),dFdy(world));
    if(dot(face,camera-world)<0.) face=-face;
    bool mesh=dot(terrainNormal,terrainNormal)>.01;
    bool ground=mesh && (surface==SURFACE_Plain || surface==SURFACE_Grass || surface==SURFACE_Pebble);
    vec3 n=normalize(mesh ? terrainNormal : dot(organicNormal,organicNormal)>.01 ? organicNormal : face);
    int finishKind=ground ? SURFACE_Plain : surface;
    if(livingSkin(surface) || surface==SURFACE_FaceDetail || surface==SURFACE_WalkerDetail) finishKind=SURFACE_Skin;
    if(jacket(surface) || surface==SURFACE_Leather) finishKind=SURFACE_Cloth;
    if(metalSurface(surface)) finishKind=SURFACE_Metal;
    bool imageSurface=useMaterials && !ground && objectLayer(surface)>=0;
    vec3 albedo=imageSurface ? material : weathered(material,modelPoint,finishKind,distanceToEye);
    if(ground && (!useMaterials || groundLayer<0)) {
        if(surface==SURFACE_Plain) valleyGround(albedo,n);
        if(surface==SURFACE_Pebble) pebbleSurface(albedo,n);
    }
    float roughness=-1.;
    if(!ground && !imageSurface) builtSurface(albedo,roughness);
    scanned(ground,albedo,n,roughness);
    if(coating>0. && coating<.5) {
        vec2 uv=vec2(modelPoint.x+modelPoint.z*.71,modelPoint.y-modelPoint.z*.24);
        float coverage=coating*(32./15.);
        float grime=soilGrain(uv*16.)*.62+soilGrain(uv*57.)*.24;
        float stain=smoothstep(.42,.56,coverage*.93+grime);
        albedo=mix(albedo,vec3(.23,.115,.073)*(1.+grime),stain*.84+coverage*.08);
        roughness=mix(max(.24,roughness),.91,stain);
    }
    float facing=max(dot(n,keyDirection),0.);
    vec3 receiverNormal=normalize(face);
    float visible=visibility(receiverNormal);
    float sun=facing*visible;
    float skyFill=.5+.5*n.y;
    vec3 shade=mix(vec3(.34,.14,.12),vec3(.34,.16,.075),skyPhase.y);
    vec3 skyFillColor=mix(vec3(.60,.33,.40),vec3(.95,.60,.27),skyPhase.y);
    vec3 nightFill=vec3(.022,.032,.058)+moonSpectrum*.055*skyPhase.w;
    vec3 ambient=mix(nightFill*(.5+.5*skyFill),mix(shade,skyFillColor,skyFill),skyPhase.x);
    vec3 direct=directLight();
    vec3 diffuse=pow(max(albedo,vec3(.001)),vec3(1.8));
    diffuse=mix(diffuse,vec3(dot(diffuse,vec3(.2126,.7152,.0722))),.42*(1.-skyPhase.x));
    float openSky=mix(1.,visible,max(skyPhase.z,skyPhase.w));
    float fill=mix(mix(.48,.36,skyPhase.y),mix(.66,.88,skyPhase.y),openSky);
    vec3 linear=diffuse*(ambient*fill+sun*direct);
    vec3 view=normalize(camera-world);
    if(surface==SURFACE_Needles) {
        float transmission=.16*smoothstep(.15,.95,-dot(view,keyDirection))*visible;
        linear+=diffuse*direct*transmission;
    }
    vec3 halfway=normalize(view+keyDirection);
    float silver=1.-smoothstep(.035,.18,max(material.r,max(material.g,material.b))-min(material.r,min(material.g,material.b)));
    float highlight=pow(max(dot(n,halfway),0.),mix(24.,85.,silver));
    float sheen=finishKind==SURFACE_Cloth ? .008 : finishKind==SURFACE_Skin ? .022 : metalSurface(surface) ? mix(.12,.52,silver) : .035;
    if(roughness>=0.) {
        highlight=pow(max(dot(n,halfway),0.),mix(110.,5.,roughness*roughness));
        sheen*=mix(1.65,.3,roughness);
    }
    linear+=sun*highlight*sheen*direct;
    linear+=lamplight(n,receiverNormal,diffuse,view,sheen);
    if(metalSurface(surface) && roughness>=0.) {
        vec3 reflection=reflect(-view,n);
        vec3 sky=skySource.z>.5 ? environmentColor(reflection,2.+roughness*7.) :
             clearDawnSky(reflection,max(dot(reflection,solarDirection),0.),lens.z);
        vec3 reflected=dawnAir(sky,reflection,lens.z);
        float fresnel=.08+.46*pow(1.-max(dot(view,n),0.),5.);
        linear=mix(linear,pow(reflected,vec3(2.2)),fresnel*(1.-roughness*.7));
    }
    float rim=pow(1.-max(dot(view,n),0.),4.)*skyFill;
    linear+=rim*vec3(.022,.020,.030)*mix(.18,1.,skyPhase.x);
    vec3 color=pow(linear,vec3(.52));
    if(coating>.5) color=mix(color,vec3(.91,.21,.13),(coating-.5)*.81);
    vec3 ray=normalize(world-camera);
    float glow=pow(max(dot(ray,solarDirection),0.),4.);
    vec3 haze=mix(mix(vec3(.76,.40,.37),vec3(1.,.57,.35),glow),
                  mix(vec3(.83,.56,.24),vec3(1.,.81,.36),glow),skyPhase.y);
    float fog=1.-exp(-max(0.,distanceToEye-8.)*mix(.007,.011,glow));
    if(skySource.z>.5 && skyPhase.x>0. && fog>0.) {
        haze=environmentColor(normalize(vec3(ray.x,.055,ray.z)),5.);
    }
    pixel=vec4(mix(color,dawnAir(haze,ray,lens.z),fog),1.);
}
