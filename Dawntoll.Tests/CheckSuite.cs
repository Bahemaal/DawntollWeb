using Dawntoll.Core.Simulation.Game;
using Dawntoll.Tests;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Actors;
using Dawntoll.Core.World.Landscape;
using System.Text.Json;

namespace Dawntoll.Tests;

internal static class CheckSuite
{
    public static readonly List<(string Name, Func<Task> Run)> Checks = [];

    public static void Check(string name, Action run) => Checks.Add((name, () => { run(); return Task.CompletedTask; }));
    public static void Assert(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
    public static int HeadingToward(GroundPoint from, GroundPoint to) =>
        ((int)Math.Round(Math.Atan2(to.X - from.X, to.Z - from.Z) * 180 / Math.PI) + 360) % 360;
    public static void Reject(string code, Action run)
    {
        try { run(); }
        catch (ConnectionException error) { Assert(error.Code == code, $"Expected {code}, got {error.Code}"); return; }
        throw new Exception($"Expected {code}");
    }

    public static async Task RejectAsync(string code, Func<Task> run)
    {
        try { await run(); }
        catch (ConnectionException error) { Assert(error.Code == code, $"Expected {code}, got {error.Code}"); return; }
        throw new Exception($"Expected {code}");
    }
}
