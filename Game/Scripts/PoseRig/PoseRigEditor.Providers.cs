using Godot;
using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    private string? samSource;
    private RigRaster? samRaster;

    private sealed record SamRun(JsonObject Request, string Engine, string Operation, bool Probe, bool Batch,
        SamFrame[] Frames, RigRaster? Source, RigDocument? Original, Dictionary<string, RigRaster> Assets);

    private sealed class SamFrame(string label, RigSourceLink? link = null)
    {
        internal string Label { get; } = label;
        internal RigSourceLink? Link { get; } = link;
        internal SamState State;
        internal string Stage = "";
        internal string Detail = "";
        internal string? RigFile;
        internal bool Finished => State is SamState.Done or SamState.Cached;
    }

    private sealed record SamResult(RigDocument Document, RigLayers? Cuts, string? File, int MaskCount, bool Cached);

    private void ClearPrompts()
    {
        prompts.Clear();
        promptBox = null;
        if (canvas is not null) RefreshPreview();
    }

    private void SeedMask()
    {
        var document = Require();
        if (Selected is not { } part || part.AssetId is not null || !part.Mask.Any(b => b != 0))
            throw new InvalidOperationException("Escolha uma máscara com pixels do frame original.");
        string folder = RigStore.Folder(ProjectRoot, "guia-sam");
        seedMask = Path.Combine(folder, "mask.png");
        var rgba = new byte[document.Width * document.Height * 4];
        for (int i = 0; i < document.Width * document.Height; i++)
            if (RigPixels.Bit(part.Mask, i))
                for (int channel = 0; channel < 4; channel++) rgba[i * 4 + channel] = 255;
        new RigRaster(document.Width, document.Height, rgba).Save(seedMask);
        Say("Máscara atual usada como guia · adicione pontos para indicar ajustes.");
    }

    private void RunSam(bool probe, bool multiple = false)
    {
        if (job is not null) throw new InvalidOperationException("Aguarde ou cancele a tarefa atual.");
        var request = new JsonObject { ["op"] = "pose-rig-sam", ["probe"] = probe, ["provider"] = provider.Selected == 0 ? "sam31" : "sam3" };
        bool batch = !probe && samMarked.ButtonPressed;
        var original = probe || batch ? null : Require();
        string name = prompt.Text.Trim();
        if (!probe)
        {
            if (batch && !multiple && (name.Length == 0 || prompts.Count > 0 || promptBox is not null || seedMask is not null))
                throw new InvalidOperationException("No lote, use um texto em inglês. Limpe os pontos e a caixa e retire a máscara guia, que pertencem a um só frame.");
            if (!multiple && name.Length == 0 && prompts.Count == 0 && promptBox is null && seedMask is null)
                throw new InvalidOperationException("Informe um termo, ponto, caixa ou máscara guia.");
            if (multiple)
            {
                request["prompts"] = new JsonArray("head", "torso", "left arm", "right arm", "left leg", "right leg");
            }
            else
            {
                request["text"] = name;
                request["points"] = new JsonArray(prompts.Select(p => (JsonNode)new JsonArray(p.Point.X, p.Point.Y, p.Positive)).ToArray());
                if (promptBox is { } box) request["box"] = new JsonArray(box.Position.X, box.Position.Y, box.End.X, box.End.Y);
                if (seedMask is not null) request["seed"] = seedMask;
            }
        }

        var frames = batch ? ReadMarked?.Invoke().Select(f =>
            new SamFrame($"{f.Slot + 1} ← {f.Link.SourceIndex + 1}", f.Link)).ToArray() ?? []
            : [new SamFrame(probe ? "Diagnóstico" : "Frame do rig")];
        if (frames.Length == 0) throw new InvalidOperationException("Marque ✓ nas miniaturas dos frames em SUA SEQUÊNCIA.");
        string operation = probe ? "Verificar motor local" : multiple ? "Identificar seis partes" : "Identificar parte";
        StartSam(new(request, provider.GetItemText(provider.Selected), operation, probe, batch, frames,
            original is null ? null : source, original, original is null ? [] : new(assets)));
    }

    private void StartSam(SamRun run)
    {
        if (job is not null) throw new InvalidOperationException("Aguarde ou cancele a tarefa atual.");
        if (run.Original is not null && !ReferenceEquals(run.Original, Document))
            throw new InvalidOperationException("O rig foi editado. Inicie uma nova identificação para usar o estado atual.");

        ShowSamRun(run);
        SamResult? activeResult = null;
        JsonObject? diagnostic = null;
        string project = ProjectRoot;
        _ = RunJob(async token =>
        {
            for (int i = 0; i < run.Frames.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var frame = run.Frames[i];
                if (frame.Finished) continue;
                samActive = i;
                frame.State = SamState.Running;
                frame.Detail = "";
                SetSamStage(run.Probe ? "Iniciando diagnóstico" : "Preparando o PNG do frame");
                UpdateSamFrame(i);
                try
                {
                    var input = (JsonObject)run.Request.DeepClone();
                    RigRaster? image = run.Source;
                    if (!run.Probe)
                    {
                        if (image is null)
                            image = await Task.Run(() => RigRaster.Load(frame.Link!.File), token);
                        string? prepared = run.Batch || !ReferenceEquals(image, samRaster) ? null : samSource;
                        if (prepared is null)
                        {
                            prepared = await Task.Run(() =>
                            {
                                var path = Path.Combine(RigStore.Folder(project, "origem-sam"), "source.png");
                                image.Save(path);
                                return path;
                            }, token);
                            if (!run.Batch) { samRaster = image; samSource = prepared; }
                        }
                        input["image"] = prepared;
                    }
                    token.ThrowIfCancellationRequested();
                    SetSamStage("Iniciando o worker local");
                    var events = samEvents = new ConcurrentQueue<JsonObject>();
                    var response = await VideoSpriteBackend.Run(project, input, cancellation: token, details: events.Enqueue);
                    DrainSamEvents();
                    token.ThrowIfCancellationRequested();
                    if (run.Probe)
                    {
                        diagnostic = response;
                        break;
                    }
                    SetSamStage("Preparando camadas");
                    var result = await Task.Run(() => PrepareSamMasks(run, frame, image!, response, token), token);
                    if (run.Batch) CompleteSamFrame(frame, result);
                    else activeResult = result;
                }
                catch (Exception error) when (run.Batch && error is not OperationCanceledException)
                {
                    DrainSamEvents();
                    MarkSamFailure(frame, error);
                }
            }
        }, $"{run.Engine} · {run.Operation}", () =>
        {
            if (diagnostic is not null)
            {
                bool ready = diagnostic["can_start"]?.GetValue<bool>() == true;
                EndSam(ready ? SamState.Done : SamState.Attention, ready
                    ? $"Motor disponível · {diagnostic["device"]} · Python {diagnostic["python"]} · PyTorch {diagnostic["torch"]}"
                    : $"VRAM disponível para o processo: {diagnostic["allocator_budget_mib"]} MiB. Aguarde a GPU ficar livre.");
            }
            else if (activeResult is not null)
            {
                SetSamStage("Aplicando as camadas ao rig");
                Commit(activeResult.Document, preparedCuts: activeResult.Cuts);
                Select(activeResult.Document.Parts[^1].Id);
                ChooseTool(RigTool.Paint);
                CompleteSamFrame(run.Frames[0], activeResult);
                EndSam(run.Frames[0].State, run.Frames[0].Detail);
            }
            else
            {
                var failed = run.Frames.FirstOrDefault(f => f.State == SamState.Failed);
                bool allCached = run.Frames.All(f => f.State == SamState.Cached);
                EndSam(failed is not null ? SamState.Failed : allCached ? SamState.Cached : SamState.Done,
                    failed is not null ? failed.Detail : allCached ? "RESULTADO RECUPERADO DO CACHE · rigs salvos" : "Lote concluído · selecione um frame para abrir o rig.");
            }
        }, StopSam, samCancel);
    }

    private SamResult PrepareSamMasks(SamRun run, SamFrame frame, RigRaster image, JsonObject response, CancellationToken token)
    {
        var masks = response["masks"]!.AsArray();
        if (masks.Count == 0)
            throw new InvalidDataException("O SAM não encontrou uma parte com confiança suficiente. Tente um termo mais específico, pontos ou uma caixa no frame individual.");
        var document = run.Original ?? RigDocument.Create(image, RigStore.Hash(image), frame.Link!.Origin);
        if (document.Parts.Length + masks.Count > 64)
            throw new InvalidOperationException("O rig comporta até 64 camadas. Libere espaço antes de identificar mais partes.");
        var parts = ReadMaskParts(image, masks.Select(m => (m!["file"]!.GetValue<string>(), m["name"]!.GetValue<string>())), false, token);
        var next = document with { Parts = [..document.Parts, ..parts] };
        token.ThrowIfCancellationRequested();
        string? path = run.Batch ? RigStore.Save(ProjectRoot, next, image, run.Assets) : null;
        var cut = run.Batch ? null : RigPixels.Cut(next, image, run.Assets);
        return new(next, cut, path, masks.Count, response["cached"]?.GetValue<bool>() == true);
    }

    private void ImportMask(bool luminance)
    {
        Require();
        string name = Names[Math.Max(0, presets.Selected)].Display;
        Choose(["*.png ; Máscara PNG"], file => AddMasks([(file, presets.Selected > 0 ? name : Path.GetFileNameWithoutExtension(file))], luminance));
    }

    private void AddMasks(IEnumerable<(string File, string Name)> inputs, bool luminance)
    {
        var document = Require();
        var appended = ReadMaskParts(source!, inputs, luminance);
        Commit(document with { Parts = [..document.Parts, ..appended] });
        if (appended.Count > 0) Select(appended[^1].Id);
        ChooseTool(RigTool.Paint);
        Say("Máscaras importadas. Ajuste os limites, os pivôs e a ordem antes de animar.");
    }

    private static List<RigPart> ReadMaskParts(RigRaster original, IEnumerable<(string File, string Name)> inputs,
        bool luminance, CancellationToken token = default)
    {
        var appended = new List<RigPart>();
        var sourceAlpha = RigPixels.Mask(original);
        foreach (var (file, name) in inputs)
        {
            token.ThrowIfCancellationRequested();
            var image = RigRaster.Load(file);
            if (image.Size != original.Size) throw new InvalidDataException("A máscara precisa ter as dimensões do sprite.");
            var mask = RigPixels.Mask(image, luminance);
            for (int i = 0; i < mask.Length; i++) mask[i] &= sourceAlpha[i];
            if (!mask.Any(b => b != 0)) throw new InvalidDataException("A máscara não contém pixels visíveis do sprite.");
            var rect = RigPixels.SubjectBounds(original, mask);
            var part = RigPart.Create(Abbreviate(name), (Vector2)rect.Position + (Vector2)rect.Size / 2, mask);
            appended.Add(part);
        }
        return appended;
    }

    private void ImportAligned(string[] files)
    {
        var inputs = files.Order(StringComparer.OrdinalIgnoreCase)
            .Select(f => new RigLayerInput(f, Path.GetFileNameWithoutExtension(f), Vector2I.Zero));
        ImportLayers(inputs, true);
    }

    private void ImportParts(string path)
    {
        var d = Require();
        if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("O manifesto de camadas excede 1 MiB.");
        var data = JsonNode.Parse(File.ReadAllText(path))?.AsObject() ?? throw new InvalidDataException("Manifesto inválido.");
        if (data["canvas"]?["w"]?.GetValue<int>() != d.Width || data["canvas"]?["h"]?.GetValue<int>() != d.Height
            || data["draw_order"]?.ToString() != "back_to_front")
            throw new InvalidDataException("O parts.json precisa usar o mesmo canvas do sprite e ordem back_to_front.");
        var list = data["parts"]?.AsArray() ?? throw new InvalidDataException("O manifesto não tem camadas.");
        if (list.Count > 64 - d.Parts.Length) throw new InvalidDataException("O manifesto ultrapassa a capacidade de camadas do rig.");
        string root = Path.GetDirectoryName(path)!;
        var inputs = new SortedDictionary<int, RigLayerInput>();
        foreach (var item in list)
        {
            string name = item?["name"]?.GetValue<string>() ?? "";
            string file = item?["file"]?.GetValue<string>() ?? "";
            if (!RigDocument.ValidName(name) || file != Path.GetFileName(file) || !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Nome ou arquivo inválido no parts.json.");
            string png = Path.Combine(root, file);
            var offset = Vector2I.Zero;
            if (!File.Exists(png))
            {
                png = Path.Combine(root, "cropped", file);
                offset = new Vector2I(item!["x"]!.GetValue<int>(), item["y"]!.GetValue<int>());
            }
            Vector2? pivot = item!["pivot_guess"]?.AsArray() is { Count: 2 } xy ? new Vector2(xy[0]!.GetValue<float>(), xy[1]!.GetValue<float>()) : null;
            if (!inputs.TryAdd(item["z"]!.GetValue<int>(), new(png, name, offset, pivot)))
                throw new InvalidDataException("Ordem de desenho repetida no manifesto.");
        }
        ImportLayers(inputs.Values, false);
    }

    private void ImportLayers(IEnumerable<RigLayerInput> inputs, bool requireAligned)
    {
        if (job is not null) throw new InvalidOperationException("Aguarde ou cancele a tarefa atual.");
        var d = Require();
        var appended = new List<RigPart>();
        var incoming = new Dictionary<string, RigRaster>();
        foreach (var input in inputs)
        {
            if (appended.Count + d.Parts.Length >= 64) throw new InvalidDataException("O rig já atingiu a capacidade de camadas.");
            var image = RigRaster.Load(input.File);
            if (requireAligned && image.Size != source!.Size)
                throw new InvalidDataException("Os PNGs alinhados devem ter o mesmo canvas do sprite.");
            image = RigStore.AlignLayer(image, source!.Size, input.Offset);
            var mask = RigPixels.Mask(image);
            if (!mask.Any(b => b != 0)) continue;
            if (!Enumerable.Range(0, image.Width * image.Height).Any(i => image.Rgba[i * 4 + 3] < 255))
                throw new InvalidDataException("Use PNGs de camadas com transparência.");
            string id = Guid.NewGuid().ToString("N");
            var pivot = input.Pivot ?? (Vector2)source.Size / 2;
            var part = RigPart.Create(Abbreviate(input.Name), pivot, mask, id) with { ClaimsOriginal = true };
            incoming[id] = image;
            appended.Add(part);
        }
        if (appended.Count == 0) throw new InvalidDataException("Nenhuma camada possui pixels visíveis.");
        var next = d with { Parts = [..d.Parts, ..appended] };
        next.Validate();
        foreach (var (id, image) in incoming) assets[id] = image;
        Commit(next);
        Select(appended[^1].Id);
        ChooseTool(RigTool.Move);
        Say($"{appended.Count} camadas importadas em ordem. Confira as partes reconstruídas e os pivôs.");
    }
}
