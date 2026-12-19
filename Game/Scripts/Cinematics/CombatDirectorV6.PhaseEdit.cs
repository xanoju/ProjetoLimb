using Godot;
using System.Text.Json.Nodes;

public partial class CombatDirectorV6
{
    private CombatDirectorStatusStrip combatStatusStrip = null!;
    private OptionButton phasePicker = null!;
    private HSlider eventScrubber = null!;
    private Label scrubberSpriteLabel = null!;
    private Button editActiveSpriteButton = null!;
    private CharacterStudio? inlineSpriteStudio;
    private IReadOnlyList<DuelView.PreviewPhasePoint> cachedPhases = [new("idle", "Repouso", 0, "Idle")];
    private double cachedPreviewDuration = 0.5;
    private bool phaseScheduleComputed, updatingScrubberUi;

    private void BuildPhaseScrubberBar(VBoxContainer parent)
    {
        var bar = new HBoxContainer { Name = "V6PhaseScrubberBar", CustomMinimumSize = new(0, 36) };
        bar.AddThemeConstantOverride("separation", 6);
        parent.AddChild(bar);

        phasePicker = new OptionButton
        {
            Name = "V6PhasePicker",
            CustomMinimumSize = new(150, 32),
            FitToLongestItem = false,
            ClipText = true,
            TooltipText = "Selecionar uma fase da luta para saltar diretamente para ela."
        };
        phasePicker.AddItem("Repouso · 0 ms");
        phasePicker.Select(0);
        bar.AddChild(phasePicker);
        phasePicker.ItemSelected += idx =>
        {
            if (updatingScrubberUi) return;
            EnsurePhaseSchedule();
            int i = (int)idx;
            if (i < 0 || i >= cachedPhases.Count) return;
            JumpToScrubTime(cachedPhases[i].Time);
        };

        eventScrubber = new HSlider
        {
            Name = "V6EventScrubber",
            MinValue = 0,
            MaxValue = 0.5,
            Step = 1.0 / 60.0,
            Value = 0,
            CustomMinimumSize = new(140, 28),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Rolar ou arrastar os eventos da luta sprite por sprite."
        };
        bar.AddChild(eventScrubber);
        eventScrubber.ValueChanged += v =>
        {
            if (updatingScrubberUi) return;
            EnsurePhaseSchedule();
            JumpToScrubTime(v);
        };
        eventScrubber.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { Pressed: true } mb) return;
            if (mb.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown)) return;
            EnsurePhaseSchedule();
            double step = 1.0 / 60.0;
            double next = Math.Clamp(duel.PreviewTime + (mb.ButtonIndex == MouseButton.WheelUp ? step : -step), 0, cachedPreviewDuration);
            JumpToScrubTime(next);
            eventScrubber.AcceptEvent();
        };

        scrubberSpriteLabel = SingleLine(bar, "Parado · clique no personagem p/ editar sprite", 12, new("9bc0d3"));
        scrubberSpriteLabel.Name = "V6ScrubberSpriteLabel";
        scrubberSpriteLabel.CustomMinimumSize = new(170, 0);
        scrubberSpriteLabel.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;

        editActiveSpriteButton = ToolButton(bar, "✎ Editar Sprite", "Abrir o modal do sprite atual do personagem selecionado (mesmo que clicar nele na arena).", () => OpenSpriteEditorForActor(selectedActor), "V6EditActiveSprite");
        editActiveSpriteButton.CustomMinimumSize = new(126, 32);
    }

    private void InvalidatePhaseSchedule()
    {
        phaseScheduleComputed = false;
        cachedPhases = [new("idle", "Repouso", 0, "Idle")];
        cachedPreviewDuration = 0.5;
        SyncPhaseScrubberUi();
    }

    private void EnsurePhaseSchedule()
    {
        if (phaseScheduleComputed || duel is null) return;
        var (phases, dur) = duel.SampleToolPreviewSchedule();
        cachedPhases = phases;
        cachedPreviewDuration = Math.Max(0.1, dur);
        phaseScheduleComputed = true;
        SyncPhaseScrubberUi();
    }

    private void JumpToScrubTime(double targetTime)
    {
        if (duel is null) return;
        playing = false;
        duel.PreviewPauseAfterAction = false;
        started = true;
        duel.SeekToolPreviewIncremental(Math.Clamp(targetTime, 0, cachedPreviewDuration));
        duel.SetToolPaused(true);
        RequestViewportRefresh(2);
        SyncPhaseScrubberUi();
        UpdatePlaybackControls();
    }

    private void SyncPhaseScrubberUi()
    {
        if (!IsInstanceValid(phasePicker) || !IsInstanceValid(eventScrubber) || duel is null) return;
        updatingScrubberUi = true;
        try
        {
            eventScrubber.MaxValue = Math.Max(0.05, cachedPreviewDuration);
            eventScrubber.SetValueNoSignal(Math.Clamp(duel.PreviewTime, 0, eventScrubber.MaxValue));

            int currentPhaseIdx = 0;
            double t = duel.PreviewTime + 0.002;
            for (int i = 0; i < cachedPhases.Count; i++)
                if (cachedPhases[i].Time <= t) currentPhaseIdx = i;

            if (phasePicker.ItemCount != cachedPhases.Count)
            {
                phasePicker.Clear();
                foreach (var ph in cachedPhases)
                    phasePicker.AddItem($"{ph.Label} · {ph.Time * 1000:0} ms");
            }
            if (phasePicker.ItemCount > 0)
                phasePicker.Select(Math.Clamp(currentPhaseIdx, 0, phasePicker.ItemCount - 1));

            var target = duel.ResolveEditableSpriteAtTime(selectedActor);
            if (target is not null && IsInstanceValid(scrubberSpriteLabel))
            {
                string who = selectedActor == "player" ? "Aliado" : "Inimigo";
                scrubberSpriteLabel.Text = $"{who}: F{target.FrameIndex + 1} · {target.Caption}";
                scrubberSpriteLabel.TooltipText = $"Clique no personagem na arena ou em 'Editar Sprite' para alterar:\n{target.Caption} (Frame {target.FrameIndex + 1})";
            }
            if (IsInstanceValid(combatStatusStrip))
            {
                combatStatusStrip.SelectedActor = selectedActor;
                combatStatusStrip.UpdateSnapshot(duel.GetToolLiveCombatSnapshot());
            }
        }
        finally { updatingScrubberUi = false; }
    }

    private void OpenSpriteEditorForActor(string actor)
    {
        if (IsInstanceValid(inlineSpriteStudio) || duel is null) return;
        selectedActor = actor;
        selectedBlock = selectedMarker = "";
        Pause();

        var target = duel.ResolveEditableSpriteAtTime(actor);
        if (target is null)
        {
            EditCharacterRequested?.Invoke(S(Doc(actor), "id"));
            return;
        }

        string beforeDocJson = CharacterLibrary.Read(Root, target.CharacterId).ToJsonString();
        double savedTime = duel.PreviewTime;
        bool wasStarted = started;
        string actorTitle = actor == "player" ? "Aliado" : "Inimigo";

        inlineSpriteStudio = CharacterStudio.OpenInlineSpriteModal(
            this,
            Root,
            target.CharacterId,
            target.AnimationId,
            target.FrameIndex,
            $"{actorTitle} · {target.Caption}",
            target.MannequinRole,
            onLiveChanged: liveDoc =>
            {
                if (!IsInstanceValid(duel)) return;
                duel.ApplyLiveCharacterDocument(actor, liveDoc);
                RequestViewportRefresh(2);
            },
            onConcluded: savedDoc =>
            {
                inlineSpriteStudio = null;
                documents[target.CharacterId] = savedDoc.DeepClone().AsObject();
                drafts.Clear();
                RecreateDuel(wasStarted);
                if (wasStarted)
                {
                    EnsurePhaseSchedule();
                    duel.SeekToolPreview(savedTime);
                    duel.SetToolPaused(true);
                }
                RefreshSelection();
                SyncPhaseScrubberUi();
                RequestViewportRefresh(3);
                status.Text = $"Sprite '{target.Caption}' salvo na ficha e atualizado na batalha.";
            },
            onCancelled: () =>
            {
                inlineSpriteStudio = null;
                if (JsonNode.Parse(beforeDocJson) is JsonObject originalDoc)
                {
                    documents[target.CharacterId] = originalDoc;
                    if (IsInstanceValid(duel))
                        duel.ApplyLiveCharacterDocument(actor, originalDoc);
                }
                SyncPhaseScrubberUi();
                RequestViewportRefresh(2);
                status.Text = "Edição cancelada · nenhuma alteração foi aplicada.";
            });
    }
}
