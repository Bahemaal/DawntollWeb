using Dawntoll.Core.World.Landscape;
using System.Numerics;

namespace Dawntoll.Web.Rendering.Graphics;

internal readonly record struct ValleyLight(Vector3 Sun, Vector3 Moon, float Daylight, float Gold, float SunPower, float MoonPower)
{
    public Vector3 ShadowDirection => Sun.Y > 0 ? Sun : Moon;

    public static ValleyLight At(DawnPass sky, float progress)
    {
        var sun = sky.Sun(progress);
        var moon = sky.Moon(progress);
        return new(sun, moon, Fade(-.20f, .105f, sun.Y), Fade(.19f, .32f, sun.Y),
            Fade(0, .115f, sun.Y), Fade(0, .22f, moon.Y));
    }

    private static float Fade(float start, float end, float height)
    {
        var t = Math.Clamp((height - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
