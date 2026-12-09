namespace Dawntoll.Web.Rendering;

public static class ValleySky
{
    public const string Vertex = """
        #version 300 es
        out vec2 screen;
        void main() {
            screen=vec2((gl_VertexID<<1)&2,gl_VertexID&2)*2.-1.;
            gl_Position=vec4(screen,1.,1.);
        }
        """;
    public const string Fragment = """
        #version 300 es
        precision highp float;
        in vec2 screen;
        uniform vec4 rotation;
        uniform vec4 sky;
        out vec4 pixel;
        float randomAt(vec2 p) { return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5453); }
        float noise(vec2 p) {
            vec2 i=floor(p),f=fract(p);
            f=f*f*(3.-2.*f);
            return mix(mix(randomAt(i),randomAt(i+vec2(1,0)),f.x),
                       mix(randomAt(i+vec2(0,1)),randomAt(i+vec2(1)),f.x),f.y);
        }
        void main() {
            vec3 f=vec3(rotation.x*rotation.z,rotation.w,rotation.y*rotation.z);
            vec3 right=vec3(rotation.y,0,-rotation.x);
            vec3 up=cross(f,right);
            vec3 ray=normalize(f+(right*screen.x*sky.x+up*screen.y)/1.6);
            float dawn=sky.y;
            vec3 sun=normalize(vec3(.32,.08+.28*dawn,-1.));
            float glow=max(dot(ray,sun),0.);
            vec3 horizon=mix(vec3(.76,.60,.52),vec3(.99,.78,.56),dawn);
            vec3 high=mix(vec3(.23,.32,.49),vec3(.37,.59,.76),dawn);
            vec3 color=mix(horizon,high,smoothstep(-.04,.8,ray.y));
            color+=vec3(.34,.18,.06)*pow(glow,23.);
            color=mix(color,vec3(1.,.91,.65),smoothstep(.9982,.9988,glow));
            if(ray.y>.015) {
                vec2 p=ray.xz/(ray.y+.12)*2.+vec2(sky.z*.022+sky.w,sky.w*.47);
                float cloud=noise(p)*.64+noise(p*2.7)*.25+noise(p*6.2)*.11;
                float density=smoothstep(.48,.73,cloud)*smoothstep(.015,.16,ray.y);
                vec3 vapor=mix(vec3(.61,.65,.71),vec3(.99,.87,.72),dawn*.45+cloud*.55);
                color=mix(color,vapor,density*.85);
            }
            pixel=vec4(color,1);
        }
        """;
}
