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

    private readonly record struct Instance(Vector3 Origin,Vector3 Travel,Vector3 Scale,Vector3 Pigment,Vector4 Shape,Vector2 Finish);
    private readonly List<Instance> _instances = new(4096);
    private WorldFrame? _frame;
    private WorldFrame? _start;
    private readonly ValleyPlayback _playback = new();
    private int? _held;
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

    private void Box(Vector3 center, Vector3 size, Vector3 color, float angle=0, float taper=1, Vector3 travel=default, float roll=0,
        Surface material=Surface.Plain, float turn=0, float pitch=0)
    {
        _instances.Add(new(center,travel,size,color,new(angle,taper,pitch,roll),new((float)material,turn)));
    }

    private Vector3 Position(GroundPoint p) => new(p.X*.01f,(float)map.WalkingHeight(p)*.01f,p.Z*.01f);

    private static Vector3 Rotate(Vector3 offset,float angle) =>
        new(offset.X*MathF.Cos(angle)+offset.Z*MathF.Sin(angle),offset.Y,offset.Z*MathF.Cos(angle)-offset.X*MathF.Sin(angle));

    private byte[] Scene(WorldFrame frame, WorldFrame start)
    {
        _instances.Clear();
        foreach(var s in frame.Supplies.Where(s=>s.Available && !s.Stowed))
        {
            var previous=start.Supplies.FirstOrDefault(p=>p.Id==s.Id) ?? s;
            var point=ItemPosition(s);
            var origin=previous.Available ? ItemPosition(previous) : point;
            var height = s.Kind == ItemKind.Part ? .10f : .14f;
            Item(s.Kind,origin+Vector3.UnitY*height,s.Id*.62f,s.Kind == ItemKind.Part ? 0 : 1.49f,1.35f,point-origin,variant:s.Id);
        }
        foreach(var player in frame.Players)
        {
            var previous=start.Players.FirstOrDefault(p=>p.Id==player.Id) ?? player;
            if(player.Id==localId)
            {
                _eye=PlayerPosition(previous)+new Vector3(0,1.65f,0);
                _travel=PlayerPosition(player)-PlayerPosition(previous);
            }
            else Carried(player,previous,frame.Supplies);
        }
        return InstanceBytes();
    }

    private Vector3 ItemPosition(Supply item) => item.Flight is { } flight ? new(item.Position.X*.01f,flight.Elevation*.01f,item.Position.Z*.01f) : Position(item.Position);

    private Vector3 PlayerPosition(PlayerState player) => Position(player.Position)+Vector3.UnitY*(player.Lift*.01f);

    private void Carried(PlayerState player, PlayerState previous, Supply[] items)
    {
        var yaw = player.Heading*MathF.PI/180;
        var before = previous.Heading*MathF.PI/180;
        if (WorldInventory.Held(items,player.Id) is { } held)
        {
            var hand = new Vector3(.28f,.99f,.38f);
            var from = PlayerPosition(previous)+Rotate(hand,before);
            Item(held.Kind,from,before,-.20f,1,PlayerPosition(player)+Rotate(hand,yaw)-from,MathF.IEEERemainder(yaw-before,MathF.Tau),held.Id);
        }
    }

    private RenderInterval Prepare(IJSInProcessObjectReference gpu, WorldFrame newest, double now)
    {
        var interval = _playback.Sample(newest,now);
        var frame = interval.End;
        if (_frame == null)
        {
            var random = new Random(frame.Seed ^ 0x7d13);
            var terrain = new ValleyTerrain(map, frame.Seed).Build(random);
            gpu.InvokeVoid("landscape", terrain.Vertices, terrain.Indices, Scenery(), RollingStock());
        }
        if (!ReferenceEquals(frame,_frame) || !ReferenceEquals(interval.Start,_start))
        {
            var actors = Scene(frame,interval.Start);
            _instances.Clear();
            if (frame.Players.FirstOrDefault(p=>p.Id==localId) is { } local)
                Carried(local,interval.Start.Players.FirstOrDefault(p=>p.Id==localId) ?? local,frame.Supplies);
            var body = InstanceBytes();
            _instances.Clear();
            foreach (var item in frame.Supplies.Where(s => s.Stowed))
                Item(item.Kind,Position(item.Position)+Vector3.UnitY*.93f,0,item.Kind==ItemKind.Part?0:.18f,.77f,variant:item.Id);
            gpu.InvokeVoid("upload",actors,body,InstanceBytes());
            var held = localId == 0 ? null : WorldInventory.Held(frame.Supplies,localId);
            if (held?.Id != _held) { gpu.InvokeVoid("equip",HeldModel(held)); _held=held?.Id; }
            _frame=frame;
            _start=interval.Start;
        }
        Animate(gpu,interval,now);
        return interval;
    }

    private static void Draw(IJSInProcessObjectReference gpu, RenderInterval interval, Vector3 eye, float yaw, float pitch, float departure, float swing)
    {
        var dawn=Math.Min(1,interval.Tick/RailwayGame.SunriseTick);
        var sunlight=ValleyLight.Direction(dawn);
        var right=Vector3.Normalize(new Vector3(sunlight.Z,0,-sunlight.X));
        var focus=eye+new Vector3(MathF.Sin(yaw),0,MathF.Cos(yaw))*12;
        const float radius=20;
        const float texel=2*radius/1024;
        var shadowX=MathF.Round(Vector3.Dot(focus,right)/texel)*texel;
        var shadowY=MathF.Round(Vector3.Dot(focus,Vector3.Cross(sunlight,right))/texel)*texel;
        gpu.InvokeVoid("draw",eye.X,eye.Y,eye.Z,MathF.Sin(yaw),MathF.Cos(yaw),MathF.Cos(pitch),MathF.Sin(pitch),interval.Blend,dawn,
            interval.Tick*.1f, (interval.End.Seed % 8191)*.031f, -yaw, departure,sunlight.X,sunlight.Y,sunlight.Z,swing,shadowX,shadowY,radius);
    }

    public void Flyover(IJSInProcessObjectReference gpu, WorldFrame frame, double now, Vector3 eye, Vector3 focus)
    {
        var direction=Vector3.Normalize(focus-eye);
        Draw(gpu,Prepare(gpu,frame,now),eye,MathF.Atan2(direction.X,direction.Z),MathF.Asin(direction.Y),0,0);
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
        var interval=Prepare(gpu,frame,now);
        var eye=frame.Departed ? new Vector3(0,2.1f,_departure+.7f) : _eye+_travel*interval.Blend;
        var lastSwing=interval.End.Players.First(p=>p.Id==localId).LastSwingTick;
        var swing=lastSwing==0 ? 0 : MathF.Sin(MathF.PI*Math.Clamp((interval.Tick-lastSwing)/4f,0,1));
        Draw(gpu,interval,eye,_yaw,_pitch,_departure,swing);
    }
}
