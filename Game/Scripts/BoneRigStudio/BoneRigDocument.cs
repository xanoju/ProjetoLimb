using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Threadbound.BoneRigStudio;

/// <summary>Interpolation applied from a key towards the next one.</summary>
internal enum RigEase { Linear, EaseIn, EaseOut, EaseInOut, Step }

/// <summary>
/// One rigid piece: a full-canvas PNG layer attached to a bone that rotates/moves/scales around <see cref="PivotX"/>,
/// <see cref="PivotY"/> (canvas pixels in the rest pose). Children inherit the parent's transform.
/// </summary>
internal sealed class RigBone
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Parent { get; set; }
    public string? Image { get; set; }
    public float PivotX { get; set; }
    public float PivotY { get; set; }
    /// <summary>Base draw order: higher draws in front.</summary>
    public int Order { get; set; }
    public bool Visible { get; set; } = true;
    /// <summary>Placeholder drawn while the bone has no sprite (rest canvas space).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public RigShape? Shape { get; set; }

    [JsonIgnore] public Vector2 Pivot { get => new(PivotX, PivotY); set { PivotX = value.X; PivotY = value.Y; } }
}

/// <summary>Capsule from A to B with a radius, drawn in place of a missing sprite ("manequim").</summary>
internal sealed class RigShape
{
    public float AX { get; set; }
    public float AY { get; set; }
    public float BX { get; set; }
    public float BY { get; set; }
    public float Radius { get; set; } = 12f;

    [JsonIgnore] public Vector2 A { get => new(AX, AY); set { AX = value.X; AY = value.Y; } }
    [JsonIgnore] public Vector2 B { get => new(BX, BY); set { BX = value.X; BY = value.Y; } }

    public RigShape() { }
    public RigShape(float ax, float ay, float bx, float by, float radius) { AX = ax; AY = ay; BX = bx; BY = by; Radius = radius; }

    public RigShape Clone() => (RigShape)MemberwiseClone();

    public Rect2 Bounds => new Rect2(A, Vector2.Zero).Expand(B).Grow(Radius);

    public bool Contains(Vector2 point)
    {
        var ab = B - A;
        float t = ab.LengthSquared() < 0.001f ? 0f : Math.Clamp((point - A).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return point.DistanceTo(A + ab * t) <= Radius;
    }
}

/// <summary>A bone's pose at one frame. Rotation in degrees, offset in the parent's rest space.</summary>
internal sealed class RigKey
{
    public int Frame { get; set; }
    public float Rotation { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float ScaleX { get; set; } = 1f;
    public float ScaleY { get; set; } = 1f;
    public bool Visible { get; set; } = true;
    /// <summary>Added to the bone's base <see cref="RigBone.Order"/> (stepped, not interpolated).</summary>
    public int Z { get; set; }
    public RigEase Ease { get; set; } = RigEase.EaseInOut;

    public RigKey Clone() => (RigKey)MemberwiseClone();
}

internal sealed class RigTrack
{
    public string Bone { get; set; } = "";
    public List<RigKey> Keys { get; set; } = [];
}

internal sealed class RigAnimation
{
    public string Name { get; set; } = "nova";
    public int Fps { get; set; } = 24;
    public int Frames { get; set; } = 48;
    public bool Loop { get; set; } = true;
    public List<RigTrack> Tracks { get; set; } = [];

    public RigTrack? Track(string bone) => Tracks.FirstOrDefault(t => t.Bone == bone);

    public RigTrack EnsureTrack(string bone)
    {
        if (Track(bone) is { } found) return found;
        var track = new RigTrack { Bone = bone };
        Tracks.Add(track);
        return track;
    }
}

/// <summary>Resolved pose of one bone at a time.</summary>
internal readonly record struct BonePose(float Rotation, Vector2 Offset, Vector2 Scale, bool Visible, int Z)
{
    public static BonePose Rest(RigBone bone) => new(0f, Vector2.Zero, Vector2.One, bone.Visible, 0);

    public RigKey ToKey(int frame, RigEase ease) => new()
    {
        Frame = frame, Rotation = Rotation, X = Offset.X, Y = Offset.Y, ScaleX = Scale.X, ScaleY = Scale.Y,
        Visible = Visible, Z = Z, Ease = ease
    };
}

/// <summary>Whole rig of one character: bones (one per part image) plus keyframed animations.</summary>
internal sealed class BoneRigDocument
{
    public int Version { get; set; } = 1;
    public string Character { get; set; } = "";
    public int CanvasWidth { get; set; }
    public int CanvasHeight { get; set; }
    public List<RigBone> Bones { get; set; } = [];
    public List<RigAnimation> Animations { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static BoneRigDocument FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<BoneRigDocument>(json, Json) ?? throw new InvalidDataException("rig.json vazio");
        doc.Validate();
        return doc;
    }

    public BoneRigDocument Clone() => FromJson(ToJson());

    public RigBone? Bone(string? id) => id is null ? null : Bones.FirstOrDefault(b => b.Id == id);

    /// <summary>Rejects duplicate ids, unknown parents and parent cycles; sorts keys.</summary>
    public void Validate()
    {
        var ids = new HashSet<string>();
        foreach (var bone in Bones)
            if (!ids.Add(bone.Id)) throw new InvalidDataException($"Bone duplicado: {bone.Id}");
        foreach (var bone in Bones)
        {
            if (bone.Parent is not null && !ids.Contains(bone.Parent)) bone.Parent = null;
            if (WouldCycle(bone.Id, bone.Parent)) throw new InvalidDataException($"Ciclo na hierarquia em {bone.Id}");
        }
        foreach (var animation in Animations)
        {
            animation.Fps = Math.Clamp(animation.Fps, 1, 120);
            animation.Frames = Math.Clamp(animation.Frames, 1, 100000);
            animation.Tracks.RemoveAll(t => !ids.Contains(t.Bone));
            foreach (var track in animation.Tracks) SortKeys(track);
        }
    }

    public static void SortKeys(RigTrack track)
    {
        track.Keys.Sort((a, b) => a.Frame.CompareTo(b.Frame));
        for (int i = track.Keys.Count - 1; i > 0; i--)
            if (track.Keys[i].Frame == track.Keys[i - 1].Frame) track.Keys.RemoveAt(i - 1);
    }

    /// <summary>True when making <paramref name="parent"/> the parent of <paramref name="bone"/> would close a loop.</summary>
    public bool WouldCycle(string bone, string? parent)
    {
        var seen = new HashSet<string> { bone };
        for (string? cursor = parent; cursor is not null; cursor = Bone(cursor)?.Parent)
            if (!seen.Add(cursor)) return true;
        return false;
    }

    /// <summary>Bones ordered parent-first (depth-first by draw order), with their depth for indented lists.</summary>
    public List<(RigBone Bone, int Depth)> Hierarchy()
    {
        var result = new List<(RigBone, int)>();
        void Visit(string? parent, int depth)
        {
            foreach (var bone in Bones.Where(b => b.Parent == parent).OrderBy(b => b.Order))
            {
                result.Add((bone, depth));
                Visit(bone.Id, depth + 1);
            }
        }
        Visit(null, 0);
        return result;
    }

    public static float Ease(RigEase ease, float u) => ease switch
    {
        RigEase.Step => 0f,
        RigEase.EaseIn => u * u,
        RigEase.EaseOut => 1f - (1f - u) * (1f - u),
        RigEase.EaseInOut => u * u * (3f - 2f * u),
        _ => u
    };

    /// <summary>Samples a bone at a (fractional) frame. Looping animations interpolate from the last key back to the first.</summary>
    public static BonePose Sample(RigBone bone, RigAnimation? animation, float frame)
    {
        var keys = animation?.Track(bone.Id)?.Keys;
        if (keys is null || keys.Count == 0) return BonePose.Rest(bone);
        if (keys.Count == 1) return Pose(keys[0]);
        RigKey a, b;
        float fa, fb;
        var first = keys[0];
        var last = keys[^1];
        if (frame < first.Frame || frame >= last.Frame)
        {
            if (!animation!.Loop) return Pose(frame < first.Frame ? first : last);
            a = last;
            b = first;
            fa = frame >= last.Frame ? last.Frame : last.Frame - animation.Frames;
            fb = frame >= last.Frame ? first.Frame + animation.Frames : first.Frame;
        }
        else
        {
            int i = keys.FindLastIndex(k => k.Frame <= frame);
            a = keys[i];
            b = keys[i + 1];
            fa = a.Frame;
            fb = b.Frame;
        }
        float u = fb > fa ? Math.Clamp((frame - fa) / (fb - fa), 0f, 1f) : 0f;
        u = Ease(a.Ease, u);
        return new BonePose(
            Mathf.Lerp(a.Rotation, b.Rotation, u),
            new Vector2(Mathf.Lerp(a.X, b.X, u), Mathf.Lerp(a.Y, b.Y, u)),
            new Vector2(Mathf.Lerp(a.ScaleX, b.ScaleX, u), Mathf.Lerp(a.ScaleY, b.ScaleY, u)),
            a.Visible, a.Z);

        static BonePose Pose(RigKey key) => new(key.Rotation, new(key.X, key.Y), new(key.ScaleX, key.ScaleY), key.Visible, key.Z);
    }

    /// <summary>Canvas-space transform of every bone at a frame: parent * T(pivot+offset) * R * S * T(-pivot).</summary>
    public Dictionary<string, (Transform2D World, BonePose Pose)> Evaluate(RigAnimation? animation, float frame,
        IReadOnlyDictionary<string, BonePose>? overrides = null)
    {
        var result = new Dictionary<string, (Transform2D, BonePose)>(Bones.Count);
        foreach (var (bone, _) in Hierarchy())
        {
            var pose = overrides is not null && overrides.TryGetValue(bone.Id, out var o) ? o : Sample(bone, animation, frame);
            var parent = bone.Parent is not null && result.TryGetValue(bone.Parent, out var p) ? p.Item1 : Transform2D.Identity;
            var local = new Transform2D(Mathf.DegToRad(pose.Rotation), pose.Scale, 0f, bone.Pivot + pose.Offset)
                        * new Transform2D(0f, -bone.Pivot);
            result[bone.Id] = (parent * local, pose);
        }
        return result;
    }

    /// <summary>Bones sorted back-to-front for drawing at the given evaluated pose.</summary>
    public List<RigBone> DrawOrder(Dictionary<string, (Transform2D World, BonePose Pose)> evaluated) =>
        Bones.Select((bone, index) => (bone, index))
            .OrderBy(x => x.bone.Order + (evaluated.TryGetValue(x.bone.Id, out var e) ? e.Pose.Z : 0))
            .ThenBy(x => x.index)
            .Select(x => x.bone)
            .ToList();
}

/// <summary>Reads/writes <c>Game/CharacterLibrary/Parts/&lt;character&gt;/rig.json</c> and builds a starter rig from the part PNGs.</summary>
internal static class BoneRigStore
{
    public const string FileName = "rig.json";

    public static string PartsRoot => ProjectSettings.GlobalizePath("res://CharacterLibrary/Parts");

    public static IReadOnlyList<string> Characters(string? root = null) =>
        Directory.Exists(root ?? PartsRoot)
            ? Directory.GetDirectories(root ?? PartsRoot)
                .Where(d => Directory.GetFiles(d, "*.png").Length > 0 || File.Exists(Path.Combine(d, FileName)))
                .Select(Path.GetFileName).OfType<string>().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
            : [];

    public static string Folder(string character, string? root = null) => Path.Combine(root ?? PartsRoot, character);

    public static BoneRigDocument Load(string character, string? root = null)
    {
        string folder = Folder(character, root);
        string path = Path.Combine(folder, FileName);
        var doc = File.Exists(path) ? BoneRigDocument.FromJson(File.ReadAllText(path)) : CreateDefault(character, folder);
        doc.Character = character;
        AddMissingImages(doc, folder);
        return doc;
    }

    /// <summary>Atomic save (temp file + replace) so a crash never leaves a half-written rig.</summary>
    public static void Save(BoneRigDocument doc, string? root = null)
    {
        doc.Validate();
        string path = Path.Combine(Folder(doc.Character, root), FileName);
        string temp = path + ".tmp";
        File.WriteAllText(temp, doc.ToJson());
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }

    private static readonly (string Key, string Parent, string Label)[] KnownParts =
    [
        ("hips", "", "Quadril"), ("torso", "hips", "Tórax"), ("head", "torso", "Cabeça"), ("face", "torso", "Rosto"),
        ("back-hair", "face", "Cabelo (trás)"), ("front-hair", "face", "Cabelo (frente)"), ("eye-left", "face", "Olho esq."),
        ("eye-right", "face", "Olho dir."), ("brows", "face", "Sobrancelhas"), ("mouth", "face", "Boca"),
        ("upper-arm-left", "torso", "Braço esq."), ("forearm-left", "upper-arm-left", "Antebraço esq."), ("hand-left", "forearm-left", "Mão esq."),
        ("upper-arm-right", "torso", "Braço dir."), ("forearm-right", "upper-arm-right", "Antebraço dir."), ("hand-right", "forearm-right", "Mão dir."),
        ("thigh-left", "hips", "Coxa esq."), ("shin-left", "thigh-left", "Canela esq."), ("foot-left", "shin-left", "Pé esq."),
        ("thigh-right", "hips", "Coxa dir."), ("shin-right", "thigh-right", "Canela dir."), ("foot-right", "shin-right", "Pé dir.")
    ];

    /// <summary>Bone id from a part file name: "11-upper-arm-left.png" → "upper-arm-left".</summary>
    public static string BoneId(string file)
    {
        string stem = Path.GetFileNameWithoutExtension(file);
        int dash = stem.IndexOf('-');
        return dash > 0 && stem[..dash].All(char.IsDigit) ? stem[(dash + 1)..] : stem;
    }

    private static BoneRigDocument CreateDefault(string character, string folder)
    {
        var doc = new BoneRigDocument { Character = character };
        AddMissingImages(doc, folder);
        foreach (var bone in doc.Bones)
        {
            var known = KnownParts.FirstOrDefault(k => k.Key == bone.Id);
            if (known.Key is null) continue;
            bone.Label = known.Label;
            if (known.Parent.Length > 0 && doc.Bone(known.Parent) is not null && !doc.WouldCycle(bone.Id, known.Parent))
                bone.Parent = known.Parent;
        }
        doc.Animations.Add(new RigAnimation { Name = "idle" });
        return doc;
    }

    /// <summary>
    /// Every PNG in the folder gets a bone (pivot at its opaque centre); files already rigged are left alone.
    /// A PNG named after a sprite-less bone ("10-torso.png" → bone "torso") dresses that bone instead.
    /// </summary>
    private static void AddMissingImages(BoneRigDocument doc, string folder)
    {
        if (!Directory.Exists(folder)) return;
        int order = doc.Bones.Count == 0 ? 0 : doc.Bones.Max(b => b.Order) + 10;
        foreach (var file in Directory.GetFiles(folder, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(file);
            if (doc.Bones.Any(b => string.Equals(b.Image, name, StringComparison.OrdinalIgnoreCase))) continue;
            if (doc.Bone(BoneId(name)) is { Image: null } bare)
            {
                bare.Image = name;
                continue;
            }
            using var image = Image.LoadFromFile(file);
            if (doc.CanvasWidth == 0) { doc.CanvasWidth = image.GetWidth(); doc.CanvasHeight = image.GetHeight(); }
            var used = image.GetUsedRect();
            string id = BoneId(name);
            while (doc.Bone(id) is not null) id += "_";
            doc.Bones.Add(new RigBone
            {
                Id = id, Label = id, Image = name, Order = order,
                Pivot = used.Size == Vector2I.Zero ? new Vector2(image.GetWidth(), image.GetHeight()) / 2 : used.GetCenter()
            });
            order += 10;
        }
    }
}
