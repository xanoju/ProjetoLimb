using Godot;
using Threadbound.Presentation;

public partial class CombatDirectorV6
{
    public void OpenMosaicInspector()
    {
        var tabs = inspector?.GetNodeOrNull<TabContainer>("V6InspectorTabs");
        var cat = inspector?.GetNodeOrNull<OptionButton>("V6PropertyCategory");
        if (tabs is not null && tabs.GetTabCount() > 5)
        {
            inspectorPage = 5;
            tabs.CurrentTab = 5;
            cat?.Select(5);
        }
    }

    private void SyncToolMosaicLive(CombatMosaicActionKind? testAction = null, bool testPlayer = true, bool heavy = false)
    {
        if (duel is null) return;
        duel.SyncMosaicLive(Profile.Mosaic);
        if (testAction is { } action)
        {
            if (action == CombatMosaicActionKind.Idle)
                duel.ClashChoreographyDirector?.Overlay.ResetFrame(0.20f);
            else if (action == CombatMosaicActionKind.Impact)
                duel.ClashChoreographyDirector?.Overlay.PulseImpact(56f, testPlayer ? 1f : -1f, heavy);
            else
                duel.ClashChoreographyDirector?.Overlay.SetActionPose(action, testPlayer, heavy, 0.14f);
        }
        RequestViewportRefresh(3);
    }

    private void MosaicChanged(bool refreshInspector = false)
    {
        dirtyLabel.Text = "ALTERADO";
        mosaicApplyDebounce = 0.18;
        SyncToolMosaicLive();
        if (refreshInspector)
            Callable.From(RefreshInspector).CallDeferred();
    }

    private void MosaicNumber(Node parent, string name, Func<double> read, Action<double> write, double min, double max, double step = 1, string id = "")
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        var caption = Label(row, name, 14);
        caption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var spin = new SpinBox
        {
            Name = id.Length > 0 ? id : "V6_" + System.Text.RegularExpressions.Regex.Replace(name, "[^a-zA-Z0-9]", "_"),
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = read(),
            CustomMinimumSize = new(104, 36)
        };
        row.AddChild(spin);
        spin.TooltipText = name + ". Ajuste leve em tempo real sem reconstruir a cena.";
        spin.ValueChanged += v =>
        {
            if (rebuilding) return;
            write(v);
            MosaicChanged();
        };
    }

    private void MosaicToggle(Node parent, string text, bool value, Action<bool> write)
    {
        var c = new CheckBox { Text = text, ButtonPressed = value, CustomMinimumSize = new(0, 30) };
        parent.AddChild(c);
        c.Toggled += v =>
        {
            if (rebuilding) return;
            write(v);
            MosaicChanged();
        };
    }

    private void BuildMosaicInspector(VBoxContainer body)
    {
        var m = Profile.Mosaic;
        Label(body, "TRANSIÇÃO E SPLIT-SCREEN / MOSAICO", 16, new Color("e3c184"));
        Label(body, "Ao apertar CLASH, a interface inferior desaparece, a HUD de cima compacta e o Mosaico com leve desfoque prioriza o centro da arena.", 12);

        // Quick action & transition tester directly inside V6 arena
        var simTop = new HFlowContainer();
        body.AddChild(simTop);
        IAPunkWorkshopTheme.Emphasize(Button(simTop, "▶ Testar Transição + HUD", () =>
        {
            arenaOnly = false;
            editCamera = false;
            duel.ToolShowReferenceHud = true;
            UpdateView();
            Restart();
            Play();
            SyncToolMosaicLive(CombatMosaicActionKind.Advance, true);
        }, "V6MosaicTestTransition"), IAPunkTile.Clash);

        Button(simTop, "⛶ Simulador Completo / Tela Cheia", () =>
        {
            FlushPendingMosaicApply();
            MosaicEditorRequested?.Invoke(Profile.Copy());
        }, "V6MosaicOpenFull");

        var simRow = new HFlowContainer();
        body.AddChild(simRow);
        Button(simRow, "Avanço 0°", () => SyncToolMosaicLive(CombatMosaicActionKind.Advance, true), "V6MosaicAdvance");
        Button(simRow, "Defesa J", () => SyncToolMosaicLive(CombatMosaicActionKind.Defense, true), "V6MosaicDefP");
        Button(simRow, "Defesa I", () => SyncToolMosaicLive(CombatMosaicActionKind.Defense, false), "V6MosaicDefE");
        Button(simRow, "Impacto J→I", () => SyncToolMosaicLive(CombatMosaicActionKind.Impact, true, true), "V6MosaicImpP");
        Button(simRow, "Impacto I→J", () => SyncToolMosaicLive(CombatMosaicActionKind.Impact, false, true), "V6MosaicImpE");
        Button(simRow, "Limpar", () => SyncToolMosaicLive(CombatMosaicActionKind.Idle, true), "V6MosaicClear");

        // Presets
        Label(body, "Estilo de Mosaico / Split-Screen", 14, new Color("5bc9d5"));
        var presetOpt = new OptionButton { Name = "V6MosaicPreset", FitToLongestItem = false, ClipText = true, CustomMinimumSize = new(0, 34) };
        var presets = CombatMosaicSettings.Presets;
        for (int i = 0; i < presets.Count; i++)
        {
            presetOpt.AddItem(presets[i].Label);
            if (string.Equals(presets[i].Id, m.Preset, StringComparison.OrdinalIgnoreCase))
                presetOpt.Select(i);
        }
        body.AddChild(presetOpt);
        presetOpt.ItemSelected += idx =>
        {
            if (rebuilding) return;
            Profile.Mosaic.ApplyPreset(presets[(int)idx].Id);
            MosaicChanged(refreshInspector: true);
        };

        MosaicToggle(body, "Ativar Transição + Mosaico", m.Enabled, v => Profile.Mosaic.Enabled = v);
        MosaicToggle(body, "Sumir interface inferior em combate", m.HidePlanningInCombat, v => Profile.Mosaic.HidePlanningInCombat = v);
        MosaicToggle(body, "Expandir cenário até a base", m.ExpandArenaInCombat, v => Profile.Mosaic.ExpandArenaInCombat = v);

        MosaicNumber(body, "HUD topo em combate · ×", () => Profile.Mosaic.CompactTopScale, v => Profile.Mosaic.CompactTopScale = (float)v, 0.50, 1.00, 0.02, "V6MosaicTopScale");
        MosaicNumber(body, "Transição · ms", () => Profile.Mosaic.TransitionSeconds * 1000, v => Profile.Mosaic.TransitionSeconds = (float)(v / 1000), 50, 1500, 20, "V6MosaicTransMs");
        MosaicNumber(body, "Opacidade Pausa/Pular/Vel.", () => Profile.Mosaic.CompactControlsOpacity, v => Profile.Mosaic.CompactControlsOpacity = (float)v, 0.15, 1.00, 0.05, "V6MosaicCtrlOpacity");

        Label(body, "Desfoque, Linhas e Transparência", 14, new Color("5bc9d5"));
        MosaicNumber(body, "Altura faixas topo/base · %", () => Profile.Mosaic.ZoneHeightRatio * 100, v => Profile.Mosaic.ZoneHeightRatio = (float)(v / 100), 0, 32, 1, "V6MosaicZonePct");
        MosaicNumber(body, "Suavidade para centro · %", () => Profile.Mosaic.EdgeSoftness * 100, v => Profile.Mosaic.EdgeSoftness = (float)(v / 100), 2, 30, 1, "V6MosaicSoftPct");
        MosaicNumber(body, "Leve desfoque (Blur)", () => Profile.Mosaic.BlurStrength, v => Profile.Mosaic.BlurStrength = (float)v, 0, 8, 0.2, "V6MosaicBlur");
        MosaicNumber(body, "Base preta topo/base · %", () => Profile.Mosaic.DarkBaseOpacity * 100, v => Profile.Mosaic.DarkBaseOpacity = (float)(v / 100), 0, 100, 5, "V6MosaicDarkBase");
        MosaicNumber(body, "Alcance degradê até feixes · %", () => Profile.Mosaic.DarkBaseWidth * 100, v => Profile.Mosaic.DarkBaseWidth = (float)(v / 100), 15, 100, 5, "V6MosaicDarkWidth");
        MosaicNumber(body, "Véu escuro opcional · %", () => Profile.Mosaic.DarkTintOpacity * 100, v => Profile.Mosaic.DarkTintOpacity = (float)(v / 100), 0, 65, 2, "V6MosaicDarkPct");
        MosaicNumber(body, "Velocidade linhas · ×", () => Profile.Mosaic.LineSpeed, v => Profile.Mosaic.LineSpeed = (float)v, 0, 6, 0.1, "V6MosaicSpeed");
        MosaicNumber(body, "Transparência linhas · %", () => Profile.Mosaic.LineOpacity * 100, v => Profile.Mosaic.LineOpacity = (float)(v / 100), 0, 100, 5, "V6MosaicLineAlpha");
        MosaicNumber(body, "Densidade mosaico · %", () => Profile.Mosaic.MosaicDensity * 100, v => Profile.Mosaic.MosaicDensity = (float)(v / 100), 0, 100, 5, "V6MosaicDensity");
        MosaicNumber(body, "Passada no impacto · %", () => Profile.Mosaic.SweepStrength * 100, v => Profile.Mosaic.SweepStrength = (float)(v / 100), 0, 150, 5, "V6MosaicSweep");

        Fold(body, "Ângulos por Ação (Avanço / Defesa / Impacto)", box =>
        {
            MosaicToggle(box, "Espelhar ângulo para defensor / alvo", Profile.Mosaic.MirrorByActorSide, v => Profile.Mosaic.MirrorByActorSide = v);
            MosaicNumber(box, "Ângulo Avanço · °", () => Profile.Mosaic.AdvanceAngleDeg, v => Profile.Mosaic.AdvanceAngleDeg = (float)v, -25, 25, 1);
            MosaicNumber(box, "Ângulo Defesa · °", () => Profile.Mosaic.DefenseAngleDeg, v => Profile.Mosaic.DefenseAngleDeg = (float)v, 0, 35, 1);
            MosaicNumber(box, "Ângulo Impacto · °", () => Profile.Mosaic.ImpactAngleDeg, v => Profile.Mosaic.ImpactAngleDeg = (float)v, 0, 35, 1);
        }, false);
    }
}
