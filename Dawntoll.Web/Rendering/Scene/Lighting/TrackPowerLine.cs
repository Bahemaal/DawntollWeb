using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using Dawntoll.Web.Rendering.Graphics;

namespace Dawntoll.Web.Rendering.Scene.Lighting;

internal static class TrackPowerLine
{
    private static readonly Vector3 Cable = new(.13f, .145f, .14f);
    private static readonly Vector3 Iron = new(.27f, .30f, .29f);

    private static ValleyRenderer.Instance Part(Vector3 at, Vector3 half, Vector3 color, Surface surface, float yaw = 0, float pitch = 0) =>
        new(at, default, half, color, new(yaw, 1, pitch, 0), new((float)surface, 0));

    private static ValleyRenderer.Instance Rod(Vector3 from, Vector3 to, float radius)
    {
        var delta = to - from;
        var length = delta.Length();
        return Part((from + to) * .5f, new(radius, radius, length * .5f), Cable, Surface.Metal,
            MathF.Atan2(delta.X, delta.Z), -MathF.Asin(Math.Clamp(delta.Y / length, -1, 1)));
    }

    public static IEnumerable<ValleyRenderer.Instance> Build(ValleyMap map, Lantern[] lamps)
    {
        var poles = lamps.Where(l => !l.OnTrain).ToArray();
        foreach (var dx in new[] { -.42f, .42f })
        {
            var anchor = new Vector3(dx, .19f, 0);
            for (var i = 1; i < poles.Length; i++)
            {
                var from = poles[i - 1].Crossarm + anchor;
                var to = poles[i].Crossarm + anchor;
                var sag = Vector3.Distance(from, to) * .037f;
                var previous = from;
                for (var segment = 1; segment <= 8; segment++)
                {
                    var t = segment / 8f;
                    var next = Vector3.Lerp(from, to, t) - Vector3.UnitY * (4 * sag * t * (1 - t));
                    yield return Rod(previous, next, .022f);
                    previous = next;
                }
            }
        }

        var pole = map.Track.FeederEnd < 0 ? poles[0] : poles[^1];
        var end = Math.Sign(pole.Base.Z);
        var point = map.Track.CableHatch;
        var hatch = new Vector3(point.X * .01f, (float)map.GroundHeight(point) * .01f, point.Z * .01f);
        yield return Part(hatch, new(.68f, .13f, .76f), new(.48f, .46f, .40f), Surface.Masonry);
        yield return Part(hatch + Vector3.UnitY * .15f, new(.55f, .04f, .63f), Iron, Surface.Metal);
        for (var i = -2; i <= 2; i++)
            yield return Part(hatch + new Vector3(i * .15f, .198f, -end * .21f), new(.022f, .009f, .22f), Cable, Surface.Metal);
        foreach (var dx in new[] { -.21f, .21f })
        {
            var foot = hatch + new Vector3(dx, .19f, end * .27f);
            yield return Rod(foot, foot + Vector3.UnitY * .09f, .021f);
            var entry = hatch + new Vector3(dx, .18f, -end * .55f);
            var elbow = new Vector3(pole.Base.X + dx, pole.Base.Y + .44f, pole.Base.Z + end * .13f);
            var junction = new Vector3(elbow.X, pole.Light.Y - .27f, elbow.Z);
            yield return Rod(pole.Crossarm + new Vector3(dx * 2, .19f, 0), junction, .027f);
            yield return Rod(junction, elbow, .048f);
            yield return Rod(elbow, entry, .048f);
        }
        yield return Part(hatch + new Vector3(0, .28f, end * .27f), new(.23f, .024f, .024f), Iron, Surface.Metal);
        yield return Part(pole.Base + new Vector3(0, 1.28f, end * .11f), new(.16f, .21f, .045f), Iron, Surface.Metal);
        yield return Part(pole.Base + new Vector3(0, 1.30f, end * .16f), new(.095f, .06f, .008f), new(.84f, .60f, .18f), Surface.Plain);
    }
}
