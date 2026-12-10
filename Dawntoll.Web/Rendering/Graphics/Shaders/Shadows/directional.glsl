float filteredShadow(highp sampler2DShadow depths,vec3 coord,vec3 normal,vec3 direction,float radius) {
    vec2 size=vec2(textureSize(depths,0));
    vec3 right=normalize(vec3(direction.z,0,-direction.x));
    vec3 up=cross(direction,right);
    float incidence=dot(normal,direction);
    float denominator=(incidence<0. ? -1. : 1.)*max(abs(incidence),.0001);
    vec2 slope=vec2(dot(normal,right),dot(normal,up))*radius/(200.*denominator*size);
    vec2 pixel=coord.xy*size;
    vec2 corner=floor(pixel-.5)+.5;
    vec2 weight=pixel-corner;
    vec2 low=clamp(corner,vec2(.5),size-.5);
    vec2 high=clamp(corner+1.,vec2(.5),size-.5);
    vec2 lowerDepth=(low-pixel)*slope, upperDepth=(high-pixel)*slope;
    float z=coord.z-.000015;
    vec2 uv0=low/size, uv1=high/size;
    float a=texture(depths,vec3(uv0,z+lowerDepth.x+lowerDepth.y));
    float b=texture(depths,vec3(uv1.x,uv0.y,z+upperDepth.x+lowerDepth.y));
    float c=texture(depths,vec3(uv0.x,uv1.y,z+lowerDepth.x+upperDepth.y));
    float d=texture(depths,vec3(uv1,z+upperDepth.x+upperDepth.y));
    return mix(mix(a,b,weight.x),mix(c,d,weight.x),weight.y);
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
