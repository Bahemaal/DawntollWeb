uniform float streamTime;
uniform int waterLayer;

vec3 riverColor() {
    vec2 p=vec2(sprigUV.x*3.5,sprigUV.y);
    float t=streamTime;
    float swell=sin(dot(p,vec2(1.63,2.1))-t*1.35);
    float crosswave=sin(dot(p,vec2(-3.3,1.71))-t*1.77+swell*.68);
    float fine=1.-smoothstep(.04,.23,fwidth(p.y)+fwidth(p.x));
    float ripple=cos(dot(p,vec2(9.2,5.1))-t*3.1+crosswave)*fine;
    vec2 slope=vec2(.055*swell-.073*crosswave,.065*swell+.041*ripple);
    vec3 bed=mix(vec3(.12,.28,.26),vec3(.31,.38,.29),smoothstep(.34,.86,abs(sprigUV.x)));
    if(useMaterials && waterLayer>=0) {
        vec3 a=vec3(p*.32+vec2(.012,-.093)*t,float(waterLayer));
        vec3 b=vec3(p*.58+vec2(-.024,-.057)*t,float(waterLayer));
        slope+=(texture(detailMaps,a).rg+texture(detailMaps,b).rg-1.)*.39;
        bed=mix(bed,texture(colorMaps,a).rgb,.42);
    }
    vec3 n=normalize(vec3(slope.x,1.,slope.y));
    vec3 eye=normalize(camera-world);
    vec3 ray=reflect(-eye,n);
    vec3 sky=skySource.z>.5 ? environmentColor(ray,2.) :
        clearDawnSky(ray,max(dot(ray,solarDirection),0.),lens.z);
    float fresnel=.14+.77*pow(1.-clamp(dot(n,eye),0.,1.),4.);
    vec3 nightBed=vec3(.17,.23,.36)+moonSpectrum*.26*skyPhase.w;
    vec3 water=mix(bed*mix(nightBed,vec3(1.),skyPhase.x),dawnAir(sky,ray,lens.z),fresnel);
    vec3 glint=pow(sunSpectrum(),vec3(.52))*skyPhase.z+moonSpectrum*skyPhase.w;
    return water+glint*pow(max(dot(ray,keyDirection),0.),150.)*.86+lamplight(n,vec3(0,1,0),bed*.16,eye,.42);
}
