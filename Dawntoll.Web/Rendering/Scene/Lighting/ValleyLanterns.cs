using Dawntoll.Core.Simulation.Game;
using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using Dawntoll.Web.Rendering.Graphics;

namespace Dawntoll.Web.Rendering.Scene.Lighting;

internal sealed record Lantern(Vector3 Base, Vector3 Light, bool OnTrain, bool Powered = true)
{
    public Vector3 Crossarm => new(Base.X, Light.Y + .59f, Base.Z);
    public IEnumerable<ValleyRenderer.Instance> Housing()
    {
        var wood = new Vector3(.38f, .26f, .16f);
        var iron = new Vector3(.21f, .19f, .15f);
        ValleyRenderer.Instance Part(Vector3 at, Vector3 half, Surface surface, Vector3 color, float taper = 1) =>
            new(at, default, half, color, new(0, taper, 0, 0), new((float)surface, 0));
        var top = Light.Y + .38f;
        var arm = new Vector3(Light.X - Base.X, 0, Light.Z - Base.Z);
        var upright = (top - Base.Y) * .5f;
        var thickness = OnTrain ? .046f : .095f;
        yield return Part(Base + Vector3.UnitY * upright, new(thickness, upright, thickness), OnTrain ? Surface.Metal : Surface.Timber, OnTrain ? iron : wood);
        yield return Part(Base + arm * .5f + Vector3.UnitY * (top - Base.Y), Vector3.Abs(arm) * .5f + new Vector3(.055f, .05f, .055f), Surface.Metal, iron);
        yield return Part(Light + Vector3.UnitY * .26f, new(.035f, .09f, .035f), Surface.Metal, iron);
        yield return Part(Light + Vector3.UnitY * .18f, new(.18f, .055f, .18f), Surface.Metal, iron, .56f);
        yield return Part(Light - Vector3.UnitY * .136f, new(.09f, .026f, .09f), Surface.Metal, iron);
        yield return Part(Light, new(.085f, .11f, .085f), Powered ? Surface.LanternGlass : Surface.Metal,
            Powered ? new(1, .75f, .39f) : new(.23f, .25f, .22f), .86f);
        if (!OnTrain)
        {
            yield return Part(Crossarm - Vector3.UnitY * .14f, new(.09f, .20f, .09f), Surface.Timber, wood);
            yield return Part(Crossarm, new(.56f, .055f, .065f), Surface.Timber, wood);
            foreach (var dx in new[] { -.42f, .42f })
                yield return Part(Crossarm + new Vector3(dx, .105f, 0), new(.07f, .09f, .07f), Surface.Plain, new(.61f, .65f, .56f), .78f);
        }
        for (var i = 0; i < 4; i++)
            yield return Part(Light + new Vector3((i % 2 * 2 - 1) * .116f, 0, (i / 2 * 2 - 1) * .116f), new(.011f, .15f, .011f), Surface.Metal, iron);
    }
}

internal static class ValleyLanterns
{
    public static Lantern[] Place(ValleyMap map, int seed)
    {
        var lamps = new List<Lantern>();
        var cars = map.Shelters.Where(s => s.IsRailcar).OrderBy(s => s.Center.Z).ToArray();
        foreach (var (car, end) in new[] { (cars[0], -1), (cars[^1], 1) })
        {
            var z = (end < 0 ? car.Bounds.Back : car.Bounds.Front) * .01f;
            var mount = new Vector3(car.Bounds.Right * .01f - .23f, car.FloorHeight * .01f, z - end * .12f);
            lamps.Add(new(mount, mount + new Vector3(0, 1.81f, end * .56f), true));
        }
        var random = new Random(seed ^ 0x5ca7);
        var side = map.Track.FeederSide;
        const int spans = 9;
        var broken = random.Next(spans + 1);
        var working = (broken + 4) % (spans + 1);
        for (var i = 0; i <= spans; i++)
        {
            var z = (2 * i - spans) * RailLine.LastPoleZ / spans;
            if (i > 0 && i < spans) z += random.Next(-130, 131);
            var p = i == 0 || i == spans ? map.Track.TerminalPole(Math.Sign(z)) : new GroundPoint((int)map.Track.Center(z) + side * random.Next(365, 405), z);
            var foot = new Vector3(p.X * .01f, (float)map.GroundHeight(p) * .01f - .05f, p.Z * .01f);
            var powered = random.NextSingle() < .65f;
            lamps.Add(new(foot, foot + new Vector3(-side * .65f, 3.95f + random.NextSingle() * .45f, 0), false,
                i == working || i != broken && powered));
        }
        return lamps.ToArray();
    }
}
