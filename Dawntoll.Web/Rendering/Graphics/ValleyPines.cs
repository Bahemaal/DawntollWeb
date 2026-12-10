using System.Numerics;

namespace Dawntoll.Web.Rendering.Graphics;

internal sealed partial class ValleyTerrain
{
    private IEnumerable<int> Pines(Random random)
    {
        foreach (var pine in map.Forest.Trees)
        {
            yield return pine.Height;
            var root = new Vector3(pine.Position.X, (float)map.GroundHeight(pine.Position), pine.Position.Z) * .01f;
            var h = pine.Height * .01f;
            var radius = pine.Radius * .01f;
            var top = root + Vector3.UnitY * h;
            var bark = new Vector3(.35f, .29f, .22f);
            for (var side = 0; side < 9; side++)
            {
                var angle = pine.Heading + MathF.Tau * side / 8;
                var normal = new Vector3(MathF.Cos(angle), .025f, MathF.Sin(angle));
                var foot = Add(root + normal * radius - Vector3.UnitY * .09f, normal, bark, Surface.Bark);
                var crown = Add(top + normal * radius * .06f, normal, bark, Surface.Bark);
                if (side == 0) continue;
                Triangle(foot - 2, crown - 2, crown);
                Triangle(foot - 2, crown, foot);
            }
            var rings = 7 + pine.Height / 200;
            var skirt = .14f + random.NextSingle() * .18f;
            for (var ring = 0; ring < rings; ring++)
            {
                var level = ring / (float)rings;
                var count = 8 - (int)(level * 3);
                for (var j = 0; j < count; j++)
                {
                    if (random.NextSingle() < .08f) continue;
                    var angle = pine.Heading + ring * 2.4f + (j + random.NextSingle() * .5f) * MathF.Tau / count;
                    var axis = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                    var across = new Vector3(-axis.Z, 0, axis.X);
                    var reach = h * (.06f + (1 - level) * .23f) * (.8f + .38f * random.NextSingle());
                    var start = root + Vector3.UnitY * (h * (skirt + (1 - skirt) * level + random.NextSingle() * .045f));
                    var color = new Vector3(.17f, .26f, .16f) * (.76f + level * .26f + .18f * random.NextSingle());
                    Bough(start, axis, across, reach, color, level);
                }
            }
        }
    }

    private void Bough(Vector3 root, Vector3 axis, Vector3 across, float length, Vector3 color, float level)
    {
        for (var row = 0; row < 3; row++)
        {
            var t = row * .5f;
            var center = root + length * (axis * t + Vector3.UnitY * (t * (.26f + .4f * level) - .55f * MathF.Sin(t * MathF.PI * .83f)));
            for (var col = 0; col < 3; col++)
            {
                var side = col - 1;
                var normal = Vector3.Normalize(Vector3.UnitY + axis * .27f + across * (side * .62f));
                var p = center + length * (across * (side * .49f) - Vector3.UnitY * (.19f * Math.Abs(side)));
                var i = Add(p, normal, color, Surface.Needles, uv: new(col * .5f, 1 - t));
                if (col == 0 || row == 0) continue;
                Triangle(i - 4, i - 3, i);
                Triangle(i - 4, i, i - 1);
            }
        }
    }
}
