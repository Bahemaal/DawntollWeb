using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Landscape;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Dawntoll.Web.Rendering.Graphics;

internal sealed partial class ValleyTerrain(ValleyMap map, int seed)
{
    private readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector3 Color, float SurfaceId, float TrackWeight, Vector2 Uv);
    private readonly List<Vertex> _vertices = new(42000);
    private readonly List<uint> _indices = new(128000);

    public (byte[] Vertices, byte[] Indices) Build(Random ridgeRandom)
    {
        foreach (var step in Steps(ridgeRandom)) { }
        return Mesh();
    }

    public async Task<(byte[] Vertices, byte[] Indices)> BuildAsync(Random random, CancellationToken cancel)
    {
        await GenerationBudget.RunAsync(Steps(random), cancel);
        return Mesh();
    }

    private (byte[], byte[]) Mesh() =>
        (MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_vertices)).ToArray(),
         MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_indices)).ToArray());

    private IEnumerable<int> Steps(Random random)
    {
        foreach (var row in Meadow()) yield return row;
        Water();
        foreach (var column in Horizon(random)) yield return column;
        foreach (var patch in GroundCover(new Random(seed ^ 0x185ea))) yield return patch;
        foreach (var tree in Pines(new Random(seed ^ 0x63ac))) yield return tree;
    }

    private uint Add(Vector3 position, Vector3 normal, Vector3 color, Surface surface = Surface.Plain, float trackWeight = 0, Vector2 uv = default)
    {
        var index = (uint)_vertices.Count;
        _vertices.Add(new(position, normal, color, (float)surface, trackWeight, uv));
        return index;
    }

    private void Triangle(uint a, uint b, uint c)
    {
        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
    }

    private void Water()
    {
        for (var z = -ValleyMap.Limit; z <= ValleyMap.Limit; z += ValleyMap.Cell)
        {
            var center = map.River.Center(z);
            var extent = map.River.Width(z) + 115;
            uint Bank(int side) => Add(new((float)(center + side * extent) * .01f,
                Dawntoll.Core.World.Landscape.RiverChannel.Level * .01f, z * .01f),
                Vector3.UnitY, Vector3.One, Surface.Water, uv: new(side, z * .01f));
            var left = Bank(-1);
            var right = Bank(1);
            if (z == -ValleyMap.Limit) continue;
            Triangle(left - 2, left, right - 2);
            Triangle(right - 2, left, right);
        }
    }

    private IEnumerable<int> Meadow()
    {
        var horizon = new TerrainHorizon(map, out var rows);
        foreach (var row in rows) yield return row;
        const int stride = ValleyMap.Cells + 1;
        for (var z = 0; z < stride; z++)
        {
            yield return z;
            for (var x = 0; x < stride; x++)
            {
                var position = new Vector3(x * ValleyMap.Cell - ValleyMap.Limit, map.Corner(x, z), z * ValleyMap.Cell - ValleyMap.Limit) * .01f;
                var left = Math.Max(0, x - 1);
                var right = Math.Min(ValleyMap.Cells, x + 1);
                var back = Math.Max(0, z - 1);
                var front = Math.Min(ValleyMap.Cells, z + 1);
                var dx = (map.Corner(right, z) - map.Corner(left, z)) / (float)((right - left) * ValleyMap.Cell);
                var dz = (map.Corner(x, front) - map.Corner(x, back)) / (float)((front - back) * ValleyMap.Cell);
                var normal = Vector3.Normalize(new(-dx, 1, -dz));
                var color = Soil(position, normal, out var trackWeight);
                Add(position, normal, color, trackWeight: trackWeight, uv: horizon.At(x, z));
                if (x == 0 || z == 0) continue;
                var d = (uint)(z * stride + x);
                Triangle(d - stride - 1, d - 1, d - stride);
                Triangle(d - stride, d - 1, d);
            }
        }
    }

    private Vector3 Soil(Vector3 p, Vector3 normal, out float shoulder)
    {
        var broad = SurfaceNoise.Sample(seed, p.X * .085f, p.Z * .085f);
        var patch = SurfaceNoise.Sample(~seed, p.X * .31f, p.Z * .31f);
        var meadow = Vector3.Lerp(new(.28f, .42f, .29f), new(.56f, .57f, .36f), broad * .74f + patch * .26f);
        shoulder = Math.Clamp((3.5f + patch * 1.6f - (float)Math.Abs(p.X - map.Track.Center(p.Z * 100) * .01)) * .42f, 0, 1);
        meadow = Vector3.Lerp(meadow, new(.53f, .47f, .36f), shoulder);
        var stone = Math.Clamp(p.Y * .035f + (1 - normal.Y) * 1.8f - .17f + (patch - .5f) * .35f, 0, 1);
        var cliff = Vector3.Lerp(new(.43f, .43f, .39f), new(.61f, .59f, .52f), broad);
        var snow = Math.Clamp((p.Y - 15 + broad * 3) * .15f - (1 - normal.Y) * .7f, 0, 1);
        return Vector3.Lerp(Vector3.Lerp(meadow, cliff, stone), new(.86f, .86f, .80f), snow);
    }

    private IEnumerable<int> Horizon(Random random)
    {
        const int segments = 256;
        const int bands = 8;
        var ridgeSeed = random.Next();
        for (var layer = 0; layer < 2; layer++)
        {
            Vector3 Ridge(int column, float t)
            {
                var angle = column * MathF.Tau / segments;
                var x = MathF.Sin(angle);
                var z = MathF.Cos(angle);
                var broad = SurfaceNoise.Sample(ridgeSeed + layer, x * 5, z * 5);
                var ridge = 1 - MathF.Abs(2 * SurfaceNoise.Sample(~ridgeSeed, x * 17 + t, z * 17 + layer) - 1);
                var erosion = SurfaceNoise.Sample(ridgeSeed, x * 43 + t * 1.8f, z * 43 - t);
                var height = 7 + broad * 30 + ridge * 11 + erosion * 4;
                var radius = 150 + 55 * layer + t * 25 + broad * 11 + ridge * (5 - t * 3);
                var summit = map.Sky.Height(x * radius, z * radius, t * (height + layer * 8));
                return new(x * radius, summit - 2, z * radius);
            }
            for (var col = 0; col <= segments; col++)
            {
                yield return col;
                for (var row = 0; row <= bands; row++)
                {
                    var t = row / (float)bands;
                    var p = Ridge(col, t);
                    var tangent = Ridge(col + 1, t) - Ridge(col - 1, t);
                    var climb = Ridge(col, t + .02f) - Ridge(col, t - .02f);
                    var normal = Vector3.Normalize(Vector3.Cross(climb, tangent));
                    var snow = Math.Clamp((p.Y - 22) * .075f + (normal.Y - .6f) * .8f, 0, 1);
                    var stone = Vector3.Lerp(new(.37f, .39f, .41f), new(.72f, .75f, .76f), snow);
                    var i = Add(p, normal, stone, uv: new(-1, -1));
                    if (row == 0 || col == 0) continue;
                    Triangle(i - bands - 2, i - bands - 1, i);
                    Triangle(i - bands - 2, i, i - 1);
                }
            }
        }
    }

    private IEnumerable<int> GroundCover(Random random)
    {
        for (var i = 0; i < 3000; i++)
        {
            if (i % 16 == 0) yield return i;
            var center = new GroundPoint(random.Next(120 - ValleyMap.Limit, ValleyMap.Limit - 119), random.Next(120 - ValleyMap.Limit, ValleyMap.Limit - 119));
            var density = SurfaceNoise.Sample(seed ^ 361, center.X / 810f, center.Z / 810f);
            var stone = random.NextSingle() < .19f;
            for (var j = 0; j < 1 + (int)(density * 6); j++)
            {
                var point = center.Offset(random.Next(-115, 116), random.Next(-115, 116));
                var clearance = map.Track.Clearance(point);
                if (clearance < 190 || !map.OpenGround(point, 125)) continue;
                var basePoint = new Vector3(point.X, (float)map.GroundHeight(point), point.Z) * .01f;
                if (stone) Pebble(basePoint, random);
                else if (basePoint.Y < 12 + density * 3 && clearance > 245) Tuft(basePoint, random);
            }
        }
    }

    private void Tuft(Vector3 p, Random random)
    {
        var color = Vector3.Lerp(new(.29f, .42f, .25f), new(.55f, .54f, .31f), random.NextSingle());
        var scale = .12f + random.NextSingle() * .22f;
        var count = random.Next(3, 6);
        for (var i = 0; i < count; i++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var outward = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var across = new Vector3(-outward.Z, 0, outward.X);
            var height = scale * (.66f + random.NextSingle() * .55f);
            var basePoint = p + outward * height * .16f - Vector3.UnitY * .018f;
            var width = across * height * .12f;
            var normal = Vector3.Normalize(Vector3.UnitY + outward * .4f);
            var a = Add(basePoint - width, normal, color * .77f, Surface.Grass);
            var b = Add(basePoint + width, normal, color * .77f, Surface.Grass);
            var tip = Add(basePoint + (Vector3.UnitY + outward * .49f) * height, normal, color * 1.18f, Surface.Grass);
            Triangle(a, b, tip);
        }
    }

    private void Pebble(Vector3 p, Random random)
    {
        const int sides = 5;
        var radius = .045f + MathF.Pow(random.NextSingle(), 2) * .23f;
        var angle = random.NextSingle() * MathF.Tau;
        var color = Vector3.Lerp(new(.40f, .42f, .39f), new(.61f, .56f, .46f), random.NextSingle());
        var crown = p + new Vector3(radius * .17f, radius * (.5f + random.NextSingle() * .33f), -radius * .08f);
        Span<Vector3> rim = stackalloc Vector3[sides];
        for (var i = 0; i < sides; i++)
        {
            var phase = angle + i * MathF.Tau / sides;
            rim[i] = p + new Vector3(MathF.Cos(phase), -.13f, MathF.Sin(phase) * .73f) * radius * (.8f + random.NextSingle() * .35f);
        }
        for (var i = 0; i < sides; i++)
        {
            var a = rim[i];
            var b = rim[(i + 1) % sides];
            var normal = Vector3.Normalize(Vector3.Cross(crown - a, b - a));
            Triangle(Add(a, normal, color * .91f, Surface.Pebble), Add(crown, normal, color, Surface.Pebble), Add(b, normal, color * .91f, Surface.Pebble));
        }
    }
}
