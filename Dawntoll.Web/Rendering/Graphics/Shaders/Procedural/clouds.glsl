float cloudHash(vec2 p) {
    vec3 q=fract(p.xyx*vec3(.1031,.11369,.13787));
    q+=dot(q,q.yzx+19.19);
    return fract((q.x+q.y)*q.z);
}

float cloudNoise(vec2 p) {
    vec2 i=floor(p), f=fract(p);
    f=f*f*(3.-2.*f);
    return mix(mix(cloudHash(i),cloudHash(i+vec2(1,0)),f.x),
               mix(cloudHash(i+vec2(0,1)),cloudHash(i+1.),f.x),f.y);
}

float cloudMass(vec2 p) {
    const mat2 turn=mat2(1.76,-1.03,1.03,1.76);
    float value=0., weight=.51;
    for(int i=0;i<5;i++) {
        value+=weight*cloudNoise(p);
        p=turn*p+vec2(7.7,2.4);
        weight*=.5;
    }
    return value;
}

vec3 dawnClouds(vec3 clearSky,vec3 ray,float time,float seed,float facing) {
    if(ray.y<-.012) return clearSky;
    vec2 plane=ray.xz/(max(ray.y,0.)+.24);
    vec2 drift=vec2(time*.013+seed*.83,time*.004+seed*.17);
    vec2 p=plane*1.57+drift;
    p+=vec2(cloudNoise(p*.64),cloudNoise(p*.53+14.))*.95;
    float mass=cloudMass(p);
    float crest=cloudMass(p+sunlight.xz*.19);
    float mist=cloudMass(plane*vec2(1.4,4.7)+drift*.51);
    float horizon=smoothstep(-.012,.12,ray.y);
    float wisps=smoothstep(.43,.69,mist)*horizon;
    vec3 sky=mix(clearSky,vec3(.90,.77,.71),wisps*.46);
    float cover=smoothstep(.36,.60,mass)*horizon;
    float rim=clamp(.44+(mass-crest)*4.7+(1.-smoothstep(.42,.65,mass))*.42,0.,1.);
    vec3 shadow=mix(vec3(.49,.50,.59),vec3(.73,.60,.59),facing*facing);
    vec3 lit=mix(vec3(.94,.92,.89),vec3(1.,.85,.68),facing);
    return mix(sky,mix(shadow,lit,rim),cover*.94);
}
