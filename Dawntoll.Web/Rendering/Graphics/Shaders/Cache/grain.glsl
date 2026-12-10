float grain(vec2 cell) {
    vec3 p=fract(vec3(cell.xyx)*vec3(.1031,.1030,.0973));
    p+=dot(p,p.yzx+33.33);
    return fract((p.x+p.y)*p.z);
}
float soilGrain(vec2 p) {
    vec2 cell=floor(p), t=fract(p);
    t=t*t*(3.-2.*t);
    return mix(mix(grain(cell),grain(cell+vec2(1,0)),t.x),
               mix(grain(cell+vec2(0,1)),grain(cell+1.),t.x),t.y)-.5;
}
