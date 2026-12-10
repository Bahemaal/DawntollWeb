uniform sampler2D panorama;
uniform vec3 skySource;
vec3 dawnAir(vec3 base, vec3 ray, float progress) {
    float alignment=max(dot(ray,sunlight),0.);
    float belt=1.-smoothstep(.02,.85,ray.y);
    float luminance=dot(base,vec3(.2126,.7152,.0722));
    vec3 gold=mix(vec3(1.,.89,.52),vec3(1.,.625,.175),belt);
    gold=mix(gold,vec3(1.,.91,.54),alignment*alignment*.42);
    return mix(base*vec3(1.06,.97,.77),gold*(.27+.79*luminance),.52+.22*belt+.09*progress);
}
vec3 solarGlow(vec3 skyColor,vec3 ray) {
    float q=max(0.,1.-dot(ray,sunlight));
    vec3 color=mix(skyColor,vec3(1.,.79,.31),.65*exp(-q*32.));
    color=mix(color,vec3(1.,.73,.32),.77*exp(-q*1120.));
    float edge=max(fwidth(q),.000011);
    return mix(color,vec3(1.,.925,.66),1.-smoothstep(.00024-edge,.00024+edge,q));
}
vec3 environmentColor(vec3 ray,float lod) {
    float yaw=atan(ray.x,ray.z)-atan(sunlight.x,sunlight.z);
    float elevation=asin(clamp(ray.y,-1.,1.))+(skySource.y-asin(sunlight.y))*cos(yaw)*length(ray.xz);
    vec2 uv=vec2(skySource.x+yaw*.15915494,.5-clamp(elevation,0.,1.5707963)*.31830989);
    return textureLod(panorama,uv,lod).rgb;
}
