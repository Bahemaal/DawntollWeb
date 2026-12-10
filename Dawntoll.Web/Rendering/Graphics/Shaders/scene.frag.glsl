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
uniform sampler2D shadowMap;
uniform sampler2D nearMap;
uniform vec3 nearWindow;
uniform vec3 camera;
uniform vec3 sunlight;
#include "Shared/environment.glsl"
uniform vec4 lens;
out vec4 pixel;
float grain(vec2 cell) {
    vec3 p=fract(vec3(cell.xyx)*vec3(.1031,.1030,.0973));
    p+=dot(p,p.yzx+33.33);
    return fract((p.x+p.y)*p.z);
}
float soilGrain(vec2 p) {
    vec2 cell=floor(p), t=fract(p);
    t=t*t*(3.-2.*t);
    return mix(mix(grain(cell),grain(cell+vec2(1,0)),t.x),
               mix(grain(cell+vec2(0,1)),grain(cell+1.),t.x),t.y)-.5;
}
#include "surface-ids"
#include "Procedural/detail.glsl"
#include "Shared/materials.glsl"
#include "Shared/canopy.glsl"
#include "Shared/scans.glsl"
#include "Procedural/ground.glsl"
#include "Procedural/pebbles.glsl"
#include "Procedural/structures.glsl"
#include "Water/river.glsl"
float filteredShadow(sampler2D depths,vec2 uv,vec2 slope) {
    ivec2 size=textureSize(depths,0);
    vec2 center=uv*vec2(size);
    ivec2 nearest=ivec2(floor(center));
    float sum=0., total=0.;
    for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++) {
        ivec2 cell=clamp(nearest+ivec2(x,y),ivec2(0),size-1);
        vec2 delta=vec2(cell)+.5-center;
        vec2 weight=max(vec2(0.),1.5-abs(delta));
        float depth=shadowCoord.z+dot(slope,delta/vec2(size))-.00012;
        sum+=weight.x*weight.y*step(depth,texelFetch(depths,cell,0).r);
        total+=weight.x*weight.y;
    }
    return sum/total;
}
float visibility(vec3 face) {
    if(any(lessThan(shadowCoord,vec3(0))) || any(greaterThan(shadowCoord,vec3(1)))) return 1.;
    vec3 right=normalize(vec3(sunlight.z,0,-sunlight.x));
    vec3 up=cross(sunlight,right);
    float incidence=dot(face,sunlight);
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
    vec3 albedo=weathered(material,modelPoint,finishKind,distanceToEye);
    if(ground && (!useMaterials || groundLayer<0)) {
        if(surface==SURFACE_Plain) valleyGround(albedo,n);
        if(surface==SURFACE_Pebble) pebbleSurface(albedo,n);
    }
    float roughness=-1.;
    if(!ground && (!useMaterials || objectLayer(surface)<0)) builtSurface(albedo,roughness);
    scanned(ground,albedo,n,roughness);
    if(coating>0. && coating<.5) {
        vec2 uv=vec2(modelPoint.x+modelPoint.z*.71,modelPoint.y-modelPoint.z*.24);
        float coverage=coating*(32./15.);
        float grime=soilGrain(uv*16.)*.62+soilGrain(uv*57.)*.24;
        float stain=smoothstep(.42,.56,coverage*.93+grime);
        albedo=mix(albedo,vec3(.23,.115,.073)*(1.+grime),stain*.84+coverage*.08);
        roughness=mix(max(.24,roughness),.91,stain);
    }
    float facing=max(dot(n,sunlight),0.);
    float visible=visibility(normalize(face));
    float sun=facing*visible;
    float skyFill=.5+.5*n.y;
    vec3 ambient=mix(vec3(.24,.25,.27),vec3(.55,.64,.78),skyFill);
    vec3 direct=mix(vec3(1.56,.77,.32),vec3(1.52,1.02,.61),lens.z);
    vec3 linear=pow(max(albedo,vec3(.001)),vec3(1.8))*(ambient*.68+sun*direct);
    vec3 view=normalize(camera-world);
    if(surface==SURFACE_Needles) {
        float transmission=.10+.32*smoothstep(.15,.95,-dot(view,sunlight))*visible;
        linear+=pow(albedo,vec3(1.8))*vec3(.92,1.,.71)*transmission;
    }
    vec3 halfway=normalize(view+sunlight);
    float silver=1.-smoothstep(.035,.18,max(material.r,max(material.g,material.b))-min(material.r,min(material.g,material.b)));
    float highlight=pow(max(dot(n,halfway),0.),mix(24.,85.,silver));
    float sheen=finishKind==SURFACE_Cloth ? .008 : finishKind==SURFACE_Skin ? .022 : metalSurface(surface) ? mix(.12,.52,silver) : .035;
    if(roughness>=0.) {
        highlight=pow(max(dot(n,halfway),0.),mix(110.,5.,roughness*roughness));
        sheen*=mix(1.65,.3,roughness);
    }
    linear+=sun*highlight*sheen*direct;
    if(metalSurface(surface) && roughness>=0.) {
        vec3 reflection=reflect(-view,n);
        vec3 sky=skySource.z>.5 ? environmentColor(reflection,2.+roughness*7.) :
             mix(vec3(.76,.68,.62),vec3(.48,.55,.69),smoothstep(.02,.8,reflection.y));
        vec3 reflected=dawnAir(sky,reflection,lens.z);
        float fresnel=.08+.46*pow(1.-max(dot(view,n),0.),5.);
        linear=mix(linear,pow(reflected,vec3(2.2)),fresnel*(1.-roughness*.7));
    }
    float rim=pow(1.-max(dot(view,n),0.),4.)*skyFill;
    linear+=rim*vec3(.022,.020,.030);
    vec3 color=pow(linear,vec3(.52));
    if(coating>.5) color=mix(color,vec3(.91,.21,.13),(coating-.5)*.81);
    vec3 ray=normalize(world-camera);
    float glow=pow(max(dot(ray,sunlight),0.),4.);
    vec3 haze=mix(vec3(.55,.53,.67),vec3(1.,.67,.43),glow);
    float fog=1.-exp(-max(0.,distanceToEye-8.)*.0047);
    if(skySource.z>.5) {
        haze=environmentColor(normalize(vec3(ray.x,.055,ray.z)),5.);
    }
    pixel=vec4(mix(color,dawnAir(haze,ray,lens.z),fog),1.);
}
