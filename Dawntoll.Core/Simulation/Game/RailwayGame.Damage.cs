using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Game;

public sealed partial class RailwayGame
{
    private sealed class FieldDamage(ValleyMap map, WorldFrame previous, PlayerState[] players, Walker[] walkers,
        Supply[] supplies, List<FallenBody> bodies, int tick, Dictionary<int, PlayerOrder> orders)
    {
        public void Fall(int actor, GroundPoint p, int lift, int heading, GroundPoint striker)
        {
            var body = BodyDynamics.Create(bodies.Count, actor, tick, previous.Seed, p, ((float)map.WalkingHeight(p) + lift) * .01f, heading, new(p.X - striker.X, p.Z - striker.Z));
            bodies.Add(actor < 0 ? body with { Wire = Array.Find(walkers, w => w.Id == ~actor)?.BarbedWire } : body);
        }
        public void HitPlayer(PlayerState target, GroundPoint striker, int damage)
        {
            if (tick - target.LastHitTick < HitProtectionTicks) return;
            var health = Math.Max(0, target.Health - damage);
            players[Array.IndexOf(players, target)] = target with
            {
                Health = health,
                LastHitTick = tick,
                Quarry = health == 0 ? null : target.Quarry,
                SwingItem = health == 0 ? null : target.SwingItem,
                DressingReadyTick = 0
            };
            if (health > 0) return;
            Fall(target.Id, target.Position, target.Lift, target.Heading, striker);
            orders.Remove(target.Id);
            if (!RoofDefense.DropHeld(map, target, supplies) && WorldInventory.Held(supplies, target.Id) is { } held)
                supplies[Array.IndexOf(supplies, held)] = held with
                {
                    Position = target.Position,
                    Carrier = 0,
                    Available = true,
                    Flight = new((int)map.WalkingHeight(target.Position) + target.Lift + 96, 0, 0, 0)
                };
        }
        public void HitWalker(Walker target, int damage, GroundPoint striker)
        {
            var health = Math.Max(0, target.Health - damage);
            walkers[Array.IndexOf(walkers, target)] = target with { Health = health, HitTick = tick, Attack = null };
            if (health == 0) Fall(~target.Id, target.Position, target.Lift, target.Heading, striker);
        }
    }
}
