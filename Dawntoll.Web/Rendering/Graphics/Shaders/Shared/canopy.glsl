uniform highp sampler2DArray colorMaps;
uniform int foliageLayer;
uniform bool useMaterials;
in vec2 sprigUV;
void trimBough() {
    if(useMaterials && foliageLayer>=0) {
        if(texture(colorMaps,vec3(sprigUV,float(foliageLayer))).a<.32) discard;
        return;
    }
    float side=2.*sprigUV.x-1.;
    float x=abs(side), t=1.-sprigUV.y;
    float row=t*9.5+side*.24-x*(2.3+.78*t);
    float pair=floor(row);
    float lengthFactor=fract(pair*.61803+step(0.,side)*.37);
    float width=(.19+.81*sin(3.14159*pow(t,.74)))*(.70+.29*lengthFactor);
    float twig=abs(fract(row)-.5)*2.;
    float needles=abs(fract(row*4.8+x*13.)-.5)*2.;
    float blur=smoothstep(.08,.72,fwidth(row));
    float spray=.33+.35*(1.-x)+.32*mix(needles,.5,blur);
    if(x>width || (x>.028 && twig>spray)) discard;
}
