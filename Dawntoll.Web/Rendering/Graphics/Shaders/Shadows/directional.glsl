float filteredShadow(highp sampler2DShadow depths,vec3 coord,vec3 normal,vec3 direction,float radius) {
    vec2 size=vec2(textureSize(depths,0));
    vec3 right=normalize(vec3(direction.z,0,-direction.x));
    vec3 up=cross(direction,right);
    float incidence=dot(normal,direction);
    float denominator=(incidence<0. ? -1. : 1.)*max(abs(incidence),.0001);
    vec2 slope=vec2(dot(normal,right),dot(normal,up))*radius/(200.*denominator*size);
    vec2 pixel=coord.xy*size;
    vec2 center=floor(pixel)+.5;
    vec2 fraction=pixel-center;
    vec2 low=.5*(.5-fraction)*(.5-fraction);
    vec2 high=.5*(.5+fraction)*(.5+fraction);
    vec2 middle=1.-low-high;
    vec3 wx=vec3(low.x,middle.x,high.x), wy=vec3(low.y,middle.y,high.y);
    float visibility=0.;
    for(int y=0;y<3;y++) for(int x=0;x<3;x++) {
        vec2 tap=clamp(center+vec2(x-1,y-1),vec2(.5),size-.5);
        float depth=coord.z+dot(tap-pixel,slope)-.000015;
        visibility+=wx[x]*wy[y]*texture(depths,vec3(tap/size,depth));
    }
    return visibility;
}

float shadowCoverage(vec3 coord,float width) {
    vec3 border=min(coord,1.-coord);
    return smoothstep(0.,width,min(border.x,min(border.y,border.z)));
}

float visibility(vec3 normal) {
    float nearWeight=shadowCoverage(nearCoord,.06);
    if(nearWeight>=1.) return filteredShadow(nearMap,nearCoord,normal,keyDirection,nearWindow.z);
    float farWeight=shadowCoverage(shadowCoord,.008);
    float light=1.;
    if(farWeight>0.) light=mix(1.,filteredShadow(shadowMap,shadowCoord,normal,farKeyDirection,160.),farWeight);
    if(nearWeight>0.) light=mix(light,filteredShadow(nearMap,nearCoord,normal,keyDirection,nearWindow.z),nearWeight);
    return light;
}
