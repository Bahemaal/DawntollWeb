using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;
namespace Dawntoll.Core.World;

public readonly record struct Pine(GroundPoint Position, int Height, int Radius, float Heading);

public sealed class ValleyForest
{
    private const int Bucket = 400;
    private readonly Dictionary<(int X, int Z), List<Pine>> _buckets = [];
    public IReadOnlyList<Pine> Trees { get; }

    public ValleyForest(ValleyMap map, int seed)
    {
        var random = new Random(seed ^ 0x341e);
        var trees = new List<Pine>();
        for (var i = 0; i < 78; i++)
        {
            var grove = new GroundPoint(random.Next(250 - ValleyMap.Limit, ValleyMap.Limit - 249), random.Next(250 - ValleyMap.Limit, ValleyMap.Limit - 249));
            for (var j = 0; j < 5; j++)
            {
                var p = grove.Offset(random.Next(-440, 441), random.Next(-440, 441));
                if (map.Sky.KeepClear(p.X * .01f, p.Z * .01f, 1.3f)) continue;
                if (map.Track.Clearance(p) < 460 || Math.Abs(p.X) < 800 && p.Z is > -1600 and < 1500 ||
                    !map.OpenGround(p, 200) || map.GroundHeight(p) > 1600 || Blocks(p, 85)) continue;
                var height = random.Next(240, 591);
                var tree = new Pine(p, height, 9 + height / 52, random.NextSingle() * MathF.Tau);
                trees.Add(tree);
                var key = (Cell(p.X), Cell(p.Z));
                if (!_buckets.TryGetValue(key, out var groveCell)) _buckets[key] = groveCell = [];
                groveCell.Add(tree);
            }
        }
        Trees = trees.AsReadOnly();
    }

    private static int Cell(int coordinate) => (coordinate + ValleyMap.Limit + Bucket) / Bucket;

    public bool Blocks(GroundPoint p, int margin)
    {
        var reach = margin + 22;
        for (var z = Cell(p.Z - reach); z <= Cell(p.Z + reach); z++)
            for (var x = Cell(p.X - reach); x <= Cell(p.X + reach); x++)
                if (_buckets.TryGetValue((x, z), out var trees))
                    foreach (var tree in trees)
                        if (p.DistanceSquared(tree.Position) < (tree.Radius + margin) * (tree.Radius + margin)) return true;
        return false;
    }
}
