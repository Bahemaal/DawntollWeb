using System.Numerics;

namespace Dawntoll.Web.Rendering.Graphics;

public static class ValleyLight
{
    public static Vector3 Direction(float dawn) => Dawntoll.Core.World.Landscape.DawnPass.Sun(dawn);
}
