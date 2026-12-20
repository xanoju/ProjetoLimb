using Godot;
using System.Text.Json.Nodes;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class DuelLitStage : Node2D
{
    private Node2D? contactLight;
    private Color arenaGrade = Colors.White;
    private float framing;
    private static readonly JsonObject ContactLightData = new()
    {
        ["mask"] = "arena", ["color"] = "#ffb665", ["radius"] = 255.0, ["height"] = 62.0, ["energy"] = 1.35
    };

    // Same local coordinates as the fighter sprites. Keep authored skill lights independent.
    public void SetCombatLighting(float blend, float pulse, Vector2 position, float scale, Color? tint = null)
    {
        framing = blend;
        float dim = pulse * Atmosphere.SkillFlashDim;
        arenaGrade = Colors.White.Lerp(Outdoor ? new Color(.91f, .93f, .98f) : new Color(.77f, .81f, .92f), blend)
            * new Color(1f - dim, 1f - dim, 1f - dim * .75f);
        if (pulse <= .005f)
        {
            if (contactLight is { Visible: true })
            {
                contactLight.Visible = false;
                contactLight.Set("enabled", false);
            }
            return;
        }
        if (contactLight is null)
        {
            contactLight = LitNodeFactory.CreateSkillLightNode("point");
            contactLight.Name = "ContactBounce";
            AddChild(contactLight);
        }
        LitNodeFactory.ConfigureSkillLight(contactLight, "point", ContactLightData,
            GetGlobalTransformWithCanvas() * position, Vector2.Zero, scale, pulse, false, true, false);
        if (tint is { } color) contactLight.Set("color", color);
    }

    public bool IsToolPreview { get; init; }
    public DuelLitAtmosphere Atmosphere { get; set; } = new();
    public bool IsActive => Visible && Atmosphere.Enabled;
    public int ActiveSkillLightCount { get; private set; }
    public int ActiveOccluderCount { get; private set; }
    public LitNodeFactory.LitPostStack? PostStack => postStack;

    private sealed class PendingLight
    {
        public required string Type;
        public required JsonObject Light;
        public required Vector2 Pos;
        public required Vector2 EndPos;
        public required float PixelScale;
        public required float IntensityFactor;
        public required bool AttackerIsPlayer;
        public required bool FacingLeft;
    }

    private readonly List<Sprite2D> arenaBgPool = [];
    private readonly List<Sprite2D> arenaFgPool = [];
    private readonly List<ParallaxLayerDraw> bgDraws = [];
    private readonly List<ParallaxLayerDraw> fgDraws = [];
    private readonly List<(string Type, Node2D Node)> lightPool = [];
    private readonly List<PendingLight> pendingLights = [];

    private Sprite2D playerSprite = null!, enemySprite = null!;
    private LightOccluder2D playerOccluder = null!, enemyOccluder = null!;
    private Node2D modulateNode = null!;
    private Node2D directionalLight = null!;
    private LitNodeFactory.LitPostStack? postStack;
    private string lastPlayerOccKey = "", lastEnemyOccKey = "";
    private readonly Dictionary<Sprite2D, float> spriteSpecularCache = [];
    private readonly Dictionary<Sprite2D, (Texture2D Tex, string Key)> arenaTextureKeyCache = [];
    private Color lastAmbColor = new(-1f, -1f, -1f, -1f), lastParsedAmbColor = new("d8deec"), lastParsedDirColor = new("ffe6c8");
    private string? lastParsedAmbHex, lastParsedDirHex;
    private float lastAmbEnergy = -1f;
    private float smoothedMaxActiveEnergy, smoothedMaxBloomBoost;
    private sealed class AttackerLightState
    {
        public string AnimKey = "";
        public float Factor;
        public float CarryRemaining;
        public readonly List<(string Type, JsonObject Light, Vector2 LocalPos, Vector2 LocalEnd, float PixelScale)> CarryLights = [];

        public void Reset()
        {
            AnimKey = "";
            Factor = 0f;
            CarryRemaining = 0f;
            CarryLights.Clear();
        }
    }
    private readonly AttackerLightState playerLightState = new(), enemyLightState = new();
    private bool hasLastDirState, lastDirEnabled, lastDirShadows;
    private Color lastDirColor;
    private float lastDirEnergy, lastDirAngle, lastDirHeight;

    private void ApplySpriteLightingTexture(Sprite2D sp, float spec, Texture2D canvasTex)
    {
        if (!spriteSpecularCache.TryGetValue(sp, out float prevSpec) || MathF.Abs(prevSpec - spec) > 0.001f)
        {
            spriteSpecularCache[sp] = spec;
            sp.Set("specular_strength", spec);
        }
        if (!ReferenceEquals(sp.Texture, canvasTex))
            sp.Texture = canvasTex;
    }

    public override void _Ready()
    {
        modulateNode = LitNodeFactory.CreateModulate(Colors.White, 1f);
        modulateNode.Name = "DuelCanvasModulate";
        AddChild(modulateNode);

        directionalLight = LitNodeFactory.CreateDirectionalLight();
        directionalLight.Name = "DuelDirectionalLight";
        AddChild(directionalLight);

        playerSprite = LitNodeFactory.CreateSprite(receiverMask: 2, selfShadow: false, specularStrength: 0.45f, specularK: 28f);
        playerSprite.Name = "DuelPlayerLitSprite";
        playerSprite.ZIndex = -3;
        AddChild(playerSprite);

        playerOccluder = new LightOccluder2D { Name = "DuelPlayerOccluder", OccluderLightMask = 2, SdfCollision = true };
        playerSprite.AddChild(playerOccluder);

        enemySprite = LitNodeFactory.CreateSprite(receiverMask: 4, selfShadow: false, specularStrength: 0.45f, specularK: 28f);
        enemySprite.Name = "DuelEnemyLitSprite";
        enemySprite.ZIndex = -2;
        AddChild(enemySprite);

        enemyOccluder = new LightOccluder2D { Name = "DuelEnemyOccluder", OccluderLightMask = 4, SdfCollision = true };
        enemySprite.AddChild(enemyOccluder);

        LitNodeFactory.RefreshLightRanges(playerSprite);
        LitNodeFactory.RefreshLightRanges(enemySprite);

        if (!IsToolPreview)
        {
            postStack = new LitNodeFactory.LitPostStack(baseLayer: 10);
            AddChild(postStack.Host);
        }
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(modulateNode))
            LitNodeFactory.ConfigureModulate(modulateNode, Colors.White, 1f);
    }

    // Both passes live inside the arena. Roofs occlude the disk, actors occlude the light shafts.
    private ColorRect? skyPass, terrainPass;
    private bool Outdoor => Atmosphere.SkyLight is "moon" or "sun";

    private ColorRect CreateSkyPass(bool sky)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/ArenaSkyLight.gdshader") };
        material.SetShaderParameter("sky_pass", sky);
        var rect = new ColorRect
        {
            Name = sky ? "SkySource" : "ArenaIrradiance", ZIndex = -6,
            Material = material, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        AddChild(rect);
        return rect;
    }

    private void SyncSkyLight(Rect2 area, float horizon, float ground, float anchor, float scale)
    {
        if (!Outdoor || !area.HasArea()) return;
        int skyIndex = bgDraws.FindLastIndex(d => d.LayerId == "sky");
        bool moon = Atmosphere.SkyLight == "moon";
        float rad = Mathf.DegToRad(Atmosphere.DirectionalAngleDeg);
        float strength = Atmosphere.DirectionalEnabled ? Math.Clamp(Atmosphere.DirectionalEnergy * 1.8f, 0f, 1.5f) : 0;
        // Follow the vertical reframing of the wide shot, behind the bridge railing.
        var source = new Vector2(.5f - MathF.Cos(rad) * .45f, .060f + framing * .053f);
        var direction = new Vector2(MathF.Cos(rad), MathF.Sin(rad));
        Color key = LitNodeFactory.ParseHex(Atmosphere.DirectionalColor, Colors.White);

        void Update(ColorRect plane)
        {
            plane.Visible = true;
            plane.Position = area.Position;
            plane.Size = area.Size;
            var mat = (ShaderMaterial)plane.Material;
            mat.SetShaderParameter("moon", moon);
            mat.SetShaderParameter("aspect", area.Size.X / area.Size.Y);
            mat.SetShaderParameter("source", source);
            mat.SetShaderParameter("ray_dir", direction);
            mat.SetShaderParameter("strength", strength);
            mat.SetShaderParameter("key_color", key);
            mat.SetShaderParameter("shadows", Atmosphere.ShadowsEnabled);
            mat.SetShaderParameter("deck", new Vector4((horizon - area.Position.Y) / area.Size.Y,
                (ground - area.Position.Y) / area.Size.Y, (anchor - area.Position.X) / area.Size.X, scale));
        }

        if (skyIndex >= 0)
        {
            skyPass ??= CreateSkyPass(true);
            skyPass.ZIndex = arenaBgPool[skyIndex].ZIndex;
            if (skyPass.GetIndex() < arenaBgPool[skyIndex].GetIndex()) MoveChild(skyPass, -1);
            Update(skyPass);
        }
        terrainPass ??= CreateSkyPass(false);
        Update(terrainPass);
    }

    /// <summary>
    /// ZIndex of the first background draw of a parallax layer (one layer can emit several tiled draws,
    /// so Z is per draw, not per layer). Null when the layer is not drawn this frame.
    /// </summary>
    public int? BackgroundLayerZ(string layerId)
    {
        for (int i = 0; i < bgDraws.Count; i++)
            if (bgDraws[i].LayerId == layerId) return -30 + i;
        return null;
    }

    /// <summary>
    /// Plane separation while in combat: distant planes go cooler and softer (lower value) so the
    /// fighters' silhouettes and the floor they stand on keep the contrast. Floor and fighters untouched.
    /// </summary>
    private Color DepthFocus(ParallaxLayerDraw d)
    {
        if (framing <= .001f || d.IsWorldFloorLocked) return Colors.White;
        Color cool = d.LayerId switch
        {
            "sky" => new Color(.86f, .9f, 1f),
            "far_skyline" => new Color(.8f, .85f, .98f),
            "mid_hangar" or "mid_structures" => new Color(.86f, .89f, .98f),
            "fg_framing" => new Color(.78f, .8f, .88f),
            _ => Colors.White
        };
        return Colors.White.Lerp(cool, framing);
    }

    private Color OutdoorTint(ParallaxLayerDraw d)
    {
        bool moon = Atmosphere.SkyLight == "moon";
        if (d.LayerId == "sky") return moon ? new(.28f, .52f, .87f) : new(.86f, 1.36f, 1.88f);
        if (d.LayerId == "far_skyline") return moon ? new(.62f, .84f, 1.14f) : new(1.10f, 1.16f, 1.34f);
        if (d.LayerId is "mid_hangar" or "mid_structures") return moon ? new(.68f, .87f, 1.02f) : new(1.16f, 1.12f, 1.08f);
        if (d.IsWorldFloorLocked) return moon ? new(.86f, 1.09f, 1.34f) : new(1.42f, 1.45f, 1.42f);
        return Colors.White;
    }

    public void BeginFrame()
    {
        Visible = Atmosphere.Enabled;
        if (skyPass is not null) skyPass.Visible = false;
        if (terrainPass is not null) terrainPass.Visible = false;
        pendingLights.Clear();
        ActiveSkillLightCount = 0;
        ActiveOccluderCount = 0;

        if (!Visible)
        {
            SetCombatLighting(0f, 0f, Vector2.Zero, 1f);
            smoothedMaxActiveEnergy = 0f;
            smoothedMaxBloomBoost = 0f;
            playerLightState.Reset();
            enemyLightState.Reset();
            if (lastAmbColor != Colors.White || MathF.Abs(lastAmbEnergy - 1f) > 0.001f)
            {
                lastAmbColor = Colors.White;
                lastAmbEnergy = 1f;
                LitNodeFactory.ConfigureModulate(modulateNode, Colors.White, 1f);
            }
            if (hasLastDirState && (lastDirEnabled || directionalLight.Visible))
            {
                directionalLight.Visible = false;
                directionalLight.Set("enabled", false);
                hasLastDirState = false;
            }
            HidePool(arenaBgPool);
            HidePool(arenaFgPool);
            HideLightPool();
            postStack?.Sync(Atmosphere, 0f);
        }
    }

    public void SyncArenaSingle(Texture2D texture, string path, Rect2 destRect, Rect2 sourceRect, Color tint)
    {
        if (!IsActive) return;
        bgDraws.Clear();
        fgDraws.Clear();
        bgDraws.Add(new ParallaxLayerDraw(texture, path, destRect, sourceRect, false, tint, true, true, "single_backdrop"));
        SyncArenaPool(arenaBgPool, bgDraws, baseZ: -20);
        SyncSkyLight(destRect, destRect.Position.Y + destRect.Size.Y * .52f,
            destRect.Position.Y + destRect.Size.Y * .72f, destRect.GetCenter().X, 1f);
        HidePool(arenaFgPool);
    }

    public void SyncArenaParallax(IAPunkParallaxArena arena, ParallaxCameraState cam)
    {
        if (!IsActive) return;
        bgDraws.Clear();
        fgDraws.Clear();
        arena.CollectLayerDraws(ParallaxPass.Background, cam, bgDraws);
        arena.CollectLayerDraws(ParallaxPass.Foreground, cam, fgDraws);
        SyncArenaPool(arenaBgPool, bgDraws, baseZ: -30);
        SyncArenaPool(arenaFgPool, fgDraws, baseZ: 10);
        if (Outdoor)
        {
            arena.ComputeFloorBandScreenY(cam, out float horizon, out float ground);
            float anchor = cam.ArenaRect.GetCenter().X + (cam.AnchorX - cam.ArenaCenterX) * cam.ArenaZoom * cam.PixelsPerUnit;
            SyncSkyLight(cam.ReferenceHudActive ? cam.StageRect : cam.ArenaRect, horizon, ground, anchor, cam.ArenaZoom);
        }
    }

    private void SyncArenaPool(List<Sprite2D> pool, List<ParallaxLayerDraw> draws, int baseZ)
    {
        while (pool.Count < draws.Count)
        {
            var sp = LitNodeFactory.CreateSprite(receiverMask: 1, selfShadow: false, specularStrength: 0f, specularK: 16f);
            sp.RegionEnabled = true;
            sp.ZIndex = baseZ + pool.Count;
            AddChild(sp);
            LitNodeFactory.RefreshLightRanges(sp);
            pool.Add(sp);
        }

        for (int i = 0; i < draws.Count; i++)
        {
            var d = draws[i];
            var sp = pool[i];
            int z = baseZ + i;
            bool receiveLocalLights = d.IsWorldFloorLocked || (baseZ < 0 && draws.Count <= 1);
            int targetMask = receiveLocalLights ? 1 : 8;
            bool refreshRanges = false;
            if ((int)sp.Get("receiver_mask") != targetMask)
            {
                sp.Set("receiver_mask", targetMask);
                refreshRanges = true;
            }
            if (sp.ZIndex != z)
            {
                sp.ZIndex = z;
                refreshRanges = true;
            }
            if (refreshRanges)
                LitNodeFactory.RefreshLightRanges(sp);

            // Keep 2D painted arena backdrops & asphalt deck matte with flat normals so skill/directional
            // lights add smooth ambient glow without noisy Sobel emboss or plastic specular hot spots.
            const float arenaSpec = 0f;
            if (!arenaTextureKeyCache.TryGetValue(sp, out var cachedArena) || !ReferenceEquals(cachedArena.Tex, d.Texture) || sp.Texture is not CanvasTexture)
            {
                string safeKey = string.IsNullOrWhiteSpace(d.FilePath)
                    ? $"arena_{d.LayerId}_{d.Texture.GetWidth()}x{d.Texture.GetHeight()}"
                    : d.FilePath;
                arenaTextureKeyCache[sp] = (d.Texture, safeKey);
                ApplySpriteLightingTexture(sp, arenaSpec, LitSpriteAssetCache.GetCanvasTexture(
                    d.Texture,
                    safeKey,
                    0f,
                    isArena: true,
                    specularIntensity: arenaSpec,
                    enableNormalMap: false));
            }
            sp.RegionRect = d.SourceRect;
            Color depthTint = Outdoor ? OutdoorTint(d) : d.LayerId switch
            {
                "far_skyline" => new Color(0.79f, 0.78f, 0.88f, 1f),
                "mid_hangar" or "mid_structures" => new Color(0.83f, 0.81f, 0.88f, 1f),
                _ => Colors.White
            };
            sp.Modulate = d.Tint * depthTint * arenaGrade * DepthFocus(d);

            float sx = d.DestRect.Size.X / Math.Max(1f, d.SourceRect.Size.X);
            float sy = d.DestRect.Size.Y / Math.Max(1f, d.SourceRect.Size.Y);
            if (d.MirrorX)
            {
                sp.Position = new Vector2(d.DestRect.Position.X + d.DestRect.Size.X, d.DestRect.Position.Y);
                sp.Scale = new Vector2(-sx, sy);
            }
            else
            {
                sp.Position = d.DestRect.Position;
                sp.Scale = new Vector2(sx, sy);
            }
            sp.Visible = true;
        }

        for (int i = draws.Count; i < pool.Count; i++)
            pool[i].Visible = false;
    }

    public void SyncFighter(
        bool player,
        Texture2D texture,
        string spritePath,
        Rect2I cropRect,
        bool pixelsFlippedX,
        Vector2 screenPos,
        float rotation,
        float scaleX,
        float scaleY,
        float pivotX,
        float pivotY,
        Color tint,
        JsonObject? animation,
        JsonObject? frame,
        int frameIndex,
        double timeMs)
    {
        if (!IsActive) return;

        var sprite = player ? playerSprite : enemySprite;
        var occluder = player ? playerOccluder : enemyOccluder;

        var litMeta = animation?["lit"];
        bool animNormal = litMeta?["normal_map_enabled"]?.ToString() != "false" && Atmosphere.NormalStrength > 0.01f;
        float normStrength = (float)CharacterAnimationProfile.Number(litMeta, "normal_strength", Atmosphere.NormalStrength);
        float specStrength = (float)CharacterAnimationProfile.Number(litMeta, "specular_strength", 0.45);
        bool castShadows = Atmosphere.ShadowsEnabled && litMeta?["cast_shadows"]?.ToString() != "false";

        string rawRes = !string.IsNullOrWhiteSpace(spritePath) ? spritePath
            : !string.IsNullOrWhiteSpace(texture.ResourcePath) ? texture.ResourcePath
            : "";
        // PreparedFrame crops/flips the GPU texture, so cache normals & occluder keyed by crop+flip using the GPU pixels.
        string croppedKey = rawRes.Length > 0
            ? $"duel_{(pixelsFlippedX ? "flip" : "crop")}:{rawRes}@{cropRect.Position.X},{cropRect.Position.Y},{cropRect.Size.X}x{cropRect.Size.Y}"
            : $"duel_builtin_{texture.GetWidth()}x{texture.GetHeight()}_{pixelsFlippedX}";
        string? sigPath = rawRes.StartsWith("res://", StringComparison.Ordinal) ? rawRes : null;

        ApplySpriteLightingTexture(sprite, specStrength, LitSpriteAssetCache.GetCanvasTexture(
            texture,
            croppedKey,
            normStrength,
            isArena: false,
            specularIntensity: specStrength,
            enableNormalMap: animNormal,
            signatureResPath: sigPath));

        sprite.Position = screenPos;
        sprite.Rotation = rotation;
        sprite.Scale = new Vector2(scaleX, scaleY);
        sprite.Offset = new Vector2(-texture.GetWidth() * pivotX, -texture.GetHeight() * pivotY);
        // Keep skin and white hair readable under the cool fill or the sun's warm key.
        sprite.Modulate = Atmosphere.SkyLight switch
        {
            "moon" => tint * new Color(1.16f, 1.035f, .95f),
            "sun" => tint * new Color(.875f, .88f, .90f),
            _ => tint
        };
        sprite.Visible = true;

        occluder.Position = sprite.Offset;
        if (castShadows)
        {
            if (player && lastPlayerOccKey != croppedKey)
            {
                lastPlayerOccKey = croppedKey;
                occluder.Occluder = LitSpriteAssetCache.GetOccluder(texture, croppedKey, sigPath);
            }
            else if (!player && lastEnemyOccKey != croppedKey)
            {
                lastEnemyOccKey = croppedKey;
                occluder.Occluder = LitSpriteAssetCache.GetOccluder(texture, croppedKey, sigPath);
            }
            occluder.Visible = occluder.Occluder is not null;
            if (occluder.Visible) ActiveOccluderCount++;
        }
        else
        {
            occluder.Visible = false;
        }

        var lightState = player ? playerLightState : enemyLightState;
        string animKey = animation?["id"]?.ToString() ?? "";
        float dt = (float)Math.Clamp(GetProcessDeltaTime(), 1.0 / 240.0, 0.05);

        if (animation is not null)
        {
            var lights = SkillLightDefinition.ActiveLights(animation, frameIndex, timeMs);
            Transform2D xf = sprite.GetTransform();
            float pixelScale = Math.Max(0.05f, MathF.Abs(scaleY));
            bool facingLeft = pixelsFlippedX ^ (scaleX < 0f);

            if (lights.Count > 0)
            {
                bool sameBurst = lightState.AnimKey == animKey && lightState.Factor > 0.15f;
                float peakRawFactor = 0f;
                foreach (var entry in lights) peakRawFactor = MathF.Max(peakRawFactor, entry.IntensityFactor);

                // Avoid 7-8Hz impact_pulse strobe across adjacent lit attack frames: ignite fast, damp drops gently.
                float nextBurstFactor = !sameBurst || peakRawFactor >= lightState.Factor
                    ? peakRawFactor
                    : Mathf.Lerp(lightState.Factor, peakRawFactor, Math.Clamp(dt * 4.5f, 0f, 1f));
                float factorGain = peakRawFactor > 0.001f ? nextBurstFactor / peakRawFactor : 1f;

                lightState.AnimKey = animKey;
                lightState.Factor = nextBurstFactor;
                lightState.CarryRemaining = 0.22f;
                lightState.CarryLights.Clear();

                Vector2 MapRawPixelToSprite(float rawX, float rawY)
                {
                    float tx = rawX - cropRect.Position.X;
                    float ty = rawY - cropRect.Position.Y;
                    if (pixelsFlippedX) tx = texture.GetWidth() - tx;
                    return new Vector2(tx, ty);
                }

                foreach (var entry in lights)
                {
                    var l = entry.Light;
                    float lx = (float)AnimationUsagePlan.Number(l, "x", cropRect.Position.X + texture.GetWidth() * 0.5);
                    float ly = (float)AnimationUsagePlan.Number(l, "y", cropRect.Position.Y + texture.GetHeight() * 0.5);
                    float ex = (float)AnimationUsagePlan.Number(l, "end_x", lx + 80);
                    float ey = (float)AnimationUsagePlan.Number(l, "end_y", ly);

                    Vector2 local0 = MapRawPixelToSprite(lx, ly) + sprite.Offset;
                    Vector2 local1 = MapRawPixelToSprite(ex, ey) + sprite.Offset;
                    string lType = l["type"]?.ToString() ?? "point";
                    float smoothedFactor = entry.IntensityFactor * factorGain;

                    lightState.CarryLights.Add((lType, l, local0, local1, pixelScale));
                    pendingLights.Add(new PendingLight
                    {
                        Type = lType,
                        Light = l,
                        Pos = xf * local0,
                        EndPos = xf * local1,
                        PixelScale = pixelScale,
                        IntensityFactor = smoothedFactor,
                        AttackerIsPlayer = player,
                        FacingLeft = facingLeft
                    });
                }
            }
            else if (animKey.Length > 0 && lightState.AnimKey == animKey && lightState.CarryRemaining > 0f && lightState.CarryLights.Count > 0)
            {
                // Bridge brief single-frame unlit gaps inside an ongoing skill burst with a smooth decay tail.
                lightState.CarryRemaining = MathF.Max(0f, lightState.CarryRemaining - dt);
                lightState.Factor *= MathF.Exp(-9f * dt);
                if (lightState.Factor > 0.08f)
                {
                    foreach (var carry in lightState.CarryLights)
                    {
                        pendingLights.Add(new PendingLight
                        {
                            Type = carry.Type,
                            Light = carry.Light,
                            Pos = xf * carry.LocalPos,
                            EndPos = xf * carry.LocalEnd,
                            PixelScale = pixelScale,
                            IntensityFactor = lightState.Factor,
                            AttackerIsPlayer = player,
                            FacingLeft = facingLeft
                        });
                    }
                }
                else
                {
                    lightState.Reset();
                }
            }
            else
            {
                lightState.Reset();
            }
        }
        else
        {
            lightState.Reset();
        }
    }

    public void FinishFrame(double timeSinceImpact)
    {
        if (!IsActive) return;

        EnsureLightPoolTypes();

        float maxActiveEnergy = 0f;
        float maxBloomBoost = 0f;
        Transform2D toGlobal = GetGlobalTransformWithCanvas();

        for (int i = 0; i < pendingLights.Count; i++)
        {
            var p = pendingLights[i];
            float effEnergy = (float)AnimationUsagePlan.Number(p.Light, "energy", 2.0) * p.IntensityFactor;
            float multiplier = p.IntensityFactor;
            if ((p.Light["blend"]?.ToString() ?? "add") == "add")
            {
                // Roll off only the brightest flashes. Keep the authored light and its falloff.
                if (effEnergy > .75f)
                {
                    float excess = effEnergy - .75f;
                    float compressed = .75f + excess / (1f + 1.5f * excess);
                    multiplier *= compressed / effEnergy;
                    effEnergy = compressed;
                }
                maxActiveEnergy = Math.Max(maxActiveEnergy, effEnergy);
                float boost = (float)AnimationUsagePlan.Number(p.Light, "bloom_boost", 0.0) * multiplier;
                maxBloomBoost = Math.Max(maxBloomBoost, boost);
            }

            LitNodeFactory.ConfigureSkillLight(
                lightPool[i].Node,
                p.Type,
                p.Light,
                toGlobal * p.Pos,
                toGlobal * p.EndPos,
                p.PixelScale,
                multiplier,
                Atmosphere.ShadowsEnabled,
                p.AttackerIsPlayer,
                p.FacingLeft);
        }

        for (int i = pendingLights.Count; i < lightPool.Count; i++)
        {
            lightPool[i].Node.Visible = false;
            lightPool[i].Node.Set("enabled", false);
        }
        ActiveSkillLightCount = pendingLights.Count;

        // Smooth ambient dim and bloom boost across multi-frame skill bursts to prevent screen strobing.
        float dt = (float)Math.Clamp(GetProcessDeltaTime(), 1.0 / 240.0, 0.05);
        float energyAlpha = maxActiveEnergy >= smoothedMaxActiveEnergy ? 1f - MathF.Exp(-24f * dt) : 1f - MathF.Exp(-5.5f * dt);
        smoothedMaxActiveEnergy = Mathf.Lerp(smoothedMaxActiveEnergy, maxActiveEnergy, energyAlpha);
        float bloomAlpha = maxBloomBoost >= smoothedMaxBloomBoost ? 1f - MathF.Exp(-24f * dt) : 1f - MathF.Exp(-6.5f * dt);
        smoothedMaxBloomBoost = Mathf.Lerp(smoothedMaxBloomBoost, maxBloomBoost, bloomAlpha);

        float flashDim = Math.Clamp(smoothedMaxActiveEnergy / 3.5f, 0f, 1f) * Atmosphere.SkillFlashDim;
        float ambEnergy = Math.Max(0.05f, Atmosphere.AmbientIntensity - flashDim);
        if (!string.Equals(lastParsedAmbHex, Atmosphere.AmbientColor, StringComparison.Ordinal))
        {
            lastParsedAmbHex = Atmosphere.AmbientColor;
            lastParsedAmbColor = LitNodeFactory.ParseHex(Atmosphere.AmbientColor, new Color("d8deec"));
        }
        Color ambColor = lastParsedAmbColor;
        if (ambColor != lastAmbColor || MathF.Abs(ambEnergy - lastAmbEnergy) > 0.001f)
        {
            lastAmbColor = ambColor;
            lastAmbEnergy = ambEnergy;
            LitNodeFactory.ConfigureModulate(modulateNode, ambColor, ambEnergy);
        }

        if (!string.Equals(lastParsedDirHex, Atmosphere.DirectionalColor, StringComparison.Ordinal))
        {
            lastParsedDirHex = Atmosphere.DirectionalColor;
            lastParsedDirColor = LitNodeFactory.ParseHex(Atmosphere.DirectionalColor, new Color("ffe6c8"));
        }
        Color dirColor = lastParsedDirColor;
        if (!hasLastDirState ||
            lastDirEnabled != Atmosphere.DirectionalEnabled ||
            lastDirColor != dirColor ||
            MathF.Abs(lastDirEnergy - Atmosphere.DirectionalEnergy) > 0.001f ||
            MathF.Abs(lastDirAngle - Atmosphere.DirectionalAngleDeg) > 0.01f ||
            MathF.Abs(lastDirHeight - Atmosphere.DirectionalHeight) > 0.001f ||
            lastDirShadows != Atmosphere.ShadowsEnabled)
        {
            hasLastDirState = true;
            lastDirEnabled = Atmosphere.DirectionalEnabled;
            lastDirColor = dirColor;
            lastDirEnergy = Atmosphere.DirectionalEnergy;
            lastDirAngle = Atmosphere.DirectionalAngleDeg;
            lastDirHeight = Atmosphere.DirectionalHeight;
            lastDirShadows = Atmosphere.ShadowsEnabled;
            LitNodeFactory.ConfigureDirectionalLight(
                directionalLight,
                Atmosphere.DirectionalEnabled,
                dirColor,
                Atmosphere.DirectionalEnergy,
                Atmosphere.DirectionalAngleDeg,
                Atmosphere.DirectionalHeight,
                shadows: false,
                lightMask: 6);
        }

        float impactPulse = timeSinceImpact is >= 0.0 and < 0.28
            ? Atmosphere.ImpactBloomBoost * (1f - (float)(timeSinceImpact / 0.28))
            : 0f;
        postStack?.Sync(Atmosphere, Math.Max(smoothedMaxBloomBoost, impactPulse));
    }

    private void EnsureLightPoolTypes()
    {
        for (int i = 0; i < pendingLights.Count; i++)
        {
            string wantedType = pendingLights[i].Type;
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

    private static void HidePool(List<Sprite2D> pool)
    {
        foreach (var sp in pool)
        {
            if (GodotObject.IsInstanceValid(sp)) sp.Visible = false;
        }
    }

    private void HideLightPool()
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
