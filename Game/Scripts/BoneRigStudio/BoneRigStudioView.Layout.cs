using Godot;

namespace Threadbound.BoneRigStudio;

internal sealed partial class BoneRigStudioView
{
    private void BuildUi()
    {
        var bg = new ColorRect { Color = IAPunkTheme.Coal, MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 8);
        AddChild(margin);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        margin.AddChild(root);

        BuildTopBar(root);

        var middle = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddChild(middle);
        middle.AddChild(BuildBonePanel());
        var centerAndRight = new HSplitContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        middle.AddChild(centerAndRight);
        canvas = new BoneRigCanvas { Name = "BoneRigCanvas", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(420, 300) };
        centerAndRight.AddChild(canvas);
        centerAndRight.AddChild(BuildInspector());

        BuildTransport(root);
        timeline = new BoneRigTimeline { Name = "BoneRigTimeline", CustomMinimumSize = new Vector2(0, 250) };
        root.AddChild(timeline);

        WireCanvas();
        WireTimeline();
    }

    private void BuildTopBar(VBoxContainer root)
    {
        var plate = new PanelContainer();
        plate.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.PlateDark, IAPunkTheme.Steel, 12, 8));
        root.AddChild(plate);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 6);
        plate.AddChild(rows);
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 8);
        rows.AddChild(bar);
        var animBar = new HBoxContainer();
        animBar.AddThemeConstantOverride("separation", 8);
        rows.AddChild(animBar);

        var title = new Label { Text = "RIG DE BONES · PEÇAS RÍGIDAS" };
        title.AddThemeFontSizeOverride("font_size", 19);
        title.AddThemeColorOverride("font_color", IAPunkTheme.Bone);
        bar.AddChild(title);

        bar.AddChild(Caption("Personagem"));
        characterOption = new OptionButton { CustomMinimumSize = new Vector2(130, 36), FocusMode = FocusModeEnum.None };
        characterOption.ItemSelected += index =>
        {
            string character = characterOption.GetItemText((int)index);
            if (doc?.Character == character) return;
            string previous = doc?.Character ?? "";
            ConfirmUnsaved(() => LoadCharacter(character));
            // If the user cancels, keep the combo showing the open character.
            for (int i = 0; i < characterOption.ItemCount; i++)
                if (characterOption.GetItemText(i) == (doc?.Character ?? previous)) characterOption.Selected = i;
        };
        bar.AddChild(characterOption);

        animBar.AddChild(Caption("Animação"));
        animationOption = new OptionButton { CustomMinimumSize = new Vector2(130, 36), FocusMode = FocusModeEnum.None };
        animationOption.ItemSelected += index =>
        {
            if (updatingUi) return;
            animationIndex = (int)index;
            StopPlaying();
            frame = 0;
            RefreshAnimationFields();
            RefreshView();
            RefreshInspector();
        };
        animBar.AddChild(animationOption);
        animationName = new LineEdit { CustomMinimumSize = new Vector2(120, 36), PlaceholderText = "nome", TooltipText = "Renomear a animação" };
        animationName.TextSubmitted += _ => animationName.ReleaseFocus();
        animationName.TextChanged += text =>
        {
            if (updatingUi || Animation is null || string.IsNullOrWhiteSpace(text)) return;
            PushUndo("rename-anim");
            Animation.Name = text.Trim();
            animationOption.SetItemText(animationIndex, Animation.Name);
            dirty = true;
            timeline.QueueRedraw();
        };
        animBar.AddChild(animationName);
        SmallButton(animBar, "+ Nova", () => NewAnimation(false), "Nova animação vazia");
        SmallButton(animBar, "Duplicar", () => NewAnimation(true), "Duplicar a animação atual");
        SmallButton(animBar, "Apagar", DeleteAnimation, "Apagar a animação atual (Ctrl+Z desfaz)");

        animBar.AddChild(Caption("FPS"));
        fpsSpin = Spin(animBar, 1, 120, 1, 70);
        fpsSpin.ValueChanged += value =>
        {
            if (updatingUi || Animation is null) return;
            PushUndo("fps");
            Animation.Fps = (int)value;
            MarkDirty();
        };
        animBar.AddChild(Caption("Frames"));
        framesSpin = Spin(animBar, 1, 2000, 1, 80);
        framesSpin.ValueChanged += value =>
        {
            if (updatingUi || Animation is null) return;
            PushUndo("frames");
            Animation.Frames = (int)value;
            if (frame >= Animation.Frames) frame = Animation.Frames - 1;
            MarkDirty();
        };
        loopCheck = new CheckBox { Text = "Loop", FocusMode = FocusModeEnum.None };
        loopCheck.Toggled += on =>
        {
            if (updatingUi || Animation is null) return;
            PushUndo("loop");
            Animation.Loop = on;
            MarkDirty();
        };
        animBar.AddChild(loopCheck);
        animBar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        SmallButton(animBar, "Desfazer", Undo, "Ctrl+Z");
        SmallButton(animBar, "Refazer", Redo, "Ctrl+Y");

        statusLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        statusLabel.AddThemeColorOverride("font_color", IAPunkTheme.Cyan);
        bar.AddChild(statusLabel);
        SmallButton(bar, "Novo esqueleto", ShowNewSkeletonDialog, "Cria um personagem sem sprites: humanoide (22 partes) ou vazio");
        var save = SmallButton(bar, "Salvar (Ctrl+S)", () => Save(), "Grava rig.json na pasta das peças");
        save.AddThemeColorOverride("font_color", IAPunkTheme.Hazard);
        SmallButton(bar, "Fechar (Esc)", CloseStudio, "Voltar ao menu");
    }

    private Control BuildBonePanel()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(220, 0) };
        panel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.Well, IAPunkTheme.Graphite, 8, 8));
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        panel.AddChild(column);
        column.AddChild(Header("BONES (hierarquia)"));
        boneTree = new Tree { HideRoot = true, SizeFlagsVertical = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.Click };
        boneTree.ItemSelected += () =>
        {
            if (boneTree.GetSelected()?.GetMetadata(0).AsString() is { } id && id != selected)
            {
                selected = id;
                RefreshView();
                RefreshInspector();
            }
        };
        column.AddChild(boneTree);
        BuildBoneButtons(column);
        skeletonCheck = new CheckBox { Text = "Modo esqueleto (B)", TooltipText = "Mostra a pose de descanso e permite arrastar as juntas (pivôs).", FocusMode = FocusModeEnum.None };
        skeletonCheck.Toggled += on =>
        {
            canvas.SkeletonMode = on;
            SetStatus(on ? "Modo esqueleto: arraste uma peça para mover a junta dela." : "Modo animar.");
            canvas.QueueRedraw();
        };
        column.AddChild(skeletonCheck);
        var help = new Label
        {
            Text = "Arrastar peça: girar\nShift+arrastar: mover\nCtrl+arrastar: escalar\nBotão dir./meio: mover vista\nRoda: zoom · F: enquadrar\n\nEspaço: tocar · ←/→: frame\nShift+←/→: key anterior/próxima\nK: key · Shift+K: key em todos\nDel: apagar key · O: onion\nH: mostrar/esconder bones\nCtrl+C/V: copiar/colar bone\nCtrl+Shift+C/V: pose inteira\nCtrl+Z / Ctrl+Y: desfazer/refazer\nTimeline: duplo clique cria key,\narrastar losango muda o frame",
            AutowrapMode = TextServer.AutowrapMode.Off
        };
        help.AddThemeFontSizeOverride("font_size", 12);
        help.AddThemeColorOverride("font_color", IAPunkTheme.Muted);
        column.AddChild(help);
        return panel;
    }

    private Control BuildInspector()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(290, 0) };
        panel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.Well, IAPunkTheme.Graphite, 10, 8));
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        panel.AddChild(scroll);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(column);

        boneHeader = Header("BONE");
        column.AddChild(boneHeader);
        var grid = Grid(column);
        BuildIdRow(grid);
        grid.AddChild(Caption("Nome"));
        boneLabel = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        boneLabel.TextSubmitted += _ => boneLabel.ReleaseFocus();
        boneLabel.TextChanged += text =>
        {
            if (updatingUi || SelectedBone is not { } bone) return;
            PushUndo("label");
            bone.Label = text;
            dirty = true;
            RefreshBoneTree();
            timeline.QueueRedraw();
            canvas.QueueRedraw();
        };
        grid.AddChild(boneLabel);
        grid.AddChild(Caption("Pai"));
        parentOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        parentOption.ItemSelected += index =>
        {
            if (updatingUi || SelectedBone is not { } bone || doc is null) return;
            string parentId = parentOption.GetItemMetadata((int)index).AsString();
            string? parent = parentId.Length == 0 ? null : parentId;
            if (doc.WouldCycle(bone.Id, parent)) { SetStatus("Esse pai criaria um ciclo.", true); RefreshInspector(); return; }
            PushUndo("parent");
            bone.Parent = parent;
            RefreshBoneTree();
            MarkDirty();
        };
        grid.AddChild(parentOption);
        grid.AddChild(Caption("Ordem base"));
        orderSpin = Spin(grid, -1000, 1000, 1);
        orderSpin.TooltipText = "Maior = desenhado na frente";
        orderSpin.ValueChanged += value => EditBone("order", b => b.Order = (int)value, refreshTree: true);
        grid.AddChild(Caption("Junta X"));
        pivotXSpin = Spin(grid, -4000, 4000, 1);
        pivotXSpin.ValueChanged += value => EditBone("pivot", b => b.PivotX = (float)value);
        grid.AddChild(Caption("Junta Y"));
        pivotYSpin = Spin(grid, -4000, 4000, 1);
        pivotYSpin.ValueChanged += value => EditBone("pivot", b => b.PivotY = (float)value);
        grid.AddChild(Caption("Visível (base)"));
        baseVisibleCheck = new CheckBox { Text = "sem keys", FocusMode = FocusModeEnum.None };
        baseVisibleCheck.Toggled += on => EditBone("base-visible", b => b.Visible = on, refreshTree: true);
        grid.AddChild(baseVisibleCheck);
        BuildShapeSection(column);

        column.AddChild(new HSeparator());
        keyHeader = Header("KEY");
        column.AddChild(keyHeader);
        var keyGrid = Grid(column);
        keyGrid.AddChild(Caption("Rotação °"));
        rotSpin = Spin(keyGrid, -3600, 3600, 0.1);
        rotSpin.ValueChanged += value => EditPose("rot", p => p with { Rotation = (float)value });
        keyGrid.AddChild(Caption("Mover X"));
        xSpin = Spin(keyGrid, -4000, 4000, 0.1);
        xSpin.ValueChanged += value => EditPose("x", p => p with { Offset = new Vector2((float)value, p.Offset.Y) });
        keyGrid.AddChild(Caption("Mover Y"));
        ySpin = Spin(keyGrid, -4000, 4000, 0.1);
        ySpin.ValueChanged += value => EditPose("y", p => p with { Offset = new Vector2(p.Offset.X, (float)value) });
        keyGrid.AddChild(Caption("Escala X"));
        sxSpin = Spin(keyGrid, -20, 20, 0.001);
        sxSpin.ValueChanged += value => EditPose("sx", p => p with { Scale = new Vector2((float)value, p.Scale.Y) });
        keyGrid.AddChild(Caption("Escala Y"));
        sySpin = Spin(keyGrid, -20, 20, 0.001);
        sySpin.ValueChanged += value => EditPose("sy", p => p with { Scale = new Vector2(p.Scale.X, (float)value) });
        keyGrid.AddChild(Caption("Ordem (Z +/-)"));
        zSpin = Spin(keyGrid, -1000, 1000, 1);
        zSpin.TooltipText = "Somado à ordem base neste trecho (troca quem fica na frente)";
        zSpin.ValueChanged += value => EditPose("z", p => p with { Z = (int)value });
        keyGrid.AddChild(Caption("Visível"));
        keyVisibleCheck = new CheckBox { Text = "neste trecho", FocusMode = FocusModeEnum.None };
        keyVisibleCheck.Toggled += on => EditPose("visible", p => p with { Visible = on });
        keyGrid.AddChild(keyVisibleCheck);
        keyGrid.AddChild(Caption("Easing"));
        easeOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, TooltipText = "Curva daqui até a próxima key" };
        foreach (var name in new[] { "Linear", "Ease in (acelera)", "Ease out (freia)", "Ease in-out (suave)", "Step (segura)" }) easeOption.AddItem(name);
        easeOption.ItemSelected += index =>
        {
            if (updatingUi || selected is null || Animation is null) return;
            PushUndo("ease");
            if (KeyAtFrame(selected, CurrentFrame) is null) SetPose(selected, PoseNow(SelectedBone!));
            KeyAtFrame(selected, CurrentFrame)!.Ease = (RigEase)(int)index;
            MarkDirty();
        };
        keyGrid.AddChild(easeOption);

        var keyButtons = new GridContainer { Columns = 2 };
        keyButtons.AddThemeConstantOverride("h_separation", 6);
        keyButtons.AddThemeConstantOverride("v_separation", 6);
        column.AddChild(keyButtons);
        SmallButton(keyButtons, "Inserir key (K)", () => { if (selected is not null) InsertKey(selected, CurrentFrame); }).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SmallButton(keyButtons, "Apagar key (Del)", DeleteKey).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SmallButton(keyButtons, "Key em todos", KeyAllBones, "Shift+K").SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SmallButton(keyButtons, "Zerar bone", () =>
        {
            if (SelectedBone is not { } bone) return;
            PushUndo("reset");
            SetPose(bone.Id, BonePose.Rest(bone));
        }, "Volta o bone à pose de descanso neste frame").SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SmallButton(keyButtons, "Copiar pose", CopyPose, "Ctrl+Shift+C: todos os bones").SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SmallButton(keyButtons, "Colar pose", PastePose, "Ctrl+Shift+V: todos os bones").SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return panel;
    }

    private void BuildTransport(VBoxContainer root)
    {
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 6);
        root.AddChild(bar);
        SmallButton(bar, "|◀", () => GoToFrame(0), "Primeiro frame (Home)");
        SmallButton(bar, "◀◆", () => JumpKey(-1), "Key anterior (Shift+←)");
        SmallButton(bar, "◀", () => StepFrame(-1), "Frame anterior (←)");
        playButton = SmallButton(bar, "▶ Tocar", TogglePlay, "Espaço");
        playButton.CustomMinimumSize = new Vector2(96, 34);
        SmallButton(bar, "▶", () => StepFrame(1), "Próximo frame (→)");
        SmallButton(bar, "◆▶", () => JumpKey(1), "Próxima key (Shift+→)");
        SmallButton(bar, "▶|", () => GoToFrame((Animation?.Frames ?? 1) - 1), "Último frame (End)");
        frameLabel = new Label { CustomMinimumSize = new Vector2(170, 0) };
        frameLabel.AddThemeColorOverride("font_color", IAPunkTheme.Paper);
        bar.AddChild(frameLabel);
        bar.AddChild(new VSeparator());
        bonesCheck = new CheckBox { Text = "Mostrar bones (H)", ButtonPressed = true, FocusMode = FocusModeEnum.None, TooltipText = "Esconde as linhas e juntas para ver só a animação (no modo esqueleto elas sempre aparecem)" };
        bonesCheck.Toggled += on => { canvas.ShowBones = on; canvas.QueueRedraw(); SetStatus(on ? "Bones visíveis." : "Bones ocultos: só a animação."); };
        bar.AddChild(bonesCheck);
        bar.AddChild(new VSeparator());
        onionCheck = new CheckBox { Text = "Onion skin (O)", FocusMode = FocusModeEnum.None, TooltipText = "Fantasmas: vermelho = antes, verde = depois" };
        onionCheck.Toggled += on => { canvas.OnionCount = on ? (int)onionCountSpin.Value : 0; canvas.QueueRedraw(); };
        bar.AddChild(onionCheck);
        bar.AddChild(Caption("qtd"));
        onionCountSpin = Spin(bar, 1, 4, 1, 60);
        onionCountSpin.Value = 2;
        onionCountSpin.ValueChanged += value => { if (onionCheck.ButtonPressed) canvas.OnionCount = (int)value; canvas.QueueRedraw(); };
        bar.AddChild(Caption("passo"));
        onionStepSpin = Spin(bar, 1, 60, 1, 60);
        onionStepSpin.Value = 4;
        onionStepSpin.Suffix = "fr";
        onionStepSpin.ValueChanged += value => { canvas.OnionStep = (int)value; canvas.QueueRedraw(); };
        bar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        SmallButton(bar, "Enquadrar (F)", () => canvas.Fit());
    }

    private void WireCanvas()
    {
        canvas.BoneClicked += id => { if (id is not null) SelectBone(id); };
        canvas.EditStarted += (_, _) => { StopPlaying(); PushUndo("drag" + Time.GetTicksUsec()); };
        canvas.PoseEdited += (id, pose) => SetPose(id, pose);
        canvas.PivotEdited += (id, pivot) =>
        {
            if (doc?.Bone(id) is not { } bone) return;
            bone.Pivot = pivot;
            MarkDirty();
        };
        canvas.ShapeEdited += (id, shape) =>
        {
            if (doc?.Bone(id) is not { } bone) return;
            bone.Shape = shape;
            MarkDirty();
        };
        canvas.EditFinished += () => SetStatus(canvas.SkeletonMode ? "Esqueleto ajustado." : $"Key no frame {CurrentFrame}.");
    }

    private void WireTimeline()
    {
        timeline.FrameRequested += GoToFrame;
        timeline.BoneSelected += SelectBone;
        timeline.KeyMoved += MoveKey;
        timeline.KeyInsertRequested += (bone, at) => { SelectBone(bone); InsertKey(bone, at); };
    }

    private void EditBone(string tag, Action<RigBone> apply, bool refreshTree = false)
    {
        if (updatingUi || SelectedBone is not { } bone) return;
        PushUndo(tag);
        apply(bone);
        if (refreshTree) RefreshBoneTree();
        MarkDirty();
    }

    private void EditPose(string tag, Func<BonePose, BonePose> change)
    {
        if (updatingUi || SelectedBone is not { } bone || Animation is null) return;
        PushUndo(tag);
        SetPose(bone.Id, change(PoseNow(bone)));
    }

    // ---------------------------------------------------------------- widget helpers

    private static Label Caption(string text)
    {
        var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", 13);
        label.AddThemeColorOverride("font_color", IAPunkTheme.Muted);
        return label;
    }

    private static Label Header(string text)
    {
        var label = new Label { Text = text, ClipText = true };
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", IAPunkTheme.Bone);
        return label;
    }

    private static GridContainer Grid(Container parent)
    {
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 4);
        parent.AddChild(grid);
        return grid;
    }

    private static SpinBox Spin(Container parent, double min, double max, double step, float width = 0)
    {
        var spin = new SpinBox
        {
            MinValue = min, MaxValue = max, Step = step, AllowGreater = false, AllowLesser = false,
            SizeFlagsHorizontal = width > 0 ? SizeFlags.Fill : SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(width, 0), SelectAllOnFocus = true
        };
        spin.GetLineEdit().TextSubmitted += _ => spin.GetLineEdit().ReleaseFocus();
        parent.AddChild(spin);
        return spin;
    }

    private static Button SmallButton(Container parent, string text, Action pressed, string? tooltip = null)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 34), TooltipText = tooltip ?? "" };
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }
}
