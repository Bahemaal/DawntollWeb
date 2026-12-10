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

