uniform sampler2D panorama;
uniform vec3 skySource;
vec3 environmentColor(vec3 ray,float lod) {
    float yaw=atan(ray.x,ray.z)-atan(sunlight.x,sunlight.z);
    float elevation=asin(clamp(ray.y,-1.,1.))+(skySource.y-asin(sunlight.y))*cos(yaw)*length(ray.xz);
    vec2 uv=vec2(skySource.x+yaw*.15915494,.5-clamp(elevation,0.,1.5707963)*.31830989);
    return textureLod(panorama,uv,lod).rgb;
}
