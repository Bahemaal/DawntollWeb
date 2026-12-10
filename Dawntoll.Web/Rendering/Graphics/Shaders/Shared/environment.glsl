uniform sampler2D panorama;
uniform vec3 skySource;
uniform vec3 solarDirection;
uniform vec3 lunarDirection;
uniform vec4 skyPhase;

const vec3 moonSpectrum=vec3(.84,.91,1.);

vec3 sunSpectrum() {
    return mix(vec3(1.,.080,.032),vec3(1.,.56,.137),skyPhase.y);
}
vec3 directLight() {
    return sunSpectrum()*mix(5.8,2.64,skyPhase.y)*skyPhase.z + moonSpectrum*1.65*skyPhase.w;
}
vec3 nightAir(vec3 ray) {
    float belt=exp(-8.*abs(ray.y-.025));
    float east=max(dot(ray.xz,normalize(solarDirection.xz)),0.);
    float firstLight=smoothstep(-.24,-.018,solarDirection.y);
    return mix(vec3(.020,.030,.073),vec3(.060,.085,.14),belt)
        +moonSpectrum*(.012+.036*belt)*skyPhase.w
        +vec3(.70,.205,.135)*belt*pow(east,9.)*(.22+.78*firstLight);
}
vec3 clearDawnSky(vec3 ray,float alignment,float progress) {
    vec3 zenith=mix(mix(vec3(.48,.39,.55),vec3(.76,.55,.65),progress),vec3(.98,.91,.62),skyPhase.y);
    vec3 horizon=mix(mix(vec3(.90,.37,.31),vec3(1.,.60,.36),alignment*alignment),
                     mix(vec3(.92,.64,.27),vec3(1.,.86,.42),alignment*alignment),skyPhase.y);
    return mix(horizon,zenith,smoothstep(.02,.74,ray.y));
}
vec3 dawnAir(vec3 base, vec3 ray, float progress) {
    float alignment=max(dot(ray,solarDirection),0.);
    float belt=1.-smoothstep(.02,.85,ray.y);
    float luminance=dot(base,vec3(.2126,.7152,.0722));
    vec3 zenith=mix(vec3(.86,.61,.77),vec3(1.,.89,.52),skyPhase.y);
    vec3 horizon=mix(vec3(1.,.40,.31),vec3(1.,.625,.175),skyPhase.y);
    vec3 tint=mix(zenith,horizon,belt);
    tint=mix(tint,mix(vec3(1.,.65,.43),vec3(1.,.91,.54),skyPhase.y),alignment*alignment*.46);
    vec3 color=mix(base*mix(vec3(1.07,.91,.94),vec3(1.06,.97,.77),skyPhase.y),
                   tint*(.29+.79*luminance),.36+.30*belt+.07*progress);
    if(skyPhase.x>=1.) return color;
    return mix(nightAir(ray),color,skyPhase.x);
}
vec3 solarGlow(vec3 skyColor,vec3 ray) {
    if(solarDirection.y < -.025) return skyColor;
    float q=max(0.,1.-dot(ray,solarDirection));
    vec3 beam=pow(sunSpectrum(),vec3(.52));
    vec3 color=mix(skyColor,beam,.65*exp(-q*32.));
    color=mix(color,mix(beam,vec3(1.),.24),.77*exp(-q*1120.));
    float edge=max(fwidth(q),.000011);
    color=mix(color,mix(beam,vec3(1.),.52),1.-smoothstep(.00024-edge,.00024+edge,q));
    return mix(skyColor,color,smoothstep(-.025,.018,solarDirection.y)*smoothstep(-.005,.014,ray.y));
}
vec3 environmentColor(vec3 ray,float lod) {
    float yaw=atan(ray.x,ray.z)-atan(solarDirection.x,solarDirection.z);
    float elevation=asin(clamp(ray.y,-1.,1.))+(skySource.y-asin(solarDirection.y))*cos(yaw)*length(ray.xz);
    vec2 uv=vec2(skySource.x+yaw*.15915494,.5-clamp(elevation,0.,1.5707963)*.31830989);
    return textureLod(panorama,uv,lod).rgb;
}
