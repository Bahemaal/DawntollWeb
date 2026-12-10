using Dawntoll.Web.Rendering.Scene;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering.Graphics;

public static class ValleyDevice
{
    public static ValueTask<IJSInProcessObjectReference> OpenAsync(IJSObjectReference module, string method, params object[] targets) =>
        module.InvokeAsync<IJSInProcessObjectReference>(method, [.. targets, ShaderSources.SceneVertex, ShaderSources.SceneFragment, ValleyRenderer.Cube(),
            ShaderSources.SkyVertex, ShaderSources.SkyFragment, ShaderSources.ShadowVertex, ShaderSources.ShadowFragment,ValleyRenderer.BodyVertices, ValleyRenderer.BodyIndices, ShaderSources.ProceduralTile]);
}
