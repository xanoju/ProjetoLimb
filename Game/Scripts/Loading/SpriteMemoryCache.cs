using System.Collections.Concurrent;
using Godot;

namespace Threadbound.Loading;

/// <summary>
/// Sprites decoded ahead of a battle by the loading screen. Each entry keeps the PNG's metadata and only the
/// opaque (cropped) region, which is exactly what the duel uploads to the GPU, so memory stays far below
/// holding full 960×544 canvases. Entries are validated against the file's size/date before use.
/// </summary>
internal static class SpriteMemoryCache
{
    private sealed record Entry(SpriteSourceInfo Info, Image Cropped);

    private static readonly ConcurrentDictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);

    public static int Count => entries.Count;

    /// <summary>Decodes, analyses and crops one PNG. Safe to call from worker threads.</summary>
    public static void Load(string resource)
    {
        string path = SpriteSourceMetadata.FullPath(resource);
        var file = new FileInfo(path);
        if (!file.Exists) throw new FileNotFoundException("Imagem ausente", resource);
        long modified = file.LastWriteTimeUtc.Ticks, length = file.Length;
        if (entries.TryGetValue(path, out var existing) && existing.Info.Modified == modified && existing.Info.Length == length)
        {
            SpriteSourceMetadata.Prime(resource, existing.Info);
            return;
        }
        using var image = Image.LoadFromFile(path);
        if (image is null || image.IsEmpty()) throw new InvalidDataException("PNG ilegível: " + resource);
        var info = SpriteSourceMetadata.Analyze(image, modified, length);
        var rect = info.Used.HasArea() ? info.Used : new Rect2I(0, 0, info.Width, info.Height);
        var cropped = image.GetRegion(rect);
        entries[path] = new Entry(info, cropped);
        SpriteSourceMetadata.Prime(resource, info);
    }

    /// <summary>The cached cropped pixels of a sprite if they still match the file on disk; otherwise null.</summary>
    public static Image? Cropped(string resource, SpriteSourceInfo current)
    {
        if (entries.TryGetValue(SpriteSourceMetadata.FullPath(resource), out var entry) && entry.Info == current) { Hits++; return entry.Cropped; }
        Misses++;
        return null;
    }

    /// <summary>Duel requests served from memory / from disk (for audits and logs).</summary>
    public static int Hits { get; private set; }
    public static int Misses { get; private set; }

    /// <summary>Frees everything not needed by the next battle.</summary>
    public static void Retain(IEnumerable<string> resources)
    {
        var keep = new HashSet<string>(resources.Select(SpriteSourceMetadata.FullPath), StringComparer.OrdinalIgnoreCase);
        foreach (var key in entries.Keys.Where(k => !keep.Contains(k)).ToList())
            if (entries.TryRemove(key, out var removed)) removed.Cropped.Dispose();
    }
}
