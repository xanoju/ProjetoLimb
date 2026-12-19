using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class VfxStudioView
{
    private PanelContainer? windLeftPanel, windCenterPanel, windRightPanel;
    private Button? pixelModeBtn, battleWindModeBtn;
    private bool battleWindMode;

    private ItemList windBuiltInList = null!, windSavedList = null!;
    private Label windMetaLabel = null!, windStatusLabel = null!;
    private LineEdit windPresetNameInput = null!;
    private Control windStageClip = null!;
    private ArenaWindStageBackdrop windArenaBackdrop = null!;
    private ColorRect windShaderRect = null!;
    private ShaderMaterial? windMaterial;
    private CheckButton windLoopCheck = null!, windArenaToggle = null!;

    private SpinBox windDirSpin = null!, windSpeedSpin = null!, windIntensitySpin = null!, windDensitySpin = null!;
    private SpinBox windThicknessSpin = null!, windLengthSpin = null!, windCurveSpin = null!, windTurbSpin = null!;
    private SpinBox windOpacitySpin = null!, windDurationSpin = null!, windFadeInSpin = null!, windFadeOutSpin = null!, windZoneSpin = null!, windImpactDelaySpin = null!;
    private ColorPickerButton windPrimaryPicker = null!, windSecondaryPicker = null!;

    private BattleWindPreset activeWind = BattleWindLibrary.GetBuiltIn("classic_wind");
    private readonly List<BattleWindPreset> savedWindPresets = [];
    private float windClock;
    private bool windPlaying = true;
    private bool windLockTime;
    private bool windUiLoading;

    private static string WindPresetsDir => ProjectSettings.GlobalizePath("res://Resources/Vfx/BattleWindPresets");

    private void BuildBattleWindPanels(HBoxContainer columns)
    {
        BuildWindLeftPanel(columns);
        BuildWindCenterPanel(columns);
        BuildWindRightPanel(columns);
        SeedMissingBattleWindPresets();
        PopulateWindBuiltInList();
        RefreshWindSavedList();
        SyncWindControlsFromActive();
        SetBattleWindMode(false);
    }

    private void SetBattleWindMode(bool enabled) =>
        SetStudioMode(enabled ? VfxStudioMode.BattleWind : VfxStudioMode.PixelFx);

    private void BuildWindLeftPanel(HBoxContainer columns)
    {
        windLeftPanel = new PanelContainer
        {
            Name = "BattleWindCatalogPanel",
            CustomMinimumSize = new Vector2(334, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        windLeftPanel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool, 12, 10, compact: true));
        columns.AddChild(windLeftPanel);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 8);
        windLeftPanel.AddChild(col);

        col.AddChild(IAPunkWorkshopTheme.Caption(MakeLabel($"VENTO DIRECIONAL ({BattleWindLibrary.BuiltInPresets.Count} ESTILOS)", 18, IAPunkTheme.InkText)));
        col.AddChild(MakeLabel("Estilos procedurais de batalha:", 14, IAPunkTheme.Hazard));

        windBuiltInList = new ItemList
        {
            Name = "WindBuiltInList",
            CustomMinimumSize = new Vector2(0, 340),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AllowReselect = true
        };
        windBuiltInList.AddThemeFontSizeOverride("font_size", 17);
        windBuiltInList.ItemSelected += idx => SelectBuiltInWindAt((int)idx);
        col.AddChild(windBuiltInList);

        col.AddChild(new HSeparator());
        col.AddChild(MakeLabel("Presets JSON salvos:", 15, IAPunkTheme.Hazard));

        windPresetNameInput = new LineEdit
        {
            Name = "WindPresetNameInput",
            PlaceholderText = "id_do_preset (ex: limbus_rush)",
            CustomMinimumSize = new Vector2(0, 40)
        };
        windPresetNameInput.AddThemeFontSizeOverride("font_size", 16);
        col.AddChild(windPresetNameInput);

        windSavedList = new ItemList
        {
            Name = "WindSavedList",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            AllowReselect = true
        };
        windSavedList.AddThemeFontSizeOverride("font_size", 16);
        windSavedList.ItemActivated += idx => LoadSavedWindAt((int)idx);
        col.AddChild(windSavedList);

        var btnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        btnRow.AddThemeConstantOverride("separation", 6);
        col.AddChild(btnRow);

        var saveBtn = MakeButton("WindSaveBtn", "Salvar", SaveCurrentWindPreset, minW: 0, minH: 42);
        saveBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        IAPunkWorkshopTheme.Emphasize(saveBtn, IAPunkTile.Player);
        btnRow.AddChild(saveBtn);

        var loadBtn = MakeButton("WindLoadBtn", "Carregar", () =>
        {
            int[] sel = windSavedList.GetSelectedItems();
            if (sel.Length > 0) LoadSavedWindAt(sel[0]);
        }, minW: 0, minH: 42);
        loadBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnRow.AddChild(loadBtn);

        var delBtn = MakeButton("WindDeleteBtn", "Excluir", DeleteSelectedWindPreset, minW: 0, minH: 42);
        delBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        btnRow.AddChild(delBtn);
    }

    private void BuildWindCenterPanel(HBoxContainer columns)
    {
        windCenterPanel = new PanelContainer
        {
            Name = "BattleWindStagePanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        windCenterPanel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Player, 12, 10, compact: true));
        columns.AddChild(windCenterPanel);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 8);
        windCenterPanel.AddChild(col);

        windMetaLabel = MakeLabel("", 14, IAPunkTheme.Bone);
        windMetaLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(windMetaLabel);

        var stageFrame = new PanelContainer
        {
            Name = "BattleWindStageFrame",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        stageFrame.AddThemeStyleboxOverride("panel", IAPunkTheme.InkedWell(new Color("090b10"), IAPunkTheme.Ink, 4, 4, 3, 4));
        col.AddChild(stageFrame);

        var aspect = new AspectRatioContainer
        {
            Ratio = 16f / 9f,
            StretchMode = AspectRatioContainer.StretchModeEnum.Fit,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        stageFrame.AddChild(aspect);

        windStageClip = new Control
        {
            Name = "BattleWindStageViewport",
            ClipContents = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        aspect.AddChild(windStageClip);

        windArenaBackdrop = new ArenaWindStageBackdrop { Name = "WindArenaBackdrop", MouseFilter = MouseFilterEnum.Ignore };
        windArenaBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        windStageClip.AddChild(windArenaBackdrop);

        var shader = GD.Load<Shader>("res://Shaders/BattleDirectionalWind.gdshader");
        windMaterial = new ShaderMaterial { Shader = shader };
        windShaderRect = new ColorRect
        {
            Name = "BattleWindShaderOverlay",
            Color = Colors.White,
            Material = windMaterial,
            MouseFilter = MouseFilterEnum.Ignore
        };
        windShaderRect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        windStageClip.AddChild(windShaderRect);

        var row = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("h_separation", 8);
        row.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(row);

        var replayBtn = MakeButton("WindReplayBtn", "▶ Replay", () =>
        {
            windClock = 0f;
            windPlaying = true;
            PushWindUniforms();
        }, minW: 120, minH: 42);
        IAPunkWorkshopTheme.Emphasize(replayBtn, IAPunkTile.Clash);
        row.AddChild(replayBtn);

        var flipDirBtn = MakeButton("WindFlipDirBtn", "⇄ Inverter Direção", () =>
        {
            windDirSpin.Value = -activeWind.Direction;
        }, minW: 164, minH: 42);
        row.AddChild(flipDirBtn);

        windLoopCheck = MakeToggle("WindLoopCheck", "Loop contínuo", true, _ =>
        {
            windClock = 0f;
            windPlaying = true;
            PushWindUniforms();
        });
        row.AddChild(windLoopCheck);

        windArenaToggle = MakeToggle("WindArenaToggle", "Cenário de Arena", true, v =>
        {
            windArenaBackdrop.ShowArena = v;
            windArenaBackdrop.QueueRedraw();
        });
        row.AddChild(windArenaToggle);
    }

    private void BuildWindRightPanel(HBoxContainer columns)
    {
        windRightPanel = new PanelContainer
        {
            Name = "BattleWindInspectorPanel",
            CustomMinimumSize = new Vector2(396, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        windRightPanel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool, 10, 10, compact: true));
        columns.AddChild(windRightPanel);

        var scroller = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        windRightPanel.AddChild(scroller);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 6);
        scroller.AddChild(col);

        col.AddChild(IAPunkWorkshopTheme.Caption(MakeLabel("PARÂMETROS DE VENTO", 18, IAPunkTheme.InkText)));

        SpinBox WindSpin(string label, string name, double min, double max, double step, double initial, Action<float> setter)
        {
            return AddParamRow(col, label, name, min, max, step, initial, v =>
            {
                if (windUiLoading) return;
                setter((float)v);
                activeWind.Clamp();
                PushWindUniforms();
            });
        }

        windDirSpin = WindSpin("Direção (-1↔+1)", "WindDir", -1.0, 1.0, 0.25, 1.0, v => activeWind.Direction = MathF.Abs(v) < 0.05f ? 1f : v);
        windSpeedSpin = WindSpin("Velocidade", "WindSpeed", 0.1, 8.0, 0.1, 2.9, v => activeWind.Speed = v);
        windIntensitySpin = WindSpin("Intensidade", "WindIntensity", 0.0, 2.5, 0.05, 1.0, v => activeWind.Intensity = v);
        windDensitySpin = WindSpin("Densidade", "WindDensity", 0.1, 2.0, 0.05, 1.0, v => activeWind.Density = v);
        windThicknessSpin = WindSpin("Espessura", "WindThickness", 0.2, 3.0, 0.05, 1.0, v => activeWind.Thickness = v);
        windLengthSpin = WindSpin("Comprimento", "WindLength", 0.2, 2.5, 0.05, 1.0, v => activeWind.Length = v);
        windCurveSpin = WindSpin("Curvatura", "WindCurve", -1.0, 1.0, 0.05, 0.0, v => activeWind.Curvature = v);
        windTurbSpin = WindSpin("Turbulência", "WindTurb", 0.0, 2.0, 0.05, 0.5, v => activeWind.Turbulence = v);
        windOpacitySpin = WindSpin("Opacidade", "WindOpacity", 0.0, 1.0, 0.02, 0.9, v => activeWind.Opacity = v);
        windDurationSpin = WindSpin("Duração (s, 0=loop)", "WindDuration", 0.0, 10.0, 0.1, 0.0, v => activeWind.Duration = v);
        windFadeInSpin = WindSpin("Fade-in (s)", "WindFadeIn", 0.0, 2.0, 0.02, 0.14, v => activeWind.FadeIn = v);
        windFadeOutSpin = WindSpin("Fade-out (s)", "WindFadeOut", 0.0, 2.0, 0.02, 0.26, v => activeWind.FadeOut = v);
        windZoneSpin = WindSpin("Altura faixa borda", "WindZone", 0.12, 0.38, 0.01, 0.22, v => activeWind.ZoneRatio = v);
        windImpactDelaySpin = WindSpin("Atraso Impacto (%)", "WindImpactDelay", 0.05, 0.80, 0.02, 0.34, v => activeWind.ImpactDelay = v);

        var colRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        colRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(colRow);
        var cLbl = MakeLabel("Cores (Prim. / Sec.)", 14, IAPunkTheme.Paper);
        cLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        colRow.AddChild(cLbl);

        windPrimaryPicker = new ColorPickerButton { Name = "WindPrimaryColor", CustomMinimumSize = new Vector2(56, 38), EditAlpha = false };
        windPrimaryPicker.ColorChanged += c => { if (!windUiLoading) { activeWind.ColorHex = "#" + c.ToHtml(false).ToUpperInvariant(); PushWindUniforms(); } };
        colRow.AddChild(windPrimaryPicker);

        windSecondaryPicker = new ColorPickerButton { Name = "WindSecondaryColor", CustomMinimumSize = new Vector2(56, 38), EditAlpha = false };
        windSecondaryPicker.ColorChanged += c => { if (!windUiLoading) { activeWind.SecondaryColorHex = "#" + c.ToHtml(false).ToUpperInvariant(); PushWindUniforms(); } };
        colRow.AddChild(windSecondaryPicker);

        windStatusLabel = MakeLabel("Biblioteca de vento direcional pronta.", 13, IAPunkTheme.Muted);
        windStatusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(windStatusLabel);
    }

    private void UpdateBattleWind(double delta)
    {
        if (!battleWindMode || windMaterial is null) return;
        if (!windLockTime && windPlaying)
        {
            windClock += (float)Math.Max(0.0, delta);
            if (activeWind.Duration > 0.001f && windClock >= activeWind.Duration)
            {
                if (windLoopCheck.ButtonPressed)
                    windClock %= activeWind.Duration;
                else
                {
                    windClock = activeWind.Duration;
                    windPlaying = false;
                }
            }
        }
        PushWindUniforms();
    }

    private void PushWindUniforms()
    {
        if (windMaterial is null) return;
        float env = windLoopCheck.ButtonPressed && activeWind.Duration <= 0.001f ? 1f : activeWind.EvaluateEnvelope(windClock);
        if (windLockTime) env = 1f;
        windMaterial.SetShaderParameter("style_id", (int)activeWind.StyleId);
        windMaterial.SetShaderParameter("direction", activeWind.Direction);
        windMaterial.SetShaderParameter("speed", activeWind.Speed);
        windMaterial.SetShaderParameter("intensity", activeWind.Intensity);
        windMaterial.SetShaderParameter("density", activeWind.Density);
        windMaterial.SetShaderParameter("thickness", activeWind.Thickness);
        windMaterial.SetShaderParameter("length_scale", activeWind.Length);
        windMaterial.SetShaderParameter("curvature", activeWind.Curvature);
        windMaterial.SetShaderParameter("turbulence", activeWind.Turbulence);
        windMaterial.SetShaderParameter("primary_color", new Color(activeWind.ColorHex));
        windMaterial.SetShaderParameter("secondary_color", new Color(activeWind.SecondaryColorHex));
        windMaterial.SetShaderParameter("opacity", activeWind.Opacity);
        windMaterial.SetShaderParameter("zone_ratio", activeWind.ZoneRatio);
        windMaterial.SetShaderParameter("flow_time", windClock);
        windMaterial.SetShaderParameter("envelope_alpha", env);
        windMaterial.SetShaderParameter("seed_offset", (float)activeWind.Seed);
        windMaterial.SetShaderParameter("duration_sec", activeWind.Duration);
        windMaterial.SetShaderParameter("impact_delay", activeWind.ImpactDelay);
    }

    private void PopulateWindBuiltInList()
    {
        windBuiltInList.Clear();
        for (int i = 0; i < BattleWindLibrary.BuiltInPresets.Count; i++)
        {
            var p = BattleWindLibrary.BuiltInPresets[i];
            windBuiltInList.AddItem(p.Name);
        }
        windBuiltInList.Select(0);
    }

    private void RefreshWindSavedList()
    {
        savedWindPresets.Clear();
        savedWindPresets.AddRange(BattleWindLibrary.LoadPresets(WindPresetsDir));
        windSavedList.Clear();
        foreach (var p in savedWindPresets)
            windSavedList.AddItem($"{p.Id} [{p.StyleId}]");
    }

    private static void SeedMissingBattleWindPresets()
    {
        Directory.CreateDirectory(WindPresetsDir);
        foreach (var preset in BattleWindLibrary.BuiltInPresets)
        {
            string file = Path.Combine(WindPresetsDir, preset.Id + ".json");
            if (!File.Exists(file))
                BattleWindLibrary.SavePreset(WindPresetsDir, preset);
        }
    }

    private void SelectBuiltInWindAt(int idx)
    {
        if (idx < 0 || idx >= BattleWindLibrary.BuiltInPresets.Count) return;
        activeWind = BattleWindLibrary.BuiltInPresets[idx].Clone();
        windClock = 0f;
        windPlaying = true;
        SyncWindControlsFromActive();
        windStatusLabel.Text = $"Estilo selecionado: {activeWind.Name}";
    }

    private void SaveCurrentWindPreset()
    {
        var copy = activeWind.Clone();
        string rawName = windPresetNameInput.Text.Trim();
        if (!string.IsNullOrEmpty(rawName))
        {
            copy.Id = BattleWindPreset.SanitizeId(rawName);
            copy.Name = rawName;
        }
        BattleWindLibrary.SavePreset(WindPresetsDir, copy);
        RefreshWindSavedList();
        windStatusLabel.Text = $"Preset salvo: {copy.Id}.json";
    }

    private void LoadSavedWindAt(int idx)
    {
        if (idx < 0 || idx >= savedWindPresets.Count) return;
        activeWind = savedWindPresets[idx].Clone();
        windClock = 0f;
        windPlaying = true;
        SyncWindControlsFromActive();
        windStatusLabel.Text = $"Preset carregado: {activeWind.Id}";
    }

    private void DeleteSelectedWindPreset()
    {
        int[] sel = windSavedList.GetSelectedItems();
        if (sel.Length == 0 || sel[0] >= savedWindPresets.Count) return;
        string id = savedWindPresets[sel[0]].Id;
        if (BattleWindLibrary.DeletePreset(WindPresetsDir, id))
        {
            RefreshWindSavedList();
            windStatusLabel.Text = $"Preset removido: {id}";
        }
    }

    private void SyncWindControlsFromActive()
    {
        windUiLoading = true;
        try
        {
            activeWind.Clamp();
            windDirSpin.Value = activeWind.Direction;
            windSpeedSpin.Value = activeWind.Speed;
            windIntensitySpin.Value = activeWind.Intensity;
            windDensitySpin.Value = activeWind.Density;
            windThicknessSpin.Value = activeWind.Thickness;
            windLengthSpin.Value = activeWind.Length;
            windCurveSpin.Value = activeWind.Curvature;
            windTurbSpin.Value = activeWind.Turbulence;
            windOpacitySpin.Value = activeWind.Opacity;
            windDurationSpin.Value = activeWind.Duration;
            windFadeInSpin.Value = activeWind.FadeIn;
            windFadeOutSpin.Value = activeWind.FadeOut;
            windZoneSpin.Value = activeWind.ZoneRatio;
            windImpactDelaySpin.Value = activeWind.ImpactDelay;
            windPrimaryPicker.Color = new Color(activeWind.ColorHex);
            windSecondaryPicker.Color = new Color(activeWind.SecondaryColorHex);
            windPresetNameInput.Text = activeWind.Id;
            windMetaLabel.Text = $"{activeWind.Name} — {activeWind.Description}";
        }
        finally
        {
            windUiLoading = false;
        }
        PushWindUniforms();
    }

    public async Task RunBattleWindPreviewAudit(string auditDir)
    {
        try
        {
            Directory.CreateDirectory(auditDir);
            var window = GetWindow();
            window.Size = new Vector2I(1920, 1080);
            SetBattleWindMode(true);
            await AuthoringUiEvidence.Settle(this, 8);

            var issues = AuthoringUiEvidence.LayoutIssues(this);
            if (issues.Count > 0)
                throw new Exception("BattleWind UI layout issues: " + string.Join("; ", issues));

            // Save full VFX Studio UI shot featuring Cinematic Wind
            SelectBuiltInWindAt(2);
            windBuiltInList.Select(2);
            windLockTime = true;
            windClock = 0.42f;
            PushWindUniforms();
            await AuthoringUiEvidence.Settle(this, 3);
            await SaveAuditShot(auditDir, "vfx_studio_battle_wind_ui.png");

            // Capture 8 animated timestamps per built-in style covering both Phase 1 (winds converging) and Phase 2 (central collision)
            float[] times = [0.16f, 0.38f, 0.56f, 0.68f, 0.84f, 1.04f, 1.24f, 1.44f];
            for (int i = 0; i < BattleWindLibrary.BuiltInPresets.Count; i++)
            {
                SelectBuiltInWindAt(i);
                windBuiltInList.Select(i);
                string slug = $"{i:00}_{activeWind.Id}";
                string styleDir = Path.Combine(auditDir, slug);
                Directory.CreateDirectory(styleDir);

                for (int f = 0; f < times.Length; f++)
                {
                    windClock = times[f];
                    PushWindUniforms();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var full = GetViewport().GetTexture().GetImage();
                    Rect2 r = windStageClip.GetGlobalRect();
                    Rect2I crop = new(
                        Math.Clamp((int)MathF.Round(r.Position.X), 0, full.GetWidth() - 2),
                        Math.Clamp((int)MathF.Round(r.Position.Y), 0, full.GetHeight() - 2),
                        Math.Clamp((int)MathF.Round(r.Size.X), 2, full.GetWidth() - Math.Max(0, (int)MathF.Round(r.Position.X))),
                        Math.Clamp((int)MathF.Round(r.Size.Y), 2, full.GetHeight() - Math.Max(0, (int)MathF.Round(r.Position.Y))));
                    using var cropped = full.GetRegion(crop);
                    cropped.Resize(960, 540, Image.Interpolation.Bilinear);
                    var err = cropped.SavePng(Path.Combine(styleDir, $"frame_{f:00}.png"));
                    if (err != Error.Ok)
                        throw new Exception($"SavePng failed for {slug}/frame_{f:00}.png: {err}");
                }
            }

            GD.Print($"BATTLE_WIND_PREVIEW_PASS styles={BattleWindLibrary.BuiltInPresets.Count} out={auditDir}");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("BATTLE_WIND_PREVIEW_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }

    private sealed partial class ArenaWindStageBackdrop : Control
    {
        public bool ShowArena { get; set; } = true;
        private Texture2D? skyTex, hangarTex, floorTex, playerTex, enemyTex;
        private bool loaded;

        private void EnsureAssets()
        {
            if (loaded) return;
            loaded = true;
            skyTex = IAPunkArt.Texture("res://Art/IAPunk/Environments/ParallaxArena/layer_0_sky.png");
            hangarTex = IAPunkArt.Texture("res://Art/IAPunk/Environments/ParallaxArena/layer_2_mid_hangar.png");
            floorTex = IAPunkArt.Texture("res://Art/IAPunk/Environments/ParallaxArena/layer_3_stage_floor.png");
            playerTex = LoadFirstIdleSprite("paladino_duelo");
            enemyTex = LoadFirstIdleSprite("brawler_robot");
        }

        private static Texture2D? LoadFirstIdleSprite(string id)
        {
            try
            {
                string jsonPath = ProjectSettings.GlobalizePath($"res://CharacterLibrary/{id}.json");
                if (!File.Exists(jsonPath)) return null;
                var root = JsonNode.Parse(File.ReadAllText(jsonPath))?.AsObject();
                var anims = root?["animations"]?.AsArray();
                if (anims is null) return null;
                foreach (var node in anims)
                {
                    if (node?["role"]?.ToString() is "idle" or "Idle" &&
                        node?["frames"]?[0]?["sprite"]?.ToString() is { Length: > 0 } sp &&
                        ResourceLoader.Exists(sp))
                        return ResourceLoader.Load<Texture2D>(sp);
                }
                if (anims.Count > 0 && anims[0]?["frames"]?[0]?["sprite"]?.ToString() is { Length: > 0 } fb && ResourceLoader.Exists(fb))
                    return ResourceLoader.Load<Texture2D>(fb);
            }
            catch { }
            return null;
        }

        public override void _Draw()
        {
            EnsureAssets();
            DrawRect(new Rect2(Vector2.Zero, Size), new Color("0d1018"));
            if (!ShowArena) return;

            var full = new Rect2(Vector2.Zero, Size);
            if (skyTex is not null) DrawTextureRect(skyTex, full, false);
            if (hangarTex is not null) DrawTextureRect(hangarTex, full, false, new Color(0.84f, 0.82f, 0.89f, 1f));
            if (floorTex is not null) DrawTextureRect(floorTex, full, false);

            // Ground shadows + idle fighter poses in combat proportion for truthful wind readability
            float floorY = Size.Y * 0.72f;
            float leftX = Size.X * 0.28f;
            float rightX = Size.X * 0.72f;
            DrawSetTransform(new Vector2(leftX, floorY), 0f, new Vector2(80f, 14f));
            DrawCircle(Vector2.Zero, 1f, new Color(0.02f, 0.03f, 0.06f, 0.65f));
            DrawSetTransform(new Vector2(rightX, floorY), 0f, new Vector2(80f, 14f));
            DrawCircle(Vector2.Zero, 1f, new Color(0.02f, 0.03f, 0.06f, 0.65f));
            DrawSetTransform(Vector2.Zero);

            void DrawActor(Texture2D? tex, float cx, bool mirror)
            {
                if (tex is null) return;
                float h = Size.Y * 0.25f;
                float w = tex.GetWidth() * (h / Math.Max(1f, tex.GetHeight()));
                var dst = new Rect2(mirror ? cx + w * 0.5f : cx - w * 0.5f, floorY - h * 0.92f, mirror ? -w : w, h);
                DrawTextureRect(tex, dst, false);
            }
            DrawActor(playerTex, leftX, false);
            DrawActor(enemyTex, rightX, true);
        }
    }
}
