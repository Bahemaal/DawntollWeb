using Dawntoll.Core.Simulation;
namespace Dawntoll.Core.World;

public sealed class RailLine(int seed, int layout = ValleyMap.CurrentLayout)
{
    public const int LastPoleZ = ValleyMap.Limit - 240;
    public int FeederSide { get; } = new Random(seed ^ 0x5ca7).Next(2) * 2 - 1;
    public int FeederEnd => Center(-ValleyMap.Limit) > Center(ValleyMap.Limit) ? -1 : 1;
    public GroundPoint TerminalPole(int end) => new((int)Center(end * LastPoleZ) + FeederSide * 385, end * LastPoleZ);
    public GroundPoint CableHatch => TerminalPole(FeederEnd).Offset(0, FeederEnd * 115);

    public double Center(double z)
    {
        if (layout != 0)
        {
            var distance = Math.Max(0, Math.Abs(z) - 2200);
            var turn = (uint)seed % 307 * .031 + (z<0 ? 1.7 : 0);
            var wavelength = 1300 + ((uint)seed >> 8) % 1200;
            return (Math.Sin(distance/wavelength + turn)-Math.Sin(turn))*
                SurfaceNoise.Fade((float)Math.Min(1,distance/1200))*(600+((uint)seed%650));
        }
        var along = Math.Max(0, Math.Abs(z)-3000);
        var side = z < 0 ? 1 : -1;
        var phase = ((uint)seed % 47)*.031;
        var bend = Math.Sin(along/1750+phase)-Math.Sin(phase);
        var fade = SurfaceNoise.Fade((float)Math.Min(1,along/1700));
        return side*bend*fade*(850+((uint)seed%380));
    }

    public double Clearance(GroundPoint p) => Math.Abs(p.X-Center(p.Z));

    public double SupportHeight(GroundPoint p)
    {
        if (Clearance(p) > 160) return double.NegativeInfinity;
        var support = double.NegativeInfinity;
        var segment = (int)Math.Floor(p.Z / 100d) * 100;
        for (var z = segment - 100; z <= segment + 100; z += 100)
        {
            if (z < -ValleyMap.Limit || z >= ValleyMap.Limit) continue;
            var start = Center(z);
            var dx = Center(z + 100) - start;
            var length = Math.Sqrt(dx * dx + 10000);
            if (layout != 0)
        {
            var distance = Math.Max(0, Math.Abs(z) - 2200);
            var turn = (uint)seed % 307 * .031 + (z<0 ? 1.7 : 0);
            var wavelength = 1300 + ((uint)seed >> 8) % 1200;
            return (Math.Sin(distance/wavelength + turn)-Math.Sin(turn))*
                SurfaceNoise.Fade((float)Math.Min(1,distance/1200))*(600+((uint)seed%650));
        }
        var along = ((p.X - start) * dx + (p.Z - z) * 100) / length;
            var across = Math.Abs(((p.X - start) * 100 - (p.Z - z) * dx) / length);
            if (along < 0 || along > length || across > 144) continue;
            support = Math.Max(support, 4.7);
            if (Math.Abs(along - length * .5) <= 13 && across <= 116) support = Math.Max(support, 12.1);
            var flange = Math.Abs(across - 73);
            if (flange <= 9) support = Math.Max(support, flange <= 4.7 ? 29 : 15.8);
        }
        return support;
    }
}
