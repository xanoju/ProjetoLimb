using Godot;
using System.Text.Json;

namespace Threadbound.PoseRig;

internal readonly record struct RigPoint(float X, float Y)
{
    public RigPoint(Vector2 point) : this(point.X, point.Y) { }
    internal Vector2 Vector => new(X, Y);
    internal bool IsFinite => float.IsFinite(X) && float.IsFinite(Y);
}

internal sealed record PartTransform(RigPoint Offset, RigPoint Pivot, float Rotation = 0,
    float ScaleX = 1, float ScaleY = 1, bool FlipX = false, bool FlipY = false, float Opacity = 1)
{
    internal static PartTransform At(Vector2 pivot) => new(default, new RigPoint(pivot));

    internal Transform2D Matrix
    {
        get
        {
            var transform = new Transform2D(Mathf.DegToRad(Rotation),
                new Vector2(ScaleX * (FlipX ? -1 : 1), ScaleY * (FlipY ? -1 : 1)), 0, Vector2.Zero);
            transform.Origin = Offset.Vector + Pivot.Vector - transform * Pivot.Vector;
            return transform;
        }
    }

    internal bool IsValid => Offset.IsFinite && Pivot.IsFinite && float.IsFinite(Rotation)
        && MathF.Abs(Rotation) <= 36000
        && MathF.Abs(Offset.X) <= 32768 && MathF.Abs(Offset.Y) <= 32768
        && MathF.Abs(Pivot.X) <= 32768 && MathF.Abs(Pivot.Y) <= 32768
        && ScaleX is >= .01f and <= 64 && ScaleY is >= .01f and <= 64 && Opacity is >= 0 and <= 1;

    internal static PartTransform Blend(PartTransform from, PartTransform to, float amount) =>
        new(new RigPoint(from.Offset.Vector.Lerp(to.Offset.Vector, amount)),
            new RigPoint(from.Pivot.Vector.Lerp(to.Pivot.Vector, amount)),
            from.Rotation + Mathf.RadToDeg(Mathf.AngleDifference(Mathf.DegToRad(from.Rotation), Mathf.DegToRad(to.Rotation))) * amount,
            Mathf.Lerp(from.ScaleX, to.ScaleX, amount), Mathf.Lerp(from.ScaleY, to.ScaleY, amount),
            from.FlipX, from.FlipY, Mathf.Lerp(from.Opacity, to.Opacity, amount));
}

internal sealed record RigPart(string Id, string Name, string Group, string? ParentId,
    PartTransform Rest, PartTransform Transform, byte[] Mask, string? AssetId = null, bool Visible = true, bool Locked = false,
    bool ClaimsOriginal = false, string? CompletionAssetId = null)
{
    internal static RigPart Create(string name, Vector2 pivot, byte[] mask, string? asset = null) =>
        new(Guid.NewGuid().ToString("N"), name, "", null, PartTransform.At(pivot), PartTransform.At(pivot), mask, asset);
}

internal sealed record RigPose(string Id, string Name, Dictionary<string, PartTransform> Parts);
internal sealed record RigKey(int Milliseconds, Dictionary<string, PartTransform> Parts);
internal sealed record RigDocument(int Width, int Height, string SourceSha256, bool ShowBase, RigPart[] Parts,
    RigPose[] Poses, RigKey[] Keys, int DurationMs = 1000, int Fps = 12, bool Loop = true, int Version = 1,
    byte[]? BaseExclusions = null, RigPoint? Origin = null)
{
    internal static RigDocument Create(RigRaster image, string hash, RigPoint origin) =>
        new(image.Width, image.Height, hash, true, [], [], [], Origin: origin);

    internal RigDocument Update(RigPart part) => this with { Parts = Parts.Select(p => p.Id == part.Id ? part : p).ToArray() };

    internal IEnumerable<string> ReferencedAssets() => Parts.SelectMany(p => new[] { p.AssetId, p.CompletionAssetId }).OfType<string>().Distinct();

    internal RigDocument Remove(string id) => this with
    {
        Parts = Parts.Where(p => p.Id != id).Select(p => p.ParentId == id ? p with { ParentId = null } : p).ToArray(),
        Poses = Poses.Select(p => p with { Parts = Without(p.Parts, id) }).ToArray(),
        Keys = Keys.Select(k => k with { Parts = Without(k.Parts, id) }).ToArray()
    };

    private static Dictionary<string, PartTransform> Without(Dictionary<string, PartTransform> source, string id)
    {
        var copy = new Dictionary<string, PartTransform>(source);
        copy.Remove(id);
        return copy;
    }

    internal Dictionary<string, PartTransform> Capture() => Parts.ToDictionary(p => p.Id, p => p.Transform);

    internal RigDocument Apply(IReadOnlyDictionary<string, PartTransform> values) =>
        this with { Parts = Parts.Select(p => p with { Transform = values.GetValueOrDefault(p.Id) ?? p.Rest }).ToArray() };

    internal Dictionary<string, PartTransform> Sample(int milliseconds)
    {
        if (Keys.Length == 0) return Capture();
        var before = Keys.LastOrDefault(k => k.Milliseconds <= milliseconds);
        var after = Keys.FirstOrDefault(k => k.Milliseconds > milliseconds);
        if (before is null) return Keys[0].Parts;
        if (after is null) return before.Parts;
        float fraction = (milliseconds - before.Milliseconds) / (float)(after.Milliseconds - before.Milliseconds);
        return Parts.ToDictionary(p => p.Id, p => PartTransform.Blend(
            before.Parts.GetValueOrDefault(p.Id) ?? p.Rest, after.Parts.GetValueOrDefault(p.Id) ?? p.Rest, fraction));
    }

    internal int[] FrameTimes()
    {
        int count = Math.Max(1, (int)Math.Ceiling(DurationMs * Fps / 1000d));
        return Enumerable.Range(0, count).Select(i => (int)(i * 1000d / Fps)).ToArray();
    }

    internal Dictionary<string, Transform2D> Matrices(IReadOnlyDictionary<string, PartTransform>? transforms = null)
    {
        var byId = Parts.ToDictionary(p => p.Id);
        var result = new Dictionary<string, Transform2D>();
        var visiting = new HashSet<string>();
        Transform2D Resolve(RigPart part)
        {
            if (result.TryGetValue(part.Id, out var found)) return found;
            if (!visiting.Add(part.Id)) throw new InvalidDataException("A hierarquia contém um ciclo.");
            var local = (transforms is null ? part.Transform : transforms.GetValueOrDefault(part.Id) ?? part.Rest).Matrix;
            if (part.ParentId is { } parent)
            {
                if (!byId.TryGetValue(parent, out var parentPart)) throw new InvalidDataException("O osso pai não existe.");
                local = Resolve(parentPart) * local;
            }
            if (!local.IsFinite() || MathF.Abs(local.Determinant()) < 1e-9f)
                throw new InvalidDataException("A hierarquia produziu uma escala fora do intervalo utilizável.");
            visiting.Remove(part.Id);
            return result[part.Id] = local;
        }

        foreach (var part in Parts) Resolve(part);
        return result;
    }

    internal void Validate()
    {
        if (Version != 1 || Width is < 1 or > 4096 || Height is < 1 or > 4096 || !RigStore.IsSha256(SourceSha256)
            || Parts is null || Poses is null || Keys is null || Parts.Length > 64 || Poses.Length > 128 || Keys.Length > 240
            || BaseExclusions is not null && BaseExclusions.Length != RigPixels.MaskBytes(Width * Height)
            || Origin is { } origin && (!origin.IsFinite || origin.X is < 0 or > 1 || origin.Y is < 0 or > 1)
            || DurationMs is < 100 or > 30000 || Fps is < 1 or > 60)
            throw new InvalidDataException("Versão, canvas ou duração do rig inválidos.");
        var ids = new HashSet<string>();
        foreach (var p in Parts)
        {
            if (p is null || !RigStore.IsId(p.Id) || !ids.Add(p.Id) || !ValidName(p.Name)
                || p.Group is null || p.Group.Length > 80 || p.Mask is null || p.Mask.Length != RigPixels.MaskBytes(Width * Height)
                || p.Rest?.IsValid != true || p.Transform?.IsValid != true || p.AssetId is not null && !RigStore.IsId(p.AssetId)
                || p.CompletionAssetId is not null && !RigStore.IsId(p.CompletionAssetId))
                throw new InvalidDataException("Camada, máscara ou transformação inválida.");
        }

        var poseIds = new HashSet<string>();
        foreach (var p in Poses)
            if (p is null || !RigStore.IsId(p.Id) || !poseIds.Add(p.Id) || !ValidName(p.Name) || !ValidTransforms(p.Parts))
                throw new InvalidDataException("Pose inválida.");

        int last = -1;
        foreach (var k in Keys)
        {
            if (k is null || k.Milliseconds <= last || k.Milliseconds > DurationMs || !ValidTransforms(k.Parts))
                throw new InvalidDataException("Keyframe fora da timeline ou repetido.");
            last = k.Milliseconds;
        }

        Matrices();
        bool ValidTransforms(Dictionary<string, PartTransform> values) =>
            values is not null && values.All(pair => ids.Contains(pair.Key) && pair.Value?.IsValid == true);
    }

    internal static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 80;
}

internal sealed class RigHistory(RigDocument initial)
{
    private readonly List<RigDocument> undo = [];
    private readonly List<RigDocument> redo = [];
    internal RigDocument Current { get; private set; } = initial;
    internal bool CanUndo => undo.Count > 0;
    internal bool CanRedo => redo.Count > 0;
    internal IEnumerable<string> AssetIds =>
        undo.Concat(redo).Append(Current).SelectMany(d => d.ReferencedAssets()).Distinct();

    internal void Commit(RigDocument next)
    {
        if (ReferenceEquals(Current, next)) return;
        undo.Add(Current);
        if (undo.Count > 32) undo.RemoveAt(0);
        Current = next;
        redo.Clear();
    }

    internal void Undo()
    {
        if (!CanUndo) return;
        redo.Add(Current);
        Current = undo[^1];
        undo.RemoveAt(undo.Count - 1);
    }

    internal void Redo()
    {
        if (!CanRedo) return;
        undo.Add(Current);
        Current = redo[^1];
        redo.RemoveAt(redo.Count - 1);
    }
}
