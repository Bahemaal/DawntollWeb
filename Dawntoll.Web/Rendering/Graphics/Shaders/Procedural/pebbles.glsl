void pebbleSurface(inout vec3 color,inout vec3 normal) {
    vec2 p=world.xz;
    float broken=filteredGrain(p*.47);
    vec2 weave=mat2(.84,-.54,.54,.84)*p;
    float tufts=filteredGrain(weave*3.6+broken);
    float blades=filteredGrain(weave*vec2(6.7,9.3)+tufts*.7);
    float litter=filteredGrain(weave*vec2(13.,31.)+filteredGrain(p*.92+broken*.87));
    vec2 rockUV=vec2(dot(p,vec2(.81,.59)),world.y+dot(p,vec2(.13,-.08)));
    vec2 faultUV=vec2(rockUV.x+world.z*.29,rockUV.y*.74-rockUV.x*.38);
    float joints=filteredGrain(faultUV*.61+broken*.88);
    float seam=(1.-smoothstep(.015,.095,abs(joints+.08)))*(1.-smoothstep(.12,.7,fwidth(joints)));
    float fracture=filteredGrain(rockUV*2.4)+.52*filteredGrain(world.zy*5.7);
    float bedding=filteredGrain(vec2(rockUV.x,rockUV.y*2.2+broken*.93));
    float strata=fracture*.39+bedding*.23+tufts*.20+blades*.19+litter*.26;
    vec3 rock=mix(vec3(.39,.35,.32),vec3(.66,.59,.51),clamp(.49+strata*1.65,0.,1.));
    rock*=1.-seam*.11+.18*filteredGrain(faultUV*11.3);
    vec3 fragments=rockFragments(faultUV*1.45+vec2(broken,joints)*.8);
    rock*=1.+fragments.x*.14-fragments.y*.11+fragments.z*.08;
    float snow=smoothstep(.57,.84,min(color.r,color.g))*smoothstep(.28,.92,normal.y+broken*.47+fracture*.23);
    color=mix(rock,vec3(.82,.83,.80)*(1.+.19*strata),snow);
    float relief=strata*.020-seam*.006;
    vec3 dx=dFdx(world),dy=dFdy(world);
    vec3 tangent=cross(dy,normal),bitangent=cross(normal,dx);
    float area=dot(dx,tangent);
    normal=normalize(normal-sign(area)*(tangent*dFdx(relief)+bitangent*dFdy(relief))/max(abs(area),.000001));
}
