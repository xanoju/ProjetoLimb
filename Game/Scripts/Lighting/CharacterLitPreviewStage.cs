using Godot;
using System.Text.Json.Nodes;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class CharacterLitPreviewStage : Node2D
{
    public bool PreviewEnabled { get; set; } = true;
    public float AmbientBrightness { get; set; } = 0.56f;
    public bool UseNormalMap { get; set; } = true;
    public float NormalStrength { get; set; } = 1.35f;
    public float SpecularStrength { get; set; } = 0.45f;
    public bool CastShadows { get; set; } = true;
    public bool RimLightEnabled { get; set; } = true;

    private static ImageTexture? studioSlateTexture;
    private Control? hostControl;
    private partial class BackVfxCanvas : Node2D
    {
        public CharacterFrameCanvas? Source;
        public bool Additive;
        public override void _Draw()
        {
            if (Source is null || Source.Frame is null || Source.FrameData is null || !Source.LitPreviewActive) return;
            var rect = Source.FrameRect;
            var texSize = Source.Frame.GetSize();
            Vector2 charScale = new(rect.Size.X / Math.Max(1f, texSize.X), rect.Size.Y / Math.Max(1f, texSize.Y));
            foreach (var vfx in FrameVfxDrawing.OrderedLayers(Source.FrameData, frontOnly: false, backOnly: true))
                FrameVfxDrawing.DrawInCharacterView(this, vfx, texSize, Source.PixelToView, charScale, Source.Mirror, Source.ShakeOffset, Additive);
        }
    }

    private Sprite2D? backdropSprite;
    private BackVfxCanvas? backVfxNormal, backVfxAdd;
    private Sprite2D? characterSprite;
    private LightOccluder2D? characterOccluder;
    private Node2D? modulateNode;
    private Node2D? rimLight;
    private readonly List<(string Type, Node2D Node)> lightPool = [];
    private bool stageActive = true;
    private string lastOccSpriteKey = "";

    public override void _Ready()
    {
        hostControl = GetParent() as Control;
        BuildNodes();
    }

    public override void _ExitTree()
    {
        DisposeModulateNode();
    }

    public void SetPreviewActive(bool active)
    {
        stageActive = active;
        Visible = active && PreviewEnabled;
        SyncModulateState(active && PreviewEnabled);
    }

    private void BuildNodes()
    {
        backdropSprite = LitNodeFactory.CreateSprite(receiverMask: 1, selfShadow: false, specularStrength: 0.22f, specularK: 20f);
        backdropSprite.Name = "StudioBackdropLit";
        backdropSprite.ZIndex = -10;
        backdropSprite.Texture = LitSpriteAssetCache.GetCanvasTexture(GetStudioSlate(), "studio_slate_bg", 0.7f, isArena: true, 0.20f, enableNormalMap: true);
        backdropSprite.Modulate = new Color(0.86f, 0.89f, 0.94f, 1f);
        AddChild(backdropSprite);

        backVfxNormal = new BackVfxCanvas
        {
            Name = "BackVfxNormal",
            ZIndex = -2,
            Additive = false,
            Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        AddChild(backVfxNormal);

        backVfxAdd = new BackVfxCanvas
        {
            Name = "BackVfxAdditive",
            ZIndex = -1,
            Additive = true,
            Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded, BlendMode = CanvasItemMaterial.BlendModeEnum.Add }
        };
        AddChild(backVfxAdd);

        characterSprite = LitNodeFactory.CreateSprite(receiverMask: 2, selfShadow: false, specularStrength: 0.48f, specularK: 30f);
        characterSprite.Name = "CharacterFrameLit";
        characterSprite.ZIndex = 0;
        AddChild(characterSprite);

        characterOccluder = new LightOccluder2D
        {
            Name = "CharacterFrameOccluder",
            OccluderLightMask = 1,
            SdfCollision = true
        };
        characterSprite.AddChild(characterOccluder);

        rimLight = LitNodeFactory.CreateDirectionalLight();
        rimLight.Name = "StudioRimLight";
        AddChild(rimLight);

        LitNodeFactory.RefreshLightRanges(backdropSprite);
        LitNodeFactory.RefreshLightRanges(characterSprite);
    }

    private static ImageTexture GetStudioSlate()
    {
        if (studioSlateTexture is not null) return studioSlateTexture;
        const int sz = 256;
        var img = Image.CreateEmpty(sz, sz, false, Image.Format.Rgb8);
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                bool checker = ((x / 32) + (y / 32)) % 2 == 0;
                float baseV = checker ? 0.20f : 0.235f;
                float grid = (x % 32 == 0 || y % 32 == 0) ? 0.025f : 0f;
                float v = baseV + grid;
                img.SetPixel(x, y, new Color(v * 0.94f, v * 0.97f, v * 1.05f));
            }
        }
        return studioSlateTexture = ImageTexture.CreateFromImage(img);
    }

    private void SyncModulateState(bool enabled)
    {
        bool wantInTree = enabled && IsInsideTree() && IsVisibleInTree();
        if (wantInTree)
        {
            if (modulateNode is null || !GodotObject.IsInstanceValid(modulateNode))
            {
                modulateNode = LitNodeFactory.CreateModulate(Colors.White, 1f);
                modulateNode.Name = "StudioCanvasModulate";
            }
            if (modulateNode.GetParent() != this)
                AddChild(modulateNode);
            float b = Math.Clamp(AmbientBrightness, 0.08f, 1.2f);
            LitNodeFactory.ConfigureModulate(modulateNode, new Color(0.84f, 0.88f, 0.96f), b);
        }
        else
        {
            DisposeModulateNode();
        }
    }

    private void DisposeModulateNode()
    {
        if (modulateNode is null) return;
        if (GodotObject.IsInstanceValid(modulateNode))
        {
            LitNodeFactory.ConfigureModulate(modulateNode, Colors.White, 1f);
            if (modulateNode.GetParent() == this)
                RemoveChild(modulateNode);
            modulateNode.QueueFree();
        }
        modulateNode = null;
    }

    public void Sync(
        CharacterFrameCanvas canvas,
        JsonObject? animation,
        int frameIndex,
        double timeMs,
        string spritePath)
    {
        bool show = stageActive && PreviewEnabled;
        Visible = show;
        canvas.LitPreviewActive = show;
        SyncModulateState(show);
        if (backVfxNormal is not null) { backVfxNormal.Source = canvas; backVfxNormal.QueueRedraw(); }
        if (backVfxAdd is not null) { backVfxAdd.Source = canvas; backVfxAdd.QueueRedraw(); }
        if (!show)
        {
            HideLights();
            if (rimLight is not null) rimLight.Visible = false;
            return;
        }

        if (backdropSprite is null || characterSprite is null || characterOccluder is null)
            return;

        Vector2 hostSize = hostControl?.Size ?? canvas.Size;
        if (hostSize.X > 1 && hostSize.Y > 1)
        {
            var slate = GetStudioSlate();
            backdropSprite.Position = Vector2.Zero;
            backdropSprite.Scale = new Vector2(hostSize.X / slate.GetWidth(), hostSize.Y / slate.GetHeight());
            backdropSprite.Visible = true;
        }

        if (canvas.Frame is null)
        {
            characterSprite.Visible = false;
            characterOccluder.Visible = false;
            HideLights();
            if (rimLight is not null) rimLight.Visible = false;
            return;
        }

        var rect = canvas.FrameRect;
        var texSize = canvas.Frame.GetSize();
        var shake = canvas.ShakeOffset;
        float sx = rect.Size.X / Math.Max(1f, texSize.X);
        float sy = rect.Size.Y / Math.Max(1f, texSize.Y);

        string safeKey = string.IsNullOrWhiteSpace(spritePath) ? $"inline_{texSize.X}x{texSize.Y}" : spritePath;
        characterSprite.Set("specular_strength", Math.Clamp(SpecularStrength, 0f, 2f));
        characterSprite.Texture = LitSpriteAssetCache.GetCanvasTexture(
            canvas.Frame,
            safeKey,
            NormalStrength,
            isArena: false,
            specularIntensity: SpecularStrength,
            enableNormalMap: UseNormalMap);
        characterSprite.Visible = true;

        if (canvas.Mirror)
        {
            characterSprite.Position = new Vector2(canvas.Size.X - rect.Position.X + shake.X, rect.Position.Y + shake.Y);
            characterSprite.Scale = new Vector2(-sx, sy);
        }
        else
        {
            characterSprite.Position = rect.Position + shake;
            characterSprite.Scale = new Vector2(sx, sy);
        }

        if (CastShadows)
        {
            if (lastOccSpriteKey != safeKey)
            {
                lastOccSpriteKey = safeKey;
                characterOccluder.Occluder = LitSpriteAssetCache.GetOccluder(canvas.Frame, safeKey);
            }
            characterOccluder.Visible = characterOccluder.Occluder is not null;
        }
        else
        {
            characterOccluder.Visible = false;
        }

        if (rimLight is not null)
        {
            LitNodeFactory.ConfigureDirectionalLight(
                rimLight,
                RimLightEnabled,
                new Color("ffe8cc"),
                energy: 0.42f,
                angleDeg: -48f,
                height: 0.65f,
                shadows: false,
                lightMask: 2);
        }

        if (animation is null)
        {
            HideLights();
            return;
        }

        var active = SkillLightDefinition.ActiveLights(animation, frameIndex, timeMs);
        EnsureLightPoolTypes(active);

        Transform2D toGlobal = GetGlobalTransformWithCanvas();
        for (int i = 0; i < active.Count; i++)
        {
            var entry = active[i];
            var l = entry.Light;
            string type = l["type"]?.ToString() ?? "point";
            var node = lightPool[i].Node;

            float lx = (float)AnimationUsagePlan.Number(l, "x", texSize.X * 0.5);
            float ly = (float)AnimationUsagePlan.Number(l, "y", texSize.Y * 0.5);
            float ex = (float)AnimationUsagePlan.Number(l, "end_x", lx + 80);
            float ey = (float)AnimationUsagePlan.Number(l, "end_y", ly);

            Vector2 localPos = canvas.PixelToView(new Vector2(lx, ly)) + shake;
            Vector2 localEnd = canvas.PixelToView(new Vector2(ex, ey)) + shake;
            Vector2 worldPos = toGlobal * localPos;
            Vector2 worldEnd = toGlobal * localEnd;

            LitNodeFactory.ConfigureSkillLight(
                node,
                type,
                l,
                worldPos,
                worldEnd,
                sy,
                entry.IntensityFactor,
                CastShadows,
                attackerIsPlayer: true,
                facingLeft: canvas.Mirror);
        }

        for (int i = active.Count; i < lightPool.Count; i++)
        {
            lightPool[i].Node.Visible = false;
            lightPool[i].Node.Set("enabled", false);
        }
    }

    private void EnsureLightPoolTypes(List<ActiveSkillLight> active)
    {
        for (int i = 0; i < active.Count; i++)
        {
            string wantedType = active[i].Light["type"]?.ToString() ?? "point";
            if (i < lightPool.Count)
            {
                if (lightPool[i].Type == wantedType && GodotObject.IsInstanceValid(lightPool[i].Node))
                    continue;
                if (GodotObject.IsInstanceValid(lightPool[i].Node))
                {
                    RemoveChild(lightPool[i].Node);
                    lightPool[i].Node.QueueFree();
                }
                var replacement = LitNodeFactory.CreateSkillLightNode(wantedType);
                AddChild(replacement);
                lightPool[i] = (wantedType, replacement);
            }
            else
            {
                var created = LitNodeFactory.CreateSkillLightNode(wantedType);
                AddChild(created);
                lightPool.Add((wantedType, created));
            }
        }
    }

    private void HideLights()
    {
        foreach (var (_, node) in lightPool)
        {
            if (GodotObject.IsInstanceValid(node))
            {
                node.Visible = false;
                node.Set("enabled", false);
            }
        }
    }
}
