namespace Dawntoll.Core;

public sealed class RailLine(int seed)
{
    public double Center(double z)
    {
        var along = Math.Max(0, Math.Abs(z)-3000);
        var side = z < 0 ? 1 : -1;
        var phase = ((uint)seed % 47)*.031;
        var bend = Math.Sin(along/1750+phase)-Math.Sin(phase);
        var fade = SurfaceNoise.Fade((float)Math.Min(1,along/1700));
        return side*bend*fade*(850+((uint)seed%380));
    }

    public double Clearance(GroundPoint p) => Math.Abs(p.X-Center(p.Z));
}
