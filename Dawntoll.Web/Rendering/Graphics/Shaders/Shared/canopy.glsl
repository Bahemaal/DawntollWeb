uniform highp sampler2DArray colorMaps;
uniform int foliageLayer;
uniform bool useMaterials;
in vec2 sprigUV;
void trimBough() {
    if(useMaterials && foliageLayer>=0) {
        if(texture(colorMaps,vec3(sprigUV,float(foliageLayer))).a<.32) discard;
        return;
    }
    float width=1.-abs(2.*sprigUV.y-.94);
    float x=abs(2.*sprigUV.x-1.);
    float spray=abs(fract(sprigUV.y*12.+x*3.4)-.5);
    if(x>width*(.32+.98*spray) || (x>.06 && spray<.065)) discard;
}
