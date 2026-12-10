uniform sampler2D proceduralTile;

vec3 stoneColor(vec3 p,float distance) {
    vec2 face=vec2(dot(p,vec3(.81,.17,.56)),dot(p,vec3(-.33,.91,.20)));
    float beds=filteredGrain(face*.73)+.42*filteredGrain(p.yz*2.7);
    float minerals=filteredGrain(face*9.4)+.44*filteredGrain(p.xy*31.);
    float close=1.-smoothstep(8.,74.,distance);
    vec3 rock=mix(vec3(.48,.422,.36),vec3(.60,.54,.468),.5+.47*beds);
    return rock*(1.+minerals*(.09+.18*close));
}

void valleyGround(inout vec3 color,vec3 normal) {
    vec2 p=world.xz;
    float moisture=filteredGrain(p*.35);
    float slope=1.-clamp(normal.y,0.,1.);
    float stone=smoothstep(.16,.76,slope*1.8+world.y*.035+.07*moisture);
    vec3 terrain=texture(proceduralTile,p*.25).rgb*mix(vec3(1.),color*2.2,.09);
    if(stone>0.) terrain=mix(terrain,stoneColor(world,distanceToEye),stone);
    float snow=smoothstep(.57,.84,min(color.r,color.g))*smoothstep(.28,.92,normal.y+moisture*.35);
    terrain=mix(terrain,vec3(.82,.83,.80)*(1.+moisture*.055),snow);
    float shoulder=smoothstep(.04,.96,ballast);
    if(shoulder>0.) {
        vec3 gravel=vec3(.47,.415,.337)*(1.+.22*filteredGrain(p*12.)+.37*filteredGrain(p*47.));
        terrain=mix(terrain,gravel,shoulder);
    }
    color=terrain;
}
