void valleyGround(inout vec3 color,inout vec3 normal) {
    vec2 p=world.xz;
    float hill=1.-clamp(normal.y,0.,1.);
    float broken=filteredGrain(p*.47);
    float patches=filteredGrain(p*.92+broken*.87);
    vec2 weave=mat2(.84,-.54,.54,.84)*p;
    float tufts=filteredGrain(weave*3.6+broken);
    float blades=filteredGrain(weave*vec2(6.7,9.3)+tufts*.7);
    float litter=filteredGrain(weave*vec2(13.,31.)+patches);
    float grit=filteredGrain(p*64.);
    vec2 stalkUV=mat2(.91,.42,-.42,.91)*weave;
    float straw=filteredGrain(stalkUV*vec2(8.,44.)+tufts);
    float heads=smoothstep(.12,.38,straw+.42*blades);
    float cover=smoothstep(-.30,.36,patches*.36+.23*broken+.74*tufts+.72*blades+.67*litter);
    vec3 earth=vec3(.49,.414,.30)*(1.+.16*broken+.34*blades+.36*litter);
    vec3 meadow=mix(vec3(.35,.422,.25),vec3(.53,.515,.342),.45+.58*broken);
    vec3 turf=mix(earth,meadow,cover)*(1.+.15*tufts+.21*blades+.36*litter+.32*grit);
    turf=mix(turf,vec3(.65,.56,.37),heads*(.15+.19*cover));
    vec3 seeds=rockFragments(weave*39.+vec2(blades,litter)*.63);
    float chaff=max(0.,seeds.x)*(.41+.35*cover);
    turf=mix(turf,vec3(.67,.58,.41),chaff);
    turf*=1.+seeds.x*.29-seeds.y*.09;
    turf*=mix(vec3(1.),color*2.35,.27);
    float stone=surface==SURFACE_Pebble ? 1. : smoothstep(.16,.72,hill*1.65+world.y*.037+.25*broken);
    vec2 rockUV=vec2(dot(p,vec2(.81,.59)),world.y+dot(p,vec2(.13,-.08)));
    float fracture=filteredGrain(rockUV*2.4)+.52*filteredGrain(world.zy*5.7);
    vec2 faultUV=vec2(rockUV.x+world.z*.29,rockUV.y*.74-rockUV.x*.38);
    float joints=filteredGrain(faultUV*.61+broken*.88);
    float seam=(1.-smoothstep(.015,.095,abs(joints+.08)))*(1.-smoothstep(.12,.7,fwidth(joints)));
    float bedding=filteredGrain(vec2(rockUV.x,rockUV.y*2.2+broken*.93));
    float strata=fracture*.39+bedding*.23+tufts*.20+blades*.19+litter*.26;
    vec3 rock=mix(vec3(.39,.35,.32),vec3(.66,.59,.51),clamp(.49+strata*1.65,0.,1.));
    rock*=1.-seam*.11+.18*filteredGrain(faultUV*11.3);
    if(stone>.001) {
        vec3 fragments=rockFragments(faultUV*1.45+vec2(broken,joints)*.8);
        rock*=1.+fragments.x*.14-fragments.y*.11+fragments.z*.08;
    }
    float snow=smoothstep(.57,.84,min(color.r,color.g))*
        smoothstep(.28,.92,normal.y+broken*.47+fracture*.23);
    vec3 scree=mix(rock,vec3(.82,.83,.80)*(1.+.19*strata),snow);
    vec3 gravel=mix(vec3(.34,.30,.255),vec3(.55,.50,.42),.50+.78*litter+.38*grit);
    color=mix(mix(turf,scree,stone),gravel,smoothstep(.04,.96,ballast));
    float relief=mix(tufts*.002+blades*.001+litter*.0006+grit*.00025,strata*.020-seam*.006,stone);
    vec3 dx=dFdx(world), dy=dFdy(world);
    vec3 tangent=cross(dy,normal), bitangent=cross(normal,dx);
    float area=dot(dx,tangent);
    vec3 gradient=tangent*dFdx(relief)+bitangent*dFdy(relief);
    normal=normalize(normal-sign(area)*gradient/max(abs(area),.000001));
}
