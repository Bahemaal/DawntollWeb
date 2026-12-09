namespace Dawntoll.Core.World;

public static class SurfaceNoise
{
    public static float Sample(int seed, float x, float z)
    {
        var ix = (int)MathF.Floor(x);
        var iz = (int)MathF.Floor(z);
        var u = Fade(x - ix);
        var v = Fade(z - iz);
        var back = float.Lerp(Value(seed, ix, iz), Value(seed, ix + 1, iz), u);
        var front = float.Lerp(Value(seed, ix, iz + 1), Value(seed, ix + 1, iz + 1), u);
        return float.Lerp(back, front, v);
    }

    public static float Fade(float t) => t * t * (3 - 2 * t);

    private static float Value(int seed, int x, int z)
    {
        var bits = unchecked((uint)seed ^ (uint)x * 0x9e3779b9u ^ (uint)z * 0x85ebca6bu);
        bits = unchecked((bits ^ (bits >> 16)) * 0x21f0aaadu);
        bits = unchecked((bits ^ (bits >> 15)) * 0x735a2d97u);
        return ((bits ^ (bits >> 15)) >> 8) / 16777215f;
    }
}
