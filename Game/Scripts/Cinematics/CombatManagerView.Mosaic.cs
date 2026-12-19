using Godot;
using Threadbound.Presentation;

public partial class CombatManagerView
{
    private const int MosaicTabIndex = 5;

    private ColorRect? mosaicPreviewRect;
    private ShaderMaterial? mosaicPreviewMat;
    private CinematicHudView? mosaicHudPreview;
    private Label? mosaicStatusLabel;
    private OptionButton? mosaicPresetOption;
    private readonly List<Action> mosaicSyncUi = [];

    private readonly CinematicHudDirector mosaicHudDemo = new();
    private string mosaicStage = "Planning";
    private bool mosaicAutoLoop;
    private float mosaicAutoClock;
    private float mosaicActionAge;
    private int mosaicAutoPhaseIdx = -1;

    private CombatMosaicActionKind mosaicActionKind = CombatMosaicActionKind.Idle;
    private bool mosaicActorIsPlayer = true;
    private bool mosaicHeavy;
    private float mosaicTopSlope;
    private float mosaicBottomSlope;
    private float mosaicFlowPhase;
    private float mosaicFlowDir = 1f;
    private float mosaicSpeedMult = 1f;
    private float mosaicSweep;
    private float mosaicSweepDir = 1f;
    private float mosaicGlow;
    private Color mosaicLineColor = new("e8d7ae");
    private bool mosaicApplyDirty, mosaicVisualDirty = true;
    private float mosaicApplyDebounce;

    private static readonly IAPunkHandCard[] SampleHandCards =
    [
        new IAPunkHandCard("3 SOCOS", 3, true, false) { Power = 8 },
        new IAPunkHandCard("NOVA SKILL", 1, false, false) { Power = 6 },
        new IAPunkHandCard("CORTE RÁPIDO", 2, false, false) { Power = 7 }
    ];

    private static readonly IAPunkHandCard[] SampleEnemyHandCards =
    [
        new IAPunkHandCard("DIRETA DUPLA", 2, true, false) { Power = 9 },
        new IAPunkHandCard("ESQUIVA", 1, false, false) { Power = 6 },
        new IAPunkHandCard("IMPACTO", 2, false, false) { Power = 10 }
    ];

    // Fullscreen modal preview state
    private CanvasLayer? mosaicFullscreenLayer;
    private CombatPlacementCanvas? mosaicFullscreenMap;
    private ColorRect? mosaicFullscreenRect;
    private ShaderMaterial? mosaicFullscreenMat;
    private CinematicHudView? mosaicFullscreenHud;
    private OptionButton? mosaicFullscreenPreset;

    private CombatMosaicSettings M => Profile.Mosaic;

    private void BuildMosaicTab(TabContainer tabs)
    {
        mosaicSyncUi.Clear();
        var root = Tab(tabs, "TRANSIÇÃO & MOSAICO");
        Label(root, "Simule a transição Planejamento → CLASH (bandeja de cartas some, HUD superior compacta e o Mosaico dinâmico com leve desfoque prioriza o centro do combate).", 13);

        // Attach preview overlay layers to map (after hudPreview so they draw cleanly on the 16:9 canvas)
        var previewPair = CombatFrameOverlay.CreatePreviewLayer();
        mosaicPreviewRect = previewPair.Rect;
        mosaicPreviewMat = previewPair.Material;
        mosaicPreviewRect.Visible = false;
        map.AddChild(mosaicPreviewRect);

        mosaicHudPreview = new CinematicHudView
        {
            Name = "MosaicHudPreview",
            ReferenceSkin = true,
            Settings = H,
            Mosaic = M,
            Director = mosaicHudDemo,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        mosaicHudPreview.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        map.AddChild(mosaicHudPreview);

        // 1. Simulator & Action Tester
        Label(root, "SIMULADOR DA TRANSIÇÃO E AÇÕES", 15);
        mosaicStatusLabel = new Label
        {
            Text = "PLANEJAMENTO · escolha de cartas visível; clique em '2 · Apertar CLASH' ou 'Loop Auto' para testar.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        mosaicStatusLabel.AddThemeColorOverride("font_color", new Color("e9c985"));
        root.AddChild(mosaicStatusLabel);

        var simRow1 = new HFlowContainer();
        root.AddChild(simRow1);
        Button(simRow1, "1 · Planejamento", () => SetMosaicDemoState("Planning"));
        IAPunkWorkshopTheme.Emphasize(Button(simRow1, "2 · Apertar CLASH", () => SetMosaicDemoState("TransitionToClash")));
        Button(simRow1, "Avanço (0°)", () => TriggerMosaicDemoAction(CombatMosaicActionKind.Advance, player: true));
        Button(simRow1, "Defesa (Jogador)", () => TriggerMosaicDemoAction(CombatMosaicActionKind.Defense, player: true));
        Button(simRow1, "Defesa (Inimigo)", () => TriggerMosaicDemoAction(CombatMosaicActionKind.Defense, player: false));

        var simRow2 = new HFlowContainer();
        root.AddChild(simRow2);
        Button(simRow2, "Impacto (J → I)", () => TriggerMosaicDemoAction(CombatMosaicActionKind.Impact, player: true, heavy: true));
        Button(simRow2, "Impacto (I → J)", () => TriggerMosaicDemoAction(CombatMosaicActionKind.Impact, player: false, heavy: true));
        var loopToggle = new CheckBox { Text = "Loop Automático", ButtonPressed = mosaicAutoLoop };
        simRow2.AddChild(loopToggle);
        loopToggle.Toggled += v =>
        {
            mosaicAutoLoop = v;
            mosaicAutoClock = 0f;
            mosaicAutoPhaseIdx = -1;
            if (v) OpenMosaicTab();
        };
        IAPunkWorkshopTheme.Emphasize(Button(simRow2, "⛶ Prévia em Tela Cheia", OpenMosaicFullscreenPreview));

        // 2. Mosaic Presets
        Label(root, "ESTILO DE SPLIT-SCREEN / MOSAICO", 15);
        var presetRow = new HBoxContainer();
        root.AddChild(presetRow);
        var presetOpt = mosaicPresetOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 34) };
        var presets = CombatMosaicSettings.Presets;
        for (int i = 0; i < presets.Count; i++)
        {
            presetOpt.AddItem(presets[i].Label);
            if (string.Equals(presets[i].Id, M.Preset, StringComparison.OrdinalIgnoreCase))
                presetOpt.Select(i);
        }
        presetRow.AddChild(presetOpt);
        presetOpt.ItemSelected += idx =>
        {
            ApplyMosaicPresetAndSync(presets[(int)idx].Id);
        };

        // Helper for synchronized HSlider + SpinBox rows
        void MosaicSlider(VBoxContainer parent, string label, Func<float> get, Action<float> set, float min, float max, float step)
        {
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 6);
            parent.AddChild(r);
            var lbl = new Label { Text = label, CustomMinimumSize = new(190, 0), AutowrapMode = TextServer.AutowrapMode.WordSmart };
            r.AddChild(lbl);
            var slider = new HSlider
            {
                MinValue = min,
                MaxValue = max,
                Step = step,
                Value = get(),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new(110, 24)
            };
            var spin = new SpinBox
            {
                MinValue = min,
                MaxValue = max,
                Step = step,
                Value = get(),
                CustomMinimumSize = new(96, 30)
            };
            r.AddChild(slider);
            r.AddChild(spin);

            bool localSync = false;
            slider.ValueChanged += v =>
            {
                if (loading || localSync) return;
                localSync = true;
                spin.Value = v;
                localSync = false;
                set((float)v);
                SyncMosaicSettingsChange();
            };
            spin.ValueChanged += v =>
            {
                if (loading || localSync) return;
                localSync = true;
                slider.Value = v;
                localSync = false;
                set((float)v);
                SyncMosaicSettingsChange();
            };
            mosaicSyncUi.Add(() =>
            {
                localSync = true;
                float val = Math.Clamp(get(), min, max);
                slider.Value = val;
                spin.Value = val;
                localSync = false;
            });
        }

        void MosaicCheck(VBoxContainer parent, string text, Func<bool> get, Action<bool> set)
        {
            var c = new CheckBox { Text = text, ButtonPressed = get() };
            parent.AddChild(c);
            c.Toggled += v =>
            {
                if (loading) return;
                set(v);
                SyncMosaicSettingsChange();
            };
            mosaicSyncUi.Add(() => c.SetPressedNoSignal(get()));
        }

        // 3. Interface Transition
        Label(root, "TRANSIÇÃO DA HUD E EXPANSÃO DO CENÁRIO", 15);
        MosaicCheck(root, "Ativar Transição + Mosaico dinâmico ao apertar CLASH", () => M.Enabled, v => M.Enabled = v);
        MosaicCheck(root, "Desaparecer interface inferior (cartas/slots) em combate", () => M.HidePlanningInCombat, v => M.HidePlanningInCombat = v);
        MosaicCheck(root, "Expandir o cenário de luta para preencher a tela", () => M.ExpandArenaInCombat, v => M.ExpandArenaInCombat = v);
        MosaicSlider(root, "Tamanho da HUD superior (×)", () => M.CompactTopScale, v => M.CompactTopScale = v, 0.50f, 1.00f, 0.02f);
        MosaicSlider(root, "Duração da transição (s)", () => M.TransitionSeconds, v => M.TransitionSeconds = v, 0.05f, 1.50f, 0.02f);
        MosaicSlider(root, "Opacidade Pausa/Pular/Vel.", () => M.CompactControlsOpacity, v => M.CompactControlsOpacity = v, 0.15f, 1.00f, 0.05f);

        // 4. Blur, Speed, and Transparency
        Label(root, "DESFOQUE SUAVE, LINHAS E TRANSPARÊNCIA", 15);
        MosaicSlider(root, "Altura das faixas topo/base", () => M.ZoneHeightRatio, v => M.ZoneHeightRatio = v, 0.00f, 0.32f, 0.01f);
        MosaicSlider(root, "Suavidade para o centro nítido", () => M.EdgeSoftness, v => M.EdgeSoftness = v, 0.02f, 0.30f, 0.01f);
        MosaicSlider(root, "Intensidade do leve desfoque", () => M.BlurStrength, v => M.BlurStrength = v, 0.0f, 8.0f, 0.2f);
        MosaicSlider(root, "Base preta topo/base (gradiente)", () => M.DarkBaseOpacity, v => M.DarkBaseOpacity = v, 0.00f, 1.00f, 0.05f);
        MosaicSlider(root, "Alcance do degradê até feixes", () => M.DarkBaseWidth, v => M.DarkBaseWidth = v, 0.15f, 1.00f, 0.05f);
        MosaicSlider(root, "Véu escuro opcional (0 = sem preto)", () => M.DarkTintOpacity, v => M.DarkTintOpacity = v, 0.00f, 0.65f, 0.02f);
        MosaicSlider(root, "Velocidade das linhas na tela", () => M.LineSpeed, v => M.LineSpeed = v, 0.0f, 6.0f, 0.1f);
        MosaicSlider(root, "Transparência das linhas e cortes", () => M.LineOpacity, v => M.LineOpacity = v, 0.00f, 1.00f, 0.05f);
        MosaicSlider(root, "Densidade de fragmentos/feixes", () => M.MosaicDensity, v => M.MosaicDensity = v, 0.00f, 1.00f, 0.05f);
        MosaicSlider(root, "Força da passada no impacto", () => M.SweepStrength, v => M.SweepStrength = v, 0.00f, 1.50f, 0.05f);

        // 5. Cut Angles by Action
        Label(root, "ORIENTAÇÃO DOS CORTES POR AÇÃO", 15);
        MosaicCheck(root, "Espelhar ângulo para o lado do defensor / alvo atingido", () => M.MirrorByActorSide, v => M.MirrorByActorSide = v);
        MosaicSlider(root, "Ângulo no Avanço (°)", () => M.AdvanceAngleDeg, v => M.AdvanceAngleDeg = v, -25f, 25f, 1f);
        MosaicSlider(root, "Ângulo na Defesa (°)", () => M.DefenseAngleDeg, v => M.DefenseAngleDeg = v, 0f, 35f, 1f);
        MosaicSlider(root, "Ângulo no Impacto (°)", () => M.ImpactAngleDeg, v => M.ImpactAngleDeg = v, 0f, 35f, 1f);
    }

    private void ApplyMosaicPresetAndSync(string presetId)
    {
        M.ApplyPreset(presetId);
        foreach (var refresh in mosaicSyncUi) refresh();
        if (mosaicPresetOption is not null)
        {
            var presets = CombatMosaicSettings.Presets;
            for (int i = 0; i < presets.Count; i++)
                if (string.Equals(presets[i].Id, M.Preset, StringComparison.OrdinalIgnoreCase))
                    mosaicPresetOption.Select(i);
        }
        if (mosaicFullscreenPreset is not null && IsInstanceValid(mosaicFullscreenPreset))
        {
            var presets = CombatMosaicSettings.Presets;
            for (int i = 0; i < presets.Count; i++)
                if (string.Equals(presets[i].Id, M.Preset, StringComparison.OrdinalIgnoreCase))
                    mosaicFullscreenPreset.Select(i);
        }
        SyncMosaicSettingsChange();
    }

    private void SyncMosaicSettingsChange()
    {
        mosaicVisualDirty = true;
        mosaicApplyDirty = true;
        mosaicApplyDebounce = 0.18f;
        try
        {
            Profile.Validate();
            if (status is not null) status.Text = "Mosaico e transição atualizados. Salve a configuração ou teste em Duel Real.";
        }
        catch (Exception ex)
        {
            if (status is not null) status.Text = ex.Message;
        }
        if ((mosaicPreviewRect is not null && mosaicPreviewRect.Visible) ||
            (mosaicFullscreenLayer is not null && IsInstanceValid(mosaicFullscreenLayer)))
            UpdateMosaicPreviewVisuals();
    }

    private void FlushPendingMosaicApply()
    {
        if (!mosaicApplyDirty) return;
        mosaicApplyDirty = false;
        mosaicApplyDebounce = 0f;
        try
        {
            Profile.Validate();
            preview.Configure(Profile);
            Applied?.Invoke(Profile.Copy());
        }
        catch (Exception ex)
        {
            if (status is not null) status.Text = ex.Message;
        }
    }

    public void OpenMosaicTab()
    {
        if (managerTabs.GetTabCount() > MosaicTabIndex)
            managerTabs.CurrentTab = MosaicTabIndex;
        SetMosaicPreviewActive(true);
        if (mosaicStage == "Planning")
            SetMosaicDemoState("TransitionToClash");
    }

    private void SetMosaicPreviewActive(bool active)
    {
        if (mosaicPreviewRect is not null) mosaicPreviewRect.Visible = active;
        if (mosaicHudPreview is not null) mosaicHudPreview.Visible = active;
        map.MosaicPreviewActive = active;
        if (!active)
        {
            map.ExternalArenaRect = null;
            CloseMosaicFullscreenPreview();
        }
        else
        {
            UpdateMosaicPreviewVisuals();
        }
    }

    private void SetMosaicDemoState(string stage)
    {
        mosaicStage = stage;
        mosaicActionAge = 0f;
        if (stage == "Planning")
        {
            mosaicAutoLoop = false;
            mosaicHudDemo.Reset();
            preview.Reset();
            mosaicActionKind = CombatMosaicActionKind.Idle;
            mosaicGlow = 0f;
            mosaicSweep = 0f;
            map.Playing = false;
            map.PlayAttacks = false;
            map.HudWinner = "";
            map.HudOutcome = "tie";
            map.PreviewSeconds = 0f;
            if (mosaicStatusLabel is not null)
                mosaicStatusLabel.Text = "PLANEJAMENTO · cartas embaixo 100%, HUD topo 100%, cenário em espera.";
        }
        else if (stage == "TransitionToClash")
        {
            Profile.Validate();
            preview.Configure(Profile);
            map.Profile = Profile;
            map.Playing = true;
            map.PlayAttacks = false;
            mosaicHudDemo.Reset();
            mosaicHudDemo.Enter(2);
            mosaicHudDemo.BeginClash(1, H);
            mosaicActionKind = CombatMosaicActionKind.Advance;
            mosaicActorIsPlayer = true;
            mosaicHeavy = false;
            if (mosaicStatusLabel is not null)
                mosaicStatusLabel.Text = "TRANSIÇÃO -> CLASH · cartas somem, topo encolhe e avanço horizontal inicia!";
        }
        UpdateMosaicPreviewVisuals();
    }

    private void TriggerMosaicDemoAction(CombatMosaicActionKind kind, bool player, bool heavy = false)
    {
        if (mosaicStage == "Planning")
        {
            SetMosaicDemoState("TransitionToClash");
        }
        mosaicStage = kind.ToString();
        mosaicActionAge = 0f;
        mosaicActionKind = kind;
        mosaicActorIsPlayer = player;
        mosaicHeavy = heavy;

        var target = M.ResolveTarget(kind, player, heavy);
        mosaicFlowDir = target.FlowDirection;
        mosaicSpeedMult = target.SpeedMultiplier;
        mosaicSweepDir = kind == CombatMosaicActionKind.Defense ? (player ? -1f : 1f) : (player ? 1f : -1f);
        mosaicLineColor = new Color(target.LineColorHex);

        if (kind == CombatMosaicActionKind.Advance)
        {
            map.Playing = true;
            map.PlayAttacks = false;
            mosaicSweep = 0.45f;
            mosaicGlow = 0.25f;
            if (mosaicStatusLabel is not null)
                mosaicStatusLabel.Text = "AVANÇO (0°) · cortes horizontais acompanhando a corrida.";
        }
        else if (kind == CombatMosaicActionKind.Defense)
        {
            map.Playing = true;
            map.PlayAttacks = true;
            map.HudWinner = player ? "enemy" : "player";
            map.HudOutcome = player ? "defeat" : "victory";
            mosaicHudDemo.Compare();
            mosaicSweep = 0.65f;
            mosaicGlow = 0.60f;
            if (mosaicStatusLabel is not null)
                mosaicStatusLabel.Text = player
                    ? "DEFESA (JOGADOR) · cortes inclinam em diagonal voltados para o jogador que defendeu."
                    : "DEFESA (INIMIGO) · cortes inclinam em diagonal voltados para o inimigo que defendeu.";
        }
        else if (kind == CombatMosaicActionKind.Impact)
        {
            map.Playing = true;
            map.PlayAttacks = true;
            map.HudWinner = player ? "player" : "enemy";
            map.HudOutcome = player ? "victory" : "defeat";
            mosaicHudDemo.Winner(player ? "player" : "enemy");
            mosaicHudDemo.Damage(player ? "enemy" : "player", heavy ? 42 : 18);
            mosaicSweep = 1.0f;
            mosaicGlow = 1.0f;
            preview.Impact();
            if (mosaicStatusLabel is not null)
                mosaicStatusLabel.Text = player
                    ? "IMPACTO (J → I) · corte diagonal agressivo apontando para o inimigo + passada rápida + TOTAL!"
                    : "IMPACTO (I → J) · corte diagonal agressivo apontando para o jogador + passada rápida + TOTAL!";
        }
        UpdateMosaicPreviewVisuals();
    }

    private void TickMosaicPreview(float dt)
    {
        if (mosaicApplyDirty)
        {
            mosaicApplyDebounce -= dt;
            if (mosaicApplyDebounce <= 0f)
                FlushPendingMosaicApply();
        }
        bool tabActive = managerTabs.CurrentTab == MosaicTabIndex;
        bool fullActive = mosaicFullscreenLayer is not null && IsInstanceValid(mosaicFullscreenLayer);
        if (!tabActive && !fullActive) return;

        bool animating = mosaicAutoLoop || mosaicStage != "Planning" || mosaicHudDemo.Blend > 0.001f || mosaicSweep > 0.001f || mosaicGlow > 0.001f;
        if (!animating && !mosaicVisualDirty) return;

        if (mosaicAutoLoop)
        {
            mosaicAutoClock += dt;
            float cycle = mosaicAutoClock % 5.4f;
            int step = cycle < 0.9f ? 0 : cycle < 2.0f ? 1 : cycle < 3.1f ? 2 : cycle < 4.2f ? 3 : 4;
            if (step != mosaicAutoPhaseIdx)
            {
                mosaicAutoPhaseIdx = step;
                if (step == 0)
                {
                    mosaicStage = "Planning";
                    mosaicHudDemo.Reset();
                    preview.Reset();
                    mosaicActionKind = CombatMosaicActionKind.Idle;
                    map.Playing = false;
                    map.PlayAttacks = false;
                }
                else if (step == 1)
                {
                    SetMosaicDemoState("TransitionToClash");
                }
                else if (step == 2)
                {
                    TriggerMosaicDemoAction(CombatMosaicActionKind.Advance, player: true);
                }
                else if (step == 3)
                {
                    TriggerMosaicDemoAction(CombatMosaicActionKind.Defense, player: true);
                }
                else
                {
                    TriggerMosaicDemoAction(CombatMosaicActionKind.Impact, player: true, heavy: true);
                }
            }
        }

        mosaicActionAge += dt;
        bool inCombat = mosaicStage != "Planning";
        mosaicHudDemo.Tick(dt, H, preview.Phase == "Normal", M.Enabled ? M.TransitionSeconds : null);
        if (inCombat)
        {
            preview.Tick(dt, true, true);
            map.PreviewSeconds += dt;
            if (mosaicFullscreenMap is not null && IsInstanceValid(mosaicFullscreenMap))
            {
                mosaicFullscreenMap.PreviewSeconds = map.PreviewSeconds;
                mosaicFullscreenMap.Playing = map.Playing;
                mosaicFullscreenMap.PlayAttacks = map.PlayAttacks;
                mosaicFullscreenMap.HudWinner = map.HudWinner;
                mosaicFullscreenMap.HudOutcome = map.HudOutcome;
                mosaicFullscreenMap.QueueRedraw();
            }
        }

        var target = M.ResolveTarget(mosaicActionKind, mosaicActorIsPlayer, mosaicHeavy);
        float blendK = 1f - MathF.Exp(-dt * 12f);
        mosaicTopSlope = Mathf.Lerp(mosaicTopSlope, target.TopSlope, blendK);
        mosaicBottomSlope = Mathf.Lerp(mosaicBottomSlope, target.BottomSlope, blendK);
        mosaicFlowDir = target.FlowDirection;
        mosaicSpeedMult = target.SpeedMultiplier;
        mosaicLineColor = mosaicLineColor.Lerp(new Color(target.LineColorHex), blendK);
        mosaicSweep = MathF.Max(0f, mosaicSweep - dt * 4.2f);
        mosaicGlow = MathF.Max(0f, mosaicGlow - dt * 3.8f);
        mosaicFlowPhase += (mosaicFlowDir == 0f ? 1f : mosaicFlowDir) * M.LineSpeed * mosaicSpeedMult * dt;

        UpdateMosaicPreviewVisuals();
    }

    private void UpdateMosaicPreviewVisuals()
    {
        void SyncHost(
            CombatPlacementCanvas hostMap,
            ColorRect? shaderRect,
            ShaderMaterial? shaderMat,
            CinematicHudView? hudView,
            bool fullscreen)
        {
            if (hudView is null || !IsInstanceValid(hudView)) return;
            hudView.Settings = H;
            hudView.Mosaic = M;
            hudView.Director = mosaicHudDemo;
            hudView.ReferenceHand = mosaicStage == "Planning" ? SampleHandCards : [];
            hudView.ReferenceEnemyHand = mosaicStage == "Planning" ? SampleEnemyHandCards : [];
            hudView.ReferenceResult = mosaicStage == "Planning" ? "MÃO" :
                mosaicActionKind == CombatMosaicActionKind.Defense ? "DEFESA" :
                mosaicActionKind == CombatMosaicActionKind.Impact ? "VENCEU" : "CLASH";

            var layout = hudView.ReferenceLayout;
            hostMap.MosaicPreviewActive = true;
            hostMap.HudBlend = layout.CombatBlend;
            hostMap.ExternalArenaRect = layout.Arena;

            var coinA = new CinemaCoinData("m-a", 1, true, 14, false, false, 3);
            var coinB = new CinemaCoinData("m-b", 1, mosaicActionKind == CombatMosaicActionKind.Defense, mosaicActionKind == CombatMosaicActionKind.Defense ? 16 : 9, mosaicActionKind == CombatMosaicActionKind.Impact, false, 0);
            hudView.Data = new CinemaHudData(
                hostMap.ActorDisplayName(true),
                hostMap.ActorDisplayName(false),
                120, 120, 120 - (mosaicHudDemo.DamageTarget == "enemy" ? mosaicHudDemo.Total : 0), 120,
                "PRONTO", "PRONTO",
                1,
                mosaicStage == "Planning" ? "Planning" : mosaicActionKind == CombatMosaicActionKind.Impact ? "IMPACTO" : "CLASH",
                new("3 SOCOS", "FOGO", 8, 3, 14, [coinA]),
                new("DIRETA DUPLA", "GELO", 6, 2, 9, [coinB]),
                hostMap.HudHead(true),
                hostMap.HudHead(false),
                coinA,
                coinB)
            {
                PlayerSp = 12,
                EnemySp = -4,
                PlayerPortrait = hostMap.ActorPortrait(true),
                EnemyPortrait = hostMap.ActorPortrait(false)
            };
            hudView.QueueRedraw();

            if (shaderRect is not null && shaderMat is not null && IsInstanceValid(shaderRect))
            {
                var vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1440f, 900f);
                Vector4 ov = new(0f, 0f, 1f, 1f);
                if (!fullscreen)
                {
                    var g = shaderRect.GetGlobalRect();
                    if (g.Size.X > 1 && g.Size.Y > 1 && vp.X > 1 && vp.Y > 1)
                        ov = new Vector4(g.Position.X / vp.X, g.Position.Y / vp.Y, g.End.X / vp.X, g.End.Y / vp.Y);
                }
                float activeBlend = mosaicStage == "Planning" ? 0f : layout.CombatBlend;
                CombatFrameOverlay.PushMosaicStateToMaterial(
                    shaderMat,
                    M,
                    vp,
                    ov,
                    activeBlend,
                    mosaicTopSlope,
                    mosaicBottomSlope,
                    mosaicFlowPhase,
                    mosaicSweep,
                    mosaicSweepDir,
                    mosaicGlow,
                    Vector2.Zero,
                    mosaicLineColor);
            }
        }

        if (mosaicFullscreenMap is not null && IsInstanceValid(mosaicFullscreenMap))
            SyncHost(mosaicFullscreenMap, mosaicFullscreenRect, mosaicFullscreenMat, mosaicFullscreenHud, fullscreen: true);
        else
            SyncHost(map, mosaicPreviewRect, mosaicPreviewMat, mosaicHudPreview, fullscreen: false);
        mosaicVisualDirty = false;
    }

    public void OpenMosaicFullscreenPreview()
    {
        if (mosaicFullscreenLayer is not null && IsInstanceValid(mosaicFullscreenLayer)) return;

        var layer = new CanvasLayer { Name = "MosaicFullscreenModal", Layer = 80 };
        AddChild(layer);
        mosaicFullscreenLayer = layer;

        var bg = new ColorRect { Color = new Color("090a0d"), MouseFilter = MouseFilterEnum.Stop };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(bg);

        var fsMap = new CombatPlacementCanvas
        {
            Name = "MosaicFullscreenMap",
            Profile = Profile,
            Preview = preview,
            MosaicPreviewActive = true,
            Playing = map.Playing,
            PlayAttacks = map.PlayAttacks,
            LoopActions = true,
            PreviewSeconds = map.PreviewSeconds,
            HudOutcome = map.HudOutcome,
            HudWinner = map.HudWinner,
            MouseFilter = MouseFilterEnum.Ignore
        };
        fsMap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(fsMap);
        mosaicFullscreenMap = fsMap;

        var fsPair = CombatFrameOverlay.CreatePreviewLayer();
        mosaicFullscreenRect = fsPair.Rect;
        mosaicFullscreenMat = fsPair.Material;
        layer.AddChild(mosaicFullscreenRect);

        var fsHud = new CinematicHudView
        {
            Name = "MosaicFullscreenHud",
            ReferenceSkin = true,
            Settings = H,
            Mosaic = M,
            Director = mosaicHudDemo,
            MouseFilter = MouseFilterEnum.Ignore
        };
        fsHud.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        layer.AddChild(fsHud);
        mosaicFullscreenHud = fsHud;

        // Compact bottom-left floating bar to test every state live in fullscreen
        var barPanel = new PanelContainer { Name = "MosaicFullscreenBar", Theme = IAPunkWorkshopTheme.Shared };
        barPanel.AddThemeStyleboxOverride("panel", GameApp.Box("#101620", "#d4ad59"));
        barPanel.AnchorLeft = 0.02f;
        barPanel.AnchorRight = 0.86f;
        barPanel.AnchorTop = 0.91f;
        barPanel.AnchorBottom = 0.985f;
        layer.AddChild(barPanel);

        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 6);
        barPanel.AddChild(bar);

        var pOpt = mosaicFullscreenPreset = new OptionButton { CustomMinimumSize = new(195, 32) };
        var presets = CombatMosaicSettings.Presets;
        for (int i = 0; i < presets.Count; i++)
        {
            pOpt.AddItem(presets[i].Label);
            if (string.Equals(presets[i].Id, M.Preset, StringComparison.OrdinalIgnoreCase))
                pOpt.Select(i);
        }
        pOpt.ItemSelected += idx => ApplyMosaicPresetAndSync(presets[(int)idx].Id);
        bar.AddChild(pOpt);

        Button(bar, "1·Planej.", () => SetMosaicDemoState("Planning"));
        IAPunkWorkshopTheme.Emphasize(Button(bar, "2·CLASH", () => SetMosaicDemoState("TransitionToClash")));
        Button(bar, "Avanço 0°", () => TriggerMosaicDemoAction(CombatMosaicActionKind.Advance, player: true));
        Button(bar, "Defesa J", () => TriggerMosaicDemoAction(CombatMosaicActionKind.Defense, player: true));
        Button(bar, "Impacto J→I", () => TriggerMosaicDemoAction(CombatMosaicActionKind.Impact, player: true, heavy: true));
        Button(bar, "Loop Auto", () =>
        {
            mosaicAutoLoop = !mosaicAutoLoop;
            mosaicAutoClock = 0f;
            mosaicAutoPhaseIdx = -1;
        });
        var closeBtn = Button(bar, "✕ Fechar (Esc)", CloseMosaicFullscreenPreview);
        closeBtn.Name = "MosaicFullscreenClose";

        if (mosaicStage == "Planning")
            SetMosaicDemoState("TransitionToClash");
        map.PauseEmbeddedRendering = true;
        UpdateMosaicPreviewVisuals();
    }

    public void CloseMosaicFullscreenPreview()
    {
        FlushPendingMosaicApply();
        if (map is not null && IsInstanceValid(map))
            map.PauseEmbeddedRendering = false;
        if (mosaicFullscreenLayer is not null && IsInstanceValid(mosaicFullscreenLayer))
            mosaicFullscreenLayer.QueueFree();
        mosaicFullscreenLayer = null;
        mosaicFullscreenMap = null;
        mosaicFullscreenRect = null;
        mosaicFullscreenMat = null;
        mosaicFullscreenHud = null;
        mosaicFullscreenPreset = null;
        if (mosaicPreviewRect is not null && mosaicPreviewRect.Visible)
            UpdateMosaicPreviewVisuals();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape &&
            mosaicFullscreenLayer is not null && IsInstanceValid(mosaicFullscreenLayer))
        {
            CloseMosaicFullscreenPreview();
            GetViewport().SetInputAsHandled();
        }
    }
}
