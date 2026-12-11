using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using System.Numerics;

namespace Dawntoll.Web.Rendering.Scene;

public sealed partial class ValleyRenderer
{
    private readonly Dictionary<int, (Supply Item, Instance[] Pieces)> _resting = [];

    private Instance[] ItemPose(Supply item)
    {
        if (_resting.TryGetValue(item.Id, out var saved) && saved.Item == item) return saved.Pieces;
        var point = item.Position;
        var yaw = item.Id * .62f;
        var flat = item.Kind != ItemKind.Part || item.Id % 3 == 2;
        var pitch = flat ? MathF.PI * .5f : 0;
        if (item.Stowed) yaw = 0;
        else if (item.Flight == null && item.RoofSurface == 0)
        {
            var dx = (float)(map.GroundHeight(point.Offset(12,0)) - map.GroundHeight(point.Offset(-12,0))) / 24;
            var dz = (float)(map.GroundHeight(point.Offset(0,12)) - map.GroundHeight(point.Offset(0,-12))) / 24;
            var slope = MathF.Sqrt(dx*dx + dz*dz);
            if (slope > .01f)
            {
                yaw = MathF.Atan2(dx,dz);
                pitch -= MathF.Atan(slope);
            }
        }
        var start = _instances.Count;
        var scale = item.Stowed ? (item.Kind is ItemKind.WallSection or ItemKind.Board ? .32f : .77f)
            : item.Kind is ItemKind.WallSection or ItemKind.Board ? 1 : 1.35f;
        Item(item.Kind,new(point.X*.01f,0,point.Z*.01f),yaw,0,scale,variant:item.Id,pitch:pitch,dirt:item.Dirt);
        var pieces = _instances.GetRange(start,_instances.Count-start).ToArray();
        _instances.RemoveRange(start,pieces.Length);
        var support = float.NegativeInfinity;
        foreach (var piece in pieces)
        {
            var rotation = Quaternion.CreateFromYawPitchRoll(piece.Shape.X,piece.Shape.Z,piece.Shape.W);
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            for (var z = -1; z <= 1; z++)
            {
                var vertex = piece.Origin + Vector3.Transform(new Vector3(x,y,z)*piece.Scale,rotation);
                var ground = new GroundPoint((int)MathF.Round(vertex.X*100),(int)MathF.Round(vertex.Z*100));
                var level = item.Stowed ? map.FreightCar.FloorHeight + RackTop*100 :
                    item.Flight?.Elevation ?? RoofDefense.ItemElevation(map,item) ?? map.ItemSupportHeight(ground);
                support = Math.Max(support, (float)level*.01f - vertex.Y);
            }
        }
        for (var i = 0; i < pieces.Length; i++)
            pieces[i] = pieces[i] with { Origin = pieces[i].Origin + Vector3.UnitY*support };
        _resting[item.Id] = (item,pieces);
        return pieces;
    }

    private void LooseItem(Supply item, Supply previous)
    {
        var from = previous.Available && !previous.Stowed && previous.Kind == item.Kind ? ItemPose(previous) : ItemPose(item);
        var to = ItemPose(item);
        for (var i = 0; i < to.Length; i++)
            _instances.Add(to[i] with { Origin = from[i].Origin, Travel = to[i].Origin - from[i].Origin });
    }

    private void Rebuilding(Supply item,int fromTick,int toTick)
    {
        var repair = map.Repairs[item.Id-WorldInventory.RackItemCount];
        var socket = new Vector3(repair.Socket.X*.01f,repair.Site.FloorHeight*.01f,repair.Socket.Z*.01f);
        var yaw = repair.Across ? 0 : MathF.PI*.5f;
        if (fromTick-item.FittedAt >= WallRepair.Duration)
        {
            Item(item.Kind,socket,yaw,0,1,variant:item.Id);
            return;
        }
        var loose = ItemPose(item with { Available=true,FittedAt=0 });
        var first = _instances.Count;
        Item(item.Kind,socket,yaw,0,1,variant:item.Id);
        float Phase(int tick)
        {
            var t = Math.Clamp((tick-item.FittedAt)/(float)WallRepair.Duration,0,1);
            return t*t*(3-2*t);
        }
        var a = Phase(fromTick);
        var b = Phase(toTick);
        for (var i=0;i<loose.Length;i++)
        {
            var landed = _instances[first+i];
            var angle = MathF.IEEERemainder(yaw-loose[i].Shape.X,MathF.Tau);
            Vector3 At(float t) => Vector3.Lerp(loose[i].Origin,landed.Origin,t)+Vector3.UnitY*(4*t*(1-t)*1.2f);
            _instances[first+i] = landed with { Origin=At(a),Travel=At(b)-At(a),
                Shape=landed.Shape with { X=loose[i].Shape.X+angle*a,Z=loose[i].Shape.Z*(1-b) },
                Finish=landed.Finish with { Y=angle*(b-a) } };
        }
    }
}
