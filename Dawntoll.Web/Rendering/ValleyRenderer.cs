using System.Numerics;
using Dawntoll.Core;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering;

public sealed partial class ValleyRenderer(int localId, int heading, ValleyMap map)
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
                (p.y*rotation.z-z*rotation.w)*1.6, depth*1.00045-.15, depth);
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

    private Vector3 Position(GroundPoint p) => new(p.X*.01f,(float)map.WalkingHeight(p)*.01f,p.Z*.01f);

    private void Actor(GroundPoint current, GroundPoint previous, float heading, Vector3 coat, Vector3 skin)
    {
        var origin = Position(previous);
        var delta = Position(current) - origin;
        Box(origin+new Vector3(0,.82f,0),new(.28f,.42f,.18f),coat,heading,travel:delta);
        Box(origin+new Vector3(0,1.46f,0),new(.2f,.21f,.19f),skin,heading,travel:delta);
        var right = new Vector3(MathF.Cos(heading),0,-MathF.Sin(heading));
        var forward = new Vector3(MathF.Sin(heading),0,MathF.Cos(heading));
        Box(origin+Vector3.UnitY*1.43f+forward*.2f,new(.12f,.07f,.065f),skin*.8f,heading,travel:delta);
        foreach (var side in new[] { -1,1 })
        {
            Box(origin+right*(side*.14f)+Vector3.UnitY*.22f,new(.1f,.22f,.12f),Iron,heading,travel:delta);
            Box(origin+right*(side*.29f)+Vector3.UnitY*.98f+forward*.17f,new(.085f,.105f,.28f),coat,heading,travel:delta);
        }
    }

    private byte[] Scene(WorldFrame frame)
    {
        _instances.Clear();
        var departure = _departure;
        foreach (var car in map.Shelters.Where(s => s.IsRailcar)) Structure(car,departure);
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
            Actor(walker.Position,previous,walker.Heading*MathF.PI/180,new(.37f,.2f,.16f),new(.51f,.56f,.32f));
        }
        return InstanceBytes();
    }

    public void Render(IJSInProcessObjectReference gpu, WorldFrame frame, double now, float mouseX, float mouseY, float stickX, float stickY)
    {
        if (_frame == null) gpu.InvokeVoid("landscape", Terrain(), Scenery(frame.Seed));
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
            (frame.Tick+blend)*.1f, (frame.Seed % 8191)*.031f, -_yaw);
    }
}
