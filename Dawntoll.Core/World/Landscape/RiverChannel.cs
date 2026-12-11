using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.World.Landscape;

public sealed class RiverChannel
{
    public const int Level = 18;
    private readonly double[] _centers = new double[ValleyMap.Cells + 1];
    private readonly double _phase;

    public RiverChannel(int seed, Shelter[] shelters, int layout, RailLine track)
    {
        var random = new Random(seed ^ 0x75ba);
        _phase = random.NextDouble() * Math.Tau;
        var bend = random.NextDouble() * Math.Tau;
        var side = layout == 0 || random.Next(2) == 0 ? 1 : -1;
        for (var row = 0; row < _centers.Length; row++)
        {
            var z = row * ValleyMap.Cell - ValleyMap.Limit;
            var center = 3150 + 840 * Math.Sin(z / 1920d + _phase) + 360 * Math.Sin(z / 830d + bend);
            foreach (var site in shelters.Where(s => s.Center.X * side > 0))
            {
                var bounds = site.Bounds;
                var clearance = Math.Max(0, Math.Max(bounds.Back - z, z - bounds.Front));
                center = Math.Max(center, (side > 0 ? bounds.Right : -bounds.Left) + 1300 - clearance * .63);
            }
            if (layout != 0) center = Math.Max(center, side * track.Center(z) + 1550);
            _centers[row] = side * center;
        }
    }

    public double Center(int z)
    {
        var row = Math.Clamp((z + ValleyMap.Limit) / (double)ValleyMap.Cell, 0, ValleyMap.Cells);
        var index = Math.Min((int)row, ValleyMap.Cells - 1);
        return double.Lerp(_centers[index], _centers[index + 1], row - index);
    }

    public double Width(int z) => 285 + 48 * Math.Sin(z / 930d + _phase);
    public double BankDistance(GroundPoint point) => Math.Abs(point.X - Center(point.Z)) - Width(point.Z);

    public int Bed(int x, int z, double terrain)
    {
        var bank = BankDistance(new(x, z));
        var shore = Level + Math.Clamp(bank * .32, -62, 70);
        var blend = Math.Clamp((bank - 160) / 610, 0, 1);
        return (int)Math.Round(double.Lerp(shore, terrain, blend * blend * (3 - 2 * blend)));
    }
}
