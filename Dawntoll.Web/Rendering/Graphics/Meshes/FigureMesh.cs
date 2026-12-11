using System.Numerics;

namespace Dawntoll.Web.Rendering.Graphics.Meshes;

internal static class FigureMesh
{
    private const int Rings = 7, Sides = 12;
    public static float[] Vertices { get; } = MakeVertices();
    public static byte[] Indices { get; } = MakeIndices(1);
    public static byte[] DistantIndices { get; } = MakeIndices(2);

    private static float[] MakeVertices()
    {
        var mesh = new List<float>((Rings + 1) * Sides * 7);
        for (var ring = 0; ring <= Rings; ring++)
            for (var side = 0; side < Sides; side++)
            {
                var latitude = MathF.PI * (ring / (float)Rings - .5f);
                var longitude = MathF.Tau * side / Sides;
                var c = Math.Max(0, MathF.Cos(latitude));
                var y = MathF.Sin(latitude);
                var r = MathF.Pow(c, .74f);
                var normal = Vector3.Normalize(new Vector3(MathF.Pow(c, 1.26f) * MathF.Sin(longitude),
                    MathF.CopySign(MathF.Pow(Math.Abs(y), 1.26f), y), MathF.Pow(c, 1.26f) * MathF.Cos(longitude)));
                mesh.AddRange([r * MathF.Sin(longitude), MathF.CopySign(MathF.Pow(Math.Abs(y), .74f), y), r * MathF.Cos(longitude), 1, normal.X, normal.Y, normal.Z]);
            }
        return mesh.ToArray();
    }

    private static byte[] MakeIndices(int step)
    {
        var indices = new List<byte>();
        static byte Index(int ring, int side) => (byte)(ring * Sides + side % Sides);
        for (var r = 0; r < Rings; r += step)
            for (var s = 0; s < Sides; s += step)
            {
                var next = Math.Min(Rings, r + step);
                if (r > 0) indices.AddRange([Index(r, s), Index(r, s + step), Index(next, s)]);
                if (next < Rings) indices.AddRange([Index(r, s + step), Index(next, s + step), Index(next, s)]);
            }
        return indices.ToArray();
    }
}
