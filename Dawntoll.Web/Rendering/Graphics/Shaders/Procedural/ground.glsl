float filteredGrain(vec2 p) {
    float width=max(length(dFdx(p)),length(dFdy(p)));
    return soilGrain(p)*(1.-smoothstep(.24,1.1,width));
}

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
    float cover=smoothstep(-.38,.42,patches*.40+.31*broken+.74*tufts+.65*blades+.57*litter);
    vec3 earth=vec3(.49,.414,.30)*(1.+.16*broken+.34*blades+.36*litter);
    vec3 meadow=mix(vec3(.35,.422,.25),vec3(.53,.515,.342),.45+.58*broken);
    vec3 turf=mix(earth,meadow,cover)*(1.+.21*tufts+.28*blades+.44*litter+.39*grit);
    turf*=mix(vec3(1.),color*2.35,.27);
    float stone=surface==SURFACE_Pebble ? 1. : smoothstep(.16,.72,hill*1.65+world.y*.037+.25*broken);
    vec2 rockUV=vec2(dot(p,vec2(.81,.59)),world.y+dot(p,vec2(.13,-.08)));
    float fracture=filteredGrain(rockUV*2.4)+.52*filteredGrain(world.zy*5.7);
    float bedding=filteredGrain(vec2(rockUV.x,rockUV.y*2.2+broken*.93));
    float strata=fracture*.39+bedding*.23+tufts*.20+blades*.19+litter*.26;
    vec3 rock=mix(vec3(.42,.37,.325),vec3(.60,.55,.49),clamp(.48+strata,0.,1.));
    float snow=smoothstep(.57,.84,min(color.r,color.g))*
        smoothstep(.28,.92,normal.y+broken*.47+fracture*.23);
    vec3 scree=mix(rock,vec3(.82,.83,.80)*(1.+.19*strata),snow);
    vec3 gravel=mix(vec3(.34,.30,.255),vec3(.55,.50,.42),.50+.78*litter+.38*grit);
    color=mix(mix(turf,scree,stone),gravel,smoothstep(.04,.96,ballast));
    float relief=mix(tufts*.007+blades*.003+litter*.002+grit*.0008,strata*.021,stone);
    vec3 dx=dFdx(world), dy=dFdy(world);
    vec3 tangent=cross(dy,normal), bitangent=cross(normal,dx);
    float area=dot(dx,tangent);
    vec3 gradient=tangent*dFdx(relief)+bitangent*dFdy(relief);
    normal=normalize(normal-sign(area)*gradient/max(abs(area),.000001));
}
