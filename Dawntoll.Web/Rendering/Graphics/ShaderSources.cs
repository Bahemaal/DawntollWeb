namespace Dawntoll.Web.Rendering.Graphics;

internal static class ShaderSources
{
    private static readonly string SurfaceIds = string.Join('\n', Enum.GetValues<Surface>()
        .Select(surface => $"#define SURFACE_{surface} {(int)surface}"));

    public static readonly string ProceduralTile = Read("Cache/tile.frag.glsl");
    public static readonly string StarField = Read("Cache/stars.frag.glsl");
    public static readonly string SceneVertex = Read("scene.vert.glsl");
    public static readonly string SceneFragment = Read("scene.frag.glsl");
    public static readonly string SkyVertex = Read("sky.vert.glsl");
    public static readonly string SkyFragment = Read("sky.frag.glsl");
    public static readonly string ShadowVertex = Read("shadow.vert.glsl");
    public static readonly string ShadowFragment = Read("shadow.frag.glsl");

    private static string Read(string path)
    {
        var type = typeof(ShaderSources);
        var resource = $"{type.Namespace}.Shaders.{path.Replace('/', '.')}";
        using var stream = type.Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Отсутствует ресурс шейдера {path}.");
        using var reader = new StreamReader(stream);
        var source = new System.Text.StringBuilder();
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("#include \"", StringComparison.Ordinal) && line.EndsWith('"'))
            {
                var include = line[10..^1];
                line = include == "surface-ids" ? SurfaceIds : Read(include);
            }
            source.AppendLine(line);
        }
        return source.ToString();
    }
}
