using Godot;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Threadbound.PoseRig;

internal sealed record RigBundle(RigDocument Rig, Dictionary<string, string> Assets);
internal sealed record RigPoseFile(int Version, string SourceSha256, RigPose Pose);
internal sealed record RigFrameExport(string File, int DurationMs, string Sha256);
internal sealed record RigExport(string Directory, RigFrameExport[] Frames, RigPoint? Origin = null);
internal sealed record RigLayerInput(string File, string Name, Vector2I Offset, Vector2? Pivot = null);

internal static class RigStore
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    internal static string Hash(RigRaster raster) =>
        Convert.ToHexString(SHA256.HashData(raster.Rgba)).ToLowerInvariant();
    internal static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    internal static bool IsId(string? id) => Guid.TryParseExact(id, "N", out _);
    internal static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    internal static string Folder(string project, string label)
    {
        string path = Path.Combine(project, "PrivateReview", "PoseRigStudio", $"{label}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
        Directory.CreateDirectory(path);
        return path;
    }

    internal static string Save(string project, RigDocument document, RigRaster source, IReadOnlyDictionary<string, RigRaster> assets)
    {
        document.Validate();
        string folder = Folder(project, "rig");
        source.Save(Path.Combine(folder, "source.png"));
        var hashes = new Dictionary<string, string>();
        foreach (string id in document.ReferencedAssets())
        {
            string file = Path.Combine(folder, $"layer-{id}.png");
            assets[id].Save(file);
            hashes[id] = Hash(file);
        }
        string manifest = Path.Combine(folder, "rig.json");
        WriteNew(manifest, new RigBundle(document, hashes));
        return manifest;
    }

    internal static (RigDocument Document, RigRaster Source, Dictionary<string, RigRaster> Assets) Load(string file)
    {
        var bundle = Read<RigBundle>(file, 196 * 1024 * 1024);
        if (bundle.Rig is null || bundle.Assets is null) throw new InvalidDataException("Rig sem manifesto de camadas.");
        bundle.Rig.Validate();
        string folder = Path.GetDirectoryName(file) ?? throw new InvalidDataException("Pasta inválida.");
        var source = RigRaster.Load(Path.Combine(folder, "source.png"));
        if (source.Width != bundle.Rig.Width || source.Height != bundle.Rig.Height || Hash(source) != bundle.Rig.SourceSha256)
            throw new InvalidDataException("O PNG de origem do rig não corresponde ao manifesto.");
        var assets = new Dictionary<string, RigRaster>();
        foreach (string id in bundle.Rig.ReferencedAssets())
        {
            string imagePath = Path.Combine(folder, $"layer-{id}.png");
            if (!bundle.Assets.TryGetValue(id, out string? hash) || !IsSha256(hash) || Hash(imagePath) != hash)
                throw new InvalidDataException("A camada do rig está ausente ou foi alterada.");
            var image = RigRaster.Load(imagePath);
            if (image.Size != source.Size) throw new InvalidDataException("A camada não usa o canvas do rig.");
            assets[id] = image;
        }
        return (bundle.Rig, source, assets);
    }

    internal static string ExportLayers(string rigFile, RigDocument document, RigLayers layers, CancellationToken token)
    {
        string folder = Path.Combine(Path.GetDirectoryName(rigFile)!, "camadas-rgba");
        Directory.CreateDirectory(folder);
        var entries = new List<object>();
        if (layers.Base is { } rest) WriteLayer("Base", null, rest);
        foreach (var part in document.Parts)
            if (layers.Parts.TryGetValue(part.Id, out var cut)) WriteLayer(part.Name, part, cut);
        string manifest = Path.Combine(folder, "parts.json");
        WriteNew(manifest, new { canvas = new { w = document.Width, h = document.Height }, draw_order = "back_to_front", parts = entries });
        return manifest;

        void WriteLayer(string name, RigPart? part, RigCutout cut)
        {
            token.ThrowIfCancellationRequested();
            int z = entries.Count;
            string filename = $"{z:00}-camada.png", path = Path.Combine(folder, filename);
            Materialize(cut).Save(path);
            entries.Add(new
            {
                name, file = filename, z, x = 0, y = 0, w = document.Width, h = document.Height,
                pivot_guess = part is null ? null : new[] { part.Rest.Pivot.X, part.Rest.Pivot.Y },
                part_id = part?.Id, parent_id = part?.ParentId, visible = part?.Visible ?? true, sha256 = Hash(path)
            });
        }

        RigRaster Materialize(RigCutout cut) => RigPixels.Materialize(cut, document.Width, document.Height);
    }

    internal static void WriteNew<T>(string file, T data)
    {
        using var stream = new FileStream(file, FileMode.CreateNew);
        JsonSerializer.Serialize(stream, data, Json);
    }

    internal static T Read<T>(string file, long maxSize)
    {
        using var stream = File.OpenRead(file);
        if (stream.Length > maxSize) throw new InvalidDataException("Arquivo de dados grande demais.");
        return JsonSerializer.Deserialize<T>(stream, Json) ?? throw new InvalidDataException("Arquivo de dados vazio.");
    }

    internal static RigRaster AlignLayer(RigRaster image, Vector2I size, Vector2I offset)
    {
        if (offset.X < 0 || offset.Y < 0 || offset.X + (long)image.Width > size.X || offset.Y + (long)image.Height > size.Y)
            throw new InvalidDataException("A camada ultrapassa o canvas. Exporte em canvas completo ou confira a caixa.");
        if (offset == Vector2I.Zero && image.Size == size) return image;
        var rgba = new byte[size.X * size.Y * 4];
        for (int y = 0; y < image.Height; y++)
            image.Rgba.AsSpan(y * image.Width * 4, image.Width * 4).CopyTo(
                rgba.AsSpan(((y + offset.Y) * size.X + offset.X) * 4, image.Width * 4));
        return new(size.X, size.Y, rgba);
    }

    internal static RigExport Export(string project, RigDocument document, RigLayers layers, bool animation,
        int stillDuration, CancellationToken cancellation)
    {
        var times = animation ? document.FrameTimes() : new[] { 0 };
        string folder = Folder(project, animation ? "sequencia" : "pose");
        var frames = new RigFrameExport[times.Length];
        for (int i = 0; i < times.Length; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var rendered = RigPixels.Render(document, layers, animation ? document.Sample(times[i]) : null);
            if (!HasAlpha(rendered.Rgba))
                throw new InvalidDataException("A pose está inteiramente transparente.");
            string file = Path.Combine(folder, animation ? $"frame-{i + 1:0000}.png" : "pose.png");
            rendered.Save(file);
            int duration = animation ? (i + 1 < times.Length ? times[i + 1] : document.DurationMs) - times[i] : stillDuration;
            frames[i] = new(file, duration, Hash(file));
        }
        var origin = document.Origin ?? new RigPoint(.5f, .85f);
        var export = new RigExport(folder, frames, origin);
        WriteNew(Path.Combine(folder, "frames.json"), new
        {
            version = 1, kind = "threadbound-pose-frames", source_sha256 = document.SourceSha256, document.Loop,
            width = document.Width, height = document.Height, origin = new[] { origin.X, origin.Y },
            frames = frames.Select(f => new { file = Path.GetFileName(f.File), f.DurationMs, f.Sha256 })
        });
        return export;
    }

    private static bool HasAlpha(byte[] rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != 0) return true;
        return false;
    }
}
