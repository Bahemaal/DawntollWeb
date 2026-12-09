namespace Dawntoll.Web.Rendering.Graphics;

internal enum Surface { Plain, Timber, Cladding, Bark, Needles, Cloth, Skin, Metal, Masonry, Rust, Roofing }

internal static class ValleyMaterials
{
    public static readonly string Shader = $$"""
        vec3 weathered(vec3 base, vec3 p, int kind, float distanceToEye) {
            vec2 uv=vec2(p.x+p.z*.37,p.y+p.z*.83);
            float footprint=max(length(dFdx(uv)),length(dFdy(uv)));
            float fine=1.-smoothstep(.012,.065,footprint);
            float fade=1.-smoothstep(20.,70.,distanceToEye);
            if(kind==0 || fade<=0.) return base;
            float patchiness=soilGrain(uv*3.1);
            float fleck=soilGrain(uv*27.)*fine;
            float detail=0.;
            if(kind=={{(int)Surface.Timber}} || kind=={{(int)Surface.Cladding}}) {
                float across=p.y+p.z*.87;
                vec2 board=vec2(p.x,across);
                vec2 knotCell=board/vec2(.83,.27);
                vec2 cell=floor(knotCell);
                vec2 offset=fract(knotCell)-.3-.4*vec2(grain(cell),grain(cell+2.7));
                vec2 ring=offset*vec2(4.5,3.8);
                float radius=dot(ring,ring);
                float knot=step(.73,grain(cell+9.1))*exp(-radius*3.);
                float warp=soilGrain(board*vec2(1.7,4.2));
                vec2 fiber=vec2(p.x*2.3,across*58.+warp*3.4+offset.y*knot*24.);
                detail=soilGrain(fiber)*.28*fine+soilGrain(fiber*.29)*.18+warp*.09;
                detail-=knot*(.22+.24*cos(radius*24.)*fine);
                base*=1.+vec3(.055,.016,-.025)*warp*fade;
                if(kind=={{(int)Surface.Cladding}}) {
                    float seam=abs(fract(across*5.+.5)-.5);
                    detail-=.24*(1.-smoothstep(.012,.055+footprint*4.,seam))*(1.-smoothstep(.025,.11,footprint));
                }
            } else if(kind=={{(int)Surface.Bark}}) {
                float furrow=soilGrain(vec2(uv.x*38.,p.y*2.9)+patchiness);
                detail=furrow*.66+fleck*.22+patchiness*.22;
            } else if(kind=={{(int)Surface.Needles}}) {
                detail=soilGrain(uv*vec2(4.,8.))*.51+soilGrain(uv*vec2(23.,13.))*.29*fine+patchiness*.26;
            } else if(kind=={{(int)Surface.Cloth}}) {
                detail=patchiness*.31+soilGrain(uv*vec2(10.,19.))*.34+fleck*.22;
            } else if(kind=={{(int)Surface.Skin}}) {
                float mottle=soilGrain(uv*11.);
                base*=mix(vec3(1.),vec3(.86,.76,.72),smoothstep(.04,.37,mottle)*fade);
                detail=mottle*.29+fleck*.12;
            } else if(kind=={{(int)Surface.Rust}}) {
                float oxide=smoothstep(-.23,.27,patchiness+fleck*.55);
                base=mix(base,vec3(.39,.20,.105),oxide*.85*fade);
                detail=patchiness*.27+fleck*.38;
            } else if(kind=={{(int)Surface.Masonry}}) {
                vec2 course=vec2((p.x+p.z)*2.7,p.y*6.);
                course.x+=.5*mod(floor(course.y),2.);
                vec2 joint=abs(fract(course)-.5);
                float mortar=smoothstep(.43,.49,max(joint.x,joint.y))*(1.-smoothstep(.02,.12,footprint));
                detail=patchiness*.27+fleck*.26+soilGrain(floor(course))*.17;
                base=mix(base,vec3(.48,.44,.38),mortar*.65*fade);
            } else {
                detail=patchiness*.17+fleck*.10;
            }
            return base*(1.+detail*fade);
        }
        """;
}
