using Godot;
using Threadbound.PoseRig;

/// <summary>Adopts existing Studio widgets into the approved workbench; callbacks and documents stay unchanged.</summary>
public partial class VideoSpriteStudioView
{
    private List<Button> workspaceLegacyButtons = [];
    private VBoxContainer workspaceBackgroundInspector = null!;
    private VBoxContainer workspaceSourceHistory = null!;
    private VBoxContainer workspaceChosenBody = null!;
    private HSplitContainer workspaceMediaPreviews = null!;
    private bool workspaceAdapting;
    private Control workspaceSequencePrecision = null!;
    private bool HasWorkbench => poseRig?.ContextualLayout == true;

    private void BuildContextualWorkbench()
    {
        if (poseRig is null) return;
        workspaceLegacyButtons = GetChildren().OfType<Button>().ToList();
        var oldRoots = GetChildren().OfType<Control>().Where(c => c != poseRig).ToArray();
        var rig = poseRig;
        if(rig.GetParent()!=this)rig.Reparent(this, false);
        rig.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        rig.WorkspaceCloseRequested += CloseWorkbench;
        rig.WorkspaceContextChanged += SyncContextualWorkbench;
        rig.WorkspaceOpenImageRequested += ChooseImage;
        foreach (Control c in oldRoots) c.Hide();
        IAPunkWorkshopTheme.Backdrop(this);
        MoveChild(GetChild(GetChildCount()-1),0);

        // The original and result canvases are the same instances, with their region/mask/drag callbacks intact.
        var mediaParent = rig.WorkspaceImport.GetParent();
        workspaceMediaPreviews = new HSplitContainer { Name = "MediaPreviews", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        mediaParent.AddChild(workspaceMediaPreviews);
        rig.WorkspaceImport.Reparent(workspaceMediaPreviews, false);
        rig.WorkspaceMedia.Reparent(workspaceMediaPreviews, false);
        StudioWorkbenchUi.Heading(rig.WorkspaceImport, "ORIGINAL · VÍDEO / ORIGEM", 18);
        StudioWorkbenchUi.Adopt(source, rig.WorkspaceImport, 130);
        source.SizeFlagsVertical = SizeFlags.ExpandFill;
        StudioWorkbenchUi.Adopt(resultTitle, rig.WorkspaceMedia);
        resultTitle.RemoveThemeStyleboxOverride("normal");
        resultTitle.RemoveThemeColorOverride("font_color");
        resultTitle.AddThemeFontSizeOverride("font_size", 18);
        StudioWorkbenchUi.Adopt(output, rig.WorkspaceMedia, 130);
        output.SizeFlagsVertical = SizeFlags.ExpandFill;

        // Import: source controls and source strip. The sequence strip is a separate, labelled lane.
        var sourceLane = StudioWorkbenchUi.Column(mediaParent, "OriginalSourceTimeline");
        StudioWorkbenchUi.Adopt(metadata, sourceLane);
        metadata.ClipText = true;
        StudioWorkbenchUi.Adopt(seek, sourceLane, 24);
        var transport = StudioWorkbenchUi.Flow(sourceLane);
        MoveLegacy("▶", transport, b => b.Position.X < 100);
        MoveLegacy("Ⅱ", transport, b => b.Position.X < 150);
        MoveLegacy("■", transport);
        MoveLegacy("◀ frame", transport); MoveLegacy("frame ▶", transport);
        StudioWorkbenchUi.Adopt(frameText, transport);
        MoveLegacy("← Página", transport); MoveLegacy("Página →", transport);
        StudioWorkbenchUi.Adopt((Control)sourceStrip.GetParent(), sourceLane, 105);
        sourceLane.Visible = rig.WorkspaceStage == 0;
        rig.WorkspaceContextChanged += () => sourceLane.Visible = rig.WorkspaceStage == 0;

        var import = rig.WorkspaceInspectors[0];
        MoveLegacy("Abrir imagem (PNG/JPG/WEBP)", import);
        MoveLegacy("+ Adicionar imagem à sessão", import);
        MoveLegacy("Importar vídeo/GIF", import);
        MoveLegacy("Sequência PNG", import);
        MoveLegacy("Abrir sessão", import);
        var range = StudioWorkbenchUi.Fold(import, "Selecionar trecho do vídeo", true);
        AdoptField(range, "Início · frame", rangeStart); AdoptField(range, "Fim · frame", rangeEnd);
        MoveLegacy("Adicionar trecho", range);
        MoveLegacy("+ Adicionar frame", range);
        var automatic = StudioWorkbenchUi.Fold(import, "Seleção automática");
        AdoptField(automatic, "Sprites desejados", want);
        foreach (string t in new[] { "Por movimento", "Por IA + movimento" }) MoveLegacyAny(t, automatic);

        // One public sequence lane, no second rig clock next to it.
        var lane = rig.WorkspaceSequenceTimeline;
        var lanePanel = StudioWorkbenchUi.Panel(lane, "SequenceLaneFrame", IAPunkTile.Clash, 12);
        lanePanel.SizeFlagsVertical = SizeFlags.Fill;
        workspaceChosenBody = StudioWorkbenchUi.Column(lanePanel);
        StudioWorkbenchUi.Heading(workspaceChosenBody, "SEQUÊNCIA DE SPRITES · ARRASTE OU REORDENE", 18);
        StudioWorkbenchUi.Adopt((Control)chosenStrip.GetParent(), workspaceChosenBody, 100);
        StudioWorkbenchUi.Adopt(chosenSeek, workspaceChosenBody, 24);
        var sequenceTransport = StudioWorkbenchUi.Flow(workspaceChosenBody);
        MoveLegacy("▶ Resultado", sequenceTransport);
        MoveLegacy("Ⅱ", sequenceTransport);
        MoveLegacy("Duplicar frame", sequenceTransport);
        MoveLegacy("← Ordem", sequenceTransport); MoveLegacy("Ordem →", sequenceTransport);
        MoveLegacy("Remover", sequenceTransport);

        var sequence = rig.WorkspaceSequenceInspector;
        StudioWorkbenchUi.Heading(sequence, "SEQUÊNCIA · FRAME ATUAL", 20);
        AdoptField(sequence, "Duração deste frame · ms", frameDuration);
        var allFps = StudioWorkbenchUi.Fold(sequence, "Aplicar FPS a toda a sequência");
        AdoptField(allFps, "FPS desejado", fps); MoveLegacy("Aplicar FPS", allFps);
        var frameActions = StudioWorkbenchUi.Fold(sequence, "Frame e marcador de impacto");
        MoveLegacy("Substituir pelo frame atual", frameActions);
        MoveLegacy("Marcar impacto", frameActions); MoveLegacy("Sem impacto", frameActions);
        var transforms = StudioWorkbenchUi.Fold(sequence, "Alinhamento e transformação");
        var transformPage = (Control)studioTabs.GetChild(0);
        var onionGroup = StudioWorkbenchUi.Fold(sequence, "Onion Skin");
        BuildWorkbenchTransforms(transformPage, transforms, onionGroup);
        var ghosts = StudioWorkbenchUi.Fold(sequence, "Afterimage / fantasmas");
        var ghostContent = StudioWorkbenchUi.Walk(studioTabs.GetChild(1)).OfType<Control>().First(c => c.GetChildren().Contains(ghostSource));
        ReflowExistingPage(ghostContent, ghosts);
        StudioWorkbenchUi.Adopt(onion, onionGroup, 34);
        var precision = StudioWorkbenchUi.Fold(sequence, "Canvas, origem e conversão pixel art");
        workspaceSequencePrecision = (Control)precision.GetParent();
        ReflowExistingPage((Control)studioTabs.GetChild(3), precision);
        var zoom = GetChildren().OfType<SpinBox>().FirstOrDefault(n => n.Position.Y == 841 && n.Position.X == 951);
        if (zoom is not null) AdoptField(onionGroup, "Zoom da prévia · ×", zoom);

        // Sprite Engine already uses responsive containers and keeps its independent model/commit queue.
        workspaceBackgroundInspector = StudioWorkbenchUi.Column(rig.WorkspaceInspectors[1], "BackgroundSeparationSettings");
        var exportCutoutSection = StudioWorkbenchUi.Column(workspaceBackgroundInspector, "ExportCutoutActions");
        StudioWorkbenchUi.Heading(exportCutoutSection, "SALVAR OU MANIPULAR RECORTE", 17);
        var saveCutoutPng = new Button { Name = "SaveCutoutPngAs", Text = "Salvar PNG sem fundo como…", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        saveCutoutPng.Pressed += () =>
        {
            try
            {
                if (session is null || Selected.Count == 0) throw new InvalidOperationException("Abra e processe uma imagem primeiro.");
                NativeFilePicker.Open(this, FileDialog.FileModeEnum.SaveFile, "Salvar imagem PNG sem fundo (RGBA)", ["*.png ; Imagem PNG (RGBA)"], async files =>
                {
                    string path = files[0];
                    string savePath = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? path : path + ".png";
                    try
                    {
                        if (session is null || Selected.Count == 0) throw new InvalidOperationException("Abra e processe uma imagem primeiro.");
                        if (inlineEngine is not null) await inlineEngine.FlushAsync();
                        EnsureSequenceInstances();
                        string? file = InstanceCutoutFile(slot, Selected[slot]!["source_index"]!.GetValue<int>());
                        if (string.IsNullOrEmpty(file) || !File.Exists(file))
                            throw new InvalidOperationException("Remova o fundo primeiro (clique em REMOVER FUNDO DA SEQUÊNCIA).");
                        using var image = Image.LoadFromFile(file) ?? throw new IOException("Falha ao carregar o PNG recortado.");
                        if (image.SavePng(savePath) != Error.Ok) throw new IOException("Falha ao salvar o PNG em " + savePath);
                        Say("PNG sem fundo salvo · " + savePath);
                    }
                    catch (Exception error) { Say(error.Message, true); }
                }, currentFile: "imagem-sem-fundo.png", size: new Vector2I(900, 590));
            }
            catch (Exception error) { Say(error.Message, true); }
        };
        exportCutoutSection.AddChild(saveCutoutPng);
        IAPunkWorkshopTheme.Emphasize(saveCutoutPng, IAPunkTile.Player);
        var saveAllCutoutsPng = new Button { Name = "SaveAllCutoutPngsToFolder", Text = "Salvar todos os PNGs sem fundo em pasta…", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        saveAllCutoutsPng.Pressed += () =>
        {
            try
            {
                if (session is null || Selected.Count == 0) throw new InvalidOperationException("Abra e processe uma imagem primeiro.");
                NativeFilePicker.Open(this, FileDialog.FileModeEnum.OpenDir, "Escolher pasta para salvar todos os PNGs sem fundo (RGBA)", [], async dirs =>
                {
                    if (dirs.Length == 0) return;
                    string folder = dirs[0];
                    try
                    {
                        if (session is null || Selected.Count == 0) throw new InvalidOperationException("Abra e processe uma imagem primeiro.");
                        if (inlineEngine is not null) await inlineEngine.FlushAsync();
                        EnsureSequenceInstances();
                        Directory.CreateDirectory(folder);
                        int saved = 0, skipped = 0;
                        for (int i = 0; i < Selected.Count; i++)
                        {
                            int sourceIndex = Selected[i]!["source_index"]!.GetValue<int>();
                            string? file = InstanceCutoutFile(i, sourceIndex);
                            if (string.IsNullOrEmpty(file))
                            {
                                skipped++;
                                continue;
                            }
                            string rawStem = Path.GetFileNameWithoutExtension(Frames[sourceIndex]!["file"]!.GetValue<string>());
                            string safeStem = string.Concat(rawStem.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
                            string fileName = string.IsNullOrEmpty(safeStem) ? $"sprite-{i + 1:D2}.png" : $"{i + 1:D2}-{safeStem}.png";
                            string savePath = Path.Combine(folder, fileName);
                            using var image = Image.LoadFromFile(file) ?? throw new IOException("Falha ao carregar o PNG recortado: " + file);
                            if (image.SavePng(savePath) != Error.Ok) throw new IOException("Falha ao salvar o PNG em " + savePath);
                            saved++;
                        }
                        if (saved == 0)
                            throw new InvalidOperationException("Remova o fundo primeiro (clique em REMOVER FUNDO DA SEQUÊNCIA).");
                        Say(skipped == 0 ? $"{saved} PNG(s) sem fundo salvos em · {folder}" : $"{saved}/{Selected.Count} PNG(s) sem fundo salvos em · {folder} ({skipped} sem recorte ignorado(s))");
                    }
                    catch (Exception error) { Say(error.Message, true); }
                }, scope: "export", size: new Vector2I(900, 590));
            }
            catch (Exception error) { Say(error.Message, true); }
        };
        exportCutoutSection.AddChild(saveAllCutoutsPng);
        IAPunkWorkshopTheme.Emphasize(saveAllCutoutsPng, IAPunkTile.Player);
        var loadCutoutRig = new Button { Name = "LoadCutoutIntoRig", Text = "Usar recorte no Rig (SAM / Partes)", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        loadCutoutRig.Pressed += async () =>
        {
            try
            {
                if (session is null || Selected.Count == 0 || poseRig is null) throw new InvalidOperationException("Abra e processe uma imagem primeiro.");
                if (inlineEngine is not null) await inlineEngine.FlushAsync();
                poseRig.LoadSingleImageIntoWorkspace();
                SyncContextualWorkbench();
            }
            catch (Exception error) { Say(error.Message, true); }
        };
        exportCutoutSection.AddChild(loadCutoutRig);
        IAPunkWorkshopTheme.Emphasize(loadCutoutRig, IAPunkTile.Clash);
        var compareActionRow = StudioWorkbenchUi.Row(exportCutoutSection);
        var appendCompare = new Button { Name = "AppendCompareImage", Text = "+ Outra imagem", TooltipText = "Adicionar outra imagem à sessão para comparar", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        appendCompare.Pressed += ChooseAppendImages;
        compareActionRow.AddChild(appendCompare);
        var compareFramesBtn = new Button { Name = "CompareFramesInRig", Text = "Comparar (1:1)", TooltipText = "Sobrepor os dois frames recortados em escala real no Rig", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        compareFramesBtn.Pressed += async () =>
        {
            try
            {
                if (session is null || Selected.Count == 0 || poseRig is null)
                    throw new InvalidOperationException("Abra uma imagem primeiro.");
                if (inlineEngine is not null) await inlineEngine.FlushAsync();
                var others = ReadComparisonFrameCandidates();
                if (others.Length == 0)
                    throw new InvalidOperationException("Adicione uma 2ª imagem primeiro em \"+ Outra imagem\".");
                string compareFile = others[^1].File;
                poseRig.LoadSingleImageIntoWorkspace();
                poseRig.SetWorkspaceStage(3);
                poseRig.LoadComparisonImage(compareFile);
                SyncContextualWorkbench();
            }
            catch (Exception error) { Say(error.Message, true); }
        };
        compareActionRow.AddChild(compareFramesBtn);
        if (inlineEngine is not null)
        {
            workspaceBackgroundInspector.AddChild(inlineEngine);
            inlineEngine.SizeFlagsVertical = SizeFlags.Fill;
        }
        var legacyTools = StudioWorkbenchUi.Fold(workspaceBackgroundInspector, "Ferramentas anteriores · compatibilidade");
        var oldCut = StudioWorkbenchUi.Walk(studioTabs).OfType<Control>().First(c => c.Name == "LegacyCutTools");
        // Origin/ROI/mask tools act on ORIGINAL, so keep them next to that visible canvas.
        var originalTools=StudioWorkbenchUi.Fold(import,"Região, máscara e origem do vídeo");
        StudioWorkbenchUi.Text(originalTools,"Edite a prévia ORIGINAL. Estes ajustes afetam o frame de origem; o rig aberto permanece independente.",14,true);
        StudioWorkbenchUi.Adopt(tool,originalTools,36);
        var originalRadius=oldCut.GetChildren().OfType<SpinBox>().Single(c=>c.Position.Y==424);
        AdoptField(originalTools,"Raio do pincel · px da origem",originalRadius);
        StudioWorkbenchUi.Adopt(maskVisible,originalTools,34);
        foreach(var button in oldCut.GetChildren().OfType<Button>().Where(b=>b.Text is "Limpar região" or "Limpar correção do frame").ToArray())StudioWorkbenchUi.Adopt(button,originalTools,36);
        foreach(var label in oldCut.GetChildren().OfType<Label>().Where(l=>l.Position.Y<194||l.Text.StartsWith("Raio do pincel")||l.Text.StartsWith("Gere os sprites")).ToArray())
        {
            label.Reparent(oldCut.GetParent(),false);label.Hide();
        }
        ReflowExistingPage(oldCut, legacyTools);
        var cutLane = StudioWorkbenchUi.Fold(workspaceBackgroundInspector, "Revisão e resultado");
        StudioWorkbenchUi.Adopt(review, cutLane, 150);

        var exports = rig.WorkspaceSequenceExport;
        StudioWorkbenchUi.Heading(exports, "ORIGEM DA SAÍDA: SEQUÊNCIA", 20);
        StudioWorkbenchUi.Text(exports, "Estes comandos usam os frames preparados do Studio, não a pose do rig.", 15, true);
        sequenceSizeSummary = StudioWorkbenchUi.Text(exports, "Resolução de saída: original da mídia", 14, true);
        sequenceSizeSummary.Name = "SequenceExportResolution";
        var exportPreRow = StudioWorkbenchUi.Row(exports);
        useOriginalSizeBtn = new Button { Name = "UseOriginalResolution", Text = "Resolução original", TooltipText = "Usar as dimensões exatas do vídeo/imagem sem reduzir", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        useOriginalSizeBtn.Pressed += UseOriginalResolution;
        exportPreRow.AddChild(useOriginalSizeBtn);
        undoSequenceExportBtn = new Button { Name = "UndoSequenceExport", Text = "↩ Voltar ação", TooltipText = "Desfazer a última ação (ex: Preparar sprites, tamanho, frames)", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        undoSequenceExportBtn.Pressed += UndoSequenceAction;
        exportPreRow.AddChild(undoSequenceExportBtn);
        MoveLegacy("PREPARAR SPRITES", exports);
        MoveLegacy("SALVAR ANIMAÇÃO PRONTA", exports);
        MoveLegacy("Exportar PNG / sheet / GIF / Godot", exports);
        MoveLegacy("APLICAR À ANIMAÇÃO", exports);
        StudioWorkbenchUi.Adopt(target, exports);
        target.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        target.ClipText = false;

        undoSequenceTopBtn = new Button { Name = "UndoSequenceAction", Text = "↩ Voltar", TooltipText = "Desfazer a última ação da sequência", MouseDefaultCursorShape = CursorShape.PointingHand };
        undoSequenceTopBtn.Pressed += UndoSequenceAction;
        rig.WorkspaceDocumentActions.AddChild(undoSequenceTopBtn);
        MoveLegacy("Salvar sessão", rig.WorkspaceDocumentActions);
        rig.WorkspaceDocumentActions.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        rig.WorkspaceDocumentActions.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        foreach (var button in rig.WorkspaceDocumentActions.GetChildren().OfType<Button>())
        {
            button.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            button.CustomMinimumSize = new Vector2(138,36);
        }
        UpdateSequenceUiStatus();
        workspaceSourceHistory = rig.WorkspaceMediaHistory;
        var sequenceHistory = StudioWorkbenchUi.Fold(rig.WorkspaceSequenceInspector, "Históricos da sequência");
        StudioWorkbenchUi.Text(sequenceHistory, "Alinhamento, máscara e fantasmas mantêm seus próprios Undo/Redo nos respectivos grupos.", 14, true);
        StudioWorkbenchUi.Adopt(message, rig.WorkspaceSourceActions);
        message.ClipText = true;
        message.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (Node n in StudioWorkbenchUi.Walk(rig))
        {
            if (n is Button b)
            {
                b.CustomMinimumSize = new Vector2(b.CustomMinimumSize.X, Math.Max(34, b.CustomMinimumSize.Y));
                b.AddThemeFontSizeOverride("font_size", 15);
                b.ClipText = b is not CheckBox;
                if (b.TooltipText.Length == 0) b.TooltipText = b.Text;
                if (inlineEngine is not null && inlineEngine.IsAncestorOf(b))
                {
                    // Keep the engine controller intact; only narrow-inspector button skins are adapted.
                    foreach (string style in new[]{"normal","hover","pressed","hover_pressed","disabled","focus"}) b.RemoveThemeStyleboxOverride(style);
                    foreach (string style in new[]{"normal","hover","pressed","hover_pressed","disabled"}) b.AddThemeStyleboxOverride(style, rig.Theme.GetStylebox(style,b is OptionButton?"OptionButton":"Button"));
                    if(b.Name=="InlineReconnect"||b.Name=="InlineCancel")b.CustomMinimumSize=new Vector2(96,36);
                }
            }
            if (n is OptionButton o) { o.FitToLongestItem = false; o.ClipText = true; }
            if (n is SpinBox s) s.GetLineEdit().AddThemeFontSizeOverride("font_size", 16);
        }
        SyncContextualWorkbench();
    }

    private void MoveLegacy(string text, Node parent, Func<Button, bool>? filter = null)
    {
        var button = workspaceLegacyButtons.FirstOrDefault(b => b.Text == text && (filter?.Invoke(b) ?? true));
        if (button is null) return;
        workspaceLegacyButtons.Remove(button);
        StudioWorkbenchUi.Adopt(button, parent, 36);
        button.ClipText = true;
        button.AddThemeFontSizeOverride("font_size", 15);
        if (parent is HFlowContainer) button.CustomMinimumSize = new Vector2(Math.Min(220, Math.Max(38, text.Length * 8 + 22)), 36);
    }

    private void MoveLegacyAny(string text, Node parent)
    {
        var button = StudioWorkbenchUi.Walk(studioTabs).OfType<Button>().FirstOrDefault(b => b.Text == text);
        if (button is not null) StudioWorkbenchUi.Adopt(button, parent, 36);
    }

    private static void AdoptField(Node parent, string label, Control field)
    {
        var box = StudioWorkbenchUi.Column(parent);
        StudioWorkbenchUi.Text(box, label, 14);
        StudioWorkbenchUi.Adopt(field, box, 36);
    }

    private void BuildWorkbenchTransforms(Control page,VBoxContainer target,VBoxContainer onionGroup)
    {
        var buttons=page.GetChildren().OfType<Button>().Where(b=>b is not CheckBox).ToDictionary(b=>b.Text);
        Button Move(string caption,Node parent)
        {
            var button=buttons[caption];
            StudioWorkbenchUi.Adopt(button,parent,36);
            button.TooltipText=caption;
            return button;
        }
        // Reuse every original control and callback, while making the scope and direction pad explicit.
        AdoptField(target,"Aplicar ajustes em",scope);
        StudioWorkbenchUi.Adopt(relative,target,34);
        StudioWorkbenchUi.Adopt(affected,target);
        affected.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        AdoptField(target,"Deslocamento por clique · px",step);
        var pad=new GridContainer{Columns=3,Name="SequenceDirectionPad",SizeFlagsHorizontal=SizeFlags.ExpandFill};target.AddChild(pad);
        foreach(string arrow in new[]{"↖","▲","↗","◀","●","▶","↙","▼","↘"})
        {
            var button=Move(arrow,pad);button.CustomMinimumSize=new Vector2(42,36);
        }
        void Pair(string a,Control x,string b,Control y)
        {
            var row=StudioWorkbenchUi.Row(target);
            AdoptField(row,a,x);AdoptField(row,b,y);
        }
        Pair("Posição X · px",tx,"Posição Y · px",ty);
        Pair("Escala X · %",sx,"Escala Y · %",sy);
        StudioWorkbenchUi.Adopt(lockAspect,target,34);
        Pair("Largura · px",contentWidth,"Altura · px",contentHeight);
        var scale=StudioWorkbenchUi.Flow(target);
        foreach(string caption in new[]{"− Diminuir","+ Aumentar"})Move(caption,scale).CustomMinimumSize=new Vector2(130,36);
        var history=StudioWorkbenchUi.Flow(target);
        foreach(string caption in new[]{"Restaurar frame","Desfazer","Refazer"})Move(caption,history).CustomMinimumSize=new Vector2(caption.Length*7+28,36);
        foreach(var control in page.GetChildren().OfType<Control>().Where(c=>c is HSlider||c is CheckBox box&&box.Text is "Anterior" or "Próximo").ToArray())
        {
            if(control is HSlider)StudioWorkbenchUi.Text(onionGroup,"Opacidade do Onion Skin",14);
            StudioWorkbenchUi.Adopt(control,onionGroup,control is HSlider?24:34);
        }
    }

    private void ReflowExistingPage(Control page, VBoxContainer targetPage)
    {
        // Group the existing absolute rows by their original Y. No action/data is reconstructed.
        var controls = page.GetChildren().OfType<Control>().OrderBy(c => c.Position.Y).ThenBy(c => c.Position.X).ToList();
        while (controls.Count > 0)
        {
            float y = controls[0].Position.Y;
            var row = controls.Where(c => c.Position.Y <= y + 15).OrderBy(c => c.Position.X).ToArray();
            foreach (var c in row) controls.Remove(c);
            bool buttonsOnly = row.All(c => c is Button && c is not OptionButton && c is not CheckBox);
            Node dest = buttonsOnly ? StudioWorkbenchUi.Flow(targetPage) : StudioWorkbenchUi.Column(targetPage);
            foreach (Control c in row)
            {
                StudioWorkbenchUi.Adopt(c, dest, c is Label ? 0 : 36);
                if (c is Label label)
                {
                    label.ClipText = false;
                    label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    label.AddThemeFontSizeOverride("font_size", 14);
                }
                if (c is Button button)
                {
                    button.ClipText = true;
                    if (buttonsOnly) button.CustomMinimumSize = new Vector2(Math.Min(220, Math.Max(42, button.Text.Length * 8 + 22)), 36);
                }
            }
        }
    }

    private void SyncContextualWorkbench()
    {
        if (!HasWorkbench || workspaceMediaPreviews is null || workspaceAdapting) return;
        workspaceAdapting = true;
        try
        {
            var rig = poseRig!;
            rig.WorkspaceImport.Visible = rig.WorkspaceStage == 0;
            rig.WorkspaceMedia.Visible = !rig.WorkspaceShowsRig;
            workspaceBackgroundInspector.Visible = rig.WorkspaceStage == 1 && !rig.WorkspaceParts;
            rig.WorkspaceDocumentActions.Visible = !rig.WorkspaceShowsRig;
            var precisionParent=rig.WorkspaceStage==5?rig.WorkspaceSequenceExport:rig.WorkspaceSequenceInspector;
            if(workspaceSequencePrecision.GetParent()!=precisionParent)workspaceSequencePrecision.Reparent(precisionParent,false);
            workspaceChosenBody.Visible = rig.WorkspaceStage is 0 or 4;
            inlineEngine?.Activate(CropActive);
            if (!CropActive && output.Tool is "erase" or "restore") output.Tool = "move";
            if (rig.WorkspaceStage != 4) playOutput = false;
            if (rig.WorkspaceStage != 0) playSource = false;
            rig.WorkspaceSourceActions.Visible=!rig.WorkspaceShowsRig||busy;
            if (session is not null) ShowOutput();
        }
        finally { workspaceAdapting = false; }
    }

    public void CloseWorkbench()
    {
        cancellation.Cancel();
        Closed?.Invoke();
        QueueFree();
    }
}
