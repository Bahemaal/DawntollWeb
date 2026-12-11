using Dawntoll.Core.Multiplayer;

namespace Dawntoll.Core.World.Actors;

public static class ActorAppearance
{
    public static uint Seed(int actor, int worldSeed) => Callsign.IsValid(actor)
        ? Callsign.Get(actor).AppearanceSeed : unchecked((uint)(worldSeed * 31 + actor * 137));

    public static float CrewHeight(int id) => .955f + (Callsign.Get(id).AppearanceSeed >> 24) * (.09f / 255);

    public static float Height(int actor, int worldSeed)
    {
        return Callsign.IsValid(actor) ? CrewHeight(actor) : .89f + Seed(actor, worldSeed) % 13 * .018f;
    }
}
