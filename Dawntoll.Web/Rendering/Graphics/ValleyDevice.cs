using Dawntoll.Web.Rendering.Scene;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering.Graphics;

public static class ValleyDevice
{
    public static ValueTask<IJSInProcessObjectReference> OpenAsync(IJSObjectReference module, string method, params object[] targets) =>
        module.InvokeAsync<IJSInProcessObjectReference>(method, [.. targets, ValleyLight.Vertex, ValleyLight.Fragment, ValleyRenderer.Cube(),
            ValleySky.Vertex, ValleySky.Fragment, ValleyLight.ShadowVertex, ValleyLight.ShadowFragment,ValleyRenderer.BodyMesh()]);
}
