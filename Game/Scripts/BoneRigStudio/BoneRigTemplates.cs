using System.Text.RegularExpressions;
using Godot;

namespace Threadbound.BoneRigStudio;

/// <summary>How a new skeleton (created without sprites) starts.</summary>
internal enum SkeletonTemplate { Humanoid, Empty }

/// <summary>
/// Starter skeletons for characters that have no part PNGs yet. The humanoid one copies the cyborg's 22 bones
/// (same ids, parents, joints and draw order), so every animation made for the cyborg plays on it unchanged.
/// Sprite-less bones are drawn as capsules ("manequim") until a PNG with the bone's name shows up.
/// </summary>
internal static partial class BoneRigTemplates
{
    public const int CanvasWidth = 960;
    public const int CanvasHeight = 544;

    private readonly record struct Part(string Id, string? Parent, string Label, float PivotX, float PivotY, int Order, bool Visible, RigShape Shape);

    // Joints and draw order taken from CharacterLibrary/Parts/cyborg/rig.json; capsules traced over the cyborg's parts.
    private static readonly Part[] Humanoid =
    [
        new("hips", null, "Quadril", 480, 300, 80, true, new(445, 318, 515, 318, 28)),
        new("torso", "hips", "Tórax", 482, 296, 90, true, new(484, 285, 490, 180, 36)),
        new("face", "torso", "Cabeça (rosto)", 502, 172, 160, true, new(503, 92, 503, 132, 46)),
        new("head", "face", "Cabeça pronta (alternativa)", 502, 172, 165, false, new(503, 92, 503, 132, 46)),
        new("back-hair", "face", "Cabelo (trás)", 505, 70, 10, true, new(462, 62, 548, 62, 34)),
        new("eye-left", "face", "Olho esq.", 494, 121, 170, true, new(494, 121, 494, 121, 8)),
        new("eye-right", "face", "Olho dir.", 537, 130, 180, true, new(537, 130, 537, 130, 8)),
        new("brows", "face", "Sobrancelhas", 515, 115, 190, true, new(488, 108, 542, 112, 4)),
        new("mouth", "face", "Boca", 508, 151, 200, true, new(500, 151, 516, 151, 4)),
        new("front-hair", "face", "Cabelo (frente)", 505, 70, 210, true, new(470, 44, 540, 44, 20)),
        new("upper-arm-left", "torso", "Braço esq.", 438, 170, 100, true, new(438, 170, 382, 248, 17)),
        new("forearm-left", "upper-arm-left", "Antebraço esq.", 382, 248, 110, true, new(382, 248, 452, 258, 14)),
        new("hand-left", "forearm-left", "Mão esq.", 452, 258, 120, true, new(456, 257, 478, 252, 15)),
        new("upper-arm-right", "torso", "Braço dir.", 512, 180, 130, true, new(512, 180, 585, 262, 17)),
        new("forearm-right", "upper-arm-right", "Antebraço dir.", 585, 262, 140, true, new(585, 262, 588, 226, 14)),
        new("hand-right", "forearm-right", "Mão dir.", 588, 226, 150, true, new(588, 222, 590, 198, 15)),
        new("thigh-left", "hips", "Coxa esq.", 462, 310, 20, true, new(462, 310, 418, 395, 21)),
        new("shin-left", "thigh-left", "Canela esq.", 418, 395, 30, true, new(418, 395, 372, 462, 17)),
        new("foot-left", "shin-left", "Pé esq.", 372, 462, 40, true, new(372, 470, 340, 506, 13)),
        new("thigh-right", "hips", "Coxa dir.", 505, 310, 50, true, new(505, 310, 582, 395, 21)),
        new("shin-right", "thigh-right", "Canela dir.", 582, 395, 60, true, new(582, 395, 596, 462, 17)),
        new("foot-right", "shin-right", "Pé dir.", 596, 462, 70, true, new(598, 470, 626, 504, 13))
    ];

    public static int HumanoidBoneCount => Humanoid.Length;

    public static BoneRigDocument Create(string character, SkeletonTemplate template)
    {
        var doc = new BoneRigDocument { Character = character, CanvasWidth = CanvasWidth, CanvasHeight = CanvasHeight };
        if (template == SkeletonTemplate.Humanoid)
        {
            foreach (var p in Humanoid)
                doc.Bones.Add(new RigBone
                {
                    Id = p.Id, Parent = p.Parent, Label = p.Label, PivotX = p.PivotX, PivotY = p.PivotY,
                    Order = p.Order, Visible = p.Visible, Shape = p.Shape.Clone()
                });
        }
        else
        {
            doc.Bones.Add(new RigBone
            {
                Id = "raiz", Label = "Raiz", PivotX = 480, PivotY = 300, Order = 0,
                Shape = new RigShape(480, 300, 480, 300, 18)
            });
        }
        doc.Animations.Add(new RigAnimation { Name = "idle" });
        return doc;
    }

    /// <summary>New bone hanging from <paramref name="parent"/>: it starts at the parent's tip and keeps its direction.</summary>
    public static RigBone NewChild(BoneRigDocument doc, RigBone? parent)
    {
        string id = UniqueId(doc, "osso");
        var start = parent?.Shape?.B ?? parent?.Pivot + new Vector2(0, -60) ?? new Vector2(CanvasWidth / 2f, CanvasHeight / 2f);
        var direction = parent?.Shape is { } s && s.A.DistanceTo(s.B) > 1f ? (s.B - s.A).Normalized() : Vector2.Up;
        float radius = parent?.Shape is { } ps ? Math.Max(6f, ps.Radius * 0.8f) : 14f;
        return new RigBone
        {
            Id = id,
            Label = "Osso " + id[4..],
            Parent = parent?.Id,
            Pivot = start.Round(),
            Order = (parent?.Order ?? 0) + 5,
            Shape = new RigShape(start.X, start.Y, start.X + direction.X * 60, start.Y + direction.Y * 60, radius)
        };
    }

    public static string UniqueId(BoneRigDocument doc, string stem)
    {
        for (int i = 1; ; i++)
            if (doc.Bone(stem + i) is null) return stem + i;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,39}$")]
    private static partial Regex SlugPattern();

    /// <summary>"Meu Ninja" → "meu-ninja"; null when nothing usable is left.</summary>
    public static string? Slug(string text)
    {
        string slug = Regex.Replace(text.Trim().ToLowerInvariant().Replace(' ', '-'), "[^a-z0-9_-]", "");
        return SlugPattern().IsMatch(slug) ? slug : null;
    }

    /// <summary>Creates <c>Parts/&lt;character&gt;/rig.json</c>; optionally brings the cyborg's animations along.</summary>
    public static BoneRigDocument CreateOnDisk(string character, SkeletonTemplate template, bool copyCyborgAnimations, string? root = null)
    {
        string folder = BoneRigStore.Folder(character, root);
        if (Directory.Exists(folder)) throw new IOException($"Já existe a pasta {character}.");
        var doc = Create(character, template);
        if (template == SkeletonTemplate.Humanoid && copyCyborgAnimations
            && File.Exists(Path.Combine(BoneRigStore.Folder("cyborg", root), BoneRigStore.FileName)))
        {
            var cyborg = BoneRigStore.Load("cyborg", root);
            doc.Animations = BoneRigDocument.FromJson(new BoneRigDocument { Bones = doc.Bones, Animations = cyborg.Animations }.ToJson()).Animations;
        }
        Directory.CreateDirectory(folder);
        BoneRigStore.Save(doc, root);
        return doc;
    }
}
