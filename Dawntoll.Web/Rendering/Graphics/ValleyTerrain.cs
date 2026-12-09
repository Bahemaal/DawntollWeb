using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Dawntoll.Web.Rendering.Graphics;

internal sealed class ValleyTerrain(ValleyMap map, int seed)
{
    private readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector3 Color);
    private readonly List<Vertex> _vertices = new(42000);
    private readonly List<uint> _indices = new(128000);

    public (byte[] Vertices, byte[] Indices) Build(Random ridgeRandom)
    {
        Meadow();
        Horizon(ridgeRandom);
        GroundCover(new Random(seed ^ 0x185ea));
        return (MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_vertices)).ToArray(),
            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_indices)).ToArray());
    }

    private uint Add(Vector3 position, Vector3 normal, Vector3 color)
    {
        var index = (uint)_vertices.Count;
        _vertices.Add(new(position, normal, color));
        return index;
    }

    private void Triangle(uint a, uint b, uint c)
    {
        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
    }

    private void Meadow()
    {
        const int stride = ValleyMap.Cells + 1;
        for (var z = 0; z < stride; z++)
        for (var x = 0; x < stride; x++)
        {
            var position = new Vector3(x * ValleyMap.Cell - ValleyMap.Limit, map.Corner(x,z), z * ValleyMap.Cell - ValleyMap.Limit) * .01f;
            var left = Math.Max(0, x-1);
            var right = Math.Min(ValleyMap.Cells, x+1);
            var back = Math.Max(0, z-1);
            var front = Math.Min(ValleyMap.Cells, z+1);
            var dx = (map.Corner(right,z) - map.Corner(left,z)) / (float)((right-left) * ValleyMap.Cell);
            var dz = (map.Corner(x,front) - map.Corner(x,back)) / (float)((front-back) * ValleyMap.Cell);
            var normal = Vector3.Normalize(new(-dx,1,-dz));
            Add(position, normal, Soil(position, normal));
            if (x == 0 || z == 0) continue;
            var d = (uint)(z * stride + x);
            Triangle(d-stride-1, d-1, d-stride);
            Triangle(d-stride, d-1, d);
        }
    }

    private Vector3 Soil(Vector3 p, Vector3 normal)
    {
        var broad = SurfaceNoise.Sample(seed, p.X * .085f, p.Z * .085f);
        var patch = SurfaceNoise.Sample(~seed, p.X * .31f, p.Z * .31f);
        var meadow = Vector3.Lerp(new(.28f,.42f,.29f), new(.56f,.57f,.36f), broad * .74f + patch * .26f);
        var shoulder = Math.Clamp((3.5f + patch * 1.6f - (float)Math.Abs(p.X-map.Track.Center(p.Z*100)*.01)) * .42f, 0, 1);
        meadow = Vector3.Lerp(meadow, new(.53f,.47f,.36f), shoulder);
        var stone = Math.Clamp(p.Y * .035f + (1-normal.Y) * 1.8f - .17f + (patch-.5f)*.35f, 0, 1);
        var cliff = Vector3.Lerp(new(.43f,.43f,.39f), new(.61f,.59f,.52f), broad);
        var snow = Math.Clamp((p.Y - 15 + broad*3) * .15f - (1-normal.Y)*.7f, 0, 1);
        return Vector3.Lerp(Vector3.Lerp(meadow, cliff, stone), new(.86f,.86f,.80f), snow);
    }

    private void Horizon(Random random)
    {
        const int steps = 48;
        var crests = new Vector3[steps];
        for (var i = 0; i < steps; i++)
        {
            var angle = i * MathF.Tau / steps;
            var radius = random.Next(157,192);
            var saddle = Math.Clamp((MathF.Abs(MathF.Sin(angle))-.05f)*2.8f,0,1);
            crests[i] = new(radius*MathF.Sin(angle),3+saddle*random.Next(13,38),radius*MathF.Cos(angle));
        }
        for (var layer = 0; layer < 2; layer++)
        {
            var start = (uint)_vertices.Count;
            var color = layer == 0 ? new Vector3(.43f,.43f,.51f) : new(.56f,.48f,.54f);
            for (var i = 0; i < steps; i++)
            {
                var p = crests[i];
                var peak = new Vector3(p.X*(1+layer*.4f), p.Y*.7f+crests[(i+steps-1)%steps].Y*.3f+layer*5, p.Z*(1+layer*.4f));
                var foot = new Vector3(peak.X*.84f,-1,peak.Z*.84f);
                var inward = Vector3.Normalize(new Vector3(-peak.X,0,-peak.Z));
                var normal = Vector3.Normalize(inward + Vector3.UnitY * Vector3.Distance(foot with {Y=peak.Y},peak)/(peak.Y+1));
                Add(foot,normal,color*.86f);
                Add(peak,normal,color);
                var a = start + (uint)(2*i);
                var b = start + (uint)(2*((i+1)%steps));
                Triangle(a,a+1,b+1);
                Triangle(a,b+1,b);
            }
        }
    }

    private void GroundCover(Random random)
    {
        for (var i = 0; i < 3000; i++)
        {
            var center = new GroundPoint(random.Next(120-ValleyMap.Limit,ValleyMap.Limit-119), random.Next(120-ValleyMap.Limit,ValleyMap.Limit-119));
            var density = SurfaceNoise.Sample(seed ^ 361, center.X / 810f, center.Z / 810f);
            var stone = random.NextSingle() < .19f;
            for (var j = 0; j < 1 + (int)(density * 6); j++)
            {
                var point = center.Offset(random.Next(-115,116), random.Next(-115,116));
                var clearance = map.Track.Clearance(point);
                if (clearance < 190 || !map.OpenGround(point,125)) continue;
                var basePoint = new Vector3(point.X, (float)map.GroundHeight(point), point.Z) * .01f;
                if (stone) Pebble(basePoint,random);
                else if (basePoint.Y < 12 + density*3 && clearance > 245) Tuft(basePoint,random);
            }
        }
    }

    private void Tuft(Vector3 p, Random random)
    {
        var color = Vector3.Lerp(new(.29f,.42f,.25f),new(.55f,.54f,.31f),random.NextSingle());
        var scale = .12f + random.NextSingle() * .22f;
        var count = random.Next(3,6);
        for (var i = 0; i < count; i++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var outward = new Vector3(MathF.Cos(angle),0,MathF.Sin(angle));
            var across = new Vector3(-outward.Z,0,outward.X);
            var height = scale * (.66f + random.NextSingle()*.55f);
            var basePoint = p + outward * height * .16f - Vector3.UnitY * .018f;
            var width = across * height * .12f;
            var normal = Vector3.Normalize(Vector3.UnitY + outward * .4f);
            var a = Add(basePoint-width,normal,color*.77f);
            var b = Add(basePoint+width,normal,color*.77f);
            var tip = Add(basePoint + (Vector3.UnitY + outward*.49f)*height, normal, color*1.18f);
            Triangle(a,b,tip);
        }
    }

    private void Pebble(Vector3 p, Random random)
    {
        const int sides = 5;
        var radius = .045f + MathF.Pow(random.NextSingle(), 2) * .23f;
        var angle = random.NextSingle()*MathF.Tau;
        var color = Vector3.Lerp(new(.40f,.42f,.39f), new(.61f,.56f,.46f), random.NextSingle());
        var crown = p + new Vector3(radius*.17f,radius*(.5f+random.NextSingle()*.33f),-radius*.08f);
        Span<Vector3> rim = stackalloc Vector3[sides];
        for (var i = 0; i < sides; i++)
        {
            var phase = angle + i*MathF.Tau/sides;
            rim[i] = p + new Vector3(MathF.Cos(phase),-.13f,MathF.Sin(phase)*.73f)*radius*(.8f+random.NextSingle()*.35f);
        }
        for (var i = 0; i < sides; i++)
        {
            var a = rim[i];
            var b = rim[(i+1)%sides];
            var normal = Vector3.Normalize(Vector3.Cross(crown-a,b-a));
            Triangle(Add(a,normal,color*.91f), Add(crown,normal,color), Add(b,normal,color*.91f));
        }
    }
}
