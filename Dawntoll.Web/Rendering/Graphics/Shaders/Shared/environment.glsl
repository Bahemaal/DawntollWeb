uniform sampler2D panorama;
uniform vec3 skySource;
vec3 dawnAir(vec3 base, vec3 ray, float progress) {
    float alignment=max(dot(ray,sunlight),0.);
    float belt=exp(-3.4*abs(ray.y-.08));
    float low=belt*(.33+.54*pow(alignment,5.))*(1.-.22*progress);
    float luminance=dot(base,vec3(.2126,.7152,.0722));
    vec3 amber=vec3(1.,.51,.205)*(.48+.62*luminance);
    return mix(base*vec3(1.02,.96,.96),amber,low);
}
vec3 solarGlow(vec3 skyColor,vec3 ray) {
    float q=max(0.,1.-dot(ray,sunlight));
    vec3 color=mix(skyColor,vec3(1.,.53,.18),.58*exp(-q*58.));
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
