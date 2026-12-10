uniform sampler2D panorama;
uniform vec3 skySource;
vec3 sunSpectrum(float progress) {
    return mix(vec3(1.,.055,.021),vec3(1.,.105,.040),progress);
}
vec3 clearDawnSky(vec3 ray,float alignment,float progress) {
    vec3 zenith=mix(vec3(.48,.39,.55),vec3(.76,.55,.65),progress);
    vec3 horizon=mix(vec3(.90,.37,.31),vec3(1.,.60,.36),alignment*alignment);
    return mix(horizon,zenith,smoothstep(.02,.74,ray.y));
}
vec3 dawnAir(vec3 base, vec3 ray, float progress) {
    float alignment=max(dot(ray,sunlight),0.);
    float belt=1.-smoothstep(.02,.85,ray.y);
    float luminance=dot(base,vec3(.2126,.7152,.0722));
    vec3 tint=mix(vec3(.86,.61,.77),vec3(1.,.40,.31),belt);
    tint=mix(tint,vec3(1.,.65,.43),alignment*alignment*.46);
    return mix(base*vec3(1.07,.91,.94),tint*(.29+.79*luminance),.36+.30*belt+.07*progress);
}
vec3 solarGlow(vec3 skyColor,vec3 ray,float progress) {
    float q=max(0.,1.-dot(ray,sunlight));
    vec3 beam=pow(sunSpectrum(progress),vec3(.52));
    vec3 color=mix(skyColor,beam,.65*exp(-q*32.));
    color=mix(color,mix(beam,vec3(1.),.24),.77*exp(-q*1120.));
    float edge=max(fwidth(q),.000011);
    return mix(color,mix(beam,vec3(1.),.52),1.-smoothstep(.00024-edge,.00024+edge,q));
}
vec3 environmentColor(vec3 ray,float lod) {
    float yaw=atan(ray.x,ray.z)-atan(sunlight.x,sunlight.z);
    float elevation=asin(clamp(ray.y,-1.,1.))+(skySource.y-asin(sunlight.y))*cos(yaw)*length(ray.xz);
    vec2 uv=vec2(skySource.x+yaw*.15915494,.5-clamp(elevation,0.,1.5707963)*.31830989);
    return textureLod(panorama,uv,lod).rgb;
}
