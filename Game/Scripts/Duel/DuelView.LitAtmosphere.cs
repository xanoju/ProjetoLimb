using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Cinematics;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class DuelView
{
    private partial class DuelDrawOverlay : Control
    {
        public Action<CanvasItem>? OnDraw;
        public override void _Draw() => OnDraw?.Invoke(this);
    }

    private DuelLitStage? duelLitStage;
    private CanvasLayer? hudCanvasLayer;
    private ColorRect? litStageBackdropClear;
    private DuelDrawOverlay? hpPulseOverlay;

    // HP pulse dots: a sibling drawn just above the HUD view (and below the panels moved after it),
    // redrawn every frame with the other overlays so the HUD itself keeps redrawing on demand.
    private void DrawHpPulse(CanvasItem surface)
    {
        if (!ReferenceHudActive || cinemaHudView is null || (IsToolPreview && ToolArenaOnly)) return;
        cinemaHudView.DrawPulseDots(surface,
            surface.GetGlobalTransformWithCanvas().AffineInverse() * cinemaHudView.GetGlobalTransformWithCanvas(),
            Time.GetTicksMsec() / 1000.0);
    }

    private DuelDrawOverlay? backEffectsOverlay, motionTrailOverlay, hudCoinsOverlay, backVfxAdditiveOverlay, frontVfxAdditiveOverlay, slashWipeColorOverlay, slashWipeLightOverlay;
    private DuelLitAtmosphere savedAtmosphere = new();
    private DuelLitAtmosphere litAtmosphere = new();
    private PanelContainer? litAtmospherePanel;
    private VBoxContainer? litAtmosphereBody;
    private bool litUiBuilding;

    public DuelLitAtmosphere CurrentLitAtmosphere => litAtmosphere;
    public DuelLitStage? LitStageNode => duelLitStage;
    private bool LitActive => duelLitStage is { IsActive: true };

    private static string LitAtmosphereDiskPath => ProjectSettings.GlobalizePath("res://Resources/Data/Duel/lit_atmosphere.json");

    private void InitializeLitStageEarly()
    {
        savedAtmosphere = DuelLitAtmosphere.Load(LitAtmosphereDiskPath);
        litAtmosphere = savedAtmosphere.ForMap(null, null);
        if (IsToolPreview) return;

        ZIndex = 50;
        litStageBackdropClear = new ColorRect
        {
            Name = "DuelLitBackdropClear",
            Color = new Color("090a0d"),
            ZIndex = -40,
            MouseFilter = MouseFilterEnum.Ignore
        };
        litStageBackdropClear.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(litStageBackdropClear);

        duelLitStage = new DuelLitStage
        {
            Name = "DuelLitStage",
            IsToolPreview = IsToolPreview,
            Atmosphere = litAtmosphere
        };
        AddChild(duelLitStage);

        backEffectsOverlay = new DuelDrawOverlay
        {
            Name = "DuelBackShadowsOverlay",
            ZIndex = -5,
            MouseFilter = MouseFilterEnum.Ignore,
            OnDraw = DrawLitBackLayer
        };
        backEffectsOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backEffectsOverlay);

        motionTrailOverlay = new DuelDrawOverlay
        {
            Name = "DuelMotionTrailOverlay",
            ZIndex = -4,
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Nearest,
            Material = PixelMotionTrail2D.CreateGhostShaderMaterial(cinema.Profile.MotionTrail.SilhouetteTint),
            OnDraw = DrawMotionTrailsOn
        };
        motionTrailOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(motionTrailOverlay);

        var addUnshadedMat = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };
        backVfxAdditiveOverlay = new DuelDrawOverlay
        {
            Name = "DuelBackVfxAdditiveOverlay",
            ZIndex = -4,
            MouseFilter = MouseFilterEnum.Ignore,
            Material = addUnshadedMat,
            OnDraw = surface => DrawDuelVfxAdditivePass(surface, front: false)
        };
        backVfxAdditiveOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backVfxAdditiveOverlay);

        frontVfxAdditiveOverlay = new DuelDrawOverlay
        {
            Name = "DuelFrontVfxAdditiveOverlay",
            ZIndex = 1,
            MouseFilter = MouseFilterEnum.Ignore,
            Material = addUnshadedMat,
            OnDraw = surface => DrawDuelVfxAdditivePass(surface, front: true)
        };
        frontVfxAdditiveOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(frontVfxAdditiveOverlay);

        hudCanvasLayer = new CanvasLayer { Name = "DuelHudLayer", Layer = 30 };
        AddChild(hudCanvasLayer);

        hudCoinsOverlay = new DuelDrawOverlay
        {
            Name = "DuelHudCoinsOverlay",
            MouseFilter = MouseFilterEnum.Ignore,
            OnDraw = DrawLitHudOverlay
        };
        hudCoinsOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        hudCanvasLayer.AddChild(hudCoinsOverlay);

        EnsureSlashWipeFrames();

        slashWipeColorOverlay = new DuelDrawOverlay
        {
            Name = "DuelSlashWipeColorOverlay",
            ZIndex = -2,
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Nearest,
            OnDraw = DrawSlashWipeColorOn
        };
        slashWipeColorOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        hudCanvasLayer.AddChild(slashWipeColorOverlay);

        slashWipeLightOverlay = new DuelDrawOverlay
        {
            Name = "DuelSlashWipeLightOverlay",
            ZIndex = -1,
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Nearest,
            Material = addUnshadedMat,
            OnDraw = DrawSlashWipeLightOn
        };
        slashWipeLightOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        hudCanvasLayer.AddChild(slashWipeLightOverlay);

        EnsureSpiralAuraNodes();
    }

    public void SetSuspendedForOverlay(bool suspended)
    {
        Visible = !suspended;
        SetProcess(!suspended);
        SetProcessInput(!suspended);
        if (hudCanvasLayer is not null && GodotObject.IsInstanceValid(hudCanvasLayer))
            hudCanvasLayer.Visible = !suspended;
        if (duelLitStage is not null && GodotObject.IsInstanceValid(duelLitStage))
        {
            duelLitStage.Visible = !suspended && litAtmosphere.Enabled;
            if (duelLitStage.PostStack?.Host is { } post && GodotObject.IsInstanceValid(post))
                post.Visible = !suspended && litAtmosphere.Enabled && litAtmosphere.PostEnabled;
        }
        if (clashDirector is not null && GodotObject.IsInstanceValid(clashDirector))
        {
            clashDirector.SetProcess(!suspended);
            if (clashDirector.Overlay is { } ov && GodotObject.IsInstanceValid(ov))
            {
                ov.Visible = !suspended;
                ov.SetProcess(!suspended);
            }
            if (clashDirector.GetNodeOrNull<CanvasLayer>("ClashVfxCanvas") is { } vfxCanvas && GodotObject.IsInstanceValid(vfxCanvas))
                vfxCanvas.Visible = !suspended;
        }
        SetSpiralAurasSuspended(suspended);
    }

    private void AttachControlsToLayer()
    {
        if (hudCanvasLayer is not null)
        {
            controls.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            hudCanvasLayer.AddChild(controls);
        }
        else
        {
            AddChild(controls);
        }
    }

    private void BuildLitAtmosphereUi()
    {
        AddButton("DuelLitAtmosphereBtn", "Atmosfera Lit (F6)", new(550, 636, 200, 32), () => OpenLitAtmospherePanel(!(litAtmospherePanel?.Visible ?? false)));

        litAtmospherePanel = new PanelContainer
        {
            Name = "DuelLitAtmospherePanel",
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
            Size = new Vector2(560, 620)
        };
        litAtmospherePanel.AddThemeStyleboxOverride("panel", GameApp.Box("#101620", "#e2bd76"));
        controls.AddChild(litAtmospherePanel);

        var rootCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rootCol.AddThemeConstantOverride("separation", 8);
        litAtmospherePanel.AddChild(rootCol);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        rootCol.AddChild(header);
        var titleLbl = new Label { Text = "ATMOSFERA LIT 2D · ILUMINAÇÃO E PÓS", SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        titleLbl.AddThemeFontSizeOverride("font_size", 18);
        titleLbl.AddThemeColorOverride("font_color", new Color("e9c985"));
        header.AddChild(titleLbl);
        var closeBtn = new Button { Name = "DuelLitClose", Text = "Fechar (F6)", CustomMinimumSize = new(110, 38) };
        closeBtn.Pressed += () => OpenLitAtmospherePanel(false);
        header.AddChild(closeBtn);

        var scroll = new ScrollContainer { Name = "DuelLitScroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        rootCol.AddChild(scroll);

        litAtmosphereBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        litAtmosphereBody.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(litAtmosphereBody);

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        rootCol.AddChild(footer);
        var saveBtn = new Button { Name = "DuelLitSave", Text = "Salvar atmosfera", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 42) };
        IAPunkTheme.ApplyPrimary(saveBtn);
        saveBtn.Pressed += SaveLitAtmosphere;
        footer.AddChild(saveBtn);

        var resetBtn = new Button { Name = "DuelLitReset", Text = "Restaurar padrão", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 42) };
        resetBtn.Pressed += () => ApplyLitAtmospherePreset("luar_prateado");
        footer.AddChild(resetBtn);

        RebuildLitAtmosphereControls();
    }

    public void OpenLitAtmospherePanel(bool open = true)
    {
        if (litAtmospherePanel is null) return;
        litAtmospherePanel.Visible = open;
        if (open)
        {
            toolsDrawer?.Hide();
            RebuildLitAtmosphereControls();
            LayoutLitAtmospherePanel();
            controls.MoveChild(litAtmospherePanel, controls.GetChildCount() - 1);
        }
    }

    private void RestoreArenaAtmosphere()
    {
        litAtmosphere = savedAtmosphere.ForMap(parallaxArena?.LightingPresetId, parallaxArena?.BattleParticles);
        if (duelLitStage is not null) duelLitStage.Atmosphere = litAtmosphere;
        if (litAtmospherePanel is { Visible: true }) RebuildLitAtmosphereControls();
    }

    public void ApplyLitAtmospherePreset(string presetId)
    {
        litAtmosphere = DuelLitAtmosphere.Preset(presetId);
        if (duelLitStage is not null) duelLitStage.Atmosphere = litAtmosphere;
        RebuildLitAtmosphereControls();
        QueueRedraw();
    }

    private void SaveLitAtmosphere()
    {
        try
        {
            DuelLitAtmosphere.Save(LitAtmosphereDiskPath, litAtmosphere);
            string repoData = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "Data", "Duel", "lit_atmosphere.json"));
            if (Directory.Exists(Path.GetDirectoryName(repoData)!))
                DuelLitAtmosphere.Save(repoData, litAtmosphere);
            savedAtmosphere = litAtmosphere.Clone();
            notice = "Atmosfera Lit salva com sucesso.";
        }
        catch (Exception e)
        {
            notice = "Erro ao salvar atmosfera: " + e.Message;
        }
    }

    private void LayoutLitAtmospherePanel()
    {
        if (litAtmospherePanel is null || !litAtmospherePanel.Visible) return;
        float w = Math.Min(560f, Size.X - 32f);
        float h = Math.Min(640f, Size.Y - 96f);
        litAtmospherePanel.Size = new Vector2(w, h);
        litAtmospherePanel.Position = new Vector2(Math.Max(16f, Size.X - w - 20f), Math.Max(48f, (Size.Y - h) * 0.42f));
    }

    private void RebuildLitAtmosphereControls()
    {
        if (litAtmosphereBody is null) return;
        litUiBuilding = true;
        foreach (var child in litAtmosphereBody.GetChildren())
        {
            litAtmosphereBody.RemoveChild(child);
            child.QueueFree();
        }
        try
        {
            void Section(string title)
            {
                litAtmosphereBody.AddChild(new HSeparator());
                var l = new Label { Text = title };
                l.AddThemeFontSizeOverride("font_size", 15);
                l.AddThemeColorOverride("font_color", new Color("e9c985"));
                litAtmosphereBody.AddChild(l);
            }

            void Toggle(string name, string label, bool val, Action<bool> set)
            {
                var c = new CheckBox { Name = name, Text = label, ButtonPressed = val, CustomMinimumSize = new(0, 38) };
                c.Toggled += v => { if (!litUiBuilding) { set(v); QueueRedraw(); } };
                litAtmosphereBody.AddChild(c);
            }

            void SliderRow(string name, string label, double val, double min, double max, double step, Action<float> set)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 8);
                litAtmosphereBody.AddChild(row);
                var cap = new Label { Text = label, CustomMinimumSize = new(175, 0), VerticalAlignment = VerticalAlignment.Center };
                cap.AddThemeFontSizeOverride("font_size", 14);
                row.AddChild(cap);
                var valLbl = new Label { Text = $"{val:0.00}", CustomMinimumSize = new(56, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                valLbl.AddThemeFontSizeOverride("font_size", 14);
                valLbl.AddThemeColorOverride("font_color", new Color("8acbe3"));
                var sl = new HSlider { Name = name, MinValue = min, MaxValue = max, Step = step, Value = val, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(140, 36) };
                sl.ValueChanged += v =>
                {
                    valLbl.Text = $"{v:0.00}";
                    if (!litUiBuilding) { set((float)v); QueueRedraw(); }
                };
                row.AddChild(sl);
                row.AddChild(valLbl);
            }

            void ColorRow(string name, string label, string hex, Action<string> set)
            {
                var row = new HBoxContainer();
                litAtmosphereBody.AddChild(row);
                var cap = new Label { Text = label, SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
                cap.AddThemeFontSizeOverride("font_size", 14);
                row.AddChild(cap);
                var btn = new ColorPickerButton { Name = name, Color = LitNodeFactory.ParseHex(hex, Colors.White), CustomMinimumSize = new(120, 36) };
                btn.ColorChanged += c => { if (!litUiBuilding) { set("#" + c.ToHtml(false)); QueueRedraw(); } };
                row.AddChild(btn);
            }

            Toggle("DuelLitEnabled", "Ativar Sistema Lit 2D (Luzes + Normal + Bloom)", litAtmosphere.Enabled, v => litAtmosphere.Enabled = v);

            Section("PRESETS DE ATMOSFERA");
            var useMap = new Button { Name = "DuelLitUseMap", Text = "Usar iluminação e partículas do mapa", CustomMinimumSize = new(0, 36) };
            useMap.Pressed += RestoreArenaAtmosphere;
            litAtmosphereBody.AddChild(useMap);
            var presetFlow = new HFlowContainer();
            presetFlow.AddThemeConstantOverride("h_separation", 6);
            presetFlow.AddThemeConstantOverride("v_separation", 6);
            litAtmosphereBody.AddChild(presetFlow);
            foreach (var (pid, pLabel) in DuelLitAtmosphere.Presets)
            {
                string id = pid;
                var pb = new Button { Name = "DuelLitPreset_" + id, Text = pLabel, CustomMinimumSize = new(0, 38) };
                pb.Pressed += () => ApplyLitAtmospherePreset(id);
                presetFlow.AddChild(pb);
            }

            Section("AMBIENTE & FLASH DE SKILLS");
            ColorRow("DuelLitAmbColor", "Cor ambiente", litAtmosphere.AmbientColor, v => litAtmosphere.AmbientColor = v);
            SliderRow("DuelLitAmbEnergy", "Brilho ambiente", litAtmosphere.AmbientIntensity, 0.08, 1.30, 0.02, v => litAtmosphere.AmbientIntensity = v);
            SliderRow("DuelLitFlashDim", "Escurecer no golpe", litAtmosphere.SkillFlashDim, 0.0, 0.70, 0.02, v => litAtmosphere.SkillFlashDim = v);

            Section("LUZ DIRECIONAL (SOL / LUA)");
            Toggle("DuelLitDirOn", "Ativar luz direcional", litAtmosphere.DirectionalEnabled, v => litAtmosphere.DirectionalEnabled = v);
            ColorRow("DuelLitDirColor", "Cor direcional", litAtmosphere.DirectionalColor, v => litAtmosphere.DirectionalColor = v);
            SliderRow("DuelLitDirEnergy", "Intensidade", litAtmosphere.DirectionalEnergy, 0.0, 2.5, 0.05, v => litAtmosphere.DirectionalEnergy = v);
            SliderRow("DuelLitDirAngle", "Ângulo (°)", litAtmosphere.DirectionalAngleDeg, -180, 180, 2, v => litAtmosphere.DirectionalAngleDeg = v);
            SliderRow("DuelLitDirHeight", "Altura 3D", litAtmosphere.DirectionalHeight, 0.1, 2.5, 0.05, v => litAtmosphere.DirectionalHeight = v);

            Section("PÓS-PROCESSAMENTO (LITPOSTPROCESS)");
            Toggle("DuelLitPostOn", "Ativar Pós-Processamento (acima do combate, abaixo da HUD)", litAtmosphere.PostEnabled, v => litAtmosphere.PostEnabled = v);
            Toggle("DuelLitBloomOn", "Bloom (brilho em poderes e impactos)", litAtmosphere.BloomEnabled, v => litAtmosphere.BloomEnabled = v);
            SliderRow("DuelLitBloomInt", "Bloom intensidade", litAtmosphere.BloomIntensity, 0.0, 2.5, 0.02, v => litAtmosphere.BloomIntensity = v);
            SliderRow("DuelLitBloomThresh", "Bloom limiar", litAtmosphere.BloomThreshold, 0.1, 1.0, 0.02, v => litAtmosphere.BloomThreshold = v);
            SliderRow("DuelLitBloomBoost", "Boost impacto/skill", litAtmosphere.ImpactBloomBoost, 0.0, 2.5, 0.05, v => litAtmosphere.ImpactBloomBoost = v);
            Toggle("DuelLitHalationOn", "Halation (halo quente)", litAtmosphere.HalationEnabled, v => litAtmosphere.HalationEnabled = v);
            SliderRow("DuelLitHalationInt", "Halation força", litAtmosphere.HalationIntensity, 0.0, 2.0, 0.02, v => litAtmosphere.HalationIntensity = v);

            Toggle("DuelLitGradeOn", "Color Grading", litAtmosphere.ColorGradeEnabled, v => litAtmosphere.ColorGradeEnabled = v);
            SliderRow("DuelLitExposure", "Exposição", litAtmosphere.Exposure, 0.4, 2.0, 0.02, v => litAtmosphere.Exposure = v);
            SliderRow("DuelLitContrast", "Contraste", litAtmosphere.Contrast, 0.5, 2.0, 0.02, v => litAtmosphere.Contrast = v);
            SliderRow("DuelLitSaturation", "Saturação", litAtmosphere.Saturation, 0.0, 2.0, 0.02, v => litAtmosphere.Saturation = v);
            SliderRow("DuelLitTemperature", "Temperatura cor", litAtmosphere.Temperature, -1.0, 1.0, 0.04, v => litAtmosphere.Temperature = v);

            Toggle("DuelLitVigOn", "Vinheta nas bordas", litAtmosphere.VignetteEnabled, v => litAtmosphere.VignetteEnabled = v);
            SliderRow("DuelLitVigInt", "Vinheta força", litAtmosphere.VignetteIntensity, 0.0, 0.9, 0.02, v => litAtmosphere.VignetteIntensity = v);

            Section("MATERIAIS & SOMBRAS 2D");
            SliderRow("DuelLitNormalStr", "Normal Map relevo", litAtmosphere.NormalStrength, 0.0, 2.5, 0.05, v => litAtmosphere.NormalStrength = v);
            Toggle("DuelLitShadowsOn", "Sombras projetadas reais (LightOccluder2D)", litAtmosphere.ShadowsEnabled, v => litAtmosphere.ShadowsEnabled = v);

            Section("PARTÍCULAS ATMOSFÉRICAS (FRIO / QUENTE)");
            var partFlow = new HFlowContainer();
            partFlow.AddThemeConstantOverride("h_separation", 6);
            partFlow.AddThemeConstantOverride("v_separation", 6);
            litAtmosphereBody.AddChild(partFlow);
            foreach (var (pid, pLabel) in BattleAtmosphereParticles.Presets)
            {
                string capturedId = pid;
                var btn = new Button { Name = "DuelLitParticlePreset_" + capturedId, Text = pLabel, CustomMinimumSize = new(0, 36) };
                btn.Pressed += () =>
                {
                    litAtmosphere.Particles = BattleAtmosphereParticles.Preset(capturedId);
                    RebuildLitAtmosphereControls();
                    QueueRedraw();
                };
                partFlow.AddChild(btn);
            }
            var curPart = ActiveBattleParticles();
            SliderRow("DuelLitPartDensity", "Densidade partículas", curPart.Density, 0.0, 2.0, 0.1, v =>
            {
                curPart.Density = v;
                curPart.Enabled = v > 0.01f;
            });
            SliderRow("DuelLitPartSpeed", "Velocidade partículas", curPart.Speed, 0.2, 2.5, 0.1, v =>
            {
                curPart.Speed = v;
            });
            ColorRow("DuelLitPartPrimary", "Cor partículas 1", curPart.PrimaryColorHex, h =>
            {
                curPart.PrimaryColorHex = h;
                curPart.PresetId = "custom";
            });
            ColorRow("DuelLitPartSecondary", "Cor partículas 2", curPart.SecondaryColorHex, h =>
            {
                curPart.SecondaryColorHex = h;
                curPart.PresetId = "custom";
            });

            Section("MOTION BLUR · RASTRO FANTASMA");
            var trail = cinema.Profile.MotionTrail;
            Toggle("DuelTrailEnabled", "Ativar rastro em movimentos rápidos", trail.Enabled, v => trail.Enabled = v);
            SliderRow("DuelTrailGhosts", "Fantasmas no histórico", trail.GhostCount, 1, 12, 1, v => trail.GhostCount = Math.Clamp((int)MathF.Round(v), 1, 12));
            SliderRow("DuelTrailInterval", "Intervalo amostragem (ms)", trail.SampleIntervalMs, 8, 120, 2, v => trail.SampleIntervalMs = v);
            SliderRow("DuelTrailOpacity", "Opacidade inicial", trail.StartOpacity, 0.05, 1.0, 0.05, v => trail.StartOpacity = v);
            Toggle("DuelTrailSilhouette", "Silhueta sólida pixel-art", trail.SilhouetteTint, v => trail.SilhouetteTint = v);
            ColorRow("DuelTrailPlayerColor", "Cor do rastro · Aliado", trail.PlayerColor, h => trail.PlayerColor = h);
            ColorRow("DuelTrailEnemyColor", "Cor do rastro · Inimigo", trail.EnemyColor, h => trail.EnemyColor = h);
        }
        finally
        {
            litUiBuilding = false;
        }
    }

    private void SyncLitStageFrame()
    {
        if (duelLitStage is null || !GodotObject.IsInstanceValid(duelLitStage)) return;

        SyncArenaBackdrop();
        duelLitStage.Atmosphere = litAtmosphere;
        duelLitStage.BeginFrame();
        if (litStageBackdropClear is not null) litStageBackdropClear.Visible = duelLitStage.IsActive;

        float blend = ReferenceHudActive && cinemaHudView is not null ? cinemaHudView.ReferenceCombatBlend : 0f;
        if (cinemaHud.Mode == "Ended") blend = 0f;
        Vector2 contact = ArenaPoint(contactWorld);
        float pulse = ContactPulse;
        if (ReferenceHudActive && clashDirector is not null)
        {
            float edgeFade = Mathf.SmoothStep(.28f, .94f, blend) * (ReducedMotion ? .35f : 1f);
            clashDirector.Overlay.SetCombatFocus(contact, pulse, clashDirector.ImpactDirection, edgeFade);
        }
        UpdateSpiralAuras();
        if (!duelLitStage.IsActive) return;
        duelLitStage.SetCombatLighting(blend, pulse, contact, ArenaZoom * ArenaPixelsPerUnit, contactTint);

        // 1. Arena (parallax layers OR single backdrop)
        if (parallaxArena is not null)
        {
            duelLitStage.SyncArenaParallax(parallaxArena, CurrentParallaxCamera());
        }
        else
        {
            ComputeSingleBackdropDraw(out Rect2 dest, out Rect2 src, out Color tint);
            duelLitStage.SyncArenaSingle(backdrop, backdrop.ResourcePath ?? "", dest, src, tint);
        }

        // 2. Fighters (Player & Enemy)
        void PushFighter(bool player)
        {
            var render = player ? playerRender : enemyRender;
            var place = player ? arenaPlacement.Player : arenaPlacement.Enemy;
            var state = player ? displayed.Player : displayed.Enemy;
            var pose = render.Pose;
            var texture = render.Texture;
            float height = render.Definition.Height;
            float px = render.Definition.PivotX;
            float py = render.Definition.PivotY;
            float ratio = height / Math.Max(1f, texture.GetHeight());
            float worldToScreen = ArenaZoom * ArenaPixelsPerUnit;

            Color tint = state.Hp == 0 ? new Color(.52f, .55f, .66f, .94f) : state.Stagger > 0 ? new Color(.7f, .75f, .85f) : Colors.White;
            if (catalog.Policy != "threadbound-v2" && clock - impactTime < .1 && attackSide != (player ? 1 : -1))
                tint = new Color(1.6f, 1.3f, 1.2f);
            tint.A *= CharacterTransitionAlpha(player);

            string actor = player ? "player" : "enemy";
            string spritePath = "";
            Rect2I cropRect = new(0, 0, texture.GetWidth(), texture.GetHeight());
            bool flippedPixels = false;
            JsonObject? anim = null, frame = null;
            int frameIdx = 0;
            double clipMs = 0;

            if (CurrentSprite(actor, out var foundAnim, out var foundFrame, out int foundIdx))
            {
                anim = foundAnim;
                frame = foundFrame;
                frameIdx = foundIdx;
                spritePath = CharacterAnimationProfile.Text(foundFrame, "sprite");
                if (spritePath.StartsWith("res://", StringComparison.Ordinal))
                {
                    var info = SpriteSourceMetadata.Read(spritePath);
                    if (info.Used.HasArea()) cropRect = info.Used;
                }
                flippedPixels = !player;
                clipMs = CharacterClipMilliseconds(actor, foundAnim);
            }

            duelLitStage.SyncFighter(
                player,
                texture,
                spritePath,
                cropRect,
                flippedPixels,
                ArenaPoint(new Vector2(place.X, place.Y)),
                render.Angle,
                ratio * pose.ScaleX * worldToScreen,
                ratio * pose.ScaleY * worldToScreen,
                px,
                py,
                tint,
                anim,
                frame,
                frameIdx,
                clipMs);
        }

        PushFighter(true);
        PushFighter(false);

        duelLitStage.FinishFrame(clock - impactTime);
    }

    private void DrawLitBackLayer(CanvasItem surface)
    {
        if (!LitActive || displayed is null) return;
        if (litAtmosphere.SkyLight == "") DrawArenaDepthAtmosphereOn(surface);
        DrawFighterShadowsOn(surface);
        if (playerRender is not null && arenaPlacement is not null)
        {
            DrawCharacterAfterimagesOn(surface, true, playerRender, arenaPlacement.Player, false);
            DrawCharacterVfxOn(surface, true, playerRender, arenaPlacement.Player, front: false, additivePass: false);
        }
        if (enemyRender is not null && arenaPlacement is not null)
        {
            DrawCharacterAfterimagesOn(surface, false, enemyRender, arenaPlacement.Enemy, false);
            DrawCharacterVfxOn(surface, false, enemyRender, arenaPlacement.Enemy, front: false, additivePass: false);
        }
    }

    private void DrawArenaDepthAtmosphereOn(CanvasItem surface)
    {
        surface.DrawSetTransform(Vector2.Zero);
        Rect2 stage = ReferenceHudActive ? IAPunkHudSpace.Fit(Size).Bounds : arenaRect;
        if (stage.Size.X <= 1f || stage.Size.Y <= 1f) return;

        float horizonY, groundY;
        if (parallaxArena is not null)
        {
            parallaxArena.ComputeFloorBandScreenY(CurrentParallaxCamera(), out horizonY, out groundY);
        }
        else
        {
            groundY = ArenaPoint(new Vector2(ArenaCenter, arenaPlacement?.Player.Y ?? 556f)).Y;
            horizonY = groundY - 155f * ArenaZoom * ArenaPixelsPerUnit;
        }

        float left = stage.Position.X;
        float right = stage.End.X;
        float mistPeakY = horizonY + 8f;
        float mistTopY = MathF.Max(stage.Position.Y, horizonY - 115f);
        float mistBottomY = MathF.Min(stage.End.Y, MathF.Min(groundY - 18f, horizonY + 125f));
        var mistPeak = new Color(0.24f, 0.19f, 0.31f, 0.28f);
        var mistClear = new Color(0.24f, 0.19f, 0.31f, 0f);

        // 1. Soft atmospheric horizon veil separating mid_hangar from the combat deck (clears above feet).
        surface.DrawPolygon(
            [new Vector2(left, mistTopY), new Vector2(right, mistTopY), new Vector2(right, mistPeakY), new Vector2(left, mistPeakY)],
            [mistClear, mistClear, mistPeak, mistPeak]);
        if (mistBottomY > mistPeakY + 2f)
        {
            surface.DrawPolygon(
                [new Vector2(left, mistPeakY), new Vector2(right, mistPeakY), new Vector2(right, mistBottomY), new Vector2(left, mistBottomY)],
                [mistPeak, mistPeak, mistClear, mistClear]);
        }

        // 2. Subtle floor edge grounding (outer 18% margins only, keeping fighters and center deck clean).
        float edgeBottom = stage.End.Y;
        if (edgeBottom > horizonY + 4f)
        {
            float marginW = stage.Size.X * 0.18f;
            var edgeDark = new Color(0.05f, 0.07f, 0.12f, 0.16f);
            var edgeClear = new Color(0.05f, 0.07f, 0.12f, 0f);
            surface.DrawPolygon(
                [new Vector2(left, horizonY), new Vector2(left + marginW, horizonY), new Vector2(left + marginW, edgeBottom), new Vector2(left, edgeBottom)],
                [edgeDark, edgeClear, edgeClear, edgeDark]);
            surface.DrawPolygon(
                [new Vector2(right - marginW, horizonY), new Vector2(right, horizonY), new Vector2(right, edgeBottom), new Vector2(right - marginW, edgeBottom)],
                [edgeClear, edgeDark, edgeDark, edgeClear]);
        }

        // 3. Subtle warm twilight combat-lane bounce along the floor deck between the two fighters.
        if (arenaPlacement is not null)
        {
            float playerX = ArenaPoint(new Vector2(arenaPlacement.Player.X, arenaPlacement.Player.Y)).X;
            float enemyX = ArenaPoint(new Vector2(arenaPlacement.Enemy.X, arenaPlacement.Enemy.Y)).X;
            float centerX = (playerX + enemyX) * 0.5f;
            float width = Math.Clamp(MathF.Abs(enemyX - playerX) * 1.18f, stage.Size.X * 0.42f, stage.Size.X * 0.78f);
            float height = Math.Max(90f, (groundY - horizonY) * 0.82f);
            var bounceRect = new Rect2(centerX - width * 0.5f, groundY + 12f - height * 0.5f, width, height);
            surface.DrawTextureRect(GetSoftShadowTexture(), bounceRect, false, new Color(0.98f, 0.76f, 0.52f, 0.11f));
        }
    }

    private void DrawDuelVfxAdditivePass(CanvasItem surface, bool front)
    {
        if (displayed is null || arenaPlacement is null) return;
        if (ReferenceHudActive && !ReducedMotion) DrawBattleAir(surface, front);
        if (playerRender is not null)
            DrawCharacterVfxOn(surface, true, playerRender, arenaPlacement.Player, front: front, additivePass: true);
        if (enemyRender is not null)
            DrawCharacterVfxOn(surface, false, enemyRender, arenaPlacement.Enemy, front: front, additivePass: true);
        if (front)
            DrawYellowCollisionVfxOn(surface);
    }

    private void DrawLitHudOverlay(CanvasItem surface)
    {
        if (battleCutIn is { } cue && Busy && ReferenceHudActive) DrawBattleCutIn(surface, cue);
        if (!LitActive || displayed is null || hudRoot is null) return;
        if (!ReferenceHudActive)
            surface.DrawRect(arenaRect, IAPunkTheme.Steel, false, 1);
        if (IsToolPreview && ToolArenaOnly) return;

        var chosen = Session.IsV2 ? CurrentV2Skill() : Selected >= 0 ? catalog.Skill(SelectedSkillId(Selected)) : null;
        var pCoins = playerCoinZone.GlobalPosition - GlobalPosition;
        var eCoins = enemyCoinZone.GlobalPosition - GlobalPosition;
        if (!ReferenceHudActive && (!CinemaHudEnabled || cinemaHud.Blend < .1f))
            DrawCoinRowOn(surface, leftCoins, chosen, pCoins + new Vector2(playerCoinZone.Size.X / 2, 16 * hudUnit), "player");
        if (!ReferenceHudActive && (!CinemaHudEnabled || cinemaHud.Blend < .1f))
            DrawCoinRowOn(surface, rightCoins, shownIntent, eCoins + new Vector2(enemyCoinZone.Size.X / 2, 16 * hudUnit), "enemy");
    }

    public string GetLitDiagnosticsJson() => JsonSerializer.Serialize(new
    {
        LitActive,
        AtmosphereEnabled = litAtmosphere.Enabled,
        PostLayer = duelLitStage?.PostStack?.Host.Layer,
        HudLayer = hudCanvasLayer?.Layer,
        ActiveSkillLights = duelLitStage?.ActiveSkillLightCount ?? 0,
        ActiveOccluders = duelLitStage?.ActiveOccluderCount ?? 0,
        PanelVisible = litAtmospherePanel?.Visible ?? false
    });
}
