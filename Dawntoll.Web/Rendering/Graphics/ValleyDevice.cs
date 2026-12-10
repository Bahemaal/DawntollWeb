using Dawntoll.Web.Rendering.Graphics.Meshes;
using Dawntoll.Web.Rendering.Scene;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering.Graphics;

public static class ValleyDevice
{
    public static string ModulePath { get; } = $"./graphics/valley.js?build={typeof(ValleyDevice).Module.ModuleVersionId:N}";

    public static ValueTask<IJSInProcessObjectReference> OpenAsync(IJSObjectReference module, string method, params object[] targets) =>
        module.InvokeAsync<IJSInProcessObjectReference>(method, [.. targets, ShaderSources.SceneVertex, ShaderSources.SceneFragment, ValleyRenderer.Cube(),
            ShaderSources.SkyVertex, ShaderSources.SkyFragment, ShaderSources.ShadowVertex, ShaderSources.ShadowFragment,
            FigureMesh.Vertices, FigureMesh.Indices, FigureMesh.DistantIndices, ShaderSources.ProceduralTile, ShaderSources.StarField]);
}
