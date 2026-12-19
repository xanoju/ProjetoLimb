using Godot;

namespace Threadbound.PoseRig;

/// <summary>Presentation only. The existing editing, IO, history and inference handlers own all data.</summary>
internal sealed partial class PoseRigEditor
{
    internal bool ContextualLayout;
    internal event Action? WorkspaceContextChanged;
    internal event Action? WorkspaceCloseRequested;
    internal event Action? WorkspaceOpenImageRequested;
    internal bool HasOpaqueSource => opaqueSource;
    internal int WorkspaceStage { get; private set; }
    internal bool WorkspaceSequence { get; private set; }
    internal bool WorkspaceParts { get; private set; } = true;
    internal Task AuditWorkspaceControl(Control control)=>AuditClick(control);
    internal VBoxContainer[] WorkspaceInspectors = new VBoxContainer[6];
    internal VBoxContainer WorkspaceImport = null!, WorkspaceMedia = null!, WorkspaceSequenceTimeline = null!;
    internal VBoxContainer WorkspaceSequenceInspector = null!, WorkspaceSequenceExport = null!;
    internal VBoxContainer WorkspaceRigCanvas = null!, WorkspaceReviewCanvas = null!, WorkspaceReviewInspector = null!;
    internal VBoxContainer WorkspaceMediaHistory = null!, WorkspaceDocumentActions = null!;
    internal HFlowContainer WorkspaceSourceActions = null!;
    internal bool WorkspaceShowsRig => WorkspaceStage >= 2 && !(WorkspaceStage is 4 or 5 && WorkspaceSequence)
        || WorkspaceStage == 1 && WorkspaceParts;
    private PanelContainer workspaceLayers = null!, workspaceProperties = null!, workspaceCanvasFrame = null!;
    private HSplitContainer workspaceSplit = null!, workspaceRightSplit = null!;
    private VBoxContainer workspaceMediaRoot = null!, workspaceRigTimeline = null!, workspaceRigExport = null!;
    private VBoxContainer workspaceSeparation = null!, workspacePartSettings = null!, workspaceRigAnimation = null!;
    private Control workspaceLayerMenu = null!, workspaceBottom = null!;
    private Container workspaceTools = null!;
    private Label workspaceObject = null!, workspaceHeading = null!, workspaceSelection = null!, workspaceEmpty = null!;
    private Button workspaceSave = null!, separatePartsButton = null!, separateBackgroundButton = null!;
    private MenuButton workspaceObjectPicker = null!;
    private Button[] workspaceSteps = [];
    private readonly Dictionary<RigTool, string> workspaceToolCaptions = [];
    private bool workspaceSyncing;
    private bool workspaceCompletionOpen, workspaceReviewOpen;
    private int workspaceLastStage = -1;
    private Control? workspaceMannequinSection, workspaceSpriteSizeSection;
    private SpinBox? spriteScaleXBox, spriteScaleYBox;
    private CheckBox? spriteLockAspect;
    private bool syncingSpriteSize;

    private void AttachContextual()
    {
        Name = "PoseRigWorkbench";
        Theme = StudioWorkbenchUi.Theme();
        AddThemeConstantOverride("separation", 10);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var margin = new MarginContainer { Name="WorkbenchInsets",SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 10);
        AddChild(margin);
        var main = StudioWorkbenchUi.Column(margin);
        main.SizeFlagsVertical = SizeFlags.ExpandFill;
        main.AddThemeConstantOverride("separation", 9);
        var header = StudioWorkbenchUi.Panel(main, "WorkbenchHeader", IAPunkTile.Player, 15);
        header.SizeFlagsVertical = SizeFlags.Fill;
        var top = StudioWorkbenchUi.Row(header);
        var mark=IAPunkWorkshopTheme.Decal(new Vector2(52,60));mark.Name="WorkbenchMark";top.AddChild(mark);
        var brand = StudioWorkbenchUi.Column(top);
        brand.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        StudioWorkbenchUi.Heading(brand, "POSE & RIG STUDIO", 29);
        workspaceObject = StudioWorkbenchUi.Text(brand, "BANCADA CONTEXTUAL · escolha a origem", 14);
        workspaceObject.ClipText = true;
        var files = new MenuButton { Text = "Documento ▾", CustomMinimumSize = new Vector2(138, 38), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        top.AddChild(files);
        var popup = files.GetPopup();
        popup.AddItem("Usar frame selecionado no rig", 0);
        popup.AddItem("Abrir rig…", 1);
        popup.AddItem("Importar camadas PNG alinhadas…", 2);
        popup.AddItem("Abrir imagem avulsa (PNG/JPG/WEBP)…", 3);
        popup.IdPressed += id => Guard(() =>
        {
            if (id == 0) LoadSelected();
            else if (id == 1) Choose(["*.json ; Rig"], file => Switch(() => OpenRig(file)));
            else if (id == 2) ChooseMany(ImportAligned);
            else if (id == 3) WorkspaceOpenImageRequested?.Invoke();
        });
        WorkspaceDocumentActions = StudioWorkbenchUi.Column(top);
        undo = WorkButton(top, "Desfazer", Undo, "RigUndo", "Ctrl+Z · Desfazer uma edição do rig.");
        redo = WorkButton(top, "Refazer", Redo, "RigRedo", "Ctrl+Y · Refazer uma edição do rig.");
        WorkspaceMediaHistory = StudioWorkbenchUi.Column(top);
        workspaceSave = WorkButton(top, "Salvar rig", Save, "SaveRig", "Salva uma cópia do rig, suas camadas, poses e chaves.");
        IAPunkWorkshopTheme.Emphasize(workspaceSave, IAPunkTile.Player);
        WorkButton(top, "Tutorial", StartInteractiveTutorial, "RigTutorial", "Abre o guia passo a passo com balões de diálogo.");
        WorkButton(top, "?", ShowHelp, "RigHelp", "Manual, atalhos e tutorial.");
        WorkButton(top, "×", () => WorkspaceCloseRequested?.Invoke(), "CloseWorkbench", "Fechar o Studio e voltar à ficha.");

        var nav = StudioWorkbenchUi.Row(main);
        nav.Name = "WorkbenchStages";
        string[] stages = ["Importar", "Separar", "Completar", "Articular", "Animar", "Exportar"];
        string[] captions = ["Origem e seleção", "Fundo e partes", "Partes ocultas", "Poses e pivôs", "Tempo e efeitos", "Revisão e destino"];
        workspaceSteps = stages.Select((name, index) =>
        {
            var button = WorkButton(nav, $"{index + 1:00}  {name}\n{captions[index]}", () => SetWorkspaceStage(index),
                "Stage" + index, "Navegação livre. Não salva nem processa imagens.");
            button.CustomMinimumSize = new Vector2(0, 54);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            button.ToggleMode = true;
            AddStageCaption(button,index,name,captions[index]);
            return button;
        }).ToArray();
        workspaceSplit = new HSplitContainer { Name = "WorkbenchLeftSplit", SizeFlagsVertical = SizeFlags.ExpandFill };
        main.AddChild(workspaceSplit);
        workspaceLayers = StudioWorkbenchUi.Panel(workspaceSplit, "WorkbenchLayers", IAPunkTile.Rival);
        workspaceLayers.SizeFlagsHorizontal = SizeFlags.Fill;
        workspaceLayers.CustomMinimumSize = new Vector2(256, 0);
        var layerContent = StudioWorkbenchUi.Column(workspaceLayers);
        layerContent.SizeFlagsVertical = SizeFlags.ExpandFill;
        var layerTitle = StudioWorkbenchUi.Row(layerContent);
        StudioWorkbenchUi.Banner(layerTitle, "CAMADAS", 20).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        WorkButton(layerTitle, "⋯", () => workspaceLayerMenu.Visible = !workspaceLayerMenu.Visible, "LayerActions", "Operações de camada e grupo.");
        keepBase = Check(layerContent, "Pixels sem camada", v => Edit(d => d with { ShowBase = v }));
        keepBase.TooltipText = "Exibe a base que não pertence a nenhuma parte.";
        var layerScroll = StudioWorkbenchUi.Scroll(layerContent, "LayerScroll");
        layerRows = new VBoxContainer { Name = "RigLayers" };
        layerRows.AddThemeConstantOverride("separation",3);
        layerScroll.AddChild(layerRows);
        var addRow = StudioWorkbenchUi.Row(layerContent);
        WorkButton(addRow, "+ Camada", AddPart, "AddRigPart", "Cria uma camada vazia e ativa o recorte.");
        var layerAdvanced = StudioWorkbenchUi.Fold(layerContent, "Nome da nova parte");
        presets = new OptionButton { ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        layerAdvanced.AddChild(presets);
        foreach (var item in Names) presets.AddItem(item.Display);
        presets.ItemSelected += i => { if (prompt is not null) prompt.Text = Names[(int)i].Prompt; };
        workspaceLayerMenu = BuildWorkspaceLayerMenu(layerContent);
        workspaceLayerMenu.Hide();

        workspaceRightSplit = new HSplitContainer { Name = "WorkbenchRightSplit", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        workspaceSplit.AddChild(workspaceRightSplit);
        var center = StudioWorkbenchUi.Column(workspaceRightSplit);
        center.Name = "WorkbenchCenter";
        center.SizeFlagsVertical = SizeFlags.ExpandFill;
        center.CustomMinimumSize = new Vector2(360, 0);
        workspaceCanvasFrame = StudioWorkbenchUi.Panel(center, "WorkbenchCanvas", IAPunkTile.Player);
        var centerBody = StudioWorkbenchUi.Column(workspaceCanvasFrame);
        centerBody.SizeFlagsVertical = SizeFlags.ExpandFill;
        var canvasHead = StudioWorkbenchUi.Row(centerBody);
        workspaceHeading = StudioWorkbenchUi.Text(canvasHead, "BANCADA", 18);
        workspaceHeading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        workspaceHeading.ClipText = true;
        WorkButton(canvasHead, "Camadas", () => ToggleWorkspacePanel(true), "ToggleLayers", "Recolhe ou mostra a lateral esquerda.");
        WorkButton(canvasHead, "Propriedades", () => ToggleWorkspacePanel(false), "ToggleProperties", "Recolhe ou mostra o inspetor.");
        WorkspaceRigCanvas = StudioWorkbenchUi.Column(centerBody, "RigCanvasColumn");
        WorkspaceRigCanvas.SizeFlagsVertical = SizeFlags.ExpandFill;
        var canvasOptions = StudioWorkbenchUi.Flow(WorkspaceRigCanvas);
        title = StudioWorkbenchUi.Text(canvasOptions, "", 14);
        title.ClipText = true;
        title.Hide();
        compare = Check(canvasOptions, "Original", enabled => { canvas.Compare = enabled; Refresh(false); });
        compare.CustomMinimumSize = new Vector2(105,36);
        WorkButton(canvasOptions, "Enquadrar", () => canvas.ResetView(), "FitRig");
        WorkButton(canvasOptions, "Canvas inteiro", () => canvas.FullCanvas(), "FullRigCanvas");
        workspaceTools = StudioWorkbenchUi.Flow(WorkspaceRigCanvas);
        foreach (var action in QuickTools)
        {
            var button = WorkButton(workspaceTools, action.Label, () => UseQuickTool(action.Tool), "RigTool" + action.Tool,
                $"{action.Key} · {action.Hint}");
            button.ToggleMode = true;
            toolButtons.Add(action.Tool, button);
            workspaceToolCaptions[action.Tool] = action.Label;
        }
        selectionReadout = StudioWorkbenchUi.Text(WorkspaceRigCanvas, "Nenhuma camada selecionada", 14);
        selectionReadout.ClipText = true;
        canvas = new RigCanvas { Name = "RigViewport", SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(160, 140), Tool = RigTool.Select };
        WorkspaceRigCanvas.AddChild(canvas);
        canvas.Started += Begin; canvas.Dragged += Drag; canvas.Ended += Finish; canvas.Canceled += CancelGesture;
        help = StudioWorkbenchUi.Text(WorkspaceRigCanvas, "Roda: zoom · botão do meio: navegar", 13);
        help.ClipText = true;
        WorkspaceRigCanvas.MoveChild(help,3);
        WorkspaceReviewCanvas = StudioWorkbenchUi.Column(centerBody, "JointReviewCanvas");
        WorkspaceReviewCanvas.SizeFlagsVertical = SizeFlags.ExpandFill;
        WorkspaceReviewCanvas.Hide();
        var mediaScroll=new ScrollContainer{Name="MediaCanvasScroll",HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill};
        centerBody.AddChild(mediaScroll);
        workspaceMediaRoot = StudioWorkbenchUi.Column(mediaScroll, "MediaCanvasColumn");
        workspaceMediaRoot.SizeFlagsVertical = SizeFlags.ExpandFill;
        WorkspaceImport = StudioWorkbenchUi.Column(workspaceMediaRoot, "MediaImport");
        WorkspaceImport.SizeFlagsVertical = SizeFlags.ExpandFill;
        WorkspaceMedia = StudioWorkbenchUi.Column(workspaceMediaRoot, "MediaResult");
        WorkspaceMedia.SizeFlagsVertical = SizeFlags.ExpandFill;

        workspaceRigTimeline = StudioWorkbenchUi.Column(center, "RigTimeline");
        var timePanel = StudioWorkbenchUi.Panel(workspaceRigTimeline, "RigTimelineFrame", IAPunkTile.Clash, 12);
        timePanel.SizeFlagsVertical = SizeFlags.Fill;
        var timeBody = StudioWorkbenchUi.Column(timePanel);
        var scrub = StudioWorkbenchUi.Row(timeBody);
        StudioWorkbenchUi.Heading(scrub, "RIG · KEYFRAMES", 18);
        play = WorkButton(scrub, "▶", Play, "PlayRig", "Reproduzir / pausar poses interpoladas.");
        WorkButton(scrub, "■", Stop, "StopRig", "Voltar ao início sem alterar as chaves.");
        timeLabel = StudioWorkbenchUi.Text(scrub, "0 / 1000 ms");
        timeLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        seek = new RigScrubber { Name = "RigTimelineSeek", MinValue = 0, MaxValue = 1000, Step = 1,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 36), Scrollable = false };
        timeBody.AddChild(seek);
        seek.ValueChanged += value => { if (!refreshing) { playing = false; Scrub((int)value); } };
        WorkspaceSequenceTimeline = StudioWorkbenchUi.Column(center, "SequenceTimeline");
        WorkspaceSequenceTimeline.Hide();

        workspaceProperties = StudioWorkbenchUi.Panel(workspaceRightSplit, "WorkbenchProperties", IAPunkTile.Tool);
        workspaceProperties.SizeFlagsHorizontal = SizeFlags.Fill;
        workspaceProperties.CustomMinimumSize = new Vector2(324, 0);
        var inspector = StudioWorkbenchUi.Column(workspaceProperties);
        inspector.SizeFlagsVertical = SizeFlags.ExpandFill;
        var inspectorTitle = StudioWorkbenchUi.Row(inspector);
        StudioWorkbenchUi.Banner(inspectorTitle, "PROPRIEDADES", 20).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var mode = workspaceObjectPicker = new MenuButton { Name = "WorkbenchObject", Text = "Rig ▾", CustomMinimumSize = new Vector2(96,36) };
        inspectorTitle.AddChild(mode);
        mode.GetPopup().AddItem("Rig / pose / timeline", 0);
        mode.GetPopup().AddItem("Sequência de sprites", 1);
        mode.GetPopup().IdPressed += id => SetWorkspaceSequence(id == 1);
        var scroll = StudioWorkbenchUi.Scroll(inspector, "WorkbenchInspectorScroll");
        for (int i = 0; i < 6; i++)
        {
            WorkspaceInspectors[i] = StudioWorkbenchUi.Column(scroll, "InspectorStage" + i);
            WorkspaceInspectors[i].Hide();
        }
        StudioWorkbenchUi.Heading(WorkspaceInspectors[0], "ADICIONAR ORIGEM", 20);
        WorkButton(WorkspaceInspectors[0], "Usar frame selecionado no rig", () => { LoadSelected(); SetWorkspaceStage(3); }, "LoadSelectedRig");
        WorkButton(WorkspaceInspectors[0], "Abrir rig…", () => Choose(["*.json ; Rig"], file => Switch(() => { OpenRig(file); SetWorkspaceStage(3); })), "OpenRig");
        var doc = StudioWorkbenchUi.Fold(WorkspaceInspectors[0], "Camadas e última cópia");
        reopen = WorkButton(doc, "Última cópia do rig", ReopenLast, "ReopenRig");
        WorkButton(doc, "Importar camadas PNG alinhadas", () => ChooseMany(ImportAligned));
        WorkButton(doc, "Importar parts.json do SpriteKiln", () => Choose(["*.json ; SpriteKiln"], ImportParts));
        workspaceSeparation = WorkspaceInspectors[1];
        var separationMode = StudioWorkbenchUi.Row(workspaceSeparation);
        separatePartsButton = WorkButton(separationMode, "Partes", () => SetWorkspaceParts(true), "SeparateParts");
        separateBackgroundButton = WorkButton(separationMode, "Fundo", () => SetWorkspaceParts(false), "SeparateBackground");
        workspacePartSettings = StudioWorkbenchUi.Column(workspaceSeparation, "PartSeparationSettings");
        BuildWorkspaceProviders(workspacePartSettings);
        StudioWorkbenchUi.Heading(WorkspaceInspectors[2], "COMPLETAR ARTICULAÇÕES", 20);
        Note(WorkspaceInspectors[2], "Complete os pixels ocultos antes de mover as partes. Revise e aprove uma parte por vez.");
        completeJoints = WorkButton(WorkspaceInspectors[2], "Analisar e completar partes · IA", OpenJoints, "CompleteJoints");
        IAPunkWorkshopTheme.Emphasize(completeJoints, IAPunkTile.Player);
        Note(WorkspaceInspectors[2], "SAM separa partes; FLUX completa a região oculta. Os pixels visíveis, os pivôs e o alinhamento são preservados.");
        WorkspaceReviewInspector = StudioWorkbenchUi.Column(scroll, "JointReviewInspector");
        WorkspaceReviewInspector.Hide();
        BuildWorkspaceFields(WorkspaceInspectors[3]);
        workspaceRigAnimation = StudioWorkbenchUi.Column(WorkspaceInspectors[4], "RigAnimationProperties");
        BuildWorkspacePoses(workspaceRigAnimation);
        WorkspaceSequenceInspector = StudioWorkbenchUi.Column(WorkspaceInspectors[4], "SequenceAnimationProperties");
        workspaceRigExport = StudioWorkbenchUi.Column(WorkspaceInspectors[5], "RigExportProperties");
        BuildWorkspaceExport(workspaceRigExport);
        WorkspaceSequenceExport = StudioWorkbenchUi.Column(WorkspaceInspectors[5], "SequenceExportProperties");

        workspaceBottom = StudioWorkbenchUi.Column(main, "WorkbenchProgress");
        BuildSamProgress(workspaceBottom);
        var foot = StudioWorkbenchUi.Row(workspaceBottom);
        status = StudioWorkbenchUi.Text(foot, "Escolha um frame da sequência ou abra um rig.", 14);
        status.Name = "RigStatus"; status.ClipText = true; status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cancelJob = WorkButton(foot, "Cancelar tarefa", () => job?.Cancel(), "CancelRigJob");
        cancelJob.Hide();
        WorkspaceSourceActions = StudioWorkbenchUi.Flow(main);
        WorkspaceSourceActions.Name = "WorkspaceSessionStatus";

        // Kept as a view adapter for existing tutorial/audit/provider navigation. No second UI is displayed.
        controlPages = new TabContainer { Name = "PoseRigControls", Visible = false };
        AddChild(controlPages);
        foreach (string label in new[] { "Camadas", "Transformar", "Poses e exportar", "IA e camadas" })
            controlPages.AddChild(new Control { Name = label });
        controlPages.TabChanged += index =>
        {
            if (workspaceSyncing) return;
            if (index == 3 || index == 0) { WorkspaceParts = true; SetWorkspaceStage(1); }
            else SetWorkspaceStage(index == 1 ? 3 : 4);
        };
        SetWorkspaceStage(0);
        Refresh(true);
        InitializeWorkbenchSizing();
    }

    private Button WorkButton(Node host, string text, Action action, string name = "", string hint = "")
    {
        var b = StudioWorkbenchUi.Action(host, text, () => Guard(action), name, hint);
        b.SizeFlagsHorizontal = host is HBoxContainer or HFlowContainer ? SizeFlags.Fill : SizeFlags.ExpandFill;
        if (host is HBoxContainer or HFlowContainer)
        {
            float measured=b.GetThemeFont("font").GetStringSize(text,HorizontalAlignment.Left,-1,15).X;
            b.CustomMinimumSize = new Vector2(Math.Min(240,Math.Max(36,measured+32)),36);
            b.SizeFlagsVertical=SizeFlags.ShrinkCenter;
        }
        b.ClipText = true;
        if (hint.Length == 0) b.TooltipText = text;
        return b;
    }

    private SpinBox WorkNumber(Node host, string label, string name, double minimum, double maximum, double step, double value, Action<double> action)
    {
        var col = StudioWorkbenchUi.Column(host);
        StudioWorkbenchUi.Text(col, label, 14);
        var input = new SpinBox { Name = name, MinValue = minimum, MaxValue = maximum, Step = step, Value = value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 36) };
        col.AddChild(input);
        input.ValueChanged += next => { if (!refreshing) Guard(() => action(next)); };
        return input;
    }

    private Control BuildWorkspaceLayerMenu(Node host)
    {
        var sc = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(0, 160) };
        host.AddChild(sc);
        var page = StudioWorkbenchUi.Column(sc);
        var row = StudioWorkbenchUi.Flow(page);
        WorkButton(row, "▲ Frente", () => Order(1));
        WorkButton(row, "▼ Fundo", () => Order(-1));
        var edit = StudioWorkbenchUi.Flow(page);
        WorkButton(edit, "Duplicar", Duplicate); WorkButton(edit, "Excluir", Delete);
        WorkButton(page,"Travar / destravar",()=>{if(Selected is{} selected)ChangePart(selected with {Locked=!selected.Locked});});
        partName = Line(page, "Nome da camada"); groupName = Line(page, "Grupo opcional");
        WorkButton(page, "Aplicar nomes", Rename);
        WorkButton(page, "Visibilidade do grupo", GroupVisibility);
        WorkButton(page, "Combinar com camada de baixo", Merge);
        removeCompletion = WorkButton(page, "Remover complemento IA", RemoveJointCompletion);
        return sc;
    }

    private void BuildWorkspaceFields(Node host)
    {
        workspaceSelection = StudioWorkbenchUi.Heading(host, "PARTE SELECIONADA", 20);
        workspaceEmpty = StudioWorkbenchUi.Text(host, "Selecione uma camada à esquerda ou no personagem.", 15, true);
        fields = StudioWorkbenchUi.Column(host);
        StudioWorkbenchUi.Text(fields,"Mova ou gire a parte no canvas, ou ajuste os valores abaixo.",16,true);
        fields.AddChild(new HSeparator());
        StudioWorkbenchUi.Heading(fields,"TRANSFORMAÇÃO",20);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        fields.AddChild(grid);
        x = WorkNumber(grid, "Posição X · px", "RigOffsetX", -32768, 32768, .1, 0, v => Change(t => t with { Offset = t.Offset with { X = (float)v } }));
        y = WorkNumber(grid, "Posição Y · px", "RigOffsetY", -32768, 32768, .1, 0, v => Change(t => t with { Offset = t.Offset with { Y = (float)v } }));
        rotation = WorkNumber(grid, "Rotação · °", "RigRotation", -36000, 36000, .1, 0, v => Change(t => t with { Rotation = (float)v }));
        sx = WorkNumber(grid, "Escala X · ×", "RigScaleX", .01, 64, .01, 1, v => SetPartScale(true, (float)v));
        proportional = Check(fields, "Travar proporção", _ => { }); proportional.ButtonPressed = true;
        fields.AddChild(new HSeparator());
        StudioWorkbenchUi.Heading(fields,"ARTICULAÇÃO",20);
        StudioWorkbenchUi.Text(fields, "Ligada a", 14);
        parent = new OptionButton { Name = "RigBoneParent", ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        fields.AddChild(parent);
        parent.ItemSelected += i =>
        {
            if (refreshing || !Editable(out var p)) return;
            var value = parent.GetItemMetadata((int)i).AsString();
            Guard(() => ChangePart(p with { ParentId = value.Length == 0 ? null : value }));
        };
        var precise = StudioWorkbenchUi.Fold(fields, "Ajustes precisos e espelhamento");
        sy = WorkNumber(precise, "Escala Y · ×", "RigScaleY", .01, 64, .01, 1, v => SetPartScale(false, (float)v));
        width = WorkNumber(precise, "Largura · px", "RigWidth", .01, 262144, .1, 1, v => SetPartScale(true, (float)v / PartSize.X));
        height = WorkNumber(precise, "Altura · px", "RigHeight", .01, 262144, .1, 1, v => SetPartScale(false, (float)v / PartSize.Y));
        opacity = WorkNumber(precise, "Opacidade · %", "RigOpacity", 0, 100, 1, 100, v => Change(t => t with { Opacity = (float)v / 100 }));
        px = WorkNumber(precise, "Pivô X · px da origem", "RigPivotX", -32768, 32768, .1, 0, v => Change(t => Repivot(t, t.Pivot.Vector with { X = (float)v })));
        py = WorkNumber(precise, "Pivô Y · px da origem", "RigPivotY", -32768, 32768, .1, 0, v => Change(t => Repivot(t, t.Pivot.Vector with { Y = (float)v })));
        flipX = Check(precise, "Espelho X", v => Change(t => t with { FlipX = v }));
        flipY = Check(precise, "Espelho Y", v => Change(t => t with { FlipY = v }));
        WorkButton(precise, "Restaurar transformação da camada", () => { if (Editable(out var p)) ChangePart(p with { Transform = p.Rest }); });
        var repair = StudioWorkbenchUi.Fold(host, "Reparar somente esta pose");
        Note(repair, "Reconstruir área oculta cria uma camada Reparo IA. O complemento reutilizável de partes fica em Completar.");
        inpaint = WorkButton(repair, "Reconstruir área oculta", OpenInpaint, "RepairCurrentPose");
        backgroundCut = WorkButton(repair, "Recortar fundo · IA", () => OpenBackgroundCut?.Invoke());
        BuildWorkspaceSpriteSize(host);
        BuildWorkspaceMannequin(host);
    }

    private void BuildWorkspaceSpriteSize(Node host)
    {
        var box = StudioWorkbenchUi.Fold(host, "Tamanho do sprite", true);
        workspaceSpriteSizeSection = (Control)box.GetParent();
        Note(box, "Ajuste largura e altura do sprite atual em relação ao manequim e copie para os demais.");
        spriteLockAspect = Check(box, "Manter proporção", _ => { });
        spriteLockAspect.Name = "RigSpriteLockAspect";
        spriteLockAspect.SetPressedNoSignal(true);

        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddChild(grid);
        spriteScaleXBox = WorkNumber(grid, "Largura · %", "RigSpriteScaleX", 10, 400, 5, 100, v => OnSpriteSizeFieldChanged(true, v));
        spriteScaleYBox = WorkNumber(grid, "Altura · %", "RigSpriteScaleY", 10, 400, 5, 100, v => OnSpriteSizeFieldChanged(false, v));

        var applyAll = WorkButton(box, "Aplicar tamanho aos outros sprites", () =>
        {
            double sxPct = spriteScaleXBox?.Value ?? 100;
            double syPct = spriteScaleYBox?.Value ?? 100;
            WriteSpriteSize?.Invoke(sxPct, syPct, true);
        }, "RigSpriteApplyAll", "Copia a largura e altura do sprite atual para todos os outros frames da sequência.");
        IAPunkWorkshopTheme.Emphasize(applyAll, IAPunkTile.Player);

        WorkButton(box, "Restaurar tamanho (100%)", () =>
        {
            syncingSpriteSize = true;
            if (spriteScaleXBox is not null) spriteScaleXBox.Value = 100;
            if (spriteScaleYBox is not null) spriteScaleYBox.Value = 100;
            syncingSpriteSize = false;
            canvas.SpriteScale = Vector2.One;
            canvas.QueueRedraw();
            WriteSpriteSize?.Invoke(100, 100, false);
        }, "RigSpriteResetSize");
    }

    private void OnSpriteSizeFieldChanged(bool widthChanged, double value)
    {
        if (syncingSpriteSize || spriteScaleXBox is null || spriteScaleYBox is null) return;
        syncingSpriteSize = true;
        try
        {
            if (spriteLockAspect?.ButtonPressed == true)
            {
                if (widthChanged) spriteScaleYBox.Value = value;
                else spriteScaleXBox.Value = value;
            }
            double sxPct = spriteScaleXBox.Value;
            double syPct = spriteScaleYBox.Value;
            canvas.SpriteScale = new Vector2((float)(sxPct / 100.0), (float)(syPct / 100.0));
            canvas.QueueRedraw();
            WriteSpriteSize?.Invoke(sxPct, syPct, false);
        }
        finally { syncingSpriteSize = false; }
    }

    internal void SyncSpriteSizeFromStudio()
    {
        if (syncingSpriteSize || ReadSpriteSize is null) return;
        var (sxPct, syPct) = ReadSpriteSize.Invoke();
        syncingSpriteSize = true;
        try
        {
            if (spriteScaleXBox is not null) spriteScaleXBox.Value = Math.Clamp(Math.Round(sxPct), 10, 400);
            if (spriteScaleYBox is not null) spriteScaleYBox.Value = Math.Clamp(Math.Round(syPct), 10, 400);
            canvas.SpriteScale = new Vector2((float)(sxPct / 100.0), (float)(syPct / 100.0));
            canvas.QueueRedraw();
        }
        finally { syncingSpriteSize = false; }
    }

    private Action? syncMannequinUi;

    internal void LoadComparisonImage(string file)
    {
        if (canvas is null) return;
        canvas.SetCustomMannequinFile(file);
        syncMannequinUi?.Invoke();
        Say($"Comparando proporção com {Path.GetFileName(file)} · arraste no canvas para alinhar.");
    }

    internal void ClearComparisonImage()
    {
        if (canvas is null) return;
        canvas.ClearCustomMannequin();
        canvas.MannequinOpacity = 0.35f;
        canvas.MannequinLocked = true;
        syncMannequinUi?.Invoke();
        Say("Imagem de comparação removida.");
    }

    private void PickSessionComparisonFrame(Button anchor)
    {
        var items = ReadComparisonFrames?.Invoke() ?? [];
        if (items.Length == 0)
            throw new InvalidOperationException("Adicione outra imagem à sessão em Importar ou Fundo (ou use Sobrepor PNG…).");
        if (items.Length == 1)
        {
            LoadComparisonImage(items[0].File);
            return;
        }
        var menu = new PopupMenu();
        AddChild(menu);
        for (int i = 0; i < items.Length; i++) menu.AddItem(items[i].Label, i);
        menu.IdPressed += id =>
        {
            menu.QueueFree();
            int index = (int)id;
            if (index >= 0 && index < items.Length) Guard(() => LoadComparisonImage(items[index].File));
        };
        menu.PopupHide += menu.QueueFree;
        var rect = anchor.GetGlobalRect();
        menu.Popup(new Rect2I((int)rect.Position.X, (int)rect.End.Y, Math.Max(220, (int)rect.Size.X), 1));
    }

    private void BuildWorkspaceMannequin(Node host)
    {
        var mannequin = StudioWorkbenchUi.Fold(host, "Comparar / Manequim", true);
        workspaceMannequinSection = (Control)mannequin.GetParent();
        Note(mannequin, "Sobreponha outro PNG ou frame da sessão para comparar proporções (não entra na exportação).");
        var comparisonStatus = StudioWorkbenchUi.Text(mannequin, "Sem imagem de comparação · usando molde padrão.", 13, true);
        comparisonStatus.Name = "RigComparisonStatus";

        var compareRow = StudioWorkbenchUi.Flow(mannequin);
        WorkButton(compareRow, "Sobrepor PNG…", () => Choose(["*.png,*.jpg,*.jpeg,*.webp,*.bmp ; Imagens (PNG, JPG, WEBP, BMP)"], LoadComparisonImage), "LoadComparisonImage");
        Button compareFrameBtn = null!;
        compareFrameBtn = WorkButton(compareRow, "Outro frame", () => PickSessionComparisonFrame(compareFrameBtn), "CompareSessionFrame");
        WorkButton(compareRow, "Limpar", ClearComparisonImage, "ClearComparisonImage");

        var showMannequin = Check(mannequin, "Mostrar referência", v => { canvas.MannequinVisible = v; canvas.QueueRedraw(); });
        showMannequin.Name = "RigMannequinVisible";
        showMannequin.SetPressedNoSignal(canvas.MannequinVisible);

        var onTopCheck = Check(mannequin, "Sobrepor por cima", v => { canvas.MannequinOnTop = v; canvas.QueueRedraw(); });
        onTopCheck.Name = "RigMannequinOnTop";
        onTopCheck.SetPressedNoSignal(canvas.MannequinOnTop);

        var realScaleCheck = Check(mannequin, "Escala real (1:1 px)", v => { canvas.MannequinRealScale = v; canvas.QueueRedraw(); });
        realScaleCheck.Name = "RigMannequinRealScale";
        realScaleCheck.SetPressedNoSignal(canvas.MannequinRealScale);

        StudioWorkbenchUi.Text(mannequin, "Modelo de referência", 14);
        var posePicker = new OptionButton { Name = "RigMannequinPose", ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        posePicker.AddItem("IDLE · descanso");
        posePicker.AddItem("DASH · aproximação");
        posePicker.AddItem("Imagem comparada");
        posePicker.Select((int)canvas.MannequinPose);
        mannequin.AddChild(posePicker);
        posePicker.ItemSelected += i =>
        {
            if (i == 2 && string.IsNullOrEmpty(canvas.CustomMannequinFile))
            {
                posePicker.Select((int)canvas.MannequinPose);
                Guard(() => Choose(["*.png,*.jpg,*.jpeg,*.webp,*.bmp ; Imagens (PNG, JPG, WEBP, BMP)"], LoadComparisonImage));
                return;
            }
            canvas.MannequinPose = i == 2 ? ReferenceMannequinPose.Custom : i == 1 ? ReferenceMannequinPose.Dash : ReferenceMannequinPose.Idle;
            syncMannequinUi?.Invoke();
            canvas.QueueRedraw();
        };

        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mannequin.AddChild(grid);
        SpinBox opSpin = null!, sxSpin = null!, sySpin = null!;
        opSpin = WorkNumber(grid, "Opacidade · %", "RigMannequinOpacity", 0, 100, 5, Math.Round(canvas.MannequinOpacity * 100), v =>
        {
            canvas.MannequinOpacity = (float)(v / 100.0);
            canvas.QueueRedraw();
        });
        sxSpin = WorkNumber(grid, "Largura · %", "RigMannequinScaleX", 10, 400, 5, Math.Round(canvas.MannequinScaleX * 100), v =>
        {
            canvas.MannequinScaleX = (float)(v / 100.0);
            canvas.QueueRedraw();
        });
        sySpin = WorkNumber(grid, "Altura · %", "RigMannequinScaleY", 10, 400, 5, Math.Round(canvas.MannequinScaleY * 100), v =>
        {
            canvas.MannequinScaleY = (float)(v / 100.0);
            canvas.QueueRedraw();
        });
        WorkButton(grid, "100% × 100%", () =>
        {
            canvas.MannequinScaleX = 1.0f;
            canvas.MannequinScaleY = 1.0f;
            sxSpin.SetValueNoSignal(100);
            sySpin.SetValueNoSignal(100);
            canvas.QueueRedraw();
        }, "RigMannequinResetScale");

        var flipMannequin = Check(mannequin, "Espelhar horizontalmente", v => { canvas.MannequinFlipX = v; canvas.QueueRedraw(); });
        flipMannequin.Name = "RigMannequinFlip";
        flipMannequin.SetPressedNoSignal(canvas.MannequinFlipX);

        bool syncingMannequin = false;
        SpinBox manX = null!, manY = null!;
        var lockPos = Check(mannequin, "Bloquear posição", v =>
        {
            canvas.MannequinLocked = v;
            if (manX is not null) manX.Editable = !v;
            if (manY is not null) manY.Editable = !v;
            canvas.QueueRedraw();
        });
        lockPos.Name = "RigMannequinLocked";
        lockPos.SetPressedNoSignal(canvas.MannequinLocked);

        var offsetGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mannequin.AddChild(offsetGrid);
        manX = WorkNumber(offsetGrid, "Posição X · px", "RigMannequinOffsetX", -4096, 4096, 1, canvas.MannequinOffset.X, v =>
        {
            if (syncingMannequin) return;
            canvas.MannequinOffset = canvas.MannequinOffset with { X = (float)v };
            canvas.QueueRedraw();
        });
        manY = WorkNumber(offsetGrid, "Posição Y · px", "RigMannequinOffsetY", -4096, 4096, 1, canvas.MannequinOffset.Y, v =>
        {
            if (syncingMannequin) return;
            canvas.MannequinOffset = canvas.MannequinOffset with { Y = (float)v };
            canvas.QueueRedraw();
        });
        manX.Editable = !canvas.MannequinLocked;
        manY.Editable = !canvas.MannequinLocked;

        canvas.MannequinMoved += () =>
        {
            syncingMannequin = true;
            manX.SetValueNoSignal(canvas.MannequinOffset.X);
            manY.SetValueNoSignal(canvas.MannequinOffset.Y);
            syncingMannequin = false;
        };

        WorkButton(mannequin, "Alinhar pés (centralizar)", () =>
        {
            canvas.MannequinOffset = Vector2.Zero;
            syncingMannequin = true;
            manX.SetValueNoSignal(0);
            manY.SetValueNoSignal(0);
            syncingMannequin = false;
            canvas.QueueRedraw();
        }, "RigMannequinCenter");

        syncMannequinUi = () =>
        {
            syncingMannequin = true;
            showMannequin.SetPressedNoSignal(canvas.MannequinVisible);
            onTopCheck.SetPressedNoSignal(canvas.MannequinOnTop);
            realScaleCheck.SetPressedNoSignal(canvas.MannequinRealScale);
            posePicker.Select((int)canvas.MannequinPose);
            opSpin.SetValueNoSignal(Math.Round(canvas.MannequinOpacity * 100));
            sxSpin.SetValueNoSignal(Math.Round(canvas.MannequinScaleX * 100));
            sySpin.SetValueNoSignal(Math.Round(canvas.MannequinScaleY * 100));
            flipMannequin.SetPressedNoSignal(canvas.MannequinFlipX);
            lockPos.SetPressedNoSignal(canvas.MannequinLocked);
            manX.Editable = !canvas.MannequinLocked;
            manY.Editable = !canvas.MannequinLocked;
            manX.SetValueNoSignal(canvas.MannequinOffset.X);
            manY.SetValueNoSignal(canvas.MannequinOffset.Y);
            bool hasCustom = canvas.CustomMannequinFile is not null;
            onTopCheck.Visible = realScaleCheck.Visible = canvas.MannequinPose == ReferenceMannequinPose.Custom;
            comparisonStatus.Text = hasCustom
                ? $"Comparando: {canvas.CustomMannequinLabel}"
                : "Sem imagem de comparação · usando molde padrão.";
            syncingMannequin = false;
        };
        syncMannequinUi();
    }

    private void BuildWorkspaceProviders(Node host)
    {
        StudioWorkbenchUi.Heading(host, "IDENTIFICAR PARTE", 20);
        provider = new OptionButton { Name = "PoseSegmentationProvider", ClipText = true, FitToLongestItem = false };
        provider.AddItem("SAM 3.1 · Multiplex"); provider.AddItem("SAM 3 · Image"); host.AddChild(provider);
        prompt = Line(host, "Parte, ex. left hand ou sword");
        var marks = StudioWorkbenchUi.Flow(host);
        WorkButton(marks, "+ Ponto", () => ChooseTool(RigTool.Positive)); WorkButton(marks, "− Ponto", () => ChooseTool(RigTool.Negative));
        WorkButton(marks, "Caixa", () => ChooseTool(RigTool.SamBox)); WorkButton(marks, "Limpar", ClearPrompts);
        var identify = WorkButton(host, "Identificar parte", () => RunSam(false)); IAPunkWorkshopTheme.Emphasize(identify);
        WorkButton(host, "Identificar seis partes principais", () => RunSam(false, true));
        var masks = StudioWorkbenchUi.Fold(host, "Máscara manual e refinamento");
        tools = new OptionButton { Name = "RigTools", ClipText = true, FitToLongestItem = false };
        masks.AddChild(tools); foreach (string n in ToolNames) tools.AddItem(n);
        tools.ItemSelected += i => SetTool((RigTool)i);
        WorkNumber(masks, "Raio · px da origem", "RigBrushRadius", 1, 300, 1, 20, v => { canvas.BrushRadius = (float)v; canvas.QueueRedraw(); });
        WorkButton(masks, "Expandir 1 px", () => Edge(true)); WorkButton(masks, "Contrair 1 px", () => Edge(false));
        WorkButton(masks, "Remover ilhas ≤ 8 px", CleanDust);
        WorkButton(masks, "Editar pixels sem camada", () => { Select(null); ChooseTool(RigTool.Erase); });
        var batch = StudioWorkbenchUi.Fold(host, "Lote, guias e importação");
        samMarked = Check(batch, "Processar frames marcados (✓)", _ => { });
        WorkButton(batch, "Usar máscara atual como guia", SeedMask);
        WorkButton(batch, "Retirar guia", () => { seedMask = null; Say("Guia removido."); });
        WorkButton(batch, "Máscara PNG (alpha)", () => ImportMask(false));
        WorkButton(batch, "Máscara PNG (branco)", () => ImportMask(true));
        WorkButton(batch, "Importar camadas PNG alinhadas", () => ChooseMany(ImportAligned));
        WorkButton(batch, "Importar parts.json do SpriteKiln", () => Choose(["*.json ; SpriteKiln"], ImportParts));
        var engine = StudioWorkbenchUi.Fold(host, "Motor e instruções");
        WorkButton(engine, "Verificar motor local", () => RunSam(true));
        Note(engine, "O texto em inglês e as marcações identificam a parte. Lotes usam texto e preservam um rig por frame. Não existe progresso numérico inventado.");
    }

    private void BuildWorkspacePoses(Node host)
    {
        StudioWorkbenchUi.Heading(host, "POSES E CHAVES", 20);
        poses = new OptionButton { Name = "RigPoses", ClipText = true, FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill }; host.AddChild(poses);
        WorkButton(host, "Aplicar pose", ApplyPose);
        var timing = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill }; host.AddChild(timing);
        duration = WorkNumber(timing, "Duração · ms", "RigDuration", 100, 30000, 1, 1000,
            v => Edit(d => d with { DurationMs = Math.Max((int)v, d.Keys.LastOrDefault()?.Milliseconds ?? 0) }));
        fps = WorkNumber(timing, "FPS do rig", "RigFps", 1, 60, 1, 12, v => Edit(d => d with { Fps = (int)v }));
        loop = Check(host, "Loop", v => Edit(d => d with { Loop = v }));
        var key = WorkButton(host, "Gravar no cursor", CaptureKey, "CaptureRigKey"); IAPunkWorkshopTheme.Emphasize(key, IAPunkTile.Player);
        keys = new OptionButton { Name = "RigKeyframes", ClipText = true, FitToLongestItem = false }; host.AddChild(keys);
        keys.ItemSelected += i => { if (!refreshing) Scrub(keys.GetItemId((int)i)); };
        var manage = StudioWorkbenchUi.Fold(host, "Gerenciar poses e chaves");
        poseName = Line(manage, "Nome da pose");
        WorkButton(manage, "Nova pose", CreatePose); WorkButton(manage, "Atualizar pose", UpdatePose);
        WorkButton(manage, "Renomear pose", RenamePose); WorkButton(manage, "Duplicar pose", DuplicatePose);
        WorkButton(manage, "Excluir pose", DeletePose); WorkButton(manage, "Restaurar original", Restore);
        WorkButton(manage, "Mover chave para o cursor", MoveKey); WorkButton(manage, "Excluir chave", DeleteKey);
        WorkButton(manage, "Importar pose JSON", ImportPose); WorkButton(manage, "Exportar pose JSON", ExportPose);
    }

    private void BuildWorkspaceExport(Node host)
    {
        StudioWorkbenchUi.Banner(host, "ORIGEM DA SAÍDA: RIG", 19);
        Note(host, "Publica a pose visível ou a timeline do rig. Salvar sessão não substitui Salvar rig.");
        WorkButton(host, "Salvar imagem PNG como…", SavePosePngAs, "SaveRigPngAs");
        WorkButton(host, "Exportar pose PNG", () => QueueExport("pose"), "ExportRigPng");
        WorkButton(host, "Exportar animação · PNG / sheet / GIF / APNG", () => QueueExport("pack"), "ExportRigAnimation");
        IAPunkWorkshopTheme.Emphasize(WorkButton(host, "Salvar rig como animação pronta", () => QueueExport("ready"), "SaveRigReady"), IAPunkTile.Player);
        var sequence = StudioWorkbenchUi.Fold(host, "Enviar para a sequência");
        WorkButton(sequence, "Anexar pose", () => QueueExport("append"));
        WorkButton(sequence, "Substituir selecionado", Replace);
        WorkButton(sequence, "Anexar animação", () => QueueExport("append-animation"));
        Note(host, "PNG mantém alpha RGBA. GIF tem limites de transparência e resolução temporal. A fonte e as associações originais permanecem disponíveis.");
    }

    internal void SetWorkspaceStage(int stage)
    {
        if (!ContextualLayout) return;
        WorkspaceStage = Math.Clamp(stage, 0, 5);
        if (WorkspaceStage is >= 1 and <= 4) RefreshSourceIfBackgroundRemoved();
        ApplyWorkspaceContext();
    }

    internal void SetWorkspaceSequence(bool value)
    {
        WorkspaceSequence = value;
        ApplyWorkspaceContext();
    }

    internal void SetWorkspaceParts(bool value)
    {
        WorkspaceParts = value;
        WorkspaceStage = 1;
        if (value) RefreshSourceIfBackgroundRemoved();
        ApplyWorkspaceContext();
    }

    private void ApplyWorkspaceContext()
    {
        if (workspaceSteps.Length == 0) return;
        workspaceSyncing = true;
        try
        {
            for (int i = 0; i < 6; i++)
            {
                bool active = i == WorkspaceStage;
                var step = workspaceSteps[i];
                step.SetPressedNoSignal(active);
                IAPunkWorkshopTheme.StyleTab(step, active);
                foreach (string state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color", "font_disabled_color" })
                    step.AddThemeColorOverride(state, Colors.Transparent);
                RefreshScaledStyles(step);
                if (step.FindChild("StageIndex" + i, true, false) is Label idxLabel)
                {
                    idxLabel.AddThemeColorOverride("font_color", active ? IAPunkTheme.InkText : IAPunkTheme.Hazard);
                    idxLabel.AddThemeConstantOverride("outline_size", active ? 0 : 4);
                    idxLabel.AddThemeColorOverride("font_shadow_color", active ? Colors.Transparent : new Color(0, 0, 0, .48f));
                    idxLabel.AddThemeConstantOverride("shadow_offset_y", active ? 0 : 2);
                }
                if (step.FindChild("StageName" + i, true, false) is Label nameLabel)
                    nameLabel.AddThemeColorOverride("font_color", active ? IAPunkTheme.InkText : IAPunkTheme.Paper);
                if (step.FindChild("StageHint" + i, true, false) is Label hintLabel)
                    hintLabel.AddThemeColorOverride("font_color", active ? new Color("3D3830") : new Color("B6C0C8"));
                WorkspaceInspectors[i].Visible = active;
            }
            workspaceHeading.Text = new[] { "ORIGEM E SELEÇÃO", "SEPARAR · " + (WorkspaceParts ? "PARTES" : "FUNDO"),
                "COMPLETAR ARTICULAÇÕES", "BANCADA DE ARTICULAÇÃO", "PRÉVIA DA ANIMAÇÃO", "CONFERIR EXPORTAÇÃO" }[WorkspaceStage];
            WorkspaceRigCanvas.Visible = WorkspaceShowsRig;
            ((Control)workspaceMediaRoot.GetParent()).Visible=!WorkspaceShowsRig;
            if (WorkspaceStage is 1 or 2 or 3)
            {
                Node targetHost = WorkspaceStage == 1 ? workspacePartSettings : WorkspaceInspectors[WorkspaceStage];
                if (workspaceSpriteSizeSection is not null && workspaceSpriteSizeSection.GetParent() != targetHost)
                    workspaceSpriteSizeSection.Reparent(targetHost, false);
                if (workspaceMannequinSection is not null && workspaceMannequinSection.GetParent() != targetHost)
                    workspaceMannequinSection.Reparent(targetHost, false);
            }
            WorkspaceReviewCanvas.Visible=WorkspaceStage==2&&workspaceCompletionOpen;
            if(WorkspaceReviewCanvas.Visible)WorkspaceRigCanvas.Hide();
            WorkspaceReviewInspector.Visible=WorkspaceStage==2&&workspaceReviewOpen;
            if(WorkspaceReviewInspector.Visible)WorkspaceInspectors[2].Hide();
            workspaceMediaRoot.Visible = !WorkspaceShowsRig;
            WorkspaceImport.Visible = WorkspaceStage == 0;
            WorkspaceMedia.Visible = WorkspaceStage != 0;
            workspacePartSettings.Visible = WorkspaceParts;
            workspaceRigTimeline.Visible = WorkspaceStage == 4 && !WorkspaceSequence;
            WorkspaceSequenceTimeline.Visible = WorkspaceStage is 0 or 4 && (WorkspaceStage == 0 || WorkspaceSequence);
            workspaceRigAnimation.Visible = !WorkspaceSequence;
            WorkspaceSequenceInspector.Visible = WorkspaceSequence;
            workspaceRigExport.Visible = !WorkspaceSequence;
            WorkspaceSequenceExport.Visible = WorkspaceSequence;
            undo.Visible = redo.Visible = workspaceSave.Visible = WorkspaceShowsRig;
            WorkspaceMediaHistory.Visible = !WorkspaceShowsRig;
            if (separatePartsButton is not null)
            {
                IAPunkWorkshopTheme.StyleChoice(separatePartsButton, WorkspaceParts);
                RefreshScaledStyles(separatePartsButton);
            }
            if (separateBackgroundButton is not null)
            {
                IAPunkWorkshopTheme.StyleChoice(separateBackgroundButton, !WorkspaceParts);
                RefreshScaledStyles(separateBackgroundButton);
            }
            foreach (var (mode, button) in toolButtons)
                button.Visible = WorkspaceStage == 1 ? mode is RigTool.Select or RigTool.Rectangle or RigTool.Paint or RigTool.Erase
                    : WorkspaceStage is 3 or 4 && mode is RigTool.Select or RigTool.Move or RigTool.Rotate or RigTool.Resize or RigTool.Pivot;
            if (workspaceLastStage != WorkspaceStage)
            {
                workspaceLastStage = WorkspaceStage;
                if (GetViewport().GuiGetFocusOwner() is Control focused && !focused.IsVisibleInTree()) workspaceSteps[WorkspaceStage].GrabFocus();
            }
            RefreshWorkspaceState();
            status.Visible=WorkspaceShowsRig||job is not null;
        }
        finally { workspaceSyncing = false; }
        WorkspaceContextChanged?.Invoke();
    }

    internal void ToggleWorkspacePanel(bool left)
    {
        var panel = left ? workspaceLayers : workspaceProperties;
        panel.Visible = !panel.Visible;
        if (!panel.Visible && panel.IsAncestorOf(GetViewport().GuiGetFocusOwner())) workspaceSteps[WorkspaceStage].GrabFocus();
    }

    private void RefreshWorkspaceState()
    {
        if (!ContextualLayout || workspaceObject is null) return;
        workspaceObject.Text = Document is { } d
            ? $"{(sourceLink is { } sl ? $"ORIGEM #{sl.SourceIndex + 1} · " : "")}RIG · {d.Parts.Length} partes · {d.Width} × {d.Height} · {(ReferenceEquals(d, saved) ? "cópia salva" : "edição em memória")}"
            : "SEM RIG · importe uma origem ou abra um rig salvo";
        if(!WorkspaceShowsRig)workspaceObject.Text="SEQUÊNCIA DE SPRITES · sessão e animação pronta";
        workspaceObjectPicker.Text=WorkspaceShowsRig?"Rig ▾":"Sequência ▾";
        workspaceObjectPicker.Disabled=WorkspaceStage is not (4 or 5);
        workspaceSave.Disabled = Document is null || job is not null;
        workspaceSelection.Text = Selected?.Name.ToUpperInvariant() ?? "PARTE SELECIONADA";
        workspaceEmpty.Visible = Selected is null;
    }

    internal void StartInteractiveTutorial()
    {
        var overlay = GetNodeOrNull<RigTutorialOverlay>("RigTutorialOverlay");
        if (overlay is null)
        {
            overlay = new RigTutorialOverlay(
                name => FindControlByName(this, name),
                stage =>
                {
                    if (workspaceLayers is not null) workspaceLayers.Visible = true;
                    if (workspaceProperties is not null) workspaceProperties.Visible = true;
                    SetWorkspaceStage(stage);
                });
            AddChild(overlay);
        }
        overlay.Start();
    }

    private static Control? FindControlByName(Node root, string targetName)
    {
        if (root is Control c && string.Equals(c.Name, targetName, StringComparison.Ordinal))
            return c;
        foreach (Node child in root.GetChildren())
        {
            var found = FindControlByName(child, targetName);
            if (found is not null)
                return found;
        }
        return null;
    }
}
