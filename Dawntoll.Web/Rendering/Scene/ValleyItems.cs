using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using Dawntoll.Web.Rendering.Graphics;
using System.Numerics;

namespace Dawntoll.Web.Rendering.Scene;

public sealed partial class ValleyRenderer
{
    private void Item(ItemKind kind, Vector3 at, float yaw, float roll, float size, Vector3 travel = default, float turn = 0, int variant = 0, float pitch = 0, int dirt = 0)
    {
        var steel = new Vector3(.65f, .73f, .75f);
        var grip = new Vector3(.20f, .17f, .17f);
        void Piece(float x, float y, float z, float w, float h, float d, Vector3 color, float tilt = 0, Surface material = Surface.Metal)
        {
            var a = x * MathF.Cos(roll) - y * MathF.Sin(roll);
            var b = x * MathF.Sin(roll) + y * MathF.Cos(roll);
            var offset = new Vector3(a, b * MathF.Cos(pitch) - z * MathF.Sin(pitch), b * MathF.Sin(pitch) + z * MathF.Cos(pitch)) * size;
            var center = Rotate(offset, yaw);
            Box(at + center, new Vector3(w, h, d) * size, color, yaw, travel: travel + Rotate(offset, yaw + turn) - center, roll: roll + tilt, material: material, turn: turn, pitch: pitch, coating: dirt / 32f);
        }
        switch (kind)
        {
            case ItemKind.Dressing:
                var gauze = new Vector3(.82f, .79f, .66f);
                var marking = new Vector3(.50f, .15f, .14f);
                Piece(0, .044f, 0, .113f, .040f, .075f, gauze, material: Surface.Plain);
                Piece(0, .086f, 0, .043f, .002f, .012f, marking, material: Surface.Plain);
                Piece(0, .087f, 0, .012f, .002f, .041f, marking, material: Surface.Plain);
                break;
            case ItemKind.Meat:
                var flesh = new Vector3(.66f, .22f, .16f);
                var fat = new Vector3(.90f, .64f, .48f);
                Piece(0, .046f, 0, .112f, .035f, .138f, flesh, material: Surface.Plain);
                Piece(.065f, .052f, -.076f, .068f, .032f, .070f, flesh, .16f, Surface.Plain);
                Piece(-.104f, .047f, -.012f, .026f, .035f, .096f, fat, material: Surface.Plain);
                Piece(.008f, .078f, .027f, .069f, .006f, .012f, fat, .18f, Surface.Plain);
                break;
            case ItemKind.WallSection:
                var bounds = map.Repairs[variant - WorldInventory.RackItemCount].Bounds;
                var half = Math.Max(bounds.Right - bounds.Left, bounds.Front - bounds.Back) * .005f;
                var board = WallRepair.Height / 600f;
                for (var i = 0; i < 3; i++)
                    Piece(0, (2 * i + 1) * board, 0, half, board - .002f, .041f, Timber * (.84f + .08f * i), material: Surface.Timber);
                foreach (var side in new[] { -1, 1 })
                    Piece(side * half * .72f, 3 * board, .05f, .036f, 3 * board, .009f, Timber, material: Surface.Timber);
                break;
            case ItemKind.Wrench:
                Piece(0, .15f, 0, .028f, .23f, .017f, steel);
                Piece(0, .045f, 0, .034f, .115f, .023f, grip);
                Piece(0, .395f, 0, .075f, .032f, .028f, steel);
                Piece(-.069f, .445f, 0, .024f, .063f, .028f, steel, -.14f);
                Piece(.057f, .445f, 0, .024f, .049f, .028f, steel, .26f);
                break;
            case ItemKind.Hammer:
                var handle = new Vector3(.66f, .36f, .15f);
                var head = new Vector3(.53f, .57f, .60f);
                Piece(0, .15f, 0, .032f, .255f, .027f, handle, material: Surface.Timber);
                Piece(0, -.071f, 0, .035f, .028f, .03f, handle * .88f, material: Surface.Timber);
                Piece(0, .398f, 0, .129f, .068f, .061f, head);
                Piece(0, .398f, 0, .106f, .079f, .071f, head * 1.08f);
                foreach (var side in new[] { -1f, 1f })
                {
                    Piece(side * .127f, .398f, 0, .015f, .059f, .053f, steel);
                    Piece(side * .108f, .398f, .057f, .018f, .06f, .012f, head * 1.16f);
                }
                break;
            case ItemKind.Axe:
                var ash = new Vector3(.63f, .41f, .23f);
                Piece(0, .24f, 0, .032f, .34f, .027f, ash, .055f, Surface.Timber);
                Piece(.013f, -.062f, 0, .041f, .055f, .034f, ash * .83f, .11f, Surface.Timber);
                Piece(0, .58f, 0, .072f, .055f, .041f, Iron);
                Piece(-.104f, .55f, 0, .081f, .069f, .032f, Iron, .33f);
                Piece(-.174f, .527f, 0, .035f, .074f, .016f, steel, .18f);
                break;
            case ItemKind.Board:
                var plank = new Vector3(.63f, .43f, .26f);
                Piece(0, .28f, 0, .083f, .49f, .018f, plank, material: Surface.Timber);
                Piece(-.039f, .766f, -.004f, .041f, .024f, .014f, plank * .92f, .11f, Surface.Timber);
                break;
            case ItemKind.ScrapMetal:
                var oxidized = new Vector3(.49f, .32f, .23f);
                Piece(0, .105f, 0, .131f, .084f, .018f, oxidized, -.21f, Surface.Rust);
                Piece(-.055f, .18f, .021f, .034f, .07f, .02f, Iron, .55f);
                Piece(.076f, .16f, .027f, .035f, .105f, .026f, steel, -.48f);
                Piece(0, .093f, .028f, .072f, .015f, .017f, Iron, .35f);
                break;
            case ItemKind.Bat:
            case ItemKind.WireBat:
                var oak = new Vector3(.62f, .35f, .17f);
                Piece(0, .10f, 0, .031f, .17f, .03f, grip);
                Piece(0, -.07f, 0, .047f, .018f, .045f, oak, material: Surface.Timber);
                Piece(0, .31f, 0, .046f, .08f, .041f, oak, material: Surface.Timber);
                Piece(0, .54f, 0, .064f, .17f, .058f, oak, material: Surface.Timber);
                if (kind == ItemKind.Bat) break;
                for (var i = 0; i < 5; i++)
                {
                    var y = .41f + i * .059f;
                    Piece(0, y, -.061f, .071f, .009f, .009f, steel, .23f);
                    Piece(0, y + .016f, .061f, .07f, .009f, .009f, steel, -.23f);
                    Piece(-.066f, y, 0, .009f, .009f, .066f, steel);
                    Piece(.066f, y + .014f, 0, .009f, .009f, .066f, steel);
                    Piece(i % 2 == 0 ? .072f : -.072f, y + .022f, -.044f, .009f, .032f, .009f, steel, i % 2 == 0 ? -.63f : .63f);
                }
                break;
            case ItemKind.Part:
                var brass = new Vector3(.83f, .52f, .22f);
                if (variant % 3 == 1)
                {
                    Piece(0, .13f, 0, .105f, .125f, .075f, Iron);
                    for (var i = 0; i < 6; i++) Piece(0, .034f + i * .038f, 0, .125f, .013f, .094f, brass);
                    foreach (var x in new[] { -.065f, .065f }) Piece(x, .29f, 0, .02f, .045f, .021f, steel);
                    break;
                }
                if (variant % 3 == 2)
                {
                    Piece(0, .12f, 0, .12f, .12f, .055f, Iron, .77f);
                    for (var i = 0; i < 8; i++)
                    {
                        var angle = i * MathF.Tau / 8;
                        Piece(.14f * MathF.Sin(angle), .12f + .14f * MathF.Cos(angle), 0, .033f, .04f, .05f, steel, -angle);
                    }
                    Piece(0, .12f, -.062f, .044f, .044f, .02f, brass);
                    break;
                }
                Piece(0, .09f, 0, .15f, .12f, .09f, brass);
                Piece(0, .09f, -.095f, .077f, .071f, .011f, Iron);
                for (var i = -1; i <= 1; i++)
                    Piece(i * .092f, .22f, 0, .023f, .033f, .085f, steel);
                break;
        }
    }

    private byte[] HeldModel(Supply? item)
    {
        _instances.Clear();
        if (item != null) Item(item.Kind, Vector3.Zero, -.25f, -.24f, 1, variant: item.Id, dirt: item.Dirt);
        return InstanceBytes();
    }

    private readonly Dictionary<int, (Supply Item, Instance[] Pieces)> _resting = [];

    private Instance[] ItemPose(Supply item)
    {
        if (_resting.TryGetValue(item.Id, out var saved) && saved.Item == item) return saved.Pieces;
        var point = item.Position;
        var yaw = item.Id * .62f;
        var flat = item.Kind != ItemKind.Part || item.Id % 3 == 2;
        var pitch = flat ? MathF.PI * .5f : 0;
        if (item.Stowed) yaw = 0;
        else if (item.Flight == null && item.RoofSurface == 0)
        {
            var dx = (float)(map.GroundHeight(point.Offset(12, 0)) - map.GroundHeight(point.Offset(-12, 0))) / 24;
            var dz = (float)(map.GroundHeight(point.Offset(0, 12)) - map.GroundHeight(point.Offset(0, -12))) / 24;
            var slope = MathF.Sqrt(dx * dx + dz * dz);
            if (slope > .01f)
            {
                yaw = MathF.Atan2(dx, dz);
                pitch -= MathF.Atan(slope);
            }
        }
        var start = _instances.Count;
        var scale = item.Stowed ? (item.Kind is ItemKind.WallSection or ItemKind.Board ? .32f : .77f)
            : item.Kind is ItemKind.WallSection or ItemKind.Board ? 1 : 1.35f;
        Item(item.Kind, new(point.X * .01f, 0, point.Z * .01f), yaw, 0, scale, variant: item.Id, pitch: pitch, dirt: item.Dirt);
        var pieces = _instances.GetRange(start, _instances.Count - start).ToArray();
        _instances.RemoveRange(start, pieces.Length);
        var support = float.NegativeInfinity;
        foreach (var piece in pieces)
        {
            var rotation = Quaternion.CreateFromYawPitchRoll(piece.Shape.X, piece.Shape.Z, piece.Shape.W);
            for (var x = -1; x <= 1; x++)
                for (var y = -1; y <= 1; y++)
                    for (var z = -1; z <= 1; z++)
                    {
                        var vertex = piece.Origin + Vector3.Transform(new Vector3(x, y, z) * piece.Scale, rotation);
                        var ground = new GroundPoint((int)MathF.Round(vertex.X * 100), (int)MathF.Round(vertex.Z * 100));
                        var level = item.Stowed ? map.FreightCar.FloorHeight + RackTop * 100 :
                            item.Flight?.Elevation ?? RoofDefense.ItemElevation(map, item) ?? map.ItemSupportHeight(ground);
                        support = Math.Max(support, (float)level * .01f - vertex.Y);
                    }
        }
        for (var i = 0; i < pieces.Length; i++)
            pieces[i] = pieces[i] with { Origin = pieces[i].Origin + Vector3.UnitY * support };
        _resting[item.Id] = (item, pieces);
        return pieces;
    }

    private void LooseItem(Supply item, Supply previous)
    {
        var from = previous.Available && !previous.Stowed && previous.Kind == item.Kind ? ItemPose(previous) : ItemPose(item);
        var to = ItemPose(item);
        for (var i = 0; i < to.Length; i++)
            _instances.Add(to[i] with { Origin = from[i].Origin, Travel = to[i].Origin - from[i].Origin });
    }

    private void Rebuilding(Supply item, int fromTick, int toTick)
    {
        var repair = map.Repairs[item.Id - WorldInventory.RackItemCount];
        var socket = new Vector3(repair.Socket.X * .01f, repair.Site.FloorHeight * .01f, repair.Socket.Z * .01f);
        var yaw = repair.Across ? 0 : MathF.PI * .5f;
        if (fromTick - item.FittedAt >= WallRepair.Duration)
        {
            Item(item.Kind, socket, yaw, 0, 1, variant: item.Id);
            return;
        }
        var loose = ItemPose(item with { Available = true, FittedAt = 0 });
        var first = _instances.Count;
        Item(item.Kind, socket, yaw, 0, 1, variant: item.Id);
        float Phase(int tick)
        {
            var t = Math.Clamp((tick - item.FittedAt) / (float)WallRepair.Duration, 0, 1);
            return t * t * (3 - 2 * t);
        }
        var a = Phase(fromTick);
        var b = Phase(toTick);
        for (var i = 0; i < loose.Length; i++)
        {
            var landed = _instances[first + i];
            var angle = MathF.IEEERemainder(yaw - loose[i].Shape.X, MathF.Tau);
            Vector3 At(float t) => Vector3.Lerp(loose[i].Origin, landed.Origin, t) + Vector3.UnitY * (4 * t * (1 - t) * 1.2f);
            _instances[first + i] = landed with
            {
                Origin = At(a),
                Travel = At(b) - At(a),
                Shape = landed.Shape with { X = loose[i].Shape.X + angle * a, Z = loose[i].Shape.Z * (1 - b) },
                Finish = landed.Finish with { Y = angle * (b - a) }
            };
        }
    }
}
