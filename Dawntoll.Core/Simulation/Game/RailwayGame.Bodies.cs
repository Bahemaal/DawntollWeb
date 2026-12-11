namespace Dawntoll.Core.Simulation.Game;

public sealed partial class RailwayGame
{
    private List<FallenBody> AdvanceBodies(WorldFrame previous, List<FallenBody> bodies, List<FootSweep> steps)
    {
        var changed = new List<FallenBody>();
        for (var i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            bodies[i] = BodyDynamics.Step(body, Map, previous.Seed, steps);
            if (previous.Bodies == null || i >= previous.Bodies.Length || !ReferenceEquals(previous.Bodies[i], bodies[i])) changed.Add(bodies[i]);
        }
        return changed;
    }
}
