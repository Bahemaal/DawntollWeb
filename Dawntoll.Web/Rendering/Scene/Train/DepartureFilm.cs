using Dawntoll.Core.Simulation.Game;
using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;
using Dawntoll.Core.World;

namespace Dawntoll.Web.Rendering.Scene.Train;

internal sealed partial class DepartureFilm(ValleyMap map)
{
    private readonly Dictionary<int, BoardingRun> _runs = [];
    public static int Shot(WorldFrame frame) =>
        frame.Voyage.Phase == VoyagePhase.Victory ? Voyage.ArrivalShot : Voyage.TravelShot(frame.Tick - frame.Voyage.Since);

    public static int Landscape(WorldFrame frame, int shot) => shot switch
    {
        0 => frame.Seed,
        Voyage.ArrivalShot => Voyage.RouteSeed(frame.Seed, 4),
        var index => Voyage.RouteSeed(frame.Seed, index)
    };

    public static float WheelDistance(WorldFrame frame, float tick)
    {
        var elapsed = Math.Max(0, tick - frame.Voyage.Since);
        if (frame.Voyage.Phase == VoyagePhase.Boarding) return elapsed * .018f;
        if (!frame.Voyage.Cinematic) return 0;
        if (frame.Voyage.Phase == VoyagePhase.Victory) elapsed = Voyage.TravelTicks;
        return frame.Players.Length * Voyage.BoardingTicks * .018f + RouteDistance(elapsed);
    }

    private static float RouteDistance(float ticks)
    {
        const float span = Voyage.ShotTicks, cruise = .27f;
        var acceleration = Math.Clamp(ticks / span, 0, 1);
        var braking = Math.Clamp((ticks - Voyage.ShotStart(Voyage.ArrivalShot)) / span, 0, 1);
        var cruising = Math.Clamp(ticks - span, 0, Voyage.ShotStart(Voyage.ArrivalShot) - span);
        var panorama = Math.Clamp(ticks - Voyage.ShotStart(Voyage.DayShot), 0, Voyage.DayShotTicks);
        return span * (.018f * acceleration + (cruise - .018f) * .5f * acceleration * acceleration
            + cruise * (braking - .5f * braking * braking)) + cruise * cruising + (.13f - cruise) * panorama;
    }

    public static float Distance(WorldFrame frame, float tick, int? activeShot = null)
    {
        if (!frame.Voyage.Cinematic || frame.Voyage.Phase == VoyagePhase.Boarding) return WheelDistance(frame, tick);
        if (frame.Voyage.Phase == VoyagePhase.Victory) return 0;
        var shot = activeShot ?? Shot(frame);
        if (shot == 0) return WheelDistance(frame, tick);
        var start = shot == Voyage.ArrivalShot ? Voyage.TravelTicks : Voyage.ShotStart(shot) + .5f * Voyage.ShotDuration(shot);
        return RouteDistance(tick - frame.Voyage.Since) - RouteDistance(start) + (shot == Voyage.DayShot ? 3.2f : 0);
    }

    public Vector3 Actor(WorldFrame frame, int index, float tick)
    {
        var player = frame.Players[index];
        var origin = new Vector3(player.Position.X * .01f, (float)map.WalkingHeight(player.Position) * .01f, player.Position.Z * .01f);
        var elapsed = tick - frame.Voyage.Since - index * Voyage.BoardingTicks;
        if (elapsed < 0) return origin;
        var t = Math.Clamp(elapsed / Voyage.BoardingTicks, 0, 1);
        var door = new Vector3(1.34f, .45f, -5.1f + Distance(frame, tick) + index * .17f);
        var approach = door + new Vector3(2.6f, 0, -1.7f);
        if (t < .77f)
        {
            if (!_runs.TryGetValue(index, out var run))
            {
                var endTick = frame.Voyage.Since + (index + .77f) * Voyage.BoardingTicks;
                var endpoint = approach with { Z = approach.Z - Distance(frame, tick) + Distance(frame, endTick) };
                _runs[index] = run = new(map, player.Position, endpoint);
            }
            var ground = run.Sample(t / .77f);
            var at = new Vector3(ground.X, 0, ground.Y);
            at.Y = (float)map.WalkingHeight(new((int)(at.X * 100), (int)(at.Z * 100))) * .01f;
            return at;
        }
        var leap = (t - .77f) / .23f;
        approach.Y = (float)map.WalkingHeight(new((int)(approach.X * 100), (int)(approach.Z * 100))) * .01f;
        door.X = .3f;
        return Vector3.Lerp(approach, door, leap) + Vector3.UnitY * (4 * leap * (1 - leap) * 1.48f);
    }

    public (Vector3 Eye, Vector3 Focus) Camera(WorldFrame frame, float tick, int shot)
    {
        Vector3 eye, focus;
        if (frame.Voyage.Phase == VoyagePhase.Boarding)
        {
            var time = Math.Max(0, tick - frame.Voyage.Since) / Voyage.BoardingTicks;
            var index = Math.Min((int)time, frame.Players.Length - 1);
            var t = Math.Clamp(time - index, 0, 1);
            focus = Actor(frame, index, tick) + Vector3.UnitY * 1.1f;
            var heading = Vector3.Subtract(focus, new Vector3(1, focus.Y, -5));
            if (heading.LengthSquared() < .1f) heading = Vector3.UnitZ;
            heading = Vector3.Normalize(heading);
            var side = new Vector3(heading.Z, 0, -heading.X);
            eye = focus + heading * (3.4f - 5.8f * t) + side * (3.1f + 2.2f * t) + Vector3.UnitY * (1.15f + t * 1.65f);
        }
        else
        {
            var t = frame.Voyage.Phase == VoyagePhase.Victory ? 1 : Math.Clamp((tick - frame.Voyage.Since - Voyage.ShotStart(shot)) / Voyage.ShotDuration(shot), 0, 1);
            if (shot == Voyage.DayShot) return DaylightCamera(t);
            var ease = t * t * (3 - 2 * t);
            focus = new(0, 1.35f, Distance(frame, tick, shot) + 1.4f);
            var sky = shot == 1 ? map.Sky.Moon(.05f) : map.Sky.Sun(.62f);
            var bearing = Vector3.Normalize(new(sky.X, 0, sky.Z));
            var side = new Vector3(bearing.Z, 0, -bearing.X);
            eye = shot switch
            {
                0 => focus + new Vector3(5 + 3 * ease, 1.15f + 3 * ease, 9 - 9 * ease),
                1 => focus - bearing * (15 + 2 * ease) + side * (3 - 5 * ease) + Vector3.UnitY * (2.5f + 1.6f * ease),
                2 => focus - bearing * (19 - 2 * ease) + side * (5 - 8 * ease) + Vector3.UnitY * (4 - 2 * ease),
                _ => focus + new Vector3(-7 - 4 * ease, 22 - 9 * ease, 8 - 8 * ease)
            };
            if (shot is 1 or 2) focus += bearing * 3.4f + Vector3.UnitY * (shot == 1 ? 2.6f : 1.2f);
        }
        eye.Y = Math.Max(eye.Y, (float)map.GroundHeight(new((int)(eye.X * 100), (int)(eye.Z * 100))) * .01f + 1.1f);
        return (eye, focus);
    }
}
