using System.Numerics;

namespace Dawntoll.Web.Rendering.Graphics;

public static class ValleyLight
{
    public static Vector3 Direction(float dawn) => Vector3.Normalize(new(.07f + .16f*dawn, .085f + .37f*dawn, -1));

    private static readonly string Geometry = $$"""
        layout(location=0) in vec3 vertex;
        layout(location=2) in vec3 origin;
        layout(location=3) in vec3 travel;
        layout(location=4) in vec3 scale;
        layout(location=6) in vec4 shape;
        layout(location=8) in vec2 finish;
        uniform vec4 lens;
        uniform vec3 sunlight;
        vec3 rotateModel(vec3 p) {
            if(int(finish.x)=={{(int)Surface.Roofing}}) return vec3(p.x,p.y+p.x*shape.w,p.z);
            float c=cos(shape.w), s=sin(shape.w);
            p.xy=vec2(p.x*c-p.y*s,p.x*s+p.y*c);
            c=cos(shape.z); s=sin(shape.z);
            p.yz=vec2(p.y*c-p.z*s,p.y*s+p.z*c);
            float yaw=shape.x+finish.y*lens.y;
            c=cos(yaw); s=sin(yaw);
            p.xz=vec2(p.x*c+p.z*s,-p.x*s+p.z*c);
            return p;
        }
        vec3 position() {
            vec3 p=vertex*scale;
            p.xz*=mix(1.,shape.y,vertex.y*.5+.5);
            return origin+travel*lens.y+rotateModel(p)+vec3(0,0,lens.w);
        }
        vec3 lightClip(vec3 p,vec3 window) {
            vec3 right=normalize(vec3(sunlight.z,0,-sunlight.x));
            vec3 up=cross(sunlight,right);
            return vec3((vec2(dot(p,right),dot(p,up))-window.xy)/window.z,-dot(p,sunlight)/200.);
        }
        """;

    public static readonly string ShadowVertex = "#version 300 es\n" + Geometry + "\nuniform vec3 shadowWindow;\nvoid main(){gl_Position=vec4(lightClip(position(),shadowWindow),1.);}";
    public const string ShadowFragment = "#version 300 es\nprecision highp float;\nvoid main(){}";

    public static readonly string Vertex = "#version 300 es\n" + Geometry + "\n" + """
        layout(location=1) in float light;
        layout(location=5) in vec3 pigment;
        layout(location=7) in vec3 surfaceNormal;
        layout(location=9) in vec3 roundNormal;
        out vec3 organicNormal;
        uniform vec3 camera;
        uniform vec4 rotation;
        uniform vec2 hand;
        uniform vec3 nearWindow;
        out vec3 world;
        out vec3 material;
        out vec3 modelPoint;
        flat out int surface;
        out vec3 terrainNormal;
        out vec3 shadowCoord;
        out vec2 nearCoord;
        out float distanceToEye;
        void main() {
            vec3 f=vec3(rotation.x*rotation.z,rotation.w,rotation.y*rotation.z);
            vec3 r=vec3(rotation.y,0,-rotation.x);
            vec3 u=cross(f,r);
            world=position();
            if(hand.x>.5) {
                vec3 model=world*.59;
                float a=hand.y*.85;
                model.xy=mat2(cos(a),sin(a),-sin(a),cos(a))*model.xy;
                model+=vec3((.235-.06*hand.y)*lens.x,-.32+.045*hand.y,.79);
                world=camera+r*model.x+u*model.y+f*model.z;
            }
            vec3 p=world-camera;
            float depth=dot(p,f);
            gl_Position=vec4(dot(p,r)*1.6/lens.x,dot(p,u)*1.6,depth*1.00045-.15,depth);
            material=pigment*mix(.92,1.,light);
            terrainNormal=surfaceNormal;
            organicNormal=dot(roundNormal,roundNormal)>.1 ? normalize(rotateModel(roundNormal/max(scale,vec3(.001)))) : vec3(0);
            surface=int(finish.x);
            modelPoint=vertex*scale;
            if(surface==1 || surface==2) {
                if(scale.y>max(scale.x,scale.z)) modelPoint=modelPoint.yxz;
                else if(scale.z>scale.x) modelPoint=modelPoint.zyx;
            }
            modelPoint+=fract(dot(scale,vec3(3.13,7.71,2.41)))*7.;
            shadowCoord=lightClip(world,vec3(0,0,160))*.5+.5;
            nearCoord=((shadowCoord.xy-.5)*320.-nearWindow.xy)/(2.*nearWindow.z)+.5;
            distanceToEye=depth;
        }
        """;

    public static readonly string Fragment = """
        #version 300 es
        precision highp float;
        precision highp sampler2D;
        in vec3 world;
        in vec3 material;
        in vec3 modelPoint;
        flat in int surface;
        in vec3 terrainNormal;
        in vec3 organicNormal;
        in vec3 shadowCoord;
        in vec2 nearCoord;
        in float distanceToEye;
        uniform sampler2D shadowMap;
        uniform sampler2D nearMap;
        uniform vec3 nearWindow;
        uniform vec3 camera;
        uniform vec3 sunlight;
        uniform vec4 lens;
        out vec4 pixel;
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
        """ + "\n" + ValleyMaterials.Shader + "\n" + """
        float filteredShadow(sampler2D depths,vec2 uv,vec2 slope) {
            ivec2 size=textureSize(depths,0);
            vec2 center=uv*vec2(size);
            ivec2 nearest=ivec2(floor(center));
            float sum=0., total=0.;
            for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++) {
                ivec2 cell=clamp(nearest+ivec2(x,y),ivec2(0),size-1);
                vec2 delta=vec2(cell)+.5-center;
                vec2 weight=max(vec2(0.),1.5-abs(delta));
                float depth=shadowCoord.z+dot(slope,delta/vec2(size))-.00012;
                sum+=weight.x*weight.y*step(depth,texelFetch(depths,cell,0).r);
                total+=weight.x*weight.y;
            }
            return sum/total;
        }
        float visibility(vec3 face) {
            if(any(lessThan(shadowCoord,vec3(0))) || any(greaterThan(shadowCoord,vec3(1)))) return 1.;
            vec3 right=normalize(vec3(sunlight.z,0,-sunlight.x));
            vec3 up=cross(sunlight,right);
            float incidence=dot(face,sunlight);
            vec2 slope=vec2(dot(face,right),dot(face,up))/200.;
            slope/=abs(incidence)>.025 ? incidence : (incidence<0. ? -.025 : .025);
            vec2 border=min(nearCoord,1.-nearCoord);
            float edge=min(border.x,border.y);
            if(edge>=.06) return filteredShadow(nearMap,nearCoord,slope*nearWindow.z);
            float farLight=filteredShadow(shadowMap,shadowCoord.xy,slope*160.);
            if(edge<=0.) return farLight;
            return mix(farLight,filteredShadow(nearMap,nearCoord,slope*nearWindow.z),smoothstep(0.,.06,edge));
        }
        void main() {
            vec3 face=cross(dFdx(world),dFdy(world));
            if(dot(face,camera-world)<0.) face=-face;
            bool ground=dot(terrainNormal,terrainNormal)>.01;
            vec3 n=normalize(ground ? terrainNormal : dot(organicNormal,organicNormal)>.01 ? organicNormal : face);
            vec3 albedo=weathered(material,modelPoint,surface,distanceToEye);
            vec2 footprint=fwidth(world.xz);
            if(ground && distanceToEye<32.) {
                vec2 soilUV=world.xz*mat2(2.1,1.3,-1.3,2.1);
                float detail=soilGrain(soilUV)*.16;
                float fine=1.-smoothstep(.015,.09,max(footprint.x,footprint.y));
                detail+=soilGrain(world.xz*13.)*.12*fine;
                albedo*=1.+detail*(1.-smoothstep(12.,32.,distanceToEye));
            }
            float facing=max(dot(n,sunlight),0.);
            float visible=visibility(normalize(face));
            float sun=facing*visible;
            float skyFill=.5+.5*n.y;
            vec3 ambient=mix(vec3(.39,.32,.38),vec3(.64,.65,.82),skyFill);
            vec3 direct=mix(vec3(1.0,.48,.21),vec3(1.,.72,.42),lens.z)*1.46;
            vec3 linear=pow(max(albedo,vec3(.001)),vec3(1.8))*(ambient*.68+sun*direct);
            vec3 view=normalize(camera-world);
            vec3 halfway=normalize(view+sunlight);
            float silver=1.-smoothstep(.035,.18,max(material.r,max(material.g,material.b))-min(material.r,min(material.g,material.b)));
            float highlight=pow(max(dot(n,halfway),0.),mix(24.,85.,silver));
            float sheen=surface==5 ? .008 : surface==6 ? .022 : surface==7 ? mix(.12,.52,silver) : .035;
            linear+=sun*highlight*sheen*direct;
            float rim=pow(1.-max(dot(view,n),0.),4.)*skyFill;
            linear+=rim*vec3(.022,.020,.030);
            vec3 color=pow(linear,vec3(.52));
            vec3 ray=normalize(world-camera);
            float glow=pow(max(dot(ray,sunlight),0.),4.);
            vec3 haze=mix(vec3(.55,.53,.67),vec3(1.,.67,.43),glow);
            float fog=(1.-exp(-max(0.,distanceToEye-5.)*.0105))*mix(.78,.97,glow);
            pixel=vec4(mix(color,haze,fog),1.);
        }
        """;
}
