using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.World.Actors;

public readonly record struct DeerAppearance(float Coat, float RackWidth, float RackHeight, int Tines)
{
    public static DeerAppearance[] Herd(int seed, WildAnimal[] animals)
    {
        var deer = animals.Where(a => a.Kind == AnimalKind.Deer).Select(a => a.Id).ToArray();
        var looks = new DeerAppearance[animals.Length];
        var random = new Random(seed ^ 0x645C71);
        random.Shuffle(deer);
        var bare = deer.Length > 1 ? random.Next(1, deer.Length) : 0;
        for (var i = 0; i < deer.Length; i++)
        {
            var coat = .83f + random.NextSingle() * .28f;
            if (i < bare)
            {
                looks[deer[i]] = new(coat, 0, 0, 0);
                continue;
            }
            var maturity = (i - bare + random.NextSingle()) / (deer.Length - bare);
            looks[deer[i]] = new(coat, .49f + .82f * maturity,
                .56f + .59f * maturity + .11f * random.NextSingle(), 2 + (int)(3 * maturity));
        }
        return looks;
    }
}
