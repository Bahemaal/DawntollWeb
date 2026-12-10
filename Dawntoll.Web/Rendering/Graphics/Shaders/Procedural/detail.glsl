float filteredGrain(vec2 p) {
    vec2 dx=dFdx(p), dy=dFdy(p);
    vec2 major=dot(dx,dx)>dot(dy,dy) ? dx : dy;
    float span=length(major);
    if(span<.48) return soilGrain(p);
    float across=abs(dx.x*dy.y-dx.y*dy.x)/max(.001,span);
    float weight=1.-smoothstep(.48,1.3,max(across,span/3.));
    if(weight<=0.) return 0.;
    vec2 offset=major*(smoothstep(.48,1.3,span)*.33);
    return (soilGrain(p-offset)+soilGrain(p)+soilGrain(p+offset))*(weight/3.);
}

float lineCoverage(float distanceToLine,float radius,float pixelWidth) {
    float aa=max(.0001,pixelWidth*.55);
    return (1.-smoothstep(max(0.,radius-aa),radius+aa,distanceToLine))*min(1.,radius/aa);
}

vec3 rockFragments(vec2 point) {
    float width=max(length(dFdx(point)),length(dFdy(point)));
    if(width>=1.4) return vec3(0.);
    vec2 cell=floor(point), local=fract(point);
    float first=9., second=9., tint=0.;
    for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++) {
        vec2 shift=vec2(x,y);
        vec2 seed=vec2(grain(cell+shift),grain(cell+shift+17.3));
        vec2 delta=shift+.18+.64*seed-local;
        float distance2=dot(delta,delta);
        if(distance2<first) {
            second=first;
            first=distance2;
            tint=seed.y;
        } else second=min(second,distance2);
    }
    float fade=1.-smoothstep(.35,1.4,width);
    return vec3((tint-.5)*fade,lineCoverage(second-first,.032,width)*fade,(.32-sqrt(first))*fade);
}
