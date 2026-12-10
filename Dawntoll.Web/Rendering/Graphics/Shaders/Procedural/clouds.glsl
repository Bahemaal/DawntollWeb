uniform sampler2D proceduralTile;
float cloudMass(vec2 p) { return texture(proceduralTile,p/32.).a; }

vec3 dawnClouds(vec3 clearSky,vec3 ray,float time,float seed,float facing) {
    if(ray.y<-.012) return clearSky;
    vec2 plane=ray.xz/(max(ray.y,0.)+.24);
    vec2 drift=vec2(time*.013+seed*.83,time*.004+seed*.17);
    vec2 p=plane*1.57+drift;
    p+=vec2(cloudMass(p*.64),cloudMass(p*.53+14.))*.95;
    float mass=cloudMass(p);
    float crest=cloudMass(p+mix(lunarDirection.xz,solarDirection.xz,skyPhase.x)*.19);
    float mist=cloudMass(plane*vec2(1.4,4.7)+drift*.51);
    float horizon=smoothstep(-.012,.12,ray.y);
    float wisps=smoothstep(.43,.69,mist)*horizon;
    vec3 wispySky=mix(clearSky,dawnAir(vec3(.90,.77,.71),ray,sky.y),wisps*.46);
    float cover=smoothstep(.36,.60,mass)*horizon;
    float rim=clamp(.44+(mass-crest)*4.7+(1.-smoothstep(.42,.65,mass))*.42,0.,1.);
    vec3 shadow=mix(vec3(.49,.50,.59),vec3(.73,.60,.59),facing*facing);
    vec3 lit=mix(vec3(.94,.92,.89),vec3(1.,.85,.68),facing);
    vec3 cloud=dawnAir(mix(shadow,lit,rim),ray,sky.y);
    if(skyPhase.x<1.) {
        float moonHalo=exp(-55.*max(0.,1.-dot(ray,lunarDirection)));
        vec3 silver=vec3(.05,.074,.12)*rim*(1.+moonHalo*2.)*skyPhase.w;
        cloud=mix(nightAir(ray)*.78+silver,cloud,skyPhase.x);
    }
    return mix(wispySky,cloud,cover*mix(.54,.94,skyPhase.x));
}
