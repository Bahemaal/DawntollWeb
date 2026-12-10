namespace Dawntoll.Signal;

public sealed class ResourcePack
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    public IEnumerable<string> Files => _files.Keys;
    public bool Available => _files.Count > 0;

    public ResourcePack(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return;
        var root = new DirectoryInfo(directory);
        foreach (var slot in root.EnumerateDirectories())
        {
            if (slot.Attributes.HasFlag(FileAttributes.ReparsePoint) || !slot.Name.All(char.IsAsciiLetterLower)) continue;
            var maps = slot.EnumerateFiles().Where(file =>
                !file.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                Path.GetFileNameWithoutExtension(file.Name) is "color" or "normal" or "roughness" &&
                file.Extension is ".webp" or ".jpg" or ".png").ToArray();
            if (!maps.Any(file => Path.GetFileNameWithoutExtension(file.Name) == "color")) continue;
            foreach (var map in maps) _files.Add($"{slot.Name}/{map.Name}", map.FullName);
        }
    }

    public IResult Serve(string slot, string name)
    {
        if (!_files.TryGetValue($"{slot}/{name}", out var path) || !File.Exists(path)) return Results.NotFound();
        var type = Path.GetExtension(path) switch { ".jpg" => "image/jpeg", ".png" => "image/png", _ => "image/webp" };
        return Results.File(path, type, lastModified: File.GetLastWriteTimeUtc(path));
    }
}
