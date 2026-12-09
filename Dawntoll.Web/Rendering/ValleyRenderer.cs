using System.Numerics;
using Dawntoll.Core;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering;

public sealed partial class ValleyRenderer(int localId, int heading, ValleyMap map)
{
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
    private ItemKind? _held;
    private double _arrival;
    private double _departureTime;
    private float _departure;
    private double _clock;
    private float _yaw = heading * MathF.PI / 180;
    private float _pitch = -.035f;
    private Vector3 _eye;
    private Vector3 _travel;
    private static readonly Vector3 Iron = new(.16f,.22f,.21f);
    private static readonly Vector3 Timber = new(.46f,.30f,.19f);
    public int Heading => ((int)Math.Round(_yaw * 180 / Math.PI) % 360 + 360) % 360;

    private void Box(Vector3 center, Vector3 size, Vector3 color, float angle=0, float taper=1, Vector3 travel=default, float roll=0)
    {
        _instances.AddRange([center.X,center.Y,center.Z,travel.X,travel.Y,travel.Z,size.X,size.Y,size.Z,color.X,color.Y,color.Z,angle,taper,0,roll]);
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
        foreach(var s in frame.Supplies.Where(s=>s.Available))
        {
            var point=Position(s.Position);
            var height = s.Kind == ItemKind.Part ? .10f : .14f;
            Item(s.Kind,point+Vector3.UnitY*height,s.Id*.62f,s.Kind == ItemKind.Part ? 0 : 1.49f,1.35f);
        }
        foreach(var player in frame.Players)
        {
            var previous=_frame?.Players.FirstOrDefault(p=>p.Id==player.Id)?.Position ?? player.Position;
            if(player.Id==localId)
            {
                _eye=Position(previous)+new Vector3(0,1.65f,0);
                _travel=Position(player.Position)-Position(previous);
            }
            else Body(player,previous,frame.Supplies);
        }
        foreach(var walker in frame.Walkers.Where(w=>w.Health>0))
        {
            var previous=_frame?.Walkers.FirstOrDefault(w=>w.Id==walker.Id)?.Position ?? walker.Position;
            Actor(walker.Position,previous,walker.Heading*MathF.PI/180,new(.37f,.2f,.16f),new(.51f,.56f,.32f));
        }
        return InstanceBytes();
    }

    private void Body(PlayerState player, GroundPoint previous, Supply[] items)
    {
        var yaw = player.Heading*MathF.PI/180;
        Actor(player.Position,previous,yaw,new(.27f,.43f,.62f),new(.8f,.62f,.44f));
        if (WorldInventory.Held(items,player.Id) is { } held)
        {
            var hand = new Vector3(.28f*MathF.Cos(yaw)+.38f*MathF.Sin(yaw),.99f,.38f*MathF.Cos(yaw)-.28f*MathF.Sin(yaw));
            Item(held.Kind,Position(previous)+hand,yaw,-.20f,1,Position(player.Position)-Position(previous));
        }
    }

    public void Render(IJSInProcessObjectReference gpu, WorldFrame frame, double now, float mouseX, float mouseY, float stickX, float stickY)
    {
        if (_frame == null)
        {
            var random = new Random(frame.Seed ^ 0x7d13);
            gpu.InvokeVoid("landscape", Terrain(random), Scenery(random), RollingStock());
        }
        var seconds=(float)Math.Clamp((now-_clock)/1000,0,.05);
        _clock=now;
        _yaw+=mouseX*.003f+stickX*seconds*2.7f;
        _pitch=Math.Clamp(_pitch-mouseY*.003f-stickY*seconds*2,-1,.8f);
        if (frame.Departed)
        {
            if (_departureTime == 0) _departureTime=now;
            _departure=Math.Min(26,(float)(now-_departureTime)*.0035f);
        }
        if (!ReferenceEquals(frame,_frame))
        {
            var actors = Scene(frame);
            _instances.Clear();
            var local = frame.Players.First(p=>p.Id==localId);
            Body(local,_frame?.Players.FirstOrDefault(p=>p.Id==localId)?.Position ?? local.Position,frame.Supplies);
            gpu.InvokeVoid("upload",actors,InstanceBytes());
            var held = WorldInventory.Held(frame.Supplies,localId)?.Kind;
            if (held != _held) { gpu.InvokeVoid("equip",HeldModel(held)); _held=held; }
            _frame=frame;
            _arrival=now;
        }
        var blend=(float)Math.Clamp((now-_arrival)/100,0,1);
        var eye=frame.Departed ? new Vector3(0,2.1f,_departure+.7f) : _eye+_travel*blend;
        var dawn=Math.Min(1,(float)frame.Tick/RailwayGame.SunriseTick);
        var sunlight=ValleyLight.Direction(dawn);
        var lastSwing=frame.Players.First(p=>p.Id==localId).LastSwingTick;
        var swing=lastSwing==0 ? 0 : MathF.Sin(MathF.PI*Math.Clamp((frame.Tick-lastSwing+blend)/4f,0,1));
        gpu.InvokeVoid("draw",eye.X,eye.Y,eye.Z,MathF.Sin(_yaw),MathF.Cos(_yaw),MathF.Cos(_pitch),MathF.Sin(_pitch),blend,dawn,
            (frame.Tick+blend)*.1f, (frame.Seed % 8191)*.031f, -_yaw, _departure,sunlight.X,sunlight.Y,sunlight.Z,swing);
    }
}
