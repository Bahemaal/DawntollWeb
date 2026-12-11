using System.Numerics;
using Dawntoll.Core.Simulation.Voyages;

namespace Dawntoll.Web.Rendering.Scene.Train;

internal sealed partial class DepartureFilm
{
    private Vector3[][]? _daylightPaths;
    private const int CameraSamples = 32;

    public void PrepareDaylight()
    {
        if (_daylightPaths != null) return;
        _daylightPaths = [ChooseDaylightPath(0), ChooseDaylightPath(1)];
    }

    private static Vector3 DaylightTrain(float time)
    {
        var start = Voyage.ShotStart(Voyage.DayShot);
        var distance = RouteDistance(start + Voyage.DayShotTicks * time) - RouteDistance(start + Voyage.DayShotTicks * .5f);
        return new(0, 1.35f, distance);
    }

    private Vector3[] ChooseDaylightPath(int cut)
    {
        var sun = map.Sky.Sun(1);
        var heading = MathF.Atan2(sun.X, sun.Z) + (cut == 0 ? -.28f : .28f);
        Vector3[] best = [];
        var bestScore = float.PositiveInfinity;
        foreach (var turn in new[] { 0f, -.3f, .3f, -.6f, .6f })
            foreach (var range in new[] { 1f, .8f, .65f })
            {
                var bearing = new Vector3(MathF.Sin(heading + turn), 0, MathF.Cos(heading + turn));
                var side = new Vector3(bearing.Z, 0, -bearing.X);
                var path = new Vector3[CameraSamples + 1];
                var lift = 0f;
                for (var i = 0; i <= CameraSamples; i++)
                {
                    var t = (float)i / CameraSamples;
                    var ease = t * t * (3 - 2 * t);
                    var train = DaylightTrain((cut + t) * .5f);
                    var eye = train - bearing * ((cut == 0 ? 64 + 5 * ease : 51 + 6 * ease) * range)
                        + side * (cut == 0 ? 7 - 14 * ease : -8 + 16 * ease) + Vector3.UnitY * ((cut == 0 ? 24 + 3 * ease : 20 + 3 * ease) * range);
                    foreach (var offset in new[] { -9.5f, 0f, 8.8f })
                        lift = Math.Max(lift, ClearanceLift(eye, train + Vector3.UnitZ * offset));
                    path[i] = eye;
                }
                var score = lift * 3 + Math.Abs(turn) * 8 + (1 - range) * 22;
                if (score >= bestScore) continue;
                bestScore = score;
                foreach (ref var point in path.AsSpan()) point.Y += lift + 2;
                best = path;
            }
        return best;
    }

    private float ClearanceLift(Vector3 eye, Vector3 target)
    {
        var steps = (int)MathF.Ceiling(Vector2.Distance(new(eye.X, eye.Z), new(target.X, target.Z)) / .65f);
        var lift = 0f;
        for (var i = 1; i <= steps; i++)
        {
            var t = (float)i / steps;
            var point = Vector3.Lerp(target, eye, t);
            var ground = (float)map.GroundHeight(new((int)(point.X * 100), (int)(point.Z * 100))) * .01f;
            lift = Math.Max(lift, (ground + .55f - point.Y) / t);
        }
        return lift;
    }

    private (Vector3 Eye, Vector3 Focus) DaylightCamera(float time)
    {
        PrepareDaylight();
        var cut = time < .5f ? 0 : 1;
        var position = Math.Clamp(time * 2 - cut, 0, 1) * CameraSamples;
        var index = Math.Min((int)position, CameraSamples - 1);
        var eye = Vector3.Lerp(_daylightPaths![cut][index], _daylightPaths[cut][index + 1], position - index);
        var train = Vector3.Normalize(DaylightTrain(time) - eye);
        var sun = map.Sky.Sun(1);
        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(train, sun), -1, 1));
        var weight = Math.Min(.43f, .35f / Math.Max(.001f, angle));
        var direction = Vector3.Normalize(Vector3.Lerp(train, sun, weight));
        return (eye, eye + direction * 65);
    }
}
