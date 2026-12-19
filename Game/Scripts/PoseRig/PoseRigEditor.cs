using Godot;
using System.Text.Json.Nodes;

namespace Threadbound.PoseRig;

internal sealed record RigSourceLink(string Session, int Generation, string Instance, int SourceIndex, string File, int Duration, RigPoint Origin);

internal sealed partial class PoseRigEditor : VBoxContainer
{
    internal string ProjectRoot = "";
    internal Func<RigSourceLink>? ReadSelected;
    internal Func<(int Slot, RigSourceLink Link)[]>? ReadMarked;
    internal Func<(string Label, string File)[]>? ReadComparisonFrames;
    internal Action<RigSourceLink, RigExport, bool, string>? Send;
    internal Action? OpenBackgroundCut;
    internal Func<(double ScaleX, double ScaleY)>? ReadSpriteSize;
    internal Action<double, double, bool>? WriteSpriteSize;
    private RigRaster? source;
    private RigHistory? history;
    private RigLayers? layers;
    private Dictionary<string, RigRaster> assets = [];
    private RigDocument? saved;
    private RigSourceLink? sourceLink;
    private RigDocument? work;
    private RigDocument? Document => work ?? history?.Current;
    private RigPart? Selected => Document?.Parts.FirstOrDefault(p => p.Id == selection);
    private string? selection;
    private RigCanvas canvas = null!;
    private TabContainer controlPages = null!;
    private Label status = null!, title = null!, timeLabel = null!, help = null!, selectionReadout = null!;
    private VBoxContainer layerRows = null!;
    private Control fields = null!;
    private LineEdit partName = null!, groupName = null!, poseName = null!, prompt = null!;
    private OptionButton tools = null!, parent = null!, poses = null!, keys = null!, presets = null!, provider = null!;
    private CheckBox keepBase = null!, proportional = null!, flipX = null!, flipY = null!, loop = null!, compare = null!;
    private SpinBox x = null!, y = null!, rotation = null!, sx = null!, sy = null!, width = null!, height = null!,
        opacity = null!, px = null!, py = null!, duration = null!, fps = null!;
    private RigScrubber seek = null!;
    private Button play = null!, undo = null!, redo = null!, cancelJob = null!, backgroundCut = null!, reopen = null!, inpaint = null!, completeJoints = null!;
    private Button removeCompletion = null!;
    private readonly Dictionary<RigTool, Button> toolButtons = [];
    private bool refreshing, playing, preview, alive = true;
    private double playTime;
    private int time;
    private CancellationTokenSource? job;
    private RigPart? gesturePart;
    private RigTool gestureTool;
    private Vector2 gestureStart, lastStroke, startParent, pivotParent;
    private Transform2D startInverse = Transform2D.Identity;
    private byte[]? brushMask;
    private Vector2? stampSource;
    private readonly List<(Vector2 Point, bool Positive)> prompts = [];
    private Rect2? promptBox;
    private string? seedMask;
    private static readonly (string Display, string Prompt)[] Names =
    [
        ("Personalizada", ""), ("Cabeça", "head"), ("Pescoço", "neck"), ("Torso", "torso"), ("Quadril", "hips"),
        ("Braço esquerdo", "left upper arm"), ("Antebraço esquerdo", "left forearm"), ("Mão esquerda", "left hand"),
        ("Braço direito", "right upper arm"), ("Antebraço direito", "right forearm"), ("Mão direita", "right hand"),
        ("Coxa esquerda", "left thigh"), ("Perna esquerda", "left lower leg"), ("Pé esquerdo", "left foot"),
        ("Coxa direita", "right thigh"), ("Perna direita", "right lower leg"), ("Pé direito", "right foot"),
        ("Capa", "cape"), ("Sobretudo", "coat"), ("Cabelo", "hair"), ("Ombreiras", "pauldrons"),
        ("Armadura", "armor"), ("Espada", "sword"), ("Arma", "weapon"), ("Acessório", "accessory")
    ];
    private static readonly string[] ToolNames =
    [
        "Mover", "Rotacionar pelo pivô", "Redimensionar pelo pivô", "Editar pivô",
        "Retângulo de recorte", "Pincel · incluir pixels", "Pincel · apagar pixels", "Pincel · restaurar pixels",
        "Dividir camada com pincel", "Clonar região da origem", "SAM · ponto positivo", "SAM · ponto negativo", "SAM · caixa",
        "Selecionar"
    ];
    private static readonly (RigTool Tool, Key Key, string Label, string Hint)[] QuickTools =
    [
        (RigTool.Select, Key.V, "Selecionar", "Clique na parte do sprite ou escolha a camada pela lista."),
        (RigTool.Rectangle, Key.C, "Recortar", "Arraste um retângulo para recortar a camada selecionada. Um novo retângulo redefine a máscara."),
        (RigTool.Paint, Key.B, "+ Pincel", "Pinte no sprite original para incluir pixels na máscara da camada."),
        (RigTool.Erase, Key.E, "− Apagar", "Pinte sobre o excesso para retirar pixels da máscara da camada."),
        (RigTool.Move, Key.M, "Mover", "Arraste a camada selecionada. Use Selecionar para trocar de parte."),
        (RigTool.Rotate, Key.R, "Rotacionar", "Arraste o puxador redondo para girar em torno do pivô."),
        (RigTool.Resize, Key.S, "Escala", "Arraste um canto para redimensionar. A trava de proporção fica no painel Transformar."),
        (RigTool.Pivot, Key.P, "Editar pivô", "Clique na articulação ou arraste a cruz dourada. A imagem mantém a posição.")
    ];

    internal void Attach(Control left)
    {
        if (ContextualLayout) { AttachContextual(); return; }
        AddThemeConstantOverride("separation", 5);
        var sourceRow = Row(this);
        IAPunkWorkshopTheme.Emphasize(Button(sourceRow, "Usar frame selecionado", LoadSelected,
            hint: "Carrega a miniatura ativa de SUA SEQUÊNCIA como origem de um rig."), IAPunkTile.Player);
        Button(sourceRow, "Abrir rig", () => Choose(["*.json ; Rig"], path => Switch(() => OpenRig(path))), hint: "Selecione o rig.json de um rig salvo.");
        Button(sourceRow, "Salvar rig", Save, hint: "Grava uma cópia com origem, camadas, poses e chaves.");
        var historyRow = Row(this);
        undo = Button(historyRow, "↶ Desfazer", Undo, hint: "Ctrl+Z · Volta uma edição do rig.");
        redo = Button(historyRow, "↷ Refazer", Redo, hint: "Ctrl+Y · Recupera uma edição desfeita.");
        reopen = Button(historyRow, "Última cópia", ReopenLast);
        reopen.TooltipText = "Reabra o último rig salvo ou aberto nesta janela.";
        cancelJob = Button(historyRow, "Cancelar tarefa", () => job?.Cancel());
        cancelJob.Visible = false;
        BuildSamProgress(this);

        var pages = controlPages = new TabContainer { Name = "PoseRigControls", SizeFlagsVertical = SizeFlags.ExpandFill };
        AddChild(pages);
        BuildLayers(Page(pages, "Camadas"));
        BuildFields(Page(pages, "Transformar"));
        BuildPoses(Page(pages, "Poses e exportar"));
        BuildProviders(Page(pages, "IA e camadas"));

        var head = Row(left);
        title = IAPunkWorkshopTheme.Heading(Label(head, "ARTICULAÇÃO 2D · escolha um frame em SUA SEQUÊNCIA", true));
        compare = Check(head, "Original", enabled => { canvas.Compare = enabled; Refresh(false); });
        compare.TooltipText = "Mostra o sprite da origem para comparação. Desmarque para editar.";
        Button(head, "Enquadrar", () => canvas.ResetView(), false, "Centraliza o conteúdo visível do sprite.");
        Button(head, "Canvas inteiro", () => canvas.FullCanvas(), false, "Enquadra os limites do PNG, inclusive o espaço transparente.");
        Button(head, "? AJUDA", ShowHelp, false, "Aprenda a recortar, articular, salvar e exportar um sprite.");
        var actions = Row(left);
        foreach (var action in QuickTools)
        {
            var button = Button(actions, action.Label, () => UseQuickTool(action.Tool));
            button.ToggleMode = true;
            button.TooltipText = $"{action.Key} · {action.Hint}";
            toolButtons.Add(action.Tool, button);
        }
        var selectionRow = Row(left);
        selectionReadout = Label(selectionRow, "Nenhuma camada selecionada", true);
        selectionReadout.AddThemeFontSizeOverride("font_size", 13);
        completeJoints = IAPunkWorkshopTheme.Emphasize(Button(selectionRow, "Completar articulações · IA", OpenJoints, false,
            "Analisa as sobreposições na pose de origem e completa cada parte com o FLUX local."), IAPunkTile.Player);
        inpaint = IAPunkWorkshopTheme.Emphasize(Button(selectionRow, "Reconstruir área oculta", OpenInpaint, false,
            "Edite a máscara da pose atual e revise o reparo gerado pelo FLUX local."));
        backgroundCut = Button(selectionRow, "Recortar fundo · IA", () => OpenBackgroundCut?.Invoke(), false);
        backgroundCut.TooltipText = "Abra o recorte de fundo do Studio. Depois volte à aba e carregue o frame recortado.";
        backgroundCut.Visible = false;
        canvas = new RigCanvas { Name = "RigViewport", SizeFlagsVertical = SizeFlags.ExpandFill, Tool = RigTool.Select };
        left.AddChild(canvas);
        canvas.Started += Begin;
        canvas.Dragged += Drag;
        canvas.Ended += Finish;
        canvas.Canceled += CancelGesture;
        help = Label(left, "Roda: zoom · arraste com o botão do meio para navegar.");
        help.ClipText = true;
        var scrub = Row(left);
        play = Button(scrub, "▶", Play, false);
        play.TooltipText = "Reproduzir / pausar poses interpoladas";
        Button(scrub, "■", () => Stop(), false, "Para a reprodução e volta ao início.");
        seek = new RigScrubber { MinValue = 0, MaxValue = 1000, Step = 1, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 28), Scrollable = false };
        scrub.AddChild(seek);
        seek.ValueChanged += value => { if (!refreshing) { playing = false; Scrub((int)value); } };
        timeLabel = Label(scrub, "0 / 1000 ms");
        status = Label(left, "Selecione o frame em SUA SEQUÊNCIA e clique em Usar frame selecionado.");
        status.ClipText = true;
        status.Name = "RigStatus";
        Refresh(true);
    }

    private void BuildLayers(VBoxContainer page)
    {
        Heading(page, "CAMADAS · frente no topo da lista");
        var add = Row(page);
        presets = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        add.AddChild(presets);
        foreach (var item in Names) presets.AddItem(item.Display);
        presets.ItemSelected += i => { if (prompt is not null) prompt.Text = Names[(int)i].Prompt; };
        presets.TooltipText = "Escolha o nome da parte para a próxima camada. O termo em inglês também é preenchido na aba IA.";
        Button(add, "+ Camada", () => AddPart(), false, "Cria uma camada vazia e ativa o retângulo de recorte.");
        var edit = Row(page);
        Button(edit, "▲ Frente", () => Order(1), hint: "Sobe a camada um nível na ordem de desenho.");
        Button(edit, "▼ Fundo", () => Order(-1), hint: "Desce a camada um nível na ordem de desenho.");
        Button(edit, "Duplicar", Duplicate, hint: "Copia os pixels visíveis da parte em uma camada independente.");
        Button(edit, "Excluir", Delete, hint: "Remove a camada ativa do rig. Use Desfazer para recuperá-la.");
        keepBase = Check(page, "Exibir pixels sem camada", v => Edit(d => d with { ShowBase = v }));
        keepBase.TooltipText = "Mostra os pixels do original que não pertencem às camadas recortadas.";
        layerRows = new VBoxContainer { Name = "RigLayers" };
        page.AddChild(layerRows);
        var names = Row(page);
        partName = Line(names, "Nome da camada");
        groupName = Line(names, "Grupo opcional");
        Button(names, "Aplicar nomes", Rename, false, "Grava o nome e o grupo opcional da camada ativa.");
        var grouping = Row(page);
        Button(grouping, "Alternar visibilidade do grupo", GroupVisibility, hint: "Mostra ou oculta as camadas destravadas do grupo ativo.");
        Button(grouping, "Combinar com camada de baixo", Merge, hint: "Une as máscaras de camadas vizinhas com origem, pai e transformação compatíveis.");
        removeCompletion = Button(page, "Remover complemento IA", RemoveJointCompletion,
            hint: "Retira somente o preenchimento da camada selecionada. O histórico permite desfazer.");
        Heading(page, "RECORTE E RECONSTRUÇÃO");
        tools = new OptionButton { Name = "RigTools", TooltipText = "Inclui as ferramentas avançadas de máscara, clonagem e marcação do SAM." };
        page.AddChild(tools);
        foreach (var name in ToolNames) tools.AddItem(name);
        tools.ItemSelected += i => SetTool((RigTool)i);
        var edge = Row(page);
        Number(edge, "Raio px", 1, 300, 1, 20, v => { canvas.BrushRadius = (float)v; canvas.QueueRedraw(); })
            .TooltipText = "Tamanho do pincel em pixels do sprite, independente do zoom.";
        Button(edge, "Expandir 1 px", () => Edge(true), hint: "Acrescenta pixels visíveis na borda da máscara.");
        Button(edge, "Contrair 1 px", () => Edge(false), hint: "Retira um pixel da borda da máscara.");
        var cleanup = Row(page);
        Button(cleanup, "Remover ilhas ≤ 8 px", CleanDust, hint: "Retira pequenos fragmentos separados da máscara.");
        Button(cleanup, "Editar pixels sem camada", () => { Select(null); ChooseTool(RigTool.Erase); },
            hint: "Edita apenas os pixels da base que ficaram fora das camadas. Restaurar pixels os recupera.");
        Note(page, "Crie ou selecione uma camada e desenhe um retângulo ou use o pincel. Para clonar, clique na origem e depois no destino. Isso cria uma camada separada.");
    }

    private void BuildFields(VBoxContainer page)
    {
        Heading(page, "AJUSTE DA CAMADA SELECIONADA");
        fields = new VBoxContainer();
        page.AddChild(fields);
        var grid = new GridContainer { Columns = 2 };
        fields.AddChild(grid);
        x = Number(grid, "X", -32768, 32768, .1, 0, v => Change(t => t with { Offset = t.Offset with { X = (float)v } }));
        y = Number(grid, "Y", -32768, 32768, .1, 0, v => Change(t => t with { Offset = t.Offset with { Y = (float)v } }));
        rotation = Number(grid, "Giro °", -36000, 36000, .1, 0, v => Change(t => t with { Rotation = (float)v }));
        opacity = Number(grid, "Opacidade %", 0, 100, 1, 100, v => Change(t => t with { Opacity = (float)v / 100 }));
        sx = Number(grid, "Escala X", .01, 64, .01, 1, v => SetPartScale(true, (float)v));
        sy = Number(grid, "Escala Y", .01, 64, .01, 1, v => SetPartScale(false, (float)v));
        width = Number(grid, "Largura px", .01, 262144, .1, 1, v => SetPartScale(true, (float)v / PartSize.X));
        height = Number(grid, "Altura px", .01, 262144, .1, 1, v => SetPartScale(false, (float)v / PartSize.Y));
        px = Number(grid, "Pivô X", -32768, 32768, .1, 0, v => Change(t => Repivot(t, t.Pivot.Vector with { X = (float)v })));
        py = Number(grid, "Pivô Y", -32768, 32768, .1, 0, v => Change(t => Repivot(t, t.Pivot.Vector with { Y = (float)v })));
        var checks = Row(fields);
        proportional = Check(checks, "Travar proporção", _ => { });
        proportional.ButtonPressed = true;
        flipX = Check(checks, "Espelho X", v => Change(t => t with { FlipX = v }));
        flipY = Check(checks, "Espelho Y", v => Change(t => t with { FlipY = v }));
        var bone = Row(fields);
        Label(bone, "Articulação pai");
        parent = new OptionButton { Name = "RigBoneParent", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bone.AddChild(parent);
        parent.ItemSelected += i => {
            if (refreshing || !Editable(out var p)) return;
            var value = parent.GetItemMetadata((int)i).AsString();
            Guard(() => ChangePart(p with { ParentId = value.Length == 0 ? null : value }));
        };
        var mouse = Row(fields);
        Button(mouse, "Mover", () => UseQuickTool(RigTool.Move));
        Button(mouse, "Girar", () => UseQuickTool(RigTool.Rotate));
        Button(mouse, "Escalar", () => UseQuickTool(RigTool.Resize));
        Button(mouse, "Pivô", () => UseQuickTool(RigTool.Pivot));
        Button(fields, "Restaurar transformação da camada", () => { if (Editable(out var p)) ChangePart(p with { Transform = p.Rest }); },
            hint: "Volta a camada ativa à sua transformação de repouso, mantendo a máscara.");
        Note(page, "A camada segue as transformações da articulação pai. O pivô fica em coordenadas do sprite original. Mover o pivô preserva a posição visível.");
    }

    private void BuildPoses(VBoxContainer page)
    {
        Heading(page, "POSES");
        var select = Row(page);
        poses = new OptionButton { Name = "RigPoses", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        select.AddChild(poses);
        Button(select, "Aplicar", () => ApplyPose(), hint: "Aplica as transformações da pose selecionada às camadas correspondentes.");
        Button(select, "Excluir", DeletePose, hint: "Retira a pose selecionada da lista.");
        var name = Row(page);
        poseName = Line(name, "Nome da pose");
        Button(name, "Nova pose", CreatePose, false, "Cria uma pose com as transformações visíveis. Salvar rig grava no disco.");
        var save = Row(page);
        Button(save, "Atualizar", UpdatePose, hint: "Substitui as transformações da pose selecionada pelas atuais.");
        Button(save, "Renomear", RenamePose, hint: "Usa o nome digitado sem alterar a pose.");
        Button(save, "Duplicar", DuplicatePose, hint: "Cria outra pose com as transformações da pose selecionada.");
        Button(save, "Restaurar original", Restore, hint: "Volta todas as camadas à posição de repouso.");
        var files = Row(page);
        Button(files, "Importar pose JSON", ImportPose, hint: "Importa uma pose para um rig com a mesma origem e as mesmas camadas.");
        Button(files, "Exportar pose JSON", ExportPose, hint: "Grava a pose selecionada em um JSON separado.");
        Heading(page, "TIMELINE DE KEYFRAMES");
        var timing = Row(page);
        duration = Number(timing, "Total ms", 100, 30000, 1, 1000, v =>
            Edit(d => d with { DurationMs = Math.Max((int)v, d.Keys.LastOrDefault()?.Milliseconds ?? 0) }));
        fps = Number(timing, "FPS", 1, 60, 1, 12, v => Edit(d => d with { Fps = (int)v }));
        loop = Check(timing, "Loop", v => Edit(d => d with { Loop = v }));
        var markers = Row(page);
        keys = new OptionButton { Name = "RigKeyframes", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        markers.AddChild(keys);
        keys.ItemSelected += i => { if (!refreshing) Scrub(keys.GetItemId((int)i)); };
        Button(markers, "Gravar no cursor", CaptureKey, false, "Cria ou atualiza a chave no ponto atual da timeline.");
        Button(markers, "Mover p/ cursor", MoveKey, false, "Move a chave selecionada para o ponto atual da timeline.");
        Button(markers, "Excluir", DeleteKey, false, "Remove a chave selecionada.");
        Note(page, "Edite a pose e grave no cursor. Arraste a barra abaixo do viewport para ver a interpolação. Para editar o ponto mostrado, mova uma camada ou ajuste um valor.");
        Heading(page, "SAÍDA RGBA");
        var output = Row(page);
        Button(output, "Exportar pose PNG", () => QueueExport("pose"), hint: "Grava a pose visível em um PNG RGBA.");
        Button(output, "PNG / sheet / GIF / APNG", () => QueueExport("pack"), hint: "Grava as saídas da pose ou da timeline se houver chaves.");
        var sequence = Row(page);
        Button(sequence, "Anexar pose", () => QueueExport("append"), hint: "Acrescenta a pose ao fim de SUA SEQUÊNCIA.");
        Button(sequence, "Substituir selecionado", Replace, hint: "Troca apenas a imagem da miniatura ativa após confirmação.");
        Button(sequence, "Anexar animação", () => QueueExport("append-animation"), hint: "Acrescenta os frames da timeline à sequência.");
        IAPunkWorkshopTheme.Emphasize(Button(page, "Salvar como nova animação pronta", () => QueueExport("ready"),
            hint: "Publica um novo pacote em Animations/Ready para uso no Character Editor."), IAPunkTile.Player);
    }

    private void BuildProviders(VBoxContainer page)
    {
        Heading(page, "SEGMENTAÇÃO LOCAL · SAM");
        provider = new OptionButton { Name = "PoseSegmentationProvider", TooltipText = "Escolhe qual motor local será usado na próxima operação." };
        provider.AddItem("SAM 3.1 · Multiplex");
        provider.AddItem("SAM 3 · Image");
        page.AddChild(provider);
        prompt = Line(page, "Ex. left hand, sword ou cape");
        var marks = Row(page);
        Button(marks, "+ Ponto", () => ChooseTool(RigTool.Positive), hint: "Clique em um pixel que a máscara deve incluir.");
        Button(marks, "− Ponto", () => ChooseTool(RigTool.Negative), hint: "Clique em um pixel que a máscara deve evitar.");
        Button(marks, "Caixa", () => ChooseTool(RigTool.SamBox), hint: "Arraste uma caixa em volta da parte desejada.");
        Button(marks, "Limpar", ClearPrompts, hint: "Limpa os pontos e a caixa. Retirar guia limpa a máscara guia.");
        var seed = Row(page);
        Button(seed, "Usar máscara atual como guia", SeedMask, hint: "Usa a camada recortada como referência para refinar a segmentação.");
        Button(seed, "Retirar guia", () => { seedMask = null; Say("Guia removido."); }, hint: "Retira a máscara guia da próxima identificação.");
        var model = Row(page);
        Button(model, "Verificar motor local", () => RunSam(true), hint: "Verifica as dependências, o checkpoint e o dispositivo.");
        IAPunkWorkshopTheme.Emphasize(Button(model, "Identificar parte", () => RunSam(false), hint: "Envia o texto ou a marcação ao motor local."));
        Button(page, "Identificar seis partes principais", () => RunSam(false, true), hint: "Procura cabeça, tronco, dois braços e duas pernas.");
        samMarked = Check(page, "Processar frames marcados (✓)", _ => { });
        samMarked.TooltipText = "Aplica a mesma instrução de texto a cada frame marcado em SUA SEQUÊNCIA e salva um rig por frame.";
        Note(page, "Use texto em inglês ou marque a parte no sprite. Para um lote, marque ✓ nas miniaturas abaixo e use texto ou as seis partes. Cada frame ganha seu próprio rig.");
        Heading(page, "MÁSCARAS E CAMADAS EXTERNAS");
        var masks = Row(page);
        Button(masks, "Máscara PNG (alpha)", () => ImportMask(false), hint: "Lê o canal de transparência de uma máscara do mesmo tamanho que o sprite.");
        Button(masks, "Máscara PNG (branco)", () => ImportMask(true), hint: "Lê as regiões claras de uma máscara do mesmo tamanho que o sprite.");
        Button(page, "Importar camadas PNG alinhadas", () => ChooseMany(ImportAligned), hint: "Importa PNGs transparentes com o mesmo canvas da origem.");
        Button(page, "Importar parts.json do SpriteKiln", () => Choose(["*.json ; SpriteKiln"], ImportParts), hint: "Importa as camadas e suas posições a partir de um manifesto local.");
        Note(page, "Exporte PSD em PNGs de canvas completo para importar as camadas em ordem. Confira as regiões reconstruídas e o pivô antes de animar.");
    }

    private static VBoxContainer Page(TabContainer host, string name)
    {
        var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        host.AddChild(scroll);
        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(margin);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 8);
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        margin.AddChild(box);
        return box;
    }

    private static HBoxContainer Row(Node parent)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        return row;
    }

    private static Label Label(Node host, string text, bool expand = false)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        if (expand) { label.SizeFlagsHorizontal = SizeFlags.ExpandFill; label.ClipText = true; }
        host.AddChild(label);
        return label;
    }

    private static void Heading(Node host, string title) =>
        IAPunkWorkshopTheme.Heading(Label(host, title)).AddThemeColorOverride("font_color", new Color("efc78b"));

    private static void Note(Node host, string text)
    {
        var label = Label(host, text);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeFontSizeOverride("font_size", 13);
    }

    private Button Button(Node host, string text, Action press, bool expand = true, string? hint = null)
    {
        var button = new Button { Text = text, TooltipText = hint ?? "", MouseDefaultCursorShape = CursorShape.PointingHand };
        if (expand) button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        button.AddThemeFontSizeOverride("font_size", 13);
        host.AddChild(button);
        button.Pressed += () => Guard(press);
        return button;
    }

    private CheckBox Check(Node host, string text, Action<bool> change)
    {
        var box = new CheckBox { Text = text };
        box.AddThemeFontSizeOverride("font_size", ContextualLayout ? 15 : 13);
        if(ContextualLayout)box.CustomMinimumSize=new Vector2(0,34);
        host.AddChild(box);
        box.Toggled += value => { if (!refreshing) Guard(() => change(value)); };
        return box;
    }

    private static LineEdit Line(Node host, string hint)
    {
        var edit = new LineEdit { PlaceholderText = hint, MaxLength = 80, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        host.AddChild(edit);
        return edit;
    }

    private SpinBox Number(Node host, string label, double minimum, double maximum, double step, double value, Action<double> change)
    {
        var row = Row(host);
        row.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var l = Label(row, label);
        l.AddThemeFontSizeOverride("font_size", 13);
        var input = new SpinBox { MinValue = minimum, MaxValue = maximum, Step = step, Value = value, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        input.GetLineEdit().AddThemeFontSizeOverride("font_size", 13);
        row.AddChild(input);
        input.ValueChanged += next => { if (!refreshing) Guard(() => change(next)); };
        return input;
    }

    private void Say(string text, bool error = false)
    {
        if (!alive) return;
        status.Text = text;
        status.TooltipText = text;
        status.AddThemeColorOverride("font_color", new Color(error ? "ffa69d" : "ead8b4"));
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) { Say(e.Message, true); Refresh(false); }
    }

    private void Choose(string[] filters, Action<string> action)
    {
        string scope = filters.Any(f => f.Contains(".json", StringComparison.OrdinalIgnoreCase)) ? "rig" : "media";
        string? fallback = scope == "rig" ? NativeFilePicker.RememberedDir("media") : null;
        NativeFilePicker.Open(this, FileDialog.FileModeEnum.OpenFile, "Selecionar arquivo", filters, files => Guard(() => action(files[0])), scope, fallback, size: new Vector2I(900, 590));
    }

    private void ChooseMany(Action<string[]> action)
    {
        NativeFilePicker.Open(this, FileDialog.FileModeEnum.OpenFiles, "Selecionar camadas PNG", ["*.png ; Camadas PNG"], files => Guard(() => action(files)), size: new Vector2I(900, 590));
    }

    private void Confirm(string text, Action action)
    {
        var dialog = new ConfirmationDialog { DialogText = text, OkButtonText = "Continuar" };
        AddChild(dialog);
        dialog.Confirmed += () => { dialog.QueueFree(); Guard(action); };
        dialog.Canceled += dialog.QueueFree;
        dialog.PopupCentered();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (!IsVisibleInTree() || !canvas.IsVisibleInTree() || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit
            || @event is not InputEventKey { Pressed: true, Echo: false } key || key.AltPressed || key.MetaPressed)
            return;

        if (key.CtrlPressed)
        {
            if (key.Keycode == Key.Z) ApplyHistory(!key.ShiftPressed);
            else if (key.Keycode == Key.Y) Redo();
            else return;
        }
        else
        {
            if (key.ShiftPressed) return;
            var tool = QuickTools.FirstOrDefault(t => t.Key == key.Keycode);
            if (tool.Label is null) return;
            Guard(() => UseQuickTool(tool.Tool));
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree()
    {
        if(ContextualLayout)DetachWorkbenchSizing();
        alive = false;
        job?.Cancel();
    }
}

internal sealed partial class RigScrubber : HSlider
{
    internal RigKey[] Marks = [];

    public override void _Draw()
    {
        foreach (var key in Marks)
        {
            float x = 9 + (Size.X - 18) * key.Milliseconds / (float)MaxValue;
            var color = new Color("ffc861");
            DrawLine(new Vector2(x, 2), new Vector2(x, 8), color, 1.5f, true);
            DrawColoredPolygon([new Vector2(x - 3, 3), new Vector2(x, 0), new Vector2(x + 3, 3), new Vector2(x, 6)], color);
        }
    }
}
