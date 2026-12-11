using System.Numerics;

namespace Dawntoll.Core.World.Landscape;

public sealed class DawnPass
{
    private readonly Vector2 _sun, _moon;
    private readonly bool _legacy;

    public DawnPass(int seed, int layout)
    {
        _legacy = layout == 0;
        var random = new Random(seed ^ 0x5ca92d);
        Vector2 Bearing()
        {
            var angle = (-114 + 228 * random.NextSingle()) * MathF.PI / 180;
            return new(MathF.Sin(angle), MathF.Cos(angle));
        }
        _sun = Bearing();
        do { _moon = Bearing(); } while (Vector2.Dot(_sun, _moon) > .76f);
    }

    private static Vector3 Direction(Vector2 axis, float drift, float elevation) =>
        Vector3.Normalize(new(axis.X + axis.Y * drift, elevation, axis.Y - axis.X * drift));

    public Vector3 Sun(float progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return _legacy ? Vector3.Normalize(new(-.055f + .22f * t, -.235f + .58f * t, -1)) :
            Direction(_sun, (t - .82f) * .21f, -.235f + .58f * t);
    }

    public Vector3 Moon(float progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return _legacy ? Vector3.Normalize(new(.28f + .40f * t, .37f - .94f * t, -1)) :
            Direction(_moon, (t - .11f) * .26f, .37f - .94f * t);
    }

    private static float LegacyOpening(float x, float z)
    {
        var depth = Math.Max(0, -z);
        var across = Math.Abs(x - .10f * depth);
        var side = Math.Clamp((across - 15 - depth * .085f) / (20 + depth * .08f), 0, 1);
        var back = Math.Clamp((z - 14) / 28, 0, 1);
        return (1 - SurfaceNoise.Fade(side)) * (1 - SurfaceNoise.Fade(back));
    }

    private static float Corridor(Vector2 point, Vector2 axis, float margin)
    {
        var along = Vector2.Dot(point, axis);
        var across = MathF.Abs(point.X * axis.Y - point.Y * axis.X);
        var edge = across - (7 + margin + Math.Max(0, along) * .075f);
        return Math.Max(edge, -along - 8 - margin);
    }

    public bool KeepClear(float x, float z, float margin)
    {
        if (_legacy) return z < 13 && z > -65 && LegacyOpening(x, z) > .98f;
        var p = new Vector2(x - 3, z - 5);
        return p.LengthSquared() < (86 + margin) * (86 + margin) &&
            Math.Min(Corridor(p, _sun, margin), Corridor(p, _moon, margin)) <= 0;
    }

    public float Height(float x, float z, float height)
    {
        if (!_legacy)
        {
            var p = new Vector2(x - 3, z - 5);
            var edge = Math.Min(Corridor(p, _sun, 0), Corridor(p, _moon, 0));
            var blend = SurfaceNoise.Fade(Math.Clamp(edge / (9 + p.Length() * .06f), 0, 1));
            var cap = .35f + p.Length() * .068f;
            var open = height > 0 ? height * cap / (height + cap) : height;
            return float.Lerp(open, height, blend);
        }
        var ceiling = 1.2f + Math.Max(0, -z) * .049f;
        var low = height * ceiling / (height + ceiling);
        return float.Lerp(height, low, LegacyOpening(x, z));
    }
}
