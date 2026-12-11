using Dawntoll.Core.Simulation.Game;
using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;

namespace Dawntoll.Web.Rendering.Scene.Train;

internal sealed partial class DepartureFilm
{
    private readonly Dictionary<int, BoardingRun> _companionRuns = [];

    public Vector3 Companion(WorldFrame frame, WildAnimal animal, float tick, int shot)
    {
        var index = 0;
        foreach (var dog in frame.Life!.Animals)
        {
            if (dog.Id == animal.Id) break;
            if (dog.Owner != 0 && dog.Health > 0) index++;
        }
        var side = index % 2 == 0 ? -1 : 1;
        var destination = new Vector3(side * (3.3f + index / 6 * .9f), 0,
            Distance(frame, tick, shot) - 5.8f - index / 2 * 1.3f);

        if (frame.Voyage.Phase == VoyagePhase.Boarding)
        {
            var elapsed = Math.Clamp((tick - frame.Voyage.Since) / Voyage.BoardingTicks, 0, 1);
            if (elapsed < 1)
            {
                if (!_companionRuns.TryGetValue(animal.Id, out var run))
                {
                    var end = destination with
                    {
                        Z = destination.Z - Distance(frame, tick, shot) +
                            Distance(frame, frame.Voyage.Since + Voyage.BoardingTicks, shot)
                    };
                    _companionRuns[animal.Id] = run = new(map, animal.Position, end);
                }
                var point = run.Sample(elapsed);
                destination = new(point.X, 0, point.Y);
            }
        }

        destination.Y = (float)map.WalkingHeight(new((int)(destination.X * 100), (int)(destination.Z * 100))) * .01f;
        return destination;
    }
}
