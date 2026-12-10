float litterCoverage(vec2 p,float width,float halfLength,float density) {
    vec2 dx=dFdx(p),dy=dFdy(p);
    float footprint=max(length(dx),length(dy));
    float mean=density*width*halfLength*2.7;
    if(footprint>=1.) return mean;
    vec2 cell=floor(p);
    float seed=grain(cell+2.7);
    float angle=6.28318*grain(cell+18.4);
    vec2 axis=vec2(cos(angle),sin(angle)),side=vec2(-axis.y,axis.x);
    vec2 offset=fract(p)-.5-(vec2(seed,grain(cell+39.1))-.5)*.24;
    float along=dot(offset,axis)/halfLength;
    float taper=max(0.,1.-along*along);
    float bend=(seed-.5)*.10*taper;
    float radius=width*taper;
    float pixel=max(abs(dot(dx,side)),abs(dot(dy,side)));
    float shape=lineCoverage(abs(dot(offset,side)-bend),radius,pixel);
    return mix(step(seed,density)*shape,mean,smoothstep(.22,1.,footprint));
}

vec3 meadowColor(vec2 p,float moisture) {
    vec2 weave=mat2(.84,-.54,.54,.84)*p;
    float tips=filteredGrain(weave*vec2(48.,104.));
    float moss=smoothstep(-.30,.24,filteredGrain(p*6.4)+tips*.75+moisture*.16);
    vec3 turf=mix(vec3(.575,.500,.344),vec3(.489,.544,.297),moss);
    float soil=smoothstep(.23,.48,filteredGrain(weave*13.)+tips*.43);
    turf=mix(turf,vec3(.53,.442,.316),soil*.57);
    float leaves=litterCoverage(weave*28.,.15,.34,.64);
    float needles=litterCoverage(mat2(.63,.78,-.78,.63)*p*13.7+7.3,.026,.37,.73);
    turf=mix(turf,vec3(.685,.526,.355),leaves*.82);
    turf=mix(turf,vec3(.73,.65,.455),needles*.82);
    return turf*(1.+.14*filteredGrain(weave*8.6)+.45*filteredGrain(p*51.)+.42*filteredGrain(weave*119.));
}
