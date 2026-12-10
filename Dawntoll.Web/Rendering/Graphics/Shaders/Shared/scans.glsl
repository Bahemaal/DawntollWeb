uniform highp sampler2DArray detailMaps;
uniform int groundLayer, cliffLayer, woodLayer, barkLayer, metalLayer, rustLayer;
uniform int masonryLayer, fabricLayer, roofLayer;
uniform int ballastLayer, snowLayer, skinLayer;
in float ballast;

int objectLayer(int kind) {
    if(kind==SURFACE_Ballast) return ballastLayer;
    if(kind==SURFACE_Timber || kind==SURFACE_Cladding) return woodLayer;
    if(kind==SURFACE_Bark) return barkLayer;
    if(kind==SURFACE_Metal) return metalLayer;
    if(kind==SURFACE_Rust) return rustLayer;
    if(kind==SURFACE_Masonry) return masonryLayer;
    if(kind==SURFACE_Cloth) return fabricLayer;
    if(kind==SURFACE_Skin) return skinLayer;
    if(kind==SURFACE_Needles) return foliageLayer;
    if(kind==SURFACE_Roofing) return roofLayer>=0 ? roofLayer : metalLayer;
    return -1;
}

vec2 planarUV(vec3 p) {
    vec3 axis=abs(cross(dFdx(p),dFdy(p)));
    if(axis.y>=max(axis.x,axis.z)) return p.xz;
    return axis.x>axis.z ? p.zy : p.xy;
}

vec3 bumped(vec3 n,vec2 uv,vec3 detail) {
    vec3 dx=dFdx(world), dy=dFdy(world);
    vec2 sx=dFdx(uv), sy=dFdy(uv);
    vec3 right=cross(dy,n), up=cross(n,dx);
    vec3 t=right*sx.x+up*sy.x;
    vec3 b=right*sx.y+up*sy.y;
    float scale=inversesqrt(max(1.e-12,max(dot(t,t),dot(b,b))));
    return normalize(n*max(.35,detail.z)+(t*detail.x-b*detail.y)*scale*.78);
}

void scanned(bool ground,inout vec3 albedo,inout vec3 n,inout float roughness) {
    if(!useMaterials || surface==SURFACE_Grass) return;
    int layer=ground ? groundLayer : objectLayer(surface);
    float rock=surface==SURFACE_Pebble ? 1. : smoothstep(.16,.76,(1.-n.y)*1.8+world.y*.035);
    bool track=ground && ballastLayer>=0 && ballast>0.;
    float snow=ground ? smoothstep(.57,.84,min(material.r,material.g)) : 0.;
    if(layer<0 && !track && !(ground && cliffLayer>=0 && rock>0.) && !(snowLayer>=0 && snow>0.)) return;
    vec2 uv=ground ? world.xz*.32 : planarUV(modelPoint)*.65;
    if(surface==SURFACE_Needles) uv=sprigUV;
    if(surface==SURFACE_Ballast) uv=world.xz*.51;
    if(surface==SURFACE_Cloth) uv*=2.6;
    if(surface==SURFACE_Skin) uv*=9.;
    vec3 color=albedo, mapped=n;
    float rough=.72;
    if(layer>=0) {
        color=texture(colorMaps,vec3(uv,float(layer))).rgb;
        vec4 detail=texture(detailMaps,vec3(uv,float(layer)));
        rough=detail.a;
        mapped=bumped(n,uv,detail.rgb*2.-1.);
    }
    if(track) {
        vec3 coord=vec3(uv*1.6,float(ballastLayer));
        vec4 detail=texture(detailMaps,coord);
        float weight=smoothstep(.04,.96,ballast);
        color=mix(color,texture(colorMaps,coord).rgb,weight);
        mapped=mix(mapped,bumped(n,coord.xy,detail.rgb*2.-1.),weight);
        rough=mix(rough,detail.a,weight);
    }
    if(ground && cliffLayer>=0 && rock>0.) {
        vec3 weights=pow(abs(n),vec3(4.));
        weights/=dot(weights,vec3(1.));
        vec3 p=world*.27;
        vec2 projections[3]=vec2[](p.zy,p.xz,p.xy);
        vec3 stone=vec3(0.), relief=vec3(0.);
        float grit=0.;
        for(int i=0;i<3;i++) {
            vec3 coord=vec3(projections[i],float(cliffLayer));
            vec4 detail=texture(detailMaps,coord);
            stone+=weights[i]*texture(colorMaps,coord).rgb;
            relief+=weights[i]*bumped(n,projections[i],detail.rgb*2.-1.);
            grit+=weights[i]*detail.a;
        }
        color=mix(color,stone,rock);
        mapped=mix(mapped,normalize(relief),rock);
        rough=mix(rough,grit,rock);
    }
    if(snow>0.) {
        float exposure=soilGrain(world.xz*.19)+.45*soilGrain(world.xz*.81);
        float cover=smoothstep(.22,.91,snow+n.y*.55-.38+exposure*.68);
        vec3 ice=vec3(.85,.87,.88);
        if(snowLayer>=0) {
            vec3 coord=vec3(uv*1.35,float(snowLayer));
            ice=texture(colorMaps,coord).rgb;
            vec4 detail=texture(detailMaps,coord);
            mapped=mix(mapped,bumped(n,coord.xy,detail.rgb*2.-1.),cover);
            rough=mix(rough,detail.a,cover);
        }
        color=mix(color,ice,cover);
    }
    vec3 tint=mix(vec3(1.),clamp(material*2.2,.35,1.5),ground ? .33 : .48);
    if(surface==SURFACE_Cloth || surface==SURFACE_Metal)
        color=mix(color,vec3(dot(color,vec3(.21,.72,.07))),.82);
    if(surface==SURFACE_Skin) {
        float tone=dot(color,vec3(.21,.72,.07));
        color=material*mix(vec3(tone),color,.28)*1.62;
        tint=vec3(1.);
        mapped=normalize(mix(n,mapped,.42));
    }
    albedo=mix(albedo,color*tint,.94);
    roughness=rough;
    n=normalize(mapped);
}
