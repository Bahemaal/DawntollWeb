using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation.Defense;
using System.Numerics;
using System.Runtime.InteropServices;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Actors;
using Dawntoll.Web.Rendering.Graphics;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering.Scene.Lighting;

internal static class CandleScene
{
    private const int LightStride = 10;
    private enum LightSpace { World, Train, Hand }
    private readonly record struct Burn(float Height, float Melt, float Flame)
    {
        public static Burn At(int tick, int dawn, int id)
        {
            var duration = dawn * (.705f + (id % 7) * .006f);
            var melt = Math.Clamp(tick / duration, 0, 1);
            var remaining = 1 - melt;
            return new(.039f + (.30f + (id % 3) * .035f) * remaining, melt, Math.Clamp(remaining * 14, 0, 1));
        }
    }

    private static Vector3 Base(ValleyMap map, Supply item, WorldFrame frame)
    {
        if (item.Carrier != 0 && Array.Find(frame.Players, p => p.Id == item.Carrier) is { } owner)
        {
            var angle = owner.Heading * MathF.PI / 180;
            var size = ActorAppearance.CrewHeight(owner.Id);
            return new(owner.Position.X * .01f + (.28f * MathF.Cos(angle) + .38f * MathF.Sin(angle)) * size,
                (float)(map.WalkingHeight(owner.Position) + owner.Lift) * .01f + .99f * size,
                owner.Position.Z * .01f + (.38f * MathF.Cos(angle) - .28f * MathF.Sin(angle)) * size);
        }
        var level = item.Stowed ? map.FreightCar.FloorHeight + ValleyRenderer.RackTop * 100
            : item.Flight?.Elevation ?? RoofDefense.ItemElevation(map, item) ?? map.ItemSupportHeight(item.Position);
        return new(item.Position.X * .01f, (float)level * .01f, item.Position.Z * .01f);
    }

    public static void Upload(IJSInProcessObjectReference gpu, ValleyMap map, Lantern[] lamps, int local, WorldFrame start, WorldFrame end)
    {
        var lights = new List<float>();
        var world = new List<ValleyRenderer.Instance>();
        var freight = new List<ValleyRenderer.Instance>();
        var hand = new List<ValleyRenderer.Instance>();
        void Light(Vector3 from, Vector3 to, float radius, float power, LightSpace space, float flameHeight = 0)
        {
            var travel = to - from;
            lights.AddRange([from.X, from.Y, from.Z, travel.X, travel.Y, travel.Z, radius, power, (float)space, flameHeight]);
        }
        foreach (var lamp in lamps)
            if (lamp.Powered) Light(lamp.Light, lamp.Light, 11, 45, lamp.OnTrain ? LightSpace.Train : LightSpace.World);
        foreach (var item in end.Supplies.Where(s => s.Kind == ItemKind.Candle))
        {
            var before = Array.Find(start.Supplies, s => s.Id == item.Id) ?? item;
            var a = Base(map, before, start);
            var b = Base(map, item, end);
            var burn = Burn.At(end.Tick - end.Voyage.Arrival, end.Voyage.SunriseAt(end.Layout) - end.Voyage.Arrival, item.Id);
            var rolling = item.Carrier == 0 && item.Flight == null && map.Shelters.Any(s => s.IsRailcar && s.Bounds.Contains(item.Position));
            var mine = local != 0 && item.Carrier == local;
            var origin = mine ? Vector3.Zero : a;
            var travel = mine ? Vector3.Zero : b - a;
            var parts = mine ? hand : rolling ? freight : world;
            var candleYaw = item.Id * 2.39f;
            var lightIndex = lights.Count / LightStride;
            void Piece(Vector3 offset, Vector3 half, Vector3 color, Surface surface, float taper = 1, float yaw = 0)
            {
                parts.Add(new(origin + offset, travel, half, color, new(yaw, taper, 0, 0), new((float)surface, surface == Surface.Flame ? lightIndex : 0)));
            }
            var brass = new Vector3(.54f, .35f, .17f);
            var wax = new Vector3(.90f, .77f, .54f);
            Piece(new(0, .019f, 0), new(.16f, .019f, .15f), brass, Surface.Metal);
            Piece(new(.133f, .036f, 0), new(.066f, .021f, .046f), brass, Surface.Metal);
            var top = .036f + burn.Height;
            Piece(new(0, .036f + burn.Height * .5f, 0), new(.059f, burn.Height * .5f, .061f), wax, Surface.CandlePillar, .96f, candleYaw);
            for (var i = 0; i < 5; i++)
            {
                var angle = candleYaw + i * 2.4f;
                var side = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                var spread = .021f + .053f * MathF.Sqrt(burn.Melt);
                Piece(side * (.018f + spread * .58f) + Vector3.UnitY * (.037f + i * .0008f),
                    new(spread, .009f + .009f * burn.Melt, spread * .68f), wax, Surface.Wax, 1, -angle);
                var drip = burn.Height * (.12f + .21f * (1 + MathF.Sin(angle))) * Math.Min(1, burn.Melt * 8);
                Piece(side * .049f + Vector3.UnitY * (top - .019f - drip * .5f), new(.015f, .018f + drip * .5f, .014f), wax, Surface.Wax);
            }
            Piece(new(0, top + .011f, 0), new(.006f, .021f, .006f), new(.14f, .095f, .07f), Surface.Plain);
            var h = .054f * burn.Flame;
            var flameCenter = new Vector3(0, top + .024f + h, 0);
            if (h > 0)
                Piece(flameCenter, new(.025f * burn.Flame, h, .023f * burn.Flame), new(1, .70f, .32f), Surface.Flame, .22f);
            Light(origin + flameCenter, origin + travel + flameCenter, 7, 12 * burn.Flame,
                mine ? LightSpace.Hand : rolling ? LightSpace.Train : LightSpace.World, h);
        }
        gpu.InvokeVoid("lamplight", lights.ToArray(), MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(world)).ToArray(),
            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(hand)).ToArray(), MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(freight)).ToArray());
    }
}
