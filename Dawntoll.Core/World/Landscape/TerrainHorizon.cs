using Dawntoll.Core.Simulation.Game;
using System.Numerics;
using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.World.Landscape;

public sealed class TerrainHorizon
{
    private const int Stride = 4;
    private const int Last = ValleyMap.Cells / Stride;
    private readonly Vector2[,] _slopes = new Vector2[Last + 1, Last + 1];

    public TerrainHorizon(ValleyMap map) : this(map, out var rows)
    {
        foreach (var row in rows) { }
    }

    public TerrainHorizon(ValleyMap map, out IEnumerable<int> rows)
    {
        rows = TraceRows(map);
    }

    private IEnumerable<int> TraceRows(ValleyMap map)
    {
        static Vector2 Bearing(Vector3 light) => Vector2.Normalize(new(light.X, light.Z));
        var sun = Bearing(map.Sky.Sun(.8f));
        var moon = Bearing(map.Sky.Moon(.12f));
        float Trace(int x, int z, float height, Vector2 bearing)
        {
            var slope = -1f;
            for (float distance = 200; distance < 26000; distance = distance * 1.18f + 85)
            {
                var p = new GroundPoint(x + (int)(distance * bearing.X), z + (int)(distance * bearing.Y));
                if (Math.Abs(p.X) > ValleyMap.Limit || Math.Abs(p.Z) > ValleyMap.Limit) break;
                slope = Math.Max(slope, ((float)map.GroundHeight(p) - height) / distance);
            }
            return slope;
        }
        for (var z = 0; z <= Last; z++)
        {
            yield return z;
            for (var x = 0; x <= Last; x++)
            {
                var y = map.Corner(x * Stride, z * Stride);
                var px = x * Stride * ValleyMap.Cell - ValleyMap.Limit;
                var pz = z * Stride * ValleyMap.Cell - ValleyMap.Limit;
                _slopes[x, z] = new(Trace(px, pz, y, sun), Trace(px, pz, y, moon));
            }
        }
    }

    public Vector2 At(int x, int z)
    {
        var i = Math.Min(x / Stride, Last - 1);
        var j = Math.Min(z / Stride, Last - 1);
        var u = x / (float)Stride - i;
        var v = z / (float)Stride - j;
        return Vector2.Lerp(Vector2.Lerp(_slopes[i, j], _slopes[i + 1, j], u),
            Vector2.Lerp(_slopes[i, j + 1], _slopes[i + 1, j + 1], u), v);
    }
}
