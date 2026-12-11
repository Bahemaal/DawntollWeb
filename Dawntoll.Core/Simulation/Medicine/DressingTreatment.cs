using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation.Defense;

namespace Dawntoll.Core.Simulation.Medicine;

internal static class DressingTreatment
{
    public static void Advance(PlayerState[] players, Supply[] supplies, SurveyDrone drone, int tick)
    {
        for (var i = 0; i < players.Length; i++)
        {
            var player = players[i];
            if (player.DressingReadyTick == 0) continue;
            if (player.Health == 0 || drone.Pilot == player.Id ||
                player.Roof is { Travel: not (RoofTravel.Deck or RoofTravel.Awning) } ||
                WorldInventory.Held(supplies, player.Id) is not { Kind: ItemKind.Dressing } dressing)
                players[i] = player with { DressingReadyTick = 0 };
            else if (tick >= player.DressingReadyTick)
            {
                supplies[Array.IndexOf(supplies, dressing)] = dressing with { Carrier = 0 };
                players[i] = player with { Health = Math.Min(3, player.Health + 1), DressingReadyTick = 0 };
            }
        }
    }
}
