using System.Numerics;

namespace Dawntoll.Web.Rendering.Graphics;

public static class ValleyLight
{
    public static Vector3 Direction(float dawn) => Vector3.Normalize(new(.07f + .16f*dawn, .085f + .37f*dawn, -1));
}
