using System.Numerics;

namespace Dawntoll.Core.World.Landscape;

public static class DawnPass
{
    public static Vector3 Sun(float progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return Vector3.Normalize(new(.055f + .11f * t, .15f + .18f * t, -1));
    }

    public static float Opening(float x, float z)
    {
        var depth = Math.Max(0, -z);
        var across = Math.Abs(x - .10f * depth);
        var side = Math.Clamp((across - 15 - depth * .085f) / (20 + depth * .08f), 0, 1);
        var back = Math.Clamp((z - 14) / 28, 0, 1);
        return (1 - SurfaceNoise.Fade(side)) * (1 - SurfaceNoise.Fade(back));
    }

    public static float Height(float x, float z, float height)
    {
        var ceiling = 1.2f + Math.Max(0, -z) * .049f;
        var low = height * ceiling / (height + ceiling);
        return float.Lerp(height, low, Opening(x, z));
    }
}
