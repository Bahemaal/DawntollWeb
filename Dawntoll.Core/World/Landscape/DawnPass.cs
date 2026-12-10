using System.Numerics;

namespace Dawntoll.Core.World.Landscape;

public static class DawnPass
{
    public static Vector3 Sun(float progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return Vector3.Normalize(new(-.055f + .22f * t, -.235f + .58f * t, -1));
    }

    public static Vector3 Moon(float progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return Vector3.Normalize(new(.28f + .40f * t, .37f - .94f * t, -1));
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
