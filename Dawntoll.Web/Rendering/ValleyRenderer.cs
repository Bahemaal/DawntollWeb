using System.Numerics;
using System.Runtime.InteropServices;
using Dawntoll.Core;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering;

public sealed class ValleyRenderer(int localId, int heading)
{
    public const string VertexShader = """
        #version 300 es
        layout(location=0) in vec3 vertex;
        layout(location=1) in float light;
        layout(location=2) in vec3 origin;
        layout(location=3) in vec3 travel;
        layout(location=4) in vec3 scale;
        layout(location=5) in vec3 pigment;
        layout(location=6) in vec2 shape;
        uniform vec3 camera;
        uniform vec4 rotation;
        uniform vec4 lens;
        out vec3 paint;
        void main() {
            vec3 local = vertex * scale;
            local.xz *= mix(1., shape.y, clamp(vertex.y*.5+.5,0.,1.));
            float c=cos(shape.x), s=sin(shape.x);
            vec3 p = origin + travel*lens.y + vec3(local.x*c+local.z*s,local.y,local.z*c-local.x*s)-camera;
            float z = dot(p.xz,rotation.xy);
            float depth = z*rotation.z + p.y*rotation.w;
            gl_Position = vec4(dot(p.xz,vec2(rotation.y,-rotation.x))*1.6/lens.x,
                (p.y*rotation.z-z*rotation.w)*1.6, depth*1.001-.15, depth);
            paint=mix(pigment*light*(.74+.26*lens.z),vec3(.85,.72,.61),clamp(depth/130.,0.,.75));
        }
        """;
    public const string FragmentShader = """
        #version 300 es
        precision mediump float;
        in vec3 paint;
        out vec4 pixel;
        void main() { pixel=vec4(paint,1.); }
        """;

    public static float[] Cube()
    {
        Vector3[] corners = [new(-1,-1,-1),new(1,-1,-1),new(1,1,-1),new(-1,1,-1),new(-1,-1,1),new(1,-1,1),new(1,1,1),new(-1,1,1)];
        int[][] faces = [[0,1,2,3],[5,4,7,6],[4,0,3,7],[1,5,6,2],[3,2,6,7],[4,5,1,0]];
        float[] lights = [.75f,.8f,.68f,.84f,1,.6f];
        var vertices = new List<float>(144);
        for (var face = 0; face < faces.Length; face++)
            foreach (var index in new[] { 0,1,2,0,2,3 })
            {
                var point = corners[faces[face][index]];
                vertices.AddRange([point.X, point.Y, point.Z, lights[face]]);
            }
        return vertices.ToArray();
    }

    private readonly List<float> _instances = new(4096);
    private WorldFrame? _frame;
    private double _arrival;
    private double _departureTime;
    private float _departure;
    private double _clock;
    private float _yaw = heading * MathF.PI / 180;
    private float _pitch = -.15f;
    private Vector3 _eye;
    private Vector3 _travel;
    private static readonly Vector3 Iron = new(.16f,.22f,.21f);
    private static readonly Vector3 Timber = new(.46f,.30f,.19f);
    public int Heading => ((int)Math.Round(_yaw * 180 / Math.PI) % 360 + 360) % 360;

    private void Box(Vector3 center, Vector3 size, Vector3 color, float angle=0, float taper=1, Vector3 travel=default)
    {
        _instances.AddRange([center.X,center.Y,center.Z,travel.X,travel.Y,travel.Z,size.X,size.Y,size.Z,color.X,color.Y,color.Z,angle,taper]);
    }

    private static Vector3 Position(GroundPoint p) => new(p.X*.01f,0,p.Z*.01f);

    private void Actor(GroundPoint current, GroundPoint previous, float heading, Vector3 coat, Vector3 skin)
    {
        var origin = Position(previous);
        var delta = Position(current) - origin;
        Box(origin+new Vector3(0,.82f,0),new(.28f,.42f,.18f),coat,heading,travel:delta);
        Box(origin+new Vector3(0,1.46f,0),new(.2f,.21f,.19f),skin,heading,travel:delta);
        foreach (var foot in new[] { -.14f,.14f })
            Box(origin+new Vector3(foot,.22f,0),new(.1f,.22f,.12f),Iron,heading,travel:delta);
    }

    private byte[] Scene(WorldFrame frame)
    {
        _instances.Clear();
        Box(new(0,-.3f,0),new(95,.3f,95),new(.45f,.5f,.35f));
        for (var i=0;i<36;i++)
        {
            var a=i*MathF.Tau/36;
            var height=7+4*MathF.Sin(i*12.3f);
            var ridge=new Vector3(45*MathF.Sin(a),height*.5f,45*MathF.Cos(a));
            Box(ridge,new(8,height*.5f,8),new(.41f,.43f,.42f),a,.04f);
            Box(ridge+new Vector3(0,height*.4f,0),new(1.7f,height*.1f,1.7f),new(.88f,.84f,.74f),a,.05f);
        }
        for(var z=-32;z<33;z++) Box(new(0,.04f,z),new(1.1f,.04f,.13f),Timber);
        foreach(var x in new[] {-.65f,.65f}) Box(new(x,.13f,0),new(.06f,.06f,34),Iron);
        var departure=_departure;
        var dawn=Math.Clamp((float)frame.Tick/RailwayGame.SunriseTick,0,1);
        Box(new(-14,-4+12*dawn,-70),new(3,3,2),new(1,.77f,.41f),taper:.9f);
        foreach(var z in new[] {0,-5,-10})
        {
            Box(new(0,1.14f,z+departure),new(.96f,.78f,2.1f),Iron);
            Box(new(0,1.72f,z+departure),new(.98f,.15f,1.9f),new(.79f,.51f,.28f));
            foreach(var end in new[] {-1.65f,1.65f})
                Box(new(0,.32f,z+departure+end),new(.84f,.23f,.25f),new(.1f,.12f,.12f));
        }
        Box(new(5,1.3f,6),new(1.9f,1.3f,1.5f),Timber);
        Box(new(5,3.05f,6),new(2.2f,.45f,1.78f),Iron,taper:.55f);
        Box(new(5,.91f,4.49f),new(.45f,.91f,.02f),Iron);
        foreach(var s in frame.Supplies.Where(s=>s.Available))
        {
            var point=Position(s.Position);
            Box(point+new Vector3(0,.3f,0),new(.45f,.3f,.4f),new(.92f,.62f,.22f));
            Box(point+new Vector3(0,.61f,0),new(.12f,.035f,.4f),Iron);
        }
        foreach(var player in frame.Players)
        {
            var previous=_frame?.Players.FirstOrDefault(p=>p.Id==player.Id)?.Position ?? player.Position;
            if(player.Id==localId)
            {
                _eye=frame.Departed ? new Vector3(0,2.7f,departure+.7f) : Position(previous)+new Vector3(0,1.65f,0);
                _travel=Position(player.Position)-Position(previous);
            }
            else Actor(player.Position,previous,player.Heading*MathF.PI/180,new(.27f,.43f,.62f),new(.8f,.62f,.44f));
        }
        foreach(var walker in frame.Walkers.Where(w=>w.Health>0))
        {
            var previous=_frame?.Walkers.FirstOrDefault(w=>w.Id==walker.Id)?.Position ?? walker.Position;
            Actor(walker.Position,previous,0,new(.37f,.2f,.16f),new(.51f,.56f,.32f));
        }
        return MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_instances)).ToArray();
    }

    public void Render(IJSInProcessObjectReference gpu, WorldFrame frame, double now, float mouseX, float mouseY, float stickX, float stickY)
    {
        var seconds=(float)Math.Clamp((now-_clock)/1000,0,.05);
        _clock=now;
        _yaw+=mouseX*.003f+stickX*seconds*2.7f;
        _pitch=Math.Clamp(_pitch-mouseY*.003f-stickY*seconds*2,-1,.8f);
        if (frame.Departed)
        {
            if (_departureTime == 0) _departureTime=now;
            _departure=Math.Min(26,(float)(now-_departureTime)*.0035f);
        }
        if (!ReferenceEquals(frame,_frame) || (frame.Departed && _departure<26))
        {
            gpu.InvokeVoid("upload",Scene(frame));
            _frame=frame;
            _arrival=now;
        }
        var blend=(float)Math.Clamp((now-_arrival)/100,0,1);
        var eye=_eye+_travel*blend;
        var dawn=Math.Min(1,(float)frame.Tick/RailwayGame.SunriseTick);
        gpu.InvokeVoid("draw",eye.X,eye.Y,eye.Z,MathF.Sin(_yaw),MathF.Cos(_yaw),MathF.Cos(_pitch),MathF.Sin(_pitch),blend,dawn,
            .38f+dawn*.58f,.4f+dawn*.36f,.51f+dawn*.11f);
    }
}
