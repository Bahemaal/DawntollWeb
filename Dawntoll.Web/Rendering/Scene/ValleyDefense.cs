using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World.Defense;
using Dawntoll.Core.Simulation.Defense;
using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using Dawntoll.Web.Rendering.Graphics;

namespace Dawntoll.Web.Rendering.Scene;

public sealed partial class ValleyRenderer
{
    private static readonly Vector3 Bracket = new(.48f, .33f, .21f);
    private static readonly Vector3 FadedPaint = new(.64f, .43f, .20f);

    private static Vector3 At(GroundPoint point, float height) => new(point.X * .01f, height, point.Z * .01f);

    private static DefenseJob? Work(RenderInterval interval, int player)
    {
        var job = interval.End.Defense?.Jobs.FirstOrDefault(job => job.PlayerId == player)
            ?? interval.Start.Defense?.Jobs.FirstOrDefault(job => job.PlayerId == player);
        return job != null && interval.Tick >= job.Started && interval.Tick < job.Ends ? job : null;
    }

    private static float WorkStroke(DefenseJob job, float tick)
    {
        var duration = Math.Max(1, job.Ends - job.Started);
        var phase = Math.Clamp((tick - job.Started) / duration, 0, 1);
        var strokes = job.Work == DefenseWork.SalvageMetal ? 1 : 2;
        return MathF.Pow(MathF.Sin(MathF.PI * phase * strokes), 2);
    }

    private void GroundDefense(WorldFrame frame)
    {
        if (map.Defense is not { } layout || frame.Defense is not { } state) return;
        for (var i = 0; i < layout.Logs.Length; i++) FallenLog(layout.Logs[i], i, state.Harvested[i]);
        for (var i = 0; i < layout.Machines.Length; i++) ScrapMachine(layout.Machines[i], i, state.Salvaged[i]);
        foreach (var socket in layout.Sockets)
        {
            var site = map.Shelters[socket.SiteId];
            var barrier = state.Barricades[socket.Id];
            var center = At(socket.Position, site.FloorHeight * .01f);
            var width = (socket.Bounds.Right - socket.Bounds.Left) * .005f;
            foreach (var side in new[] { -1f, 1f })
            {
                var edge = center + new Vector3(side * (width + .035f), .88f, 0);
                Box(edge, new(.061f, .88f, .104f), Bracket, material: Surface.Timber);
                Box(edge + new Vector3(0, .22f, -.111f), new(.066f, .053f, .009f), FadedPaint, material: Surface.Rust);
            }
            if (barrier.Wood > 0) PlankedOpening(center, width, barrier);
            if (barrier.BoardId != 0 && Array.Find(frame.Supplies, item => item.Id == barrier.BoardId) is { } board)
                Box(Position(board.Position) + new Vector3(.16f, .043f, 0), new(.105f, .034f, .54f), Timber * 1.35f, .48f, material: Surface.Timber);
            if (barrier.ScrapId != 0 && Array.Find(frame.Supplies, item => item.Id == barrier.ScrapId) is { } scrap)
                Item(ItemKind.ScrapMetal, Position(scrap.Position) + new Vector3(.43f, .08f, -.12f), .37f, 0, .92f, pitch: MathF.PI * .5f);
        }
    }

    private void FallenLog(GroundPoint point, int id, bool harvested)
    {
        var baseAt = Position(point);
        var yaw = id * 1.97f;
        var radius = harvested ? .125f : .23f;
        var half = harvested ? .33f : 1.15f;
        var wood = new Vector3(.63f, .44f, .26f);
        var bark = new Vector3(.36f, .25f, .19f);
        for (var face = 0; face < 4; face++)
        {
            var roll = face * MathF.PI * .25f;
            Box(baseAt + new Vector3(0, radius, 0), new(radius * .72f, radius * .92f, half), bark * (.91f + .08f * face), yaw,
                roll: roll, material: Surface.Bark);
        }
        foreach (var side in new[] { -1f, 1f })
        {
            var tip = baseAt + Rotate(new Vector3(0, radius, side * (half + .004f)), yaw);
            Box(tip, new(radius * .63f, radius * .65f, .012f), wood, yaw, roll: .24f, material: Surface.Timber);
            Box(tip + Rotate(new Vector3(0, 0, side * .016f), yaw), new(radius * .29f, radius * .31f, .006f), wood * .74f, yaw,
                roll: .64f, material: Surface.Timber);
        }
        if (!harvested)
            Box(baseAt + Rotate(new Vector3(.12f, .33f, -.29f), yaw), new(.095f, .27f, .091f), bark, yaw, roll: -.48f, material: Surface.Bark);
    }

    private void ScrapMachine(GroundPoint point, int id, bool salvaged)
    {
        var origin = Position(point);
        var yaw = id * .91f;
        var rust = new Vector3(.49f, .31f, .21f);
        void Piece(Vector3 offset, Vector3 half, Vector3 color, Surface surface, float roll = 0)
            => Box(origin + Rotate(offset, yaw), half, color, yaw, roll: roll, material: surface);
        Piece(new(0, .11f, 0), new(.66f, .112f, .44f), Iron, Surface.Rust);
        Piece(new(-.32f, .32f, 0), new(.11f, .24f, .32f), rust, Surface.Rust);
        Piece(new(.4f, .26f, .03f), new(.16f, .18f, .31f), rust * .85f, Surface.Rust);
        if (salvaged) return;
        Piece(new(-.08f, .50f, 0), new(.33f, .29f, .30f), rust, Surface.Rust);
        Piece(new(-.08f, .80f, .05f), new(.32f, .025f, .24f), rust * 1.15f, Surface.Rust);
        Piece(new(.23f, .58f, .02f), new(.26f, .07f, .075f), Iron, Surface.Metal);
        for (var i = 0; i < 4; i++)
        {
            Piece(new(.45f, .58f, .02f), new(.033f, .185f, .13f), Iron, Surface.Metal, i * MathF.PI * .25f);
            Piece(new(-.22f + i * .095f, .65f, -.305f), new(.017f, .087f, .011f), Iron, Surface.Metal);
        }
        Piece(new(-.30f, .58f, -.327f), new(.043f, .035f, .023f), FadedPaint, Surface.Rust);
    }

    private void PlankedOpening(Vector3 origin, float width, BarricadeState barrier)
    {
        var wear = 1 - barrier.Wood / (float)DefenseRules.WoodHealth;
        for (var i = 0; i < 5; i++)
        {
            var level = .17f + i * .348f;
            var plank = Timber * (1.15f + (i % 3) * .10f - wear * .14f);
            var lean = ((i & 1) == 0 ? 1 : -1) * wear * .031f;
            Box(origin + new Vector3(0, level, 0), new(width + .015f, .154f, .056f), plank, roll: lean, material: Surface.Timber);
            for (var side = -1; side <= 1; side += 2)
            {
                Box(origin + new Vector3(side * width * .76f, level + .015f, -.061f), new(.012f, .012f, .006f), Iron, material: Surface.Metal);
                if (wear > .25f && i % 3 != 0)
                {
                    var crack = origin + new Vector3(side * width * .37f, level - .036f, -.059f);
                    Box(crack, new(.13f + .13f * wear, .008f, .004f), Timber * .32f, roll: side * .19f, material: Surface.Timber);
                    Box(crack + new Vector3(-side * .076f, .022f, 0), new(.07f, .006f, .004f), Timber * .38f, roll: -side * .52f, material: Surface.Timber);
                }
            }
        }
        if (barrier.Metal <= 0) return;
        var bent = 1 - barrier.Metal / (float)DefenseRules.MetalHealth;
        var metal = new Vector3(.55f, .52f, .45f) * (.95f - bent * .2f);
        for (var side = -1; side <= 1; side += 2)
        {
            var fastening = origin + new Vector3(side * width * .45f, .86f, -.105f);
            Box(fastening, new(.094f, .65f, .040f), metal, roll: side * (.35f + bent * .36f), material: Surface.Rust);
            Box(fastening - new Vector3(-side * .21f, .54f, 0), new(.025f, .025f, .031f), Iron, material: Surface.Metal);
            Box(fastening + new Vector3(-side * .21f, .54f, -.018f), new(.025f, .025f, .031f), Iron, material: Surface.Metal);
        }
    }

    private static Footprint Hatch(RoofSite roof) => new(roof.Ladder.X - 43, roof.Ladder.Z - 43, roof.Ladder.X + 43, roof.Ladder.Z + 43);

    private static IEnumerable<Footprint> CutOpening(Footprint surface, Footprint gap)
    {
        if (!surface.Overlaps(gap))
        {
            yield return surface;
            yield break;
        }
        var overlap = new Footprint(Math.Max(surface.Left, gap.Left), Math.Max(surface.Back, gap.Back),
            Math.Min(surface.Right, gap.Right), Math.Min(surface.Front, gap.Front));
        if (surface.Left < overlap.Left) yield return surface with { Right = overlap.Left };
        if (surface.Right > overlap.Right) yield return surface with { Left = overlap.Right };
        if (surface.Back < overlap.Back) yield return surface with { Left = overlap.Left, Right = overlap.Right, Front = overlap.Back };
        if (surface.Front > overlap.Front) yield return surface with { Left = overlap.Left, Right = overlap.Right, Back = overlap.Front };
    }

    private void RoofPlatforms(RoofSite roof)
    {
        var floor = roof.Shelter.FloorHeight * .01f;
        var deckHeight = floor + roof.Height * .01f;
        var awningHeight = floor + roof.AwningHeight * .01f;
        void Platform(Footprint platform, float height, Surface surface)
        {
            for (var x = platform.Left; x < platform.Right; x += 34)
            {
                var limit = Math.Min(x + 34, platform.Right);
                var center = new Vector3((x + limit) * .005f, height - .072f, (platform.Back + platform.Front) * .005f);
                Box(center, new(Math.Max(.002f, (limit - x) * .005f - .003f), .072f, (platform.Front - platform.Back) * .005f),
                    Timber * (1.06f + MathF.Abs(MathF.Sin(x)) * .23f), material: surface);
            }
        }
        foreach (var part in CutOpening(roof.Deck, Hatch(roof))) Platform(part, deckHeight, Surface.Timber);
        Platform(roof.Awning, awningHeight, Surface.Timber);
        var ladder = At(roof.Ladder, floor);
        var rise = roof.Height * .01f;
        foreach (var side in new[] { -1f, 1f })
        {
            Box(ladder + new Vector3(side * .31f, (rise + .5f) * .5f, -.20f), new(.049f, (rise + .5f) * .5f, .054f), Bracket, material: Surface.Timber);
            Box(At(roof.AwningLanding, awningHeight * .5f) + new Vector3(side * .79f, 0, .60f),
                new(.068f, awningHeight * .5f, .069f), Bracket, material: Surface.Timber);
        }
        for (var y = .28f; y < rise + .14f; y += .28f)
            Box(ladder + new Vector3(0, y, -.211f), new(.31f, .027f, .035f), FadedPaint, material: Surface.Rust);
        foreach (var point in new[] { roof.RoofEdge, roof.Escape })
        {
            var height = point == roof.RoofEdge ? deckHeight : awningHeight;
            var origin = At(point, height + .015f);
            Box(origin + new Vector3(0, 0, -.07f), new(.39f, .014f, .072f), FadedPaint, material: Surface.Timber);
            for (var i = -2; i <= 2; i++)
                Box(origin + new Vector3(i * .15f, .015f, -.07f), new(.015f, .005f, .070f), Iron, .32f);
        }
    }

    private void RoofCannons(WorldFrame frame, WorldFrame start)
    {
        if (frame.Cannons is not { } cannons) return;
        foreach (var roof in RoofDefense.Sites(map))
        {
            if (Array.Find(cannons, state => state.Site == roof.Id) is not { } cannon) continue;
            var old = Array.Find(start.Cannons ?? [], state => state.Site == roof.Id) ?? cannon;
            var origin = At(roof.Cannon, (roof.Shelter.FloorHeight + roof.Height) * .01f);
            var steel = cannon.Repaired ? new Vector3(.35f, .40f, .38f) : new Vector3(.44f, .29f, .20f);
            var material = cannon.Repaired ? Surface.Metal : Surface.Rust;
            Box(origin + new Vector3(0, .085f, 0), new(.45f, .085f, .47f), Iron, material: Surface.Metal);
            Box(origin + new Vector3(0, .38f, 0), new(.18f, .30f, .195f), steel, material: material);
            Box(origin + new Vector3(0, .64f, 0), new(.29f, .093f, .27f), Iron, material: Surface.Metal);
            var yaw = old.Heading * MathF.PI / 180;
            var turn = MathF.IEEERemainder((cannon.Heading - old.Heading) * MathF.PI / 180, MathF.Tau);
            var pitch = -cannon.Pitch * MathF.PI / 180;
            var length = cannon.Repaired ? 1.34f : 1.06f;
            var pivot = origin + Vector3.UnitY * .77f;
            Vector3 BarrelPoint(float at) => new(0, -MathF.Sin(pitch) * at, MathF.Cos(pitch) * at);
            void Barrel(float distance, Vector3 half, Vector3 color, Surface surface)
            {
                var offset = BarrelPoint(distance);
                var before = Rotate(offset, yaw);
                Box(pivot + before, half, color, yaw, travel: Rotate(offset, yaw + turn) - before, material: surface, turn: turn, pitch: pitch);
            }
            Barrel(length * .32f, new(.103f, .092f, length * .68f), steel, material);
            Barrel(length * .25f, new(.148f, .126f, .13f), steel * .83f, material);
            Barrel(length, new(.149f, .132f, .099f), steel * 1.12f, material);
            Barrel(length + .101f, new(.092f, .077f, .006f), Iron * .43f, Surface.Plain);
            if (!cannon.Repaired)
                for (var i = 0; i < cannon.Material; i++)
                    Item(ItemKind.ScrapMetal, origin + new Vector3(.47f + .12f * i, .075f, .35f - i * .18f), i * .72f, 0, .74f, pitch: MathF.PI * .5f);
            if (cannon.LastShot == 0 || frame.Tick - cannon.LastShot > 6) continue;
            if (frame.Tick - cannon.LastShot < 3)
                Barrel(length + .26f, new(.13f, .13f, .25f), new(1, .70f, .25f), Surface.Plain);
            var hit = Position(cannon.Impact);
            var age = Math.Max(0, frame.Tick - cannon.LastShot) * .1f;
            for (var i = 0; i < 9; i++)
            {
                var heading = i * MathF.Tau / 9;
                var puff = new Vector3(MathF.Sin(heading) * (age + .08f), age * .52f, MathF.Cos(heading) * (age + .08f));
                Box(hit + puff, new Vector3(.06f, .065f, .08f) * (1 + age), new Vector3(.71f, .55f, .41f) * (.96f - age), heading, roll: age * 2);
            }
        }
    }
}
