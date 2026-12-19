using System.Text.Json.Nodes;
using Godot;
using Threadbound.Presentation;

namespace Threadbound.ArtStudio;

/// <summary>
/// Shared asset persistence, AlphaIslandDetector fast slicing, SAM 3.1 multi-instance cutting, and KitLibrary store.
/// </summary>
internal static class ArtKitStore
{
    internal static string PresetsPath =>
        ProjectSettings.GlobalizePath("res://Resources/ArtDirection/iapunk_style_presets.json");

    internal static string KitLibraryDir =>
        ProjectSettings.GlobalizePath("res://Art/IAPunk/KitLibrary");

    internal static string HudProjectsDir =>
        ProjectSettings.GlobalizePath("res://Art/IAPunk/UI/Composed");

    internal static string EnvironmentsDir =>
        ProjectSettings.GlobalizePath("res://Art/IAPunk/Environments");

    internal static string DefaultKitPackDir
    {
        get
        {
            string pack01 = ProjectSettings.GlobalizePath("res://Art/IAPunk/KitPacks/Pack01_Industrial");
            if (Directory.Exists(pack01)) return pack01;
            string iapunk = ProjectSettings.GlobalizePath("res://Art/IAPunk");
            if (Directory.Exists(iapunk)) return iapunk;
            return ProjectSettings.GlobalizePath("res://Art");
        }
    }

    internal static ArtDirectionCatalog LoadCatalog() =>
        ArtDirectionCatalog.Load(PresetsPath);

    internal static KitLibraryManifest LoadLibrary(string? customDir = null)
    {
        string dir = customDir ?? KitLibraryDir;
        Directory.CreateDirectory(Path.Combine(dir, "pieces"));
        var manifest = KitLibraryManifest.Load(dir);
        manifest.Pieces.RemoveAll(p => !File.Exists(Path.Combine(dir, p.File)));
        return manifest;
    }

    internal static Texture2D? LoadPieceTexture(KitPieceEntry piece, string? customDir = null)
    {
        string path = Path.Combine(customDir ?? KitLibraryDir, piece.File);
        if (!File.Exists(path)) return null;
        using var img = Image.LoadFromFile(path);
        if (img is null || img.IsEmpty()) return null;
        return ImageTexture.CreateFromImage(img);
    }

    internal static KitPieceEntry SaveCroppedPiece(
        Image source,
        Rect2I region,
        string name,
        string category,
        string sourceImage,
        string cutMethod,
        string? customDir = null)
    {
        string dir = customDir ?? KitLibraryDir;
        Directory.CreateDirectory(Path.Combine(dir, "pieces"));

        var clamped = ClampRect(region, source.GetWidth(), source.GetHeight());
        if (clamped.Size.X < 2 || clamped.Size.Y < 2)
            throw new InvalidOperationException("Região de recorte muito pequena.");

        using var pieceImg = source.GetRegion(clamped);
        if (pieceImg.GetFormat() != Image.Format.Rgba8)
            pieceImg.Convert(Image.Format.Rgba8);

        var manifest = LoadLibrary(dir);
        var existing = manifest.Pieces.FirstOrDefault(p =>
            string.Equals(p.SourceImage, sourceImage, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) &&
            p.Width == pieceImg.GetWidth() &&
            p.Height == pieceImg.GetHeight() &&
            string.Equals(p.CutMethod, cutMethod, StringComparison.OrdinalIgnoreCase));

        string id = existing?.Id ?? $"{ArtFilterShader.ToSafeSlug(name)}_{Guid.NewGuid().ToString("N")[..6]}";
        string relFile = existing?.File ?? Path.Combine("pieces", id + ".png").Replace('\\', '/');
        string absFile = Path.Combine(dir, relFile);
        var err = pieceImg.SavePng(absFile);
        if (err != Error.Ok)
            throw new IOException($"Falha ao salvar peça PNG: {err}");

        var entry = new KitPieceEntry
        {
            Id = id,
            Name = name,
            Category = category,
            File = relFile,
            SourceImage = sourceImage,
            Width = pieceImg.GetWidth(),
            Height = pieceImg.GetHeight(),
            CutMethod = cutMethod,
            CreatedUtc = DateTime.UtcNow.ToString("O")
        };

        manifest.Upsert(entry);
        manifest.SaveAtomic(dir);
        return entry;
    }

    internal static List<(KitPieceEntry Entry, Rect2I SourceRect)> AutoSliceIslands(
        Image source,
        string baseName,
        string category,
        string sourceImage,
        byte alphaThreshold = 16,
        int minArea = 64,
        int padding = 2,
        string? customDir = null)
    {
        using var rgbaImg = (Image)source.Duplicate();
        if (rgbaImg.IsCompressed()) rgbaImg.Decompress();
        if (rgbaImg.GetFormat() != Image.Format.Rgba8)
            rgbaImg.Convert(Image.Format.Rgba8);

        byte[] data = rgbaImg.GetData();
        var rects = AlphaIslandDetector.FindIslands(
            data,
            rgbaImg.GetWidth(),
            rgbaImg.GetHeight(),
            alphaThreshold,
            minArea,
            padding);

        var created = new List<(KitPieceEntry Entry, Rect2I SourceRect)>();
        for (int i = 0; i < rects.Count; i++)
        {
            var r = rects[i];
            var srcRect = new Rect2I(r.X, r.Y, r.Width, r.Height);
            var entry = SaveCroppedPiece(
                rgbaImg,
                srcRect,
                $"{baseName}_{i + 1:00}",
                category,
                sourceImage,
                "auto_island",
                customDir);
            created.Add((entry, srcRect));
        }
        return created;
    }

    internal static bool DeletePiece(string id, string? customDir = null)
    {
        string dir = customDir ?? KitLibraryDir;
        var manifest = LoadLibrary(dir);
        var target = manifest.Pieces.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        if (target is null) return false;
        string abs = Path.Combine(dir, target.File);
        manifest.Remove(id);
        manifest.SaveAtomic(dir);
        if (File.Exists(abs)) File.Delete(abs);
        return true;
    }

    internal static async Task<List<KitPieceEntry>> RunSam31Async(
        string projectRoot,
        Image source,
        string sourceImageLabel,
        string category,
        string textPrompt,
        List<(int X, int Y, bool Positive)> points,
        Rect2I? box,
        bool allInstances,
        float threshold,
        Action<string>? progress,
        CancellationToken ct,
        string? customDir = null)
    {
        if (string.IsNullOrWhiteSpace(textPrompt) && points.Count == 0 && box is null)
            throw new InvalidOperationException("Informe um termo em inglês (ex: building, tree, border), clique no canvas ou desenhe uma caixa.");

        string stageDir = Path.Combine(projectRoot, "PrivateReview", "PoseRigStudio", "kitbash-sam");
        Directory.CreateDirectory(stageDir);
        string stagedPath = Path.Combine(stageDir, $"src_{Guid.NewGuid():N}.png");

        using var rgbaSource = (Image)source.Duplicate();
        if (rgbaSource.IsCompressed()) rgbaSource.Decompress();
        if (rgbaSource.GetFormat() != Image.Format.Rgba8)
            rgbaSource.Convert(Image.Format.Rgba8);
        var saveErr = rgbaSource.SavePng(stagedPath);
        if (saveErr != Error.Ok)
            throw new IOException($"Falha ao preparar PNG para SAM 3.1: {saveErr}");

        try
        {
            var req = new JsonObject
            {
                ["op"] = "pose-rig-sam",
                ["provider"] = "sam31",
                ["probe"] = false,
                ["image"] = stagedPath,
                ["text"] = textPrompt.Trim(),
                ["all_instances"] = allInstances,
                ["threshold"] = threshold,
                ["max_instances"] = 24
            };

            if (points.Count > 0)
            {
                var pts = new JsonArray();
                foreach (var p in points)
                    pts.Add(new JsonArray(p.X, p.Y, p.Positive));
                req["points"] = pts;
            }
            if (box is { } b)
            {
                var cb = ClampRect(b, rgbaSource.GetWidth(), rgbaSource.GetHeight());
                req["box"] = new JsonArray(cb.Position.X, cb.Position.Y, cb.End.X, cb.End.Y);
            }

            var response = await VideoSpriteBackend.Run(projectRoot, req, progress, ct);
            var masksNode = response["masks"]?.AsArray();
            if (masksNode is null || masksNode.Count == 0)
                return [];

            var created = new List<KitPieceEntry>();
            int srcW = rgbaSource.GetWidth(), srcH = rgbaSource.GetHeight();
            byte[] srcBytes = rgbaSource.GetData();

            foreach (var node in masksNode)
            {
                if (node is not JsonObject mObj) continue;
                string? maskFile = mObj["file"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(maskFile) || !File.Exists(maskFile)) continue;

                string maskName = mObj["name"]?.GetValue<string>() ?? (string.IsNullOrWhiteSpace(textPrompt) ? "sam_piece" : textPrompt);
                using var maskImg = Image.LoadFromFile(maskFile);
                if (maskImg is null || maskImg.IsEmpty()) continue;
                if (maskImg.GetFormat() != Image.Format.Rgba8) maskImg.Convert(Image.Format.Rgba8);
                if (maskImg.GetWidth() != srcW || maskImg.GetHeight() != srcH)
                    maskImg.Resize(srcW, srcH, Image.Interpolation.Nearest);

                byte[] maskBytes = maskImg.GetData();
                byte[] cutBytes = new byte[srcBytes.Length];
                int minX = srcW, minY = srcH, maxX = -1, maxY = -1;

                for (int y = 0; y < srcH; y++)
                {
                    for (int x = 0; x < srcW; x++)
                    {
                        int idx = (y * srcW + x) * 4;
                        byte ma = maskBytes[idx + 3];
                        byte sa = srcBytes[idx + 3];
                        byte finalA = (byte)((sa * ma) / 255);
                        if (finalA < 8) continue;

                        cutBytes[idx] = srcBytes[idx];
                        cutBytes[idx + 1] = srcBytes[idx + 1];
                        cutBytes[idx + 2] = srcBytes[idx + 2];
                        cutBytes[idx + 3] = finalA;

                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }

                if (maxX < minX || maxY < minY) continue;

                using var maskedFull = Image.CreateFromData(srcW, srcH, false, Image.Format.Rgba8, cutBytes);
                var bounds = new Rect2I(minX, minY, maxX - minX + 1, maxY - minY + 1);
                var entry = SaveCroppedPiece(maskedFull, bounds, maskName, category, sourceImageLabel, "sam31", customDir);
                created.Add(entry);
            }
            return created;
        }
        finally
        {
            try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
        }
    }

    private static Rect2I ClampRect(Rect2I r, int maxW, int maxH)
    {
        int x0 = Math.Clamp(Math.Min(r.Position.X, r.End.X), 0, Math.Max(0, maxW - 1));
        int y0 = Math.Clamp(Math.Min(r.Position.Y, r.End.Y), 0, Math.Max(0, maxH - 1));
        int x1 = Math.Clamp(Math.Max(r.Position.X, r.End.X), x0 + 1, maxW);
        int y1 = Math.Clamp(Math.Max(r.Position.Y, r.End.Y), y0 + 1, maxH);
        return new Rect2I(x0, y0, x1 - x0, y1 - y0);
    }
}
