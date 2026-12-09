using System.Numerics;

namespace Dawntoll.Web.Rendering;

public static class ValleyLight
{
    public static Vector3 Direction(float dawn) => Vector3.Normalize(new(.07f + .16f*dawn, .085f + .37f*dawn, -1));

    private const string Geometry = """
        layout(location=0) in vec3 vertex;
        layout(location=2) in vec3 origin;
        layout(location=3) in vec3 travel;
        layout(location=4) in vec3 scale;
        layout(location=6) in vec4 shape;
        uniform vec4 lens;
        uniform vec3 sunlight;
        vec3 position() {
            vec3 p=vertex*scale;
            p.xz*=mix(1.,shape.y,vertex.y*.5+.5);
            float c=cos(shape.w), s=sin(shape.w);
            p.xy=vec2(p.x*c-p.y*s,p.x*s+p.y*c);
            c=cos(shape.z); s=sin(shape.z);
            p.yz=vec2(p.y*c-p.z*s,p.y*s+p.z*c);
            c=cos(shape.x); s=sin(shape.x);
            p.xz=vec2(p.x*c+p.z*s,-p.x*s+p.z*c);
            return origin+travel*lens.y+p+vec3(0,0,lens.w);
        }
        vec3 lightClip(vec3 p) {
            vec3 right=normalize(vec3(sunlight.z,0,-sunlight.x));
            vec3 up=cross(sunlight,right);
            return vec3(dot(p,right)/94.,dot(p,up)/94.,-dot(p,sunlight)/200.);
        }
        """;

    public const string ShadowVertex = "#version 300 es\n" + Geometry + "\nvoid main(){gl_Position=vec4(lightClip(position()),1.);}";
    public const string ShadowFragment = "#version 300 es\nprecision highp float;\nvoid main(){}";

    public const string Vertex = "#version 300 es\n" + Geometry + "\n" + """
        layout(location=1) in float light;
        layout(location=5) in vec3 pigment;
        uniform vec3 camera;
        uniform vec4 rotation;
        uniform vec2 hand;
        out vec3 world;
        out vec3 material;
        out vec3 shadowCoord;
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
            shadowCoord=lightClip(world)*.5+.5;
            distanceToEye=depth;
        }
        """;

    public const string Fragment = """
        #version 300 es
        precision highp float;
        precision highp sampler2DShadow;
        in vec3 world;
        in vec3 material;
        in vec3 shadowCoord;
        in float distanceToEye;
        uniform sampler2DShadow shadowMap;
        uniform vec3 camera;
        uniform vec3 sunlight;
        uniform vec4 lens;
        out vec4 pixel;
        float visibility(float facing) {
            if(any(lessThan(shadowCoord,vec3(0))) || any(greaterThan(shadowCoord,vec3(1)))) return 1.;
            vec2 texel=1./vec2(textureSize(shadowMap,0));
            float bias=.00016+.00052*(1.-facing);
            float sum=0.;
            for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++)
                sum+=texture(shadowMap,vec3(shadowCoord.xy+vec2(x,y)*texel,shadowCoord.z-bias));
            return sum/9.;
        }
        void main() {
            vec3 n=normalize(cross(dFdx(world),dFdy(world)));
            if(dot(n,camera-world)<0.) n=-n;
            float facing=max(dot(n,sunlight),0.);
            float visible=visibility(facing);
            float sun=facing*visible;
            float skyFill=.5+.5*n.y;
            vec3 ambient=mix(vec3(.39,.32,.38),vec3(.64,.65,.82),skyFill);
            vec3 direct=mix(vec3(1.0,.48,.21),vec3(1.,.72,.42),lens.z)*1.46;
            vec3 linear=pow(max(material,vec3(.001)),vec3(1.8))*(ambient*.68+sun*direct);
            vec3 view=normalize(camera-world);
            vec3 halfway=normalize(view+sunlight);
            float silver=1.-smoothstep(.035,.18,max(material.r,max(material.g,material.b))-min(material.r,min(material.g,material.b)));
            float highlight=pow(max(dot(n,halfway),0.),mix(24.,85.,silver));
            linear+=sun*highlight*mix(.09,.52,silver)*direct;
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
