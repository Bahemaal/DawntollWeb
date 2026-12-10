using Dawntoll.Core.Simulation;
using System.Numerics;

namespace Dawntoll.Web.Rendering.Scene;

public sealed partial class ValleyRenderer
{
    private void Wildlife(ValleyLife life, ValleyLife previous, int tick)
    {
        foreach (var animal in life.Animals)
        {
            if (animal.Harvested) continue;
            var old = previous.Animals[animal.Id];
            var from = Position(old.Position);
            var travel = Position(animal.Position) - from;
            var yaw = animal.Heading * MathF.PI / 180;
            var (height, halfWidth, halfLength, fur) = animal.Kind switch
            {
                AnimalKind.Deer => (.79f, .19f, .43f, new Vector3(.61f, .39f, .24f)),
                AnimalKind.Bear => (.73f, .34f, .54f, new Vector3(.38f, .24f, .16f)),
                AnimalKind.Wolf => (.47f, .17f, .34f, new Vector3(.45f, .49f, .49f)),
                _ => (.24f, .13f, .22f, new Vector3(.48f, .40f, .33f))
            };
            if (animal.LastHitTick > 0 && tick - animal.LastHitTick < 3)
                fur = Vector3.Lerp(fur, new(.76f, .29f, .20f), .45f);
            var pale = animal.Kind == AnimalKind.Bear ? new Vector3(.57f, .38f, .25f) : new(.75f, .70f, .61f);
            var dark = new Vector3(.18f, .14f, .12f);
            var alive = animal.Health > 0;
            var hare = animal.Kind == AnimalKind.Hare;
            var deer = animal.Kind == AnimalKind.Deer;
            var bear = animal.Kind == AnimalKind.Bear;
            var headHeight = height + (deer ? .46f : bear ? .20f : .10f);
            var headDepth = halfLength - .04f;
            var headWidth = bear ? .18f : deer ? .12f : .10f;
            if (alive && animal.LastAttackTick > 0 && tick - animal.LastAttackTick < 3)
            {
                headHeight -= .06f;
                headDepth += .08f;
            }
            void Piece(Vector3 center, Vector3 size, Vector3 color, float pitch = 0)
            {
                if (!alive) center = new(center.Y - height, -center.X + halfWidth, center.Z);
                Box(from + Rotate(center, yaw), size, color, yaw, travel: travel, pitch: pitch,
                    roll: alive ? 0 : MathF.PI / 2);
            }

            Piece(new(0, height, -.06f), new(halfWidth, bear ? .32f : deer ? .22f : .15f, halfLength), fur);
            if (deer || bear)
                Piece(new(0, (height + headHeight) / 2, headDepth - .15f),
                    deer ? new(.103f, .30f, .14f) : new(.26f, .27f, .28f), fur, .30f);
            Piece(new(0, headHeight, headDepth), new(headWidth, headWidth * .92f, headWidth * 1.24f), fur);
            Piece(new(0, headHeight - .042f, headDepth + headWidth), new(headWidth * .68f, headWidth * .54f, headWidth * .84f), pale);
            Piece(new(0, headHeight - .022f, headDepth + headWidth * 1.86f), new(.037f, .027f, .023f), dark);
            for (var side = -1; side <= 1; side += 2)
            {
                Piece(new(side * headWidth * .86f, headHeight + .046f, headDepth + headWidth * .72f), new(.026f, .022f, .023f), dark);
                Piece(new(side * headWidth * .77f, headHeight + (hare ? .22f : headWidth), headDepth - .045f),
                    hare ? new(.039f, .14f, .042f) : bear ? new(.067f, .064f, .044f) : new(.056f, .085f, .045f), fur, -.15f);
                if (deer && alive)
                {
                    Piece(new(side * .069f, headHeight + .225f, headDepth - .03f), new(.024f, .155f, .026f), pale, -.35f);
                    Piece(new(side * .069f, headHeight + .23f, headDepth + .06f), new(.022f, .089f, .023f), pale, -.8f);
                }
                for (var end = -1; end <= 1; end += 2)
                {
                    var stride = travel.LengthSquared() > .0001f && alive ? MathF.Sin(tick * .9f + animal.Id) * side * end : 0;
                    Piece(new(side * halfWidth * .74f, height * .38f, end * halfLength * .70f + stride * .06f),
                        new(bear ? .106f : .047f, height * .41f, bear ? .109f : .059f), hare || bear ? fur : dark, stride * .36f);
                }
            }
            var bushy = animal.Kind == AnimalKind.Wolf;
            Piece(new(0, height + .04f, -halfLength - (bushy ? .18f : .08f)),
                bushy ? new(.065f, .067f, .20f) : new(.068f, .066f, .085f), hare || deer ? pale : fur, .21f);
            if (animal.Owner != 0)
                Piece(new(0, height, .24f), new(.148f, .124f, .032f), new(.12f, .63f, .60f));
        }

        var drone = life.Drone;
        if (drone.Pilot != 0 && drone.Pilot == localId) return;
        var oldDrone = previous.Drone.Pilot == drone.Pilot ? previous.Drone : drone;
        var origin = DronePosition(oldDrone);
        var flight = DronePosition(drone) - origin;
        var heading = drone.Heading * MathF.PI / 180;
        void Part(Vector3 offset, Vector3 size, Vector3 color, float angle = 0) =>
            Box(origin + Rotate(offset, heading), size, color, heading + angle, travel: flight);

        Part(new(0, 0, 0), new(.16f, .065f, .22f), Iron);
        Part(new(0, .068f, -.06f), new(.123f, .014f, .097f), new(.95f, .62f, .22f));
        Part(new(0, .027f, .20f), new(.082f, .060f, .048f), new(.10f, .13f, .14f));
        Part(new(0, .027f, .25f), new(.038f, .034f, .017f), new(.20f, .59f, .70f));
        Part(new(0, 0, 0), new(.045f, .022f, .39f), Iron, MathF.PI / 4);
        Part(new(0, 0, 0), new(.045f, .022f, .39f), Iron, -MathF.PI / 4);
        foreach (var x in new[] { -.26f, .26f })
        foreach (var z in new[] { -.26f, .26f })
        {
            Part(new(x, .033f, z), new(.050f, .054f, .050f), Iron);
            Part(new(x, .093f, z), new(.146f, .012f, .028f), new(.49f, .53f, .51f), drone.Pilot == 0 ? x * 2 : tick * 2.4f);
            Part(new(x, -.011f, z), new(.043f, .018f, .043f), z > 0 ? new(.95f, .42f, .16f) : new(.15f, .77f, .66f));
        }
    }

    private Vector3 DronePosition(SurveyDrone drone) => drone.Pilot == 0
        ? Position(drone.Pad) + Vector3.UnitY * .08f
        : new(drone.Position.X * .01f, drone.Elevation * .01f, drone.Position.Z * .01f);
}
