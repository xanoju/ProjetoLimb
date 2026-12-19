using Godot;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    private Vector2 PartSize => Selected is { } p && layers?.Parts.TryGetValue(p.Id, out var cut) == true
        ? cut.Bounds.Size : Vector2.One;
    private bool opaqueSource, gesturePreview;
    private sealed record InstanceRigState(
        RigHistory History,
        RigDocument? Saved,
        RigRaster Source,
        Dictionary<string, RigRaster> Assets,
        RigSourceLink Link,
        string? Selection
    );

    private readonly Dictionary<string, InstanceRigState> instanceRigs = [];
    private string? lastRigPath;

    private void LoadSelected()
    {
        var link = ReadSelected?.Invoke() ?? throw new InvalidOperationException("Selecione um frame em SUA SEQUÊNCIA.");
        Switch(() => {
            lastRigPath = null;
            var image = RigRaster.Load(link.File);
            SetDocument(RigDocument.Create(image, RigStore.Hash(image), link.Origin), image, [], link);
            Say(opaqueSource
                ? "Este frame tem fundo. Use Recortar fundo · IA e carregue o frame recortado de volta nesta aba."
                : $"Frame carregado · {image.Width} × {image.Height} px. Recorte uma parte ou identifique-a com SAM.");
        });
    }

    internal void LoadSingleImageIntoWorkspace()
    {
        LoadSelected();
        if (!ContextualLayout || Document is null) return;
        SetWorkspaceStage(1);
        SetWorkspaceParts(true);
        Say(opaqueSource
            ? "Imagem carregada · use SAM 3.1 (Identificar parte) ou mude para Fundo para recortar o fundo."
            : $"Imagem carregada · {Document.Width} × {Document.Height} px. Use SAM 3.1 ou recorte partes.");
    }

    internal void SyncSelectedInstance()
    {
        if (job is not null || ReadSelected is null) return;
        try
        {
            var link = ReadSelected.Invoke();
            if (link is null || !File.Exists(link.File)) return;
            SyncSpriteSizeFromStudio();

            // Do not overwrite an explicitly opened standalone .json rig when navigating stages.
            if (sourceLink is null && lastRigPath is not null) return;

            if (instanceRigs.Values.FirstOrDefault() is { } first
                && (first.Link.Session != link.Session || first.Link.Generation != link.Generation))
            {
                instanceRigs.Clear();
            }

            if (sourceLink is not null && !string.Equals(sourceLink.Instance, link.Instance, StringComparison.Ordinal))
            {
                if (history is not null && source is not null)
                    instanceRigs[sourceLink.Instance] = new(history, saved, source, new(assets), sourceLink, selection);

                if (instanceRigs.TryGetValue(link.Instance, out var cached))
                {
                    bool updatedFile = !string.Equals(cached.Link.File, link.File, StringComparison.OrdinalIgnoreCase);
                    bool canUpgradeSource = updatedFile && (cached.History.Current.Parts.Length == 0 || !cached.Source.HasTransparency());
                    if (!canUpgradeSource)
                    {
                        RestoreInstanceState(cached, link);
                        Say($"Sprite {link.SourceIndex + 1} restaurado · {cached.History.Current.Parts.Length} parte(s).");
                        return;
                    }
                }

                lastRigPath = null;
                var nextImg = RigRaster.Load(link.File);
                SetDocument(RigDocument.Create(nextImg, RigStore.Hash(nextImg), link.Origin), nextImg, [], link);
                Say(opaqueSource
                    ? $"Sprite {link.SourceIndex + 1} carregado (com fundo). Use Fundo para remover o background."
                    : $"Sprite {link.SourceIndex + 1} sem fundo carregado · {nextImg.Width} × {nextImg.Height} px.");
                return;
            }

            if (Document is null)
            {
                lastRigPath = null;
                var img = RigRaster.Load(link.File);
                SetDocument(RigDocument.Create(img, RigStore.Hash(img), link.Origin), img, [], link);
                Say(opaqueSource
                    ? $"Sprite {link.SourceIndex + 1} carregado (com fundo). Use Fundo para remover o background."
                    : $"Sprite sem fundo carregado · {img.Width} × {img.Height} px. O SAM e o manequim agora usam a imagem recortada.");
                return;
            }

            bool fileChanged = sourceLink is not null && !string.Equals(link.File, sourceLink.File, StringComparison.OrdinalIgnoreCase);
            if (fileChanged && (opaqueSource || Document.Parts.Length == 0))
            {
                var updated = RigRaster.Load(link.File);
                if (!opaqueSource || updated.HasTransparency())
                {
                    lastRigPath = null;
                    SetDocument(RigDocument.Create(updated, RigStore.Hash(updated), link.Origin), updated, [], link);
                    Say($"Sprite sem fundo atualizado · {updated.Width} × {updated.Height} px.");
                }
            }
        }
        catch { }
    }

    internal void RefreshSourceIfBackgroundRemoved() => SyncSelectedInstance();

    private void RestoreInstanceState(InstanceRigState state, RigSourceLink link)
    {
        lastRigPath = null;
        source = state.Source;
        assets = new(state.Assets);
        sourceLink = link;
        opaqueSource = !state.Source.HasTransparency();
        history = state.History;
        saved = state.Saved;
        work = null;
        selection = state.Selection;
        layers = RigPixels.Cut(state.History.Current, state.Source, state.Assets);
        time = 0;
        preview = playing = false;
        stampSource = null;
        canvas.StampSource = null;
        seedMask = null;
        ClearPrompts();
        compare.SetPressedNoSignal(false);
        canvas.Compare = false;
        ChooseTool(RigTool.Select);
        Refresh(true);
    }

    private void Switch(Action action)
    {
        if (job is not null) throw new InvalidOperationException("Aguarde ou cancele a tarefa atual.");
        if (history is not null && !ReferenceEquals(saved, history.Current))
            Confirm("O rig atual tem edições. Salve uma cópia primeiro se quiser guardá-las. Carregar outro rig agora?", action);
        else action();
    }

    private void SetDocument(RigDocument document, RigRaster image, Dictionary<string, RigRaster> pixels, RigSourceLink? link)
    {
        var cut = RigPixels.Cut(document, image, pixels);
        source = image; assets = pixels; sourceLink = link;
        opaqueSource = !image.HasTransparency();
        history = new RigHistory(document); saved = document;
        work = null; selection = document.Parts.LastOrDefault()?.Id;
        layers = cut;
        time = 0; preview = playing = false;
        stampSource = null; canvas.StampSource = null;
        seedMask = null;
        ClearPrompts();
        compare.SetPressedNoSignal(false);
        canvas.Compare = false;
        ChooseTool(RigTool.Select);
        Refresh(true);
    }

    internal void OpenExisting(string path) => Guard(() => OpenRig(path));

    private void OpenRig(string path)
    {
        var data = RigStore.Load(path);
        lastRigPath = path;
        SetDocument(data.Document, data.Source, data.Assets, null);
        Say("Rig reaberto · máscaras, poses, timeline e hierarquia recuperadas.");
    }

    private void ReopenLast()
    {
        if (lastRigPath is { } path) Switch(() => OpenRig(path));
    }

    private void Save()
    {
        var document = Require();
        string path = RigStore.Save(ProjectRoot, document, source!, assets);
        lastRigPath = path;
        saved = history!.Current;
        Refresh(false);
        Say($"Rig salvo como cópia · {path}");
    }

    private RigDocument Require() => history?.Current ?? throw new InvalidOperationException("Carregue um frame da sequência primeiro.");

    private bool Editable(out RigPart part)
    {
        part = Selected!;
        return job is null && part is not null && !part.Locked;
    }

    private static bool SameCuts(RigDocument before, RigDocument after)
    {
        if (before.ShowBase != after.ShowBase || !ReferenceEquals(before.BaseExclusions, after.BaseExclusions)
            || before.Parts.Length != after.Parts.Length) return false;
        for (int i = 0; i < before.Parts.Length; i++)
        {
            var a = before.Parts[i]; var b = after.Parts[i];
            if (a.Id != b.Id || a.AssetId != b.AssetId || a.CompletionAssetId != b.CompletionAssetId
                || a.ClaimsOriginal != b.ClaimsOriginal || !ReferenceEquals(a.Mask, b.Mask)) return false;
        }
        return true;
    }

    private void Commit(RigDocument next, bool full = true, RigLayers? preparedCuts = null)
    {
        if (job is not null) throw new InvalidOperationException("Aguarde ou cancele a tarefa atual.");
        var before = Require();
        if (ReferenceEquals(before, next)) return;
        next.Validate();
        var cut = preparedCuts ?? (SameCuts(before, next) ? layers : RigPixels.Cut(next, source!, assets));
        history!.Commit(next);
        if (assets.Count > 0)
        {
            var retained = history.AssetIds.ToHashSet();
            foreach (string id in assets.Keys.Where(id => !retained.Contains(id)).ToArray()) assets.Remove(id);
        }
        layers = cut;
        playing = preview = false;
        work = null;
        time = Math.Min(time, next.DurationMs);
        Refresh(full);
    }

    private void Edit(Func<RigDocument, RigDocument> edit)
    {
        if (history is not null) Commit(edit(history.Current));
    }

    private void ApplyHistory(bool backward)
    {
        if (job is not null || history is null) return;
        var before = history.Current;
        if (backward) history.Undo();
        else history.Redo();
        if (!SameCuts(before, history.Current)) layers = RigPixels.Cut(history.Current, source!, assets);
        work = null; playing = preview = false;
        time = Math.Min(time, history.Current.DurationMs);
        if (!history.Current.Parts.Any(p => p.Id == selection)) selection = history.Current.Parts.LastOrDefault()?.Id;
        Refresh(true);
    }

    private void Undo() => ApplyHistory(true);
    private void Redo() => ApplyHistory(false);

    private void Select(string? id)
    {
        selection = id;
        Refresh(true);
    }

    private void ChooseTool(RigTool value)
    {
        tools.Select((int)value);
        SetTool(value);
    }

    private void SetTool(RigTool value)
    {
        if (canvas is null) return;
        canvas.CancelDrag();
        if (canvas.Compare)
        {
            compare.SetPressedNoSignal(false);
            canvas.Compare = false;
        }
        canvas.Tool = value;
        Refresh(false);
    }

    private void UseQuickTool(RigTool tool)
    {
        Require();
        if (tool is RigTool.Rectangle or RigTool.Paint or RigTool.Erase)
        {
            controlPages.CurrentTab = 0;
            if (tool == RigTool.Rectangle && Selected is null)
            {
                AddPart();
                return;
            }
        }
        else if (tool is RigTool.Move or RigTool.Rotate or RigTool.Resize or RigTool.Pivot)
            controlPages.CurrentTab = 1;
        ChooseTool(tool);
    }

    private void AddPart()
    {
        var document = Require();
        string name = Names[Math.Max(0, presets.Selected)].Display;
        if (presets.Selected == 0) name = $"Camada {document.Parts.Length + 1}";
        var part = RigPart.Create(name, (Vector2)source!.Size / 2, new byte[RigPixels.MaskBytes(source.Width * source.Height)]);
        Commit(document with { Parts = [..document.Parts, part] });
        Select(part.Id);
        ChooseTool(RigTool.Rectangle);
        Say("Arraste um retângulo em torno da parte. Refine depois com o pincel.");
    }

    private void Rename()
    {
        if (!Editable(out var part)) return;
        string name = partName.Text.Trim(), group = groupName.Text.Trim();
        if (!RigDocument.ValidName(name)) throw new InvalidDataException("Preencha o nome da camada.");
        ChangePart(part with { Name = name, Group = group });
    }

    private void GroupVisibility()
    {
        if (Selected is not { Group.Length: > 0 } part) throw new InvalidOperationException("Defina um grupo na camada.");
        bool visible = !part.Visible;
        Edit(d => d with { Parts = d.Parts.Select(p => p.Group == part.Group && !p.Locked ? p with { Visible = visible } : p).ToArray() });
    }

    private void Order(int step)
    {
        if (!Editable(out var part)) return;
        var document = Require();
        int from = Array.IndexOf(document.Parts, part), to = from + step;
        if (to < 0 || to >= document.Parts.Length || document.Parts[to].Locked) return;
        var parts = (RigPart[])document.Parts.Clone();
        (parts[from], parts[to]) = (parts[to], parts[from]);
        Commit(document with { Parts = parts });
    }

    private void Delete()
    {
        if (!Editable(out var part)) return;
        Commit(Require().Remove(part.Id));
        Select(Require().Parts.LastOrDefault()?.Id);
    }

    private void Duplicate()
    {
        if (job is not null) throw new InvalidOperationException("Aguarde ou cancele a tarefa atual.");
        if (Selected is not { } part || layers is null || !layers.Parts.TryGetValue(part.Id, out var cut))
            throw new InvalidOperationException("Escolha uma camada com pixels para duplicar.");
        var document = Require();
        var raster = RigPixels.Materialize(cut, document.Width, document.Height);
        string asset = Guid.NewGuid().ToString("N");
        var copy = part with { Id = Guid.NewGuid().ToString("N"), Name = Abbreviate(part.Name + " · cópia"), AssetId = asset,
            Mask = RigPixels.Mask(raster), Locked = false, ClaimsOriginal = false, CompletionAssetId = null };
        assets.Add(asset, raster);
        Commit(document with { Parts = [..document.Parts, copy] });
        Select(copy.Id);
    }

    private void Merge()
    {
        if (!Editable(out var part)) return;
        var document = Require();
        int index = Array.IndexOf(document.Parts, part);
        if (index == 0) throw new InvalidOperationException("Não há camada abaixo.");
        var below = document.Parts[index - 1];
        if (below.Locked || !below.Visible || !part.Visible || below.ParentId != part.ParentId || part.AssetId != below.AssetId
            || part.ClaimsOriginal != below.ClaimsOriginal || part.Transform.Opacity != below.Transform.Opacity
            || !part.Transform.Matrix.IsEqualApprox(below.Transform.Matrix) || !part.Rest.Matrix.IsEqualApprox(below.Rest.Matrix)
            || document.Parts.Any(p => p.ParentId == part.Id)
            || document.Poses.Any(p => p.Parts.ContainsKey(part.Id)) || document.Keys.Any(k => k.Parts.ContainsKey(part.Id)))
            throw new InvalidOperationException("Para combinar, use camadas visíveis da mesma origem, com pai e transformação iguais, sem filhos ou chaves na camada superior.");
        var mask = (byte[])below.Mask.Clone();
        for (int i = 0; i < mask.Length; i++) mask[i] |= part.Mask[i];
        if (part.CompletionAssetId is not null || below.CompletionAssetId is not null)
            throw new InvalidOperationException("Desfaça ou remova a reconstrução antes de combinar essas camadas.");
        Commit(document.Remove(part.Id).Update(below with { Mask = mask }));
        Select(below.Id);
    }

    private void ChangePart(RigPart part, bool full = true)
    {
        var document = Require();
        var previous = document.Parts.First(p => p.Id == part.Id);
        bool recut = !ReferenceEquals(previous.Mask, part.Mask) && !previous.Mask.AsSpan().SequenceEqual(part.Mask);
        Commit(document.Update(recut ? part with { CompletionAssetId = null } : part), full);
        if (recut && previous.CompletionAssetId is not null)
            Say("Recorte atualizado. Use Completar articulações · IA para revisar a nova máscara.");
    }
    private RigRaster PixelsOf(RigPart part) => part.AssetId is { } id ? assets[id] : source!;

    private void Edge(bool expand)
    {
        if (Editable(out var part)) ChangePart(part with { Mask = RigPixels.AdjustEdge(part.Mask, PixelsOf(part), expand) });
    }

    private void CleanDust()
    {
        if (Editable(out var part)) ChangePart(part with { Mask = RigPixels.RemoveDust(part.Mask, source!.Width, source.Height, 8) });
    }

    private static string Abbreviate(string name) => name.Length <= 80 ? name : name[..80];

    private void Change(Func<PartTransform, PartTransform> change)
    {
        if (!Editable(out var part)) return;
        var document = EditAtCursor();
        part = document.Parts.First(p => p.Id == part.Id);
        var next = change(part.Transform);
        if (next != part.Transform) Commit(document.Update(part with { Transform = next }), false);
    }

    private void SetPartScale(bool horizontal, float value)
    {
        Change(t => {
            float a = horizontal ? t.ScaleX : t.ScaleY;
            float b = horizontal ? t.ScaleY : t.ScaleX;
            value = Math.Clamp(value, .01f, 64);
            if (proportional.ButtonPressed)
            {
                float factor = Math.Clamp(value / a, .01f / Math.Min(a, b), 64 / Math.Max(a, b));
                return t with { ScaleX = Math.Clamp(t.ScaleX * factor, .01f, 64), ScaleY = Math.Clamp(t.ScaleY * factor, .01f, 64) };
            }
            return horizontal ? t with { ScaleX = value } : t with { ScaleY = value };
        });
    }

    private static PartTransform Repivot(PartTransform transform, Vector2 pivot) =>
        transform with { Pivot = new RigPoint(pivot), Offset = new RigPoint(transform.Matrix * pivot - pivot) };

    private RigDocument EditAtCursor()
    {
        var document = Require();
        if (preview) document = document.Apply(document.Sample(time));
        preview = playing = false;
        return document;
    }

    private void Begin(Vector2 position) => Guard(() => BeginGesture(position));

    private void BeginGesture(Vector2 position)
    {
        if (job is not null || history is null) return;
        gestureTool = canvas.Tool;
        gestureStart = lastStroke = position;
        if (canvas.MaskView)
        {
            if (gestureTool is RigTool.Positive or RigTool.Negative)
            {
                if (prompts.Count < 24) prompts.Add((position, gestureTool == RigTool.Positive));
                RefreshPreview();
                return;
            }
            if (gestureTool is RigTool.SamBox or RigTool.Stamp) return;
            if (Selected is { Locked: true }) return;
            gesturePart = Selected;
            if (gesturePart is null && gestureTool is RigTool.Paint or RigTool.Rectangle or RigTool.Split) return;
            if (gesturePart is not null && gestureTool is RigTool.Paint or RigTool.Erase or RigTool.Restore)
                brushMask = (byte[])gesturePart.Mask.Clone();
            else if (gestureTool is RigTool.Erase or RigTool.Restore)
                brushMask = (byte[]?)Require().BaseExclusions?.Clone() ?? new byte[RigPixels.MaskBytes(source!.Width * source.Height)];
            else brushMask = new byte[RigPixels.MaskBytes(source!.Width * source.Height)];
            if (gestureTool != RigTool.Rectangle) PaintTo(position);
            return;
        }

        if (gestureTool == RigTool.Select)
        {
            Select(canvas.Hit(position));
            return;
        }
        if (Selected is null) Select(canvas.Hit(position));
        if (!Editable(out var part) || !canvas.OnGestureTarget(position, part)) return;
        gesturePreview = preview;
        var document = Require();
        work = preview ? document.Apply(document.Sample(time)) : document;
        gesturePart = work.Parts.First(p => p.Id == part.Id);
        startParent = canvas.ParentPoint(gesturePart, position);
        pivotParent = gesturePart.Transform.Pivot.Vector + gesturePart.Transform.Offset.Vector;
        startInverse = gesturePart.Transform.Matrix.AffineInverse();
    }

    private void Drag(Vector2 position) => Guard(() => {
        if (brushMask is not null && gestureTool != RigTool.Rectangle) PaintTo(position);
        else if (work is not null && gesturePart is { } part) DragTransform(part, position);
    });

    private void DragTransform(RigPart part, Vector2 position)
    {
        var at = canvas.ParentPoint(part, position);
        var before = part.Transform;
        var next = before;
        if (gestureTool == RigTool.Move) next = before with { Offset = new RigPoint(before.Offset.Vector + at - startParent) };
        else if (gestureTool == RigTool.Pivot) next = Repivot(before, startInverse * at);
        else if (gestureTool == RigTool.Rotate && (startParent - pivotParent).LengthSquared() > 1)
            next = before with { Rotation = before.Rotation + Mathf.RadToDeg((startParent - pivotParent).AngleTo(at - pivotParent)) };
        else if (gestureTool == RigTool.Resize)
        {
            var from = startInverse * startParent - before.Pivot.Vector;
            var to = startInverse * at - before.Pivot.Vector;
            float ratio = from.LengthSquared() > .01f ? to.Length() / from.Length() : 1;
            float rx = !proportional.ButtonPressed && MathF.Abs(from.X) > 2 ? MathF.Abs(to.X / from.X) : ratio;
            float ry = !proportional.ButtonPressed && MathF.Abs(from.Y) > 2 ? MathF.Abs(to.Y / from.Y) : ratio;
            next = before with { ScaleX = Math.Clamp(before.ScaleX * rx, .01f, 64), ScaleY = Math.Clamp(before.ScaleY * ry, .01f, 64) };
        }
        if (!next.IsValid) return;
        preview = playing = false;
        work = work!.Update(part with { Transform = next });
        Refresh(false);
    }

    private void PaintTo(Vector2 position)
    {
        var image = gesturePart is null ? source! : PixelsOf(gesturePart);
        float distance = lastStroke.DistanceTo(position);
        int steps = Math.Max(1, Mathf.CeilToInt(distance / Math.Max(1, canvas.BrushRadius * .45f)));
        bool include = gesturePart is null ? gestureTool == RigTool.Erase : gestureTool != RigTool.Erase;
        for (int i = 1; i <= steps; i++)
            RigPixels.Brush(brushMask!, lastStroke.Lerp(position, i / (float)steps), canvas.BrushRadius, include, image,
                gestureTool == RigTool.Split ? gesturePart?.Mask : null);
        lastStroke = position;
    }

    private void Finish(Vector2 position) => Guard(() => {
        if (history is null || job is not null) { CancelGesture(); return; }
        try
        {
            if (gestureTool == RigTool.SamBox)
            {
                var box = Rectangle(gestureStart, position);
                if (box.Size.X >= 2 && box.Size.Y >= 2) promptBox = box;
                RefreshPreview();
            }
            else if (gestureTool == RigTool.Stamp) Stamp(position);
            else if (brushMask is not null) FinishMask(position);
            else if (work is not null && gesturePart is { } part)
            {
                if (gestureTool != RigTool.Pivot && position.DistanceSquaredTo(gestureStart) < .0001f)
                {
                    preview = gesturePreview;
                    return;
                }
                DragTransform(part, position);
                if (work!.Parts.First(p => p.Id == part.Id).Transform != part.Transform) Commit(work, false);
            }
        }
        finally
        {
            work = null; brushMask = null; gesturePart = null;
            Refresh(false);
        }
    });

    private Rect2 Rectangle(Vector2 from, Vector2 to) =>
        new Rect2(from, to - from).Abs().Intersection(new Rect2(Vector2.Zero, source!.Size));

    private void FinishMask(Vector2 position)
    {
        var document = Require();
        var mask = brushMask!;
        var part = gesturePart;
        if (gestureTool == RigTool.Rectangle && part is not null)
        {
            var image = PixelsOf(part);
            var rect = Rectangle(gestureStart, position);
            if (!rect.HasArea()) return;
            for (int y = Mathf.FloorToInt(rect.Position.Y); y < Mathf.CeilToInt(rect.End.Y); y++)
            for (int x = Mathf.FloorToInt(rect.Position.X); x < Mathf.CeilToInt(rect.End.X); x++)
            {
                int i = y * image.Width + x;
                if (image.Rgba[i * 4 + 3] > 0) RigPixels.Bit(mask, i, true);
            }
            var rest = PartTransform.At(rect.GetCenter());
            if (!part.Mask.Any(b => b != 0)) part = part with { Rest = rest, Transform = rest };
        }
        else PaintTo(position);

        if (part is null) Commit(document with { BaseExclusions = mask });
        else if (gestureTool == RigTool.Split)
        {
            if (!mask.Any(b => b != 0)) return;
            var remaining = (byte[])part.Mask.Clone();
            for (int i = 0; i < mask.Length; i++) remaining[i] &= unchecked((byte)~mask[i]);
            var split = part with { Id = Guid.NewGuid().ToString("N"), Name = Abbreviate(part.Name + " · parte"), Mask = mask, CompletionAssetId = null };
            var updated = document.Update(part with { Mask = remaining, CompletionAssetId = null });
            int index = Array.FindIndex(updated.Parts, p => p.Id == part.Id) + 1;
            Commit(updated with
            {
                Parts = [..updated.Parts[..index], split, ..updated.Parts[index..]],
                Poses = document.Poses.Select(p => p with { Parts = SplitTransforms(p.Parts, part.Id, split.Id) }).ToArray(),
                Keys = document.Keys.Select(k => k with { Parts = SplitTransforms(k.Parts, part.Id, split.Id) }).ToArray()
            });
            Select(split.Id);
        }
        else ChangePart(part with { Mask = mask });
    }

    private static Dictionary<string, PartTransform> SplitTransforms(Dictionary<string, PartTransform> source, string from, string to)
    {
        if (!source.TryGetValue(from, out var t)) return source;
        return new Dictionary<string, PartTransform>(source) { [to] = t };
    }

    private void Stamp(Vector2 position)
    {
        if (stampSource is not { } origin)
        {
            stampSource = canvas.StampSource = position;
            Say("Amostra marcada. Clique na área a preencher.");
            return;
        }
        var raster = RigPixels.Stamp(source!, origin, position, (int)canvas.BrushRadius);
        var mask = RigPixels.Mask(raster);
        if (!mask.Any(b => b != 0)) throw new InvalidOperationException("A amostra escolhida não contém pixels visíveis.");
        string id = Guid.NewGuid().ToString("N");
        var part = RigPart.Create("Reparo", position, mask, id);
        assets.Add(id, raster);
        Commit(Require() with { Parts = [..Require().Parts, part] });
        stampSource = canvas.StampSource = null;
        Select(part.Id);
        ChooseTool(RigTool.Move);
        Say("Reparo clonado como camada separada.");
    }

    private void CancelGesture()
    {
        if (gesturePart is null && work is null && brushMask is null) return;
        if (work is not null) preview = gesturePreview;
        gesturePart = null; work = null; brushMask = null;
        Refresh(false);
    }

    private void Refresh(bool full)
    {
        if (!alive || canvas is null || seek is null) return;
        refreshing = true;
        try
        {
            var document = Document;
            var part = Selected;
            string titleState = document is null ? "escolha um frame em SUA SEQUÊNCIA" : $"{document.Width} × {document.Height} px · {document.Parts.Length} camadas";
            if (sourceLink is { } link) titleState += $" · origem {link.SourceIndex + 1}";
            title.Text = "ARTICULAÇÃO 2D · " + titleState;
            undo.Disabled = history?.CanUndo != true || job is not null;
            redo.Disabled = history?.CanRedo != true || job is not null;
            reopen.Disabled = lastRigPath is null || job is not null;
            inpaint.Disabled = document is null || job is not null;
            completeJoints.Disabled = document is null || job is not null;
            removeCompletion.Visible = part?.CompletionAssetId is not null;
            removeCompletion.Disabled = part?.Locked != false || job is not null;
            keepBase.SetPressedNoSignal(document?.ShowBase != false);
            backgroundCut.Visible = opaqueSource && OpenBackgroundCut is not null;
            foreach (var (mode, button) in toolButtons)
            {
                button.Disabled = document is null || job is not null;
                button.SetPressedNoSignal(canvas.Tool == mode);
            }
            fields.Visible = part is not null;
            if (part is not null)
            {
                var t = preview && document is not null ? document.Sample(time).GetValueOrDefault(part.Id) ?? part.Rest : part.Transform;
                x.SetValueNoSignal(t.Offset.X); y.SetValueNoSignal(t.Offset.Y);
                rotation.SetValueNoSignal(t.Rotation); opacity.SetValueNoSignal(t.Opacity * 100);
                sx.SetValueNoSignal(t.ScaleX); sy.SetValueNoSignal(t.ScaleY);
                width.SetValueNoSignal(t.ScaleX * PartSize.X); height.SetValueNoSignal(t.ScaleY * PartSize.Y);
                px.SetValueNoSignal(t.Pivot.X); py.SetValueNoSignal(t.Pivot.Y);
                flipX.SetPressedNoSignal(t.FlipX); flipY.SetPressedNoSignal(t.FlipY);
                selectionReadout.Text = $"{part.Name} · X {t.Offset.X:0.#} · Y {t.Offset.Y:0.#} · {t.Rotation:0.#}° · escala {t.ScaleX:P0} × {t.ScaleY:P0}"
                    + (part.Locked ? " · bloqueada" : "");
                foreach (var input in new[] { x, y, rotation, opacity, sx, sy, width, height, px, py })
                    input.Editable = !part.Locked && job is null;
                parent.Disabled = flipX.Disabled = flipY.Disabled = part.Locked || job is not null;
                if (full) { partName.Text = part.Name; groupName.Text = part.Group; }
            }
            else
            {
                selectionReadout.Text = "Nenhuma camada selecionada";
                if (full) { partName.Text = ""; groupName.Text = ""; }
            }
            duration.SetValueNoSignal(document?.DurationMs ?? 1000);
            fps.SetValueNoSignal(document?.Fps ?? 12);
            loop.SetPressedNoSignal(document?.Loop != false);
            RefreshPreview();
            if (full)
            {
                FillLayerRows();
                FillParents();
                FillPoseLists();
            }
        }
        finally { refreshing = false; RefreshWorkspaceState(); }
    }

    private void FillLayerRows()
    {
        if (ContextualLayout) { FillWorkspaceLayerRows(); return; }
        foreach (var child in layerRows.GetChildren()) { layerRows.RemoveChild(child); child.QueueFree(); }
        if (Document is null) { Note(layerRows, "O frame original permanece na sequência."); return; }
        foreach (var part in Document.Parts.Reverse())
        {
            var row = Row(layerRows);
            var thumbnail = new TextureRect { Texture = canvas.Thumbnail(part.Id), CustomMinimumSize = new Vector2(34, 32),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
            row.AddChild(thumbnail);
            string caption = part.Name + (part.Group.Length == 0 ? "" : $"  [{part.Group}]")
                + (part.CompletionAssetId is null ? "" : " · IA");
            var choose = Button(row, caption, () => Select(part.Id));
            choose.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            choose.TooltipText = caption;
            if (part.Id == selection) IAPunkWorkshopTheme.Emphasize(choose);
            var visible = Check(row, "Vis.", v => ChangePart(part with { Visible = v }));
            visible.Disabled = part.Locked;
            visible.SetPressedNoSignal(part.Visible);
            Check(row, "Trava", v => ChangePart(part with { Locked = v })).SetPressedNoSignal(part.Locked);
        }
    }

    private void FillParents()
    {
        parent.Clear();
        parent.AddItem("Raiz · independente");
        parent.SetItemMetadata(0, "");
        if (Selected is not { } part || Document is null) return;
        foreach (var choice in Document.Parts.Where(p => p.Id != part.Id && !IsDescendant(p, part.Id)))
        {
            parent.AddItem(choice.Name);
            parent.SetItemMetadata(parent.ItemCount - 1, choice.Id);
            if (choice.Id == part.ParentId) parent.Select(parent.ItemCount - 1);
        }
    }

    private bool IsDescendant(RigPart part, string id)
    {
        string? current = part.ParentId;
        while (current is not null)
        {
            if (current == id) return true;
            current = Document!.Parts.First(p => p.Id == current).ParentId;
        }
        return false;
    }

    private void RefreshPreview()
    {
        var document = Document;
        canvas.Selected = selection;
        canvas.Sample = preview ? document?.Sample(time) : null;
        canvas.Prompts = prompts;
        canvas.PromptBox = promptBox;
        canvas.UpdateRig(document, source, layers);
        var active = QuickTools.FirstOrDefault(t => t.Tool == canvas.Tool);
        string tip = canvas.Warning ?? (canvas.Compare ? "Original · desmarque para editar."
            : document is not null && selection is null && !canvas.MaskView ? "Sem camada selecionada. Crie uma camada em Camadas ou clique em uma parte com Selecionar."
            : active.Hint ?? (canvas.MaskView ? "Recorte no original · volte para Selecionar para ver a pose."
            : "Roda: zoom · arraste com o botão do meio para navegar."));
        if (help.Text != tip) help.Text = tip;
        help.AddThemeColorOverride("font_color", new Color(canvas.Warning is null ? "c7bfae" : "ff9c83"));
        seek.MaxValue = document?.DurationMs ?? 1000;
        var marks = document?.Keys ?? [];
        if (!ReferenceEquals(seek.Marks, marks))
        {
            seek.Marks = marks;
            seek.QueueRedraw();
        }
        seek.SetValueNoSignal(time);
        timeLabel.Text = $"{time} / {document?.DurationMs ?? 1000} ms";
        play.Text = playing ? "Ⅱ" : "▶";
    }
}
