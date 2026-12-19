using Godot;
using Threadbound.Cinematics;
using Threadbound.Presentation;

public partial class VfxStudioView
{
    private PanelContainer? auraLeftPanel, auraCenterPanel, auraRightPanel;
    private Button? auraModeBtn;
    private bool auraStudioMode;
    private RisingSpiralAuraPreviewControl? auraPreviewControl;
    private ColorPickerButton? auraColorPicker;
    private SpinBox? auraIntensitySpin, auraSpeedSpin;
    private OptionButton? auraPassSelect;
    private CheckButton? auraSpriteCheck;
    private Texture2D? auraDemoTexture;
    private Label? auraHexLabel;
    private readonly List<(CharacterThemeSwatch Swatch, Button Btn)> auraSwatchBtns = [];
    private Color activeAuraColor = new("22b8ff");

    private void BuildAuraStudioPanels(HBoxContainer columns)
    {
        BuildAuraLeftPanel(columns);
        BuildAuraCenterPanel(columns);
        BuildAuraRightPanel(columns);
        SetStudioMode(VfxStudioMode.PixelFx);
    }

    private enum VfxStudioMode { PixelFx, BattleWind, SpiralAura }

    private void SetStudioMode(VfxStudioMode mode)
    {
        battleWindMode = mode == VfxStudioMode.BattleWind;
        auraStudioMode = mode == VfxStudioMode.SpiralAura;

        bool px = mode == VfxStudioMode.PixelFx;
        bool bw = mode == VfxStudioMode.BattleWind;
        bool au = mode == VfxStudioMode.SpiralAura;

        if (pixelLeftPanel is not null) pixelLeftPanel.Visible = px;
        if (pixelCenterPanel is not null) pixelCenterPanel.Visible = px;
        if (pixelRightPanel is not null) pixelRightPanel.Visible = px;

        if (windLeftPanel is not null) windLeftPanel.Visible = bw;
        if (windCenterPanel is not null) windCenterPanel.Visible = bw;
        if (windRightPanel is not null) windRightPanel.Visible = bw;

        if (auraLeftPanel is not null) auraLeftPanel.Visible = au;
        if (auraCenterPanel is not null) auraCenterPanel.Visible = au;
        if (auraRightPanel is not null) auraRightPanel.Visible = au;

        presetNameInput.Visible = px;
        if (pixelSavePresetBtn is not null) pixelSavePresetBtn.Visible = px;

        if (pixelModeBtn is not null)
        {
            pixelModeBtn.Disabled = px;
            pixelModeBtn.Modulate = px ? new Color("fff2c6") : Colors.White;
        }
        if (battleWindModeBtn is not null)
        {
            battleWindModeBtn.Disabled = bw;
            battleWindModeBtn.Modulate = bw ? new Color("fff2c6") : Colors.White;
        }
        if (auraModeBtn is not null)
        {
            auraModeBtn.Disabled = au;
            auraModeBtn.Modulate = au ? new Color("fff2c6") : Colors.White;
        }

        if (bw) PushWindUniforms();
        if (au) SyncAuraStudioPreview();
    }

    private void BuildAuraLeftPanel(HBoxContainer columns)
    {
        auraLeftPanel = new PanelContainer
        {
            Name = "AuraCatalogPanel",
            CustomMinimumSize = new Vector2(334, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        auraLeftPanel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool, 12, 10, compact: true));
        columns.AddChild(auraLeftPanel);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 8);
        auraLeftPanel.AddChild(col);

        col.AddChild(IAPunkWorkshopTheme.Caption(MakeLabel("AURA ESPIRAL · CORES", 18, IAPunkTheme.InkText)));
        col.AddChild(MakeLabel("Selecione uma cor ou personalize no seletor:", 14, IAPunkTheme.Hazard));

        foreach (var swatch in CharacterThemeColor.Presets)
        {
            var captured = swatch;
            var btn = new Button
            {
                Name = "VfxAuraSwatch_" + swatch.Id,
                Text = "     " + swatch.Label,
                CustomMinimumSize = new Vector2(0, 44),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Alignment = HorizontalAlignment.Left
            };
            btn.AddThemeFontSizeOverride("font_size", 17);
            btn.AddChild(new ColorRect
            {
                Color = new Color(swatch.Hex),
                Position = new Vector2(10, 10),
                Size = new Vector2(22, 24),
                MouseFilter = MouseFilterEnum.Ignore
            });
            btn.Pressed += () =>
            {
                activeAuraColor = new Color(captured.Hex);
                if (auraColorPicker is not null) auraColorPicker.Color = activeAuraColor;
                SyncAuraStudioPreview();
            };
            col.AddChild(btn);
            auraSwatchBtns.Add((captured, btn));
        }

        auraHexLabel = MakeLabel("Hex ativo: #22B8FF", 15, IAPunkTheme.InkText);
        col.AddChild(auraHexLabel);
    }

    private void BuildAuraCenterPanel(HBoxContainer columns)
    {
        auraCenterPanel = new PanelContainer
        {
            Name = "AuraStagePanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        auraCenterPanel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool, 10, 10, compact: true));
        columns.AddChild(auraCenterPanel);

        auraDemoTexture = LoadDemoFighterTexture();

        auraPreviewControl = new RisingSpiralAuraPreviewControl
        {
            Name = "VfxAuraPreviewStage",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            AuraColor = activeAuraColor,
            Intensity = 1.15f,
            Speed = 1.0f,
            AuraEnabled = true
        };
        auraCenterPanel.AddChild(auraPreviewControl);
        auraPreviewControl.Sprite = auraDemoTexture;
    }

    private void BuildAuraRightPanel(HBoxContainer columns)
    {
        auraRightPanel = new PanelContainer
        {
            Name = "AuraInspectorPanel",
            CustomMinimumSize = new Vector2(360, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        auraRightPanel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool, 12, 10, compact: true));
        columns.AddChild(auraRightPanel);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 12);
        auraRightPanel.AddChild(col);

        col.AddChild(IAPunkWorkshopTheme.Caption(MakeLabel("PARÂMETROS DA AURA", 18, IAPunkTheme.InkText)));

        var colorRow = new HBoxContainer();
        colorRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(colorRow);
        var colorLbl = MakeLabel("Cor livre:", 16, IAPunkTheme.Paper);
        colorLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        colorRow.AddChild(colorLbl);
        auraColorPicker = new ColorPickerButton
        {
            Name = "VfxAuraColorPicker",
            EditAlpha = false,
            Color = activeAuraColor,
            CustomMinimumSize = new Vector2(120, 42)
        };
        auraColorPicker.ColorChanged += c =>
        {
            activeAuraColor = c;
            SyncAuraStudioPreview();
        };
        colorRow.AddChild(auraColorPicker);

        var intRow = new HBoxContainer();
        intRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(intRow);
        var intLbl = MakeLabel("Intensidade:", 16, IAPunkTheme.Paper);
        intLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        intRow.AddChild(intLbl);
        auraIntensitySpin = new SpinBox { Name = "VfxAuraIntensity", MinValue = 0.2, MaxValue = 2.0, Step = 0.1, Value = 1.15, CustomMinimumSize = new(120, 40) };
        auraIntensitySpin.ValueChanged += _ => SyncAuraStudioPreview();
        intRow.AddChild(auraIntensitySpin);

        var spdRow = new HBoxContainer();
        spdRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(spdRow);
        var spdLbl = MakeLabel("Velocidade:", 16, IAPunkTheme.Paper);
        spdLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        spdRow.AddChild(spdLbl);
        auraSpeedSpin = new SpinBox { Name = "VfxAuraSpeed", MinValue = 0.2, MaxValue = 2.5, Step = 0.1, Value = 1.0, CustomMinimumSize = new(120, 40) };
        auraSpeedSpin.ValueChanged += _ => SyncAuraStudioPreview();
        spdRow.AddChild(auraSpeedSpin);

        var passRow = new HBoxContainer();
        passRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(passRow);
        var passLbl = MakeLabel("Camadas:", 16, IAPunkTheme.Paper);
        passLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        passRow.AddChild(passLbl);
        auraPassSelect = new OptionButton { Name = "VfxAuraPass", CustomMinimumSize = new(170, 40) };
        auraPassSelect.AddItem("2-Pass (Atrás + Frente)", -1);
        auraPassSelect.AddItem("Somente Atrás", 0);
        auraPassSelect.AddItem("Somente Frente", 1);
        auraPassSelect.ItemSelected += _ => SyncAuraStudioPreview();
        passRow.AddChild(auraPassSelect);

        auraSpriteCheck = MakeToggle("VfxAuraShowSprite", "Exibir personagem no centro", true, _ => SyncAuraStudioPreview());
        col.AddChild(auraSpriteCheck);

        var hint = MakeLabel("Esta mesma aura procedural funciona no Editor de Personagem (botão 'Cor Base e Aura') e na batalha real, tingindo aura, fantasma e vento do Mosaico.", 14, IAPunkTheme.Muted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(hint);
    }

    private void SyncAuraStudioPreview()
    {
        if (auraPreviewControl is null) return;
        string hex = "#" + activeAuraColor.ToHtml(false).ToUpperInvariant();
        if (auraHexLabel is not null)
        {
            auraHexLabel.AddThemeColorOverride("font_color", IAPunkTheme.Paper);
            auraHexLabel.Text = "Hex ativo: " + hex;
        }
        auraPreviewControl.AuraColor = activeAuraColor;
        auraPreviewControl.Intensity = auraIntensitySpin is not null ? (float)auraIntensitySpin.Value : 1.15f;
        auraPreviewControl.Speed = auraSpeedSpin is not null ? (float)auraSpeedSpin.Value : 1.0f;
        auraPreviewControl.LayerPassOverride = auraPassSelect is not null ? auraPassSelect.GetSelectedId() : -1;
        auraPreviewControl.Sprite = auraSpriteCheck?.ButtonPressed != false ? auraDemoTexture : null;
        auraPreviewControl.SyncVisuals();

        foreach (var item in auraSwatchBtns)
        {
            bool selected = string.Equals(item.Swatch.Hex, hex, StringComparison.OrdinalIgnoreCase);
            IAPunkWorkshopTheme.StyleChoice(item.Btn, selected, IAPunkTile.Clash);
        }
    }

    private static Texture2D? LoadDemoFighterTexture()
    {
        try
        {
            string root = ProjectSettings.GlobalizePath("res://CharacterLibrary");
            var doc = CharacterLibrary.Read(root, "paladino_duelo");
            string idleId = doc["idle_animation"]?.GetValue<string>() ?? "player_idle";
            var anim = doc["animations"]?.AsArray().OfType<System.Text.Json.Nodes.JsonObject>()
                .FirstOrDefault(a => a["id"]?.GetValue<string>() == idleId);
            string sprite = anim?["frames"]?.AsArray().FirstOrDefault()?["sprite"]?.GetValue<string>() ?? "";
            if (!string.IsNullOrWhiteSpace(sprite))
            {
                var baseTex = ResourceLoader.Load<Texture2D>(sprite) ?? ImageTexture.CreateFromImage(Image.LoadFromFile(ProjectSettings.GlobalizePath(sprite)));
                var info = SpriteSourceMetadata.Read(sprite);
                if (baseTex is not null && info.Used.HasArea())
                    return new AtlasTexture { Atlas = baseTex, Region = new Rect2(info.Used.Position, info.Used.Size) };
                return baseTex;
            }
        }
        catch { }
        return null;
    }

    public async System.Threading.Tasks.Task RunAuraPreviewAudit(string auditDir)
    {
        try
        {
            Directory.CreateDirectory(auditDir);
            GetWindow().Size = new Vector2I(1440, 810);
            SetStudioMode(VfxStudioMode.SpiralAura);
            await AuthoringUiEvidence.Settle(this, 8);

            var issues = AuthoringUiEvidence.LayoutIssues(this);
            if (issues.Count > 0)
                throw new Exception("Aura UI layout issues: " + string.Join("; ", issues));

            auraPreviewControl!.LockTime = true;
            auraPreviewControl.SetElapsedTime(0.65f);
            await AuthoringUiEvidence.Settle(this, 3);
            await SaveAuditShot(auditDir, "vfx_studio_aura_ui.png");

            string[] ids = ["azul_ciano", "vermelho_carmesim", "ambar_ouro", "violeta_arcano", "esmeralda_neon"];
            foreach (string id in ids)
            {
                var swatch = CharacterThemeColor.Presets.First(p => p.Id == id);
                activeAuraColor = new Color(swatch.Hex);
                if (auraColorPicker is not null) auraColorPicker.Color = activeAuraColor;
                SyncAuraStudioPreview();
                auraPreviewControl.SetElapsedTime(0.65f);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var full = GetViewport().GetTexture().GetImage();
                Rect2 r = auraPreviewControl.GetGlobalRect();
                Rect2I crop = new(
                    Math.Clamp((int)MathF.Round(r.Position.X), 0, full.GetWidth() - 2),
                    Math.Clamp((int)MathF.Round(r.Position.Y), 0, full.GetHeight() - 2),
                    Math.Clamp((int)MathF.Round(r.Size.X), 2, full.GetWidth() - Math.Max(0, (int)MathF.Round(r.Position.X))),
                    Math.Clamp((int)MathF.Round(r.Size.Y), 2, full.GetHeight() - Math.Max(0, (int)MathF.Round(r.Position.Y))));
                using var cropped = full.GetRegion(crop);
                var err = cropped.SavePng(Path.Combine(auditDir, $"aura_{id}.png"));
                if (err != Error.Ok) throw new Exception($"SavePng failed for {id}: {err}");
            }

            GD.Print($"AURA_PREVIEW_PASS swatches={ids.Length} out={auditDir}");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("AURA_PREVIEW_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }
}
