using Godot;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Threadbound.PoseRig;

internal sealed record RigInpaintReview(string PartName, string Instruction, byte[] Allowed);
internal sealed record RigReviewPlacement(Container Canvas, Container Inspector, Action Closed);

internal sealed partial class RigInpaintDialog : Window
{
    private const string DefaultPrompt = "Reconstruct only the missing part of this 2D game sprite. Continue the adjacent shapes, linework, materials and colors. Preserve the silhouette and pose.";
    private readonly ConcurrentQueue<JsonObject> events = new();
    private readonly Stopwatch clock = new();
    private string project = "", lastStage = "", readout = "";
    private RigRaster before = null!;
    private RigRaster? reference, patch;
    private RigInpaintReview? joint;
    private byte[] suggested = [], mask = [];
    private int pixels;
    private CancellationTokenSource? cancellation;
    private Action<RigRaster> apply = null!;
    private Button generate = null!, accept = null!, cancel = null!, removeReference = null!;
    private Label status = null!, metrics = null!, referenceLabel = null!;
    private ProgressBar progress = null!;
    private TextEdit prompt = null!;
    private RigReviewPlacement? placement;
    private PanelContainer? inlinePanel;
    private VBoxContainer? inlineSettings;
    internal Node UiRoot => inlinePanel is null ? this : inlinePanel;
    internal Node? UiSettingsRoot => inlineSettings;
    private CheckBox erase = null!, showMask = null!;
    private HSlider radius = null!;
    private Container maskTools = null!, referenceTools = null!;
    private RigInpaintCanvas input = null!, output = null!;

    internal void Open(string projectRoot, RigRaster posed, byte[] initialMask, Action<RigRaster> applyLayer, RigInpaintReview? completion = null, RigReviewPlacement? inline = null)
    {
        project = projectRoot;
        before = posed;
        suggested = initialMask;
        apply = applyLayer;
        joint = completion;
        placement=inline;
        Title = joint is null ? "Pose & Rig Studio · Reconstruir área oculta" : $"Completar articulações · {joint.PartName}";
        Theme = IAPunkWorkshopTheme.Shared;
        Transient = Exclusive = true;
        MinSize = new Vector2I(650, 510);
        CloseRequested += Close;

        var frame = new PanelContainer();
        frame.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool));
        if(inline is null){AddChild(frame);frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);}
        else{inlinePanel=frame;inline.Canvas.AddChild(frame);frame.SizeFlagsHorizontal=frame.SizeFlagsVertical=Control.SizeFlags.ExpandFill;}
        var body = new VBoxContainer();
        frame.AddChild(body);
        string name = joint is null ? "RECONSTRUIR ÁREA OCULTA" : joint.PartName.ToUpperInvariant();
        IAPunkWorkshopTheme.Heading(Label(body, $"{name}  /  FLUX.2 Klein 9B NVFP4"));

        var panels = Row(body);
        panels.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        input = Preview(panels, joint is null ? "Antes · editar máscara" : "Parte visível · editar máscara");
        output = Preview(panels, joint is null ? "Depois · prévia do reparo" : "Parte completada · prévia");
        input.SetSprite(posed);
        output.SetCanvasSize(posed.Size);
        input.Stroke += Paint;

        Node settings=body;
        if(inline is not null)
        {
            inlineSettings=StudioWorkbenchUi.Column(inline.Inspector,"InpaintSettings");settings=inlineSettings;
            StudioWorkbenchUi.Heading(settings,joint?.PartName??"Reparar esta pose",20);
            StudioWorkbenchUi.Text(settings,"Edite a máscara e confira a prévia. O rig só muda após a aprovação.",15,true);
        }
        var framing=StudioWorkbenchUi.Flow(settings);
        Button(framing,"Enquadrar parte",FocusPart);
        Button(framing,"Canvas inteiro",()=>SetPreviewRegion(null));
        input.ViewChanged+=region=>output.SetViewRegion(region);
        output.ViewChanged+=region=>input.SetViewRegion(region);

        maskTools = StudioWorkbenchUi.Flow(settings);
        Button(maskTools, "Sugerir máscara", () => SetMask((byte[])suggested.Clone(), "Confira o contorno sugerido e ajuste com o pincel."));
        Button(maskTools, "Importar máscara PNG", () => ChoosePng(LoadMask));
        Button(maskTools, "Limpar", () => SetMask(new byte[mask.Length], "Pinte a área que precisa de reconstrução."));
        erase = new CheckBox { Text = "Apagar", TooltipText = "Alterna a função do botão esquerdo. O botão direito sempre apaga." };
        maskTools.AddChild(erase);
        Label(maskTools, "Raio");
        radius = new HSlider { MinValue = 1, MaxValue = Math.Max(16, Math.Min(120, Math.Min(posed.Width, posed.Height) / 5)),
            Step = 1, Value = 12, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(52, 20) };
        maskTools.AddChild(radius);
        radius.ValueChanged += v => { input.BrushRadius = (float)v; input.QueueRedraw(); };
        showMask = new CheckBox { Text = "Mostrar máscara", ButtonPressed = true };
        maskTools.AddChild(showMask);
        showMask.Toggled += value => { input.ShowMask = value; input.QueueRedraw(); };

        var advanced=StudioWorkbenchUi.Fold(settings,"Referência e instruções do motor");
        referenceTools = StudioWorkbenchUi.Flow(advanced);
        Button(referenceTools, "Referência PNG", () => ChoosePng(LoadReference), "Escolha um detalhe intacto de material ou uma vista da mesma parte.");
        removeReference = Button(referenceTools, "Retirar", () => SetReference(null, ""));
        referenceLabel = Label(referenceTools, "Referência opcional", true);

        prompt = new TextEdit { Text = joint?.Instruction ?? DefaultPrompt, PlaceholderText = "Descreva o que deve aparecer na máscara",
            WrapMode=TextEdit.LineWrappingMode.Boundary,CustomMinimumSize=new Vector2(0,96),
            TooltipText = "Descreva a região, os materiais e o contorno a completar. Inglês recomendado. Até 600 caracteres." };
        advanced.AddChild(prompt);
        prompt.TextChanged += () => {if(prompt.Text.Length>600)prompt.Text=prompt.Text[..600];InvalidatePreview();};

        status = Label(body, "", true);
        progress = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 12) };
        progress.AddThemeStyleboxOverride("background", IAPunkTheme.Flat(new Color("1e2022"), new Color("77634d")));
        body.AddChild(progress);
        metrics = Label(body, "", true);

        var actions = StudioWorkbenchUi.Flow(body);
        Button(actions, "Fechar", Close);
        cancel = Button(actions, "Cancelar", () =>
        {
            if (cancellation is null) return;
            cancel.Disabled = true;
            SetStatus("Cancelando a tarefa local…", "ffd070");
            cancellation.Cancel();
        });
        generate = IAPunkWorkshopTheme.Emphasize(Button(actions, "Reconstruir", Start));
        accept = IAPunkWorkshopTheme.Emphasize(Button(actions, joint is null ? "Aplicar Reparo IA" : "Aprovar parte", Apply), IAPunkTile.Player);
        accept.TooltipText = joint is null ? "Adiciona o reparo como camada independente na posição desta pose."
            : "Guarda o preenchimento na própria camada. Seus pivôs e vínculos continuam sendo usados.";
        SetMask((byte[])suggested.Clone(), joint is null ? "Pinte o que deve ser reconstruído. Clique com o botão direito para apagar."
            : "A máscara fica limitada à oclusão original. Apague o que não pertence à parte.");
        if(joint is not null)FocusPart();
        if(inline is null)PopupCenteredRatio(.90f);
    }

    private void SetPreviewRegion(Rect2? region){input.SetViewRegion(region);output.SetViewRegion(region);}

    private void FocusPart()
    {
        int x0=before.Width,y0=before.Height,x1=-1,y1=-1;
        for(int y=0;y<before.Height;y++)for(int x=0;x<before.Width;x++)
        {
            int i=y*before.Width+x;
            if(before.Rgba[i*4+3]==0&&suggested[i]==0)continue;
            x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x);y1=Math.Max(y1,y);
        }
        if(x1<x0){SetPreviewRegion(null);return;}
        int pad=Math.Max(8,(int)(Math.Max(x1-x0,y1-y0)*.08));
        x0=Math.Max(0,x0-pad);y0=Math.Max(0,y0-pad);x1=Math.Min(before.Width,x1+pad+1);y1=Math.Min(before.Height,y1+pad+1);
        SetPreviewRegion(new Rect2(x0,y0,x1-x0,y1-y0));
    }

    private static HBoxContainer Row(Node parent)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        return row;
    }

    private static Label Label(Node parent, string text, bool expand = false)
    {
        var label = new Label { Text = text, ClipText = expand, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (expand) label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        parent.AddChild(label);
        return label;
    }

    private static Button Button(Node parent, string text, Action pressed, string hint = "")
    {
        var button = new Button { Text = text, TooltipText = hint, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        button.AddThemeFontSizeOverride("font_size", 15);
        button.CustomMinimumSize=new Vector2(0,36);
        parent.AddChild(button);
        button.Pressed += pressed;
        return button;
    }

    private static RigInpaintCanvas Preview(Node parent, string title)
    {
        var card = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        parent.AddChild(card);
        IAPunkWorkshopTheme.Heading(Label(card, title));
        var canvas = new RigInpaintCanvas { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        card.AddChild(canvas);
        return canvas;
    }

    private void ChoosePng(Action<string> load)
    {
        Node host = placement is null ? this : placement.Canvas;
        NativeFilePicker.Open(host, FileDialog.FileModeEnum.OpenFile, "Selecionar imagem PNG", ["*.png ; Imagem PNG"], files =>
        {
            try { load(files[0]); }
            catch (Exception e) { SetStatus(e.Message, "ff9a88"); }
        }, size: new Vector2I(850, 530));
    }

    internal void LoadMask(string file)
    {
        var imported = RigRaster.Load(file);
        if (imported.Size != before.Size) throw new InvalidDataException("A máscara deve ter as mesmas dimensões do sprite.");
        bool alpha = imported.HasTransparency();
        var weights = new byte[mask.Length];
        for (int i = 0; i < weights.Length; i++)
        {
            int p = 4 * i;
            var rgba = imported.Rgba;
            weights[i] = alpha ? rgba[p + 3] : (byte)((77 * rgba[p] + 150 * rgba[p + 1] + 29 * rgba[p + 2] + 128) >> 8);
        }
        SetMask(weights, alpha ? "Máscara carregada pelo canal alpha." : "Máscara carregada · branco reconstrói e preto preserva.");
    }

    internal void LoadReference(string file) => SetReference(RigRaster.Load(file), Path.GetFileName(file));

    private void SetReference(RigRaster? image, string name)
    {
        reference = image;
        referenceLabel.Text = name.Length > 0 ? name : "Referência opcional";
        referenceLabel.TooltipText = referenceLabel.Text;
        InvalidatePreview();
    }

    private void SetMask(byte[] values, string message)
    {
        if (joint is { } completion)
            for (int i = 0; i < values.Length; i++)
                if (values[i] != 0 && !RigPixels.Bit(completion.Allowed, i)) values[i] = 0;
        mask = values;
        pixels = mask.Count(v => v != 0);
        input.SetMask(mask);
        showMask.ButtonPressed = true;
        InvalidatePreview();
        SetStatus(message, "ead8b4");
    }

    private void Paint(Vector2 from, Vector2 to, bool rightButton)
    {
        if (cancellation is not null) return;
        byte value = erase.ButtonPressed || rightButton ? (byte)0 : (byte)255;
        float r = (float)radius.Value;
        int steps = Math.Max(1, Mathf.CeilToInt(from.DistanceTo(to) / Math.Max(1, r / 2)));
        bool changed = false;
        for (int step = 1; step <= steps; step++)
        {
            var center = from.Lerp(to, step / (float)steps);
            int x0 = Math.Max(0, Mathf.FloorToInt(center.X - r)), x1 = Math.Min(before.Width - 1, Mathf.CeilToInt(center.X + r));
            int y0 = Math.Max(0, Mathf.FloorToInt(center.Y - r)), y1 = Math.Min(before.Height - 1, Mathf.CeilToInt(center.Y + r));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int index = y * before.Width + x;
                byte previous = mask[index];
                if (previous == value || center.DistanceSquaredTo(new Vector2(x + .5f, y + .5f)) > r * r
                    || value != 0 && joint is { } completion && !RigPixels.Bit(completion.Allowed, index)) continue;
                if (previous == 0) pixels++;
                if (value == 0) pixels--;
                mask[index] = value;
                changed = true;
            }
        }
        if (!changed) return;
        showMask.ButtonPressed = true;
        input.MaskChanged();
        InvalidatePreview();
    }

    private void InvalidatePreview()
    {
        if (patch is not null)
        {
            patch = null;
            output.SetSprite(null);
            progress.SetValueNoSignal(0);
            readout = "";
            SetStatus("A entrada mudou. Reconstrua para atualizar a prévia.", "ead8b4");
        }
        RefreshControls();
    }

    private void RefreshControls()
    {
        bool active = cancellation is not null;
        input.Editable = !active;
        prompt.Editable = !active;
        erase.Disabled = active;
        radius.Editable = !active;
        foreach (var b in maskTools.GetChildren().Concat(referenceTools.GetChildren()).OfType<Button>()) b.Disabled = active;
        removeReference.Disabled = active || reference is null;
        generate.Disabled = active || pixels == 0 || string.IsNullOrWhiteSpace(prompt.Text);
        accept.Disabled = active || patch is null;
        cancel.Disabled = !active;
        UpdateMetrics();
    }

    private async void Start()
    {
        if (generate.Disabled) return;
        using var source = new CancellationTokenSource();
        cancellation = source;
        var token = source.Token;
        byte[] weights = (byte[])mask.Clone();
        var styleReference = reference;
        string instruction = prompt.Text.Trim();
        patch = null;
        output.SetSprite(null);
        readout = "";
        clock.Restart();
        lastStage = "Preparando arquivos de entrada";
        SetStatus(lastStage, "67dfe9");
        progress.Indeterminate = true;
        RefreshControls();
        try
        {
            var result = await Task.Run(async () =>
            {
                string folder = RigStore.Folder(project, joint is null ? "inpaint" : "joint-inpaint");
                string image = Path.Combine(folder, "danificado.png"), maskFile = Path.Combine(folder, "mascara.png");
                before.Save(image);
                using var maskImage = Image.CreateFromData(before.Width, before.Height, false, Image.Format.L8, weights);
                if (maskImage.SavePng(maskFile) != Error.Ok) throw new IOException("Não foi possível gravar a máscara.");
                var request = new JsonObject { ["op"] = "pose-rig-inpaint", ["image"] = image, ["mask"] = maskFile, ["text"] = instruction };
                if (joint is not null) request["complete_part"] = true;
                if (styleReference is not null)
                {
                    string file = Path.Combine(folder, "referencia.png");
                    styleReference.Save(file);
                    request["reference"] = file;
                }
                var data = await VideoSpriteBackend.Run(project, request, cancellation: token, details: events.Enqueue);
                token.ThrowIfCancellationRequested();
                var layer = RigRaster.Load(Path.Combine(folder, "reparo-rgba.png"));
                if (layer.Size != before.Size) throw new InvalidDataException("O FLUX retornou um canvas diferente.");
                for (int i = 0; i < weights.Length; i++)
                {
                    byte alpha = layer.Rgba[i * 4 + 3];
                    if (joint is null ? alpha != weights[i] : alpha > weights[i] || alpha != 0 && before.Rgba[i * 4 + 3] != 0)
                        throw new InvalidDataException("A transparência da camada gerada diverge da máscara.");
                }
                return (Layer: layer, Preview: RigPixels.Overlay(before, layer), Data: data);
            }, token);
            token.ThrowIfCancellationRequested();
            if (!IsInstanceValid(this) || !IsInsideTree()) return;
            DrainEvents();
            patch = result.Layer;
            output.SetSprite(result.Preview);
            showMask.ButtonPressed = false;
            progress.SetValueNoSignal(100);
            readout = $"{result.Data["peak_reserved_mib"]} MiB reservados · inferência {result.Data["inference_s"]} s";
            if (joint is not null) readout = $"{result.Data["layer_pixels"]} px novos · " + readout;
            metrics.TooltipText = result.Data["layer"]?.GetValue<string>() ?? "";
            SetStatus("Prévia pronta. Confira o resultado antes de aplicar.", "83dc9b");
        }
        catch (Exception e)
        {
            if (!IsInstanceValid(this) || !IsInsideTree()) return;
            DrainEvents();
            progress.SetValueNoSignal(0);
            if (e is OperationCanceledException) SetStatus("Reconstrução cancelada. A máscara permanece disponível.", "ffd070");
            else SetStatus($"Falha em “{lastStage}” · {e.Message}", "ff9a88");
        }
        finally
        {
            clock.Stop();
            cancellation = null;
            if (IsInstanceValid(this) && IsInsideTree())
            {
                progress.Indeterminate = false;
                RefreshControls();
            }
        }
    }

    private void Apply()
    {
        if (patch is null || cancellation is not null) return;
        try { apply(patch); Close(); }
        catch (Exception e) { SetStatus(e.Message, "ff9a88"); }
    }

    private void SetStatus(string message, string color)
    {
        status.Text = status.TooltipText = message;
        var tint = new Color(color);
        status.AddThemeColorOverride("font_color", tint);
        progress.AddThemeStyleboxOverride("fill", IAPunkTheme.Flat(tint, tint.Darkened(.38f)));
    }

    private void DrainEvents()
    {
        while (events.TryDequeue(out var next))
        {
            lastStage = next["stage"]!.GetValue<string>();
            if (cancellation?.IsCancellationRequested == true) continue;
            if (next["done"]?.GetValue<int>() is int done && next["total"]?.GetValue<int>() is int total && total > 0)
            {
                progress.Indeterminate = false;
                progress.SetValueNoSignal(done * 100d / total);
                SetStatus($"{lastStage} · passo {done}/{total} ({progress.Value:0}%)", "67dfe9");
            }
            else
            {
                progress.Indeterminate = true;
                SetStatus(lastStage, "67dfe9");
            }
        }
    }

    private void UpdateMetrics()
    {
        string text = $"{before.Width} × {before.Height} px · {pixels:N0} pixels na máscara";
        if (clock.ElapsedTicks > 0) text += $" · {clock.Elapsed.TotalSeconds:0.0} s";
        if (readout.Length > 0) text += " · " + readout;
        if (metrics.Text != text) metrics.Text = text;
    }

    public override void _Process(double delta)
    {
        if (cancellation is null) return;
        DrainEvents();
        UpdateMetrics();
    }

    private void Close()
    {
        cancellation?.Cancel();
        Hide();
        if(inlinePanel is not null){inlinePanel.Hide();inlinePanel.QueueFree();}
        if(inlineSettings is not null){inlineSettings.Hide();inlineSettings.QueueFree();}
        placement?.Closed();
        QueueFree();
    }

    public override void _ExitTree() => cancellation?.Cancel();
}
