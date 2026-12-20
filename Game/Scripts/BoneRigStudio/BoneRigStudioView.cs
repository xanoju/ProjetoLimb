using Godot;

namespace Threadbound.BoneRigStudio;

/// <summary>
/// Full-screen cut-out ("rigid body") bone rig editor. Each PNG in <c>CharacterLibrary/Parts/&lt;character&gt;</c>
/// is a rigid piece on its own bone; animations are keyframed per bone on a dope-sheet timeline and saved to
/// <c>rig.json</c> next to the parts.
/// </summary>
internal sealed partial class BoneRigStudioView : Control
{
    private BoneRigDocument? doc;
    private int animationIndex;
    private string? selected;
    private float frame;
    private bool playing;
    private bool dirty;
    private bool updatingUi;
    private string? partsRootOverride;
    private RigKey? copiedKey;
    private Dictionary<string, RigKey>? copiedPose;

    private readonly List<string> undo = [];
    private readonly List<string> redo = [];
    private string? lastUndoTag;
    private ulong lastUndoTime;

    private OptionButton characterOption = null!, animationOption = null!, parentOption = null!, easeOption = null!;
    private LineEdit animationName = null!, boneLabel = null!;
    private SpinBox fpsSpin = null!, framesSpin = null!, orderSpin = null!, pivotXSpin = null!, pivotYSpin = null!;
    private SpinBox rotSpin = null!, xSpin = null!, ySpin = null!, sxSpin = null!, sySpin = null!, zSpin = null!;
    private SpinBox onionCountSpin = null!, onionStepSpin = null!;
    private CheckBox loopCheck = null!, keyVisibleCheck = null!, baseVisibleCheck = null!, skeletonCheck = null!, bonesCheck = null!, onionCheck = null!;
    private Label statusLabel = null!, frameLabel = null!, keyHeader = null!, boneHeader = null!;
    private Button playButton = null!;
    private Tree boneTree = null!;
    private BoneRigCanvas canvas = null!;
    private BoneRigTimeline timeline = null!;

    internal event Action? Closed;

    private RigAnimation? Animation => doc is not null && animationIndex >= 0 && animationIndex < doc.Animations.Count ? doc.Animations[animationIndex] : null;
    private int CurrentFrame => (int)MathF.Round(frame) % Math.Max(1, Animation?.Frames ?? 1);
    private RigBone? SelectedBone => doc?.Bone(selected);

    public override void _Ready()
    {
        Theme = IAPunkTheme.Shared;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildUi();
        var characters = RefreshCharacterList();
        if (characters.Count == 0) SetStatus("Nenhum personagem em CharacterLibrary/Parts. Use \"Novo esqueleto\".", true);
        else LoadCharacter(characters.Contains("cyborg") ? "cyborg" : characters[0]);
    }

    private IReadOnlyList<string> RefreshCharacterList()
    {
        var characters = BoneRigStore.Characters(partsRootOverride);
        characterOption.Clear();
        foreach (var c in characters) characterOption.AddItem(c);
        if (doc is not null)
            for (int i = 0; i < characterOption.ItemCount; i++)
                if (characterOption.GetItemText(i) == doc.Character) characterOption.Selected = i;
        return characters;
    }

    // ---------------------------------------------------------------- loading / saving

    private void LoadCharacter(string character)
    {
        try
        {
            doc = BoneRigStore.Load(character, partsRootOverride);
        }
        catch (Exception ex)
        {
            SetStatus("Falha ao abrir rig: " + ex.Message, true);
            return;
        }
        canvas.Textures.Clear();
        foreach (var image in canvas.Images.Values) image.Dispose();
        canvas.Images.Clear();
        string folder = BoneRigStore.Folder(character, partsRootOverride);
        foreach (var bone in doc.Bones.Where(b => b.Image is not null))
        {
            string path = Path.Combine(folder, bone.Image!);
            if (!File.Exists(path) || canvas.Images.ContainsKey(bone.Image!)) continue;
            var image = Image.LoadFromFile(path);
            if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
            canvas.Images[bone.Image!] = image;
            canvas.Textures[bone.Image!] = ImageTexture.CreateFromImage(image);
        }
        for (int i = 0; i < characterOption.ItemCount; i++)
            if (characterOption.GetItemText(i) == character) characterOption.Selected = i;
        animationIndex = Math.Clamp(doc.Animations.FindIndex(a => a.Name == "idle"), 0, Math.Max(0, doc.Animations.Count - 1));
        selected = doc.Bones.FirstOrDefault()?.Id;
        frame = 0;
        playing = false;
        dirty = false;
        undo.Clear();
        redo.Clear();
        canvas.Document = doc;
        timeline.Document = doc;
        RefreshAll();
        canvas.Fit();
        int bare = doc.Bones.Count(b => !canvas.HasSprite(b));
        SetStatus($"{character}: {doc.Bones.Count} bones, {doc.Animations.Count} animação(ões)"
                  + (bare > 0 ? $", {bare} sem sprite (manequim)." : "."));
    }

    private bool Save()
    {
        if (doc is null) return false;
        try
        {
            BoneRigStore.Save(doc, partsRootOverride);
            dirty = false;
            SetStatus($"Salvo em CharacterLibrary/Parts/{doc.Character}/{BoneRigStore.FileName}");
            return true;
        }
        catch (Exception ex)
        {
            SetStatus("Falha ao salvar: " + ex.Message, true);
            return false;
        }
    }

    private void ConfirmUnsaved(Action then)
    {
        if (!dirty) { then(); return; }
        var dialog = new ConfirmationDialog
        {
            Title = "Alterações não salvas",
            DialogText = "O rig tem alterações não salvas. Salvar antes de continuar?",
            OkButtonText = "Salvar",
            CancelButtonText = "Cancelar"
        };
        dialog.AddButton("Descartar", true, "discard");
        AddChild(dialog);
        dialog.Confirmed += () => { if (Save()) then(); dialog.QueueFree(); };
        dialog.CustomAction += action => { if (action == "discard") { dirty = false; dialog.Hide(); then(); } dialog.QueueFree(); };
        dialog.Canceled += () => dialog.QueueFree();
        dialog.PopupCentered();
    }

    private void CloseStudio() => ConfirmUnsaved(() => { Closed?.Invoke(); QueueFree(); });

    // ---------------------------------------------------------------- undo

    private void PushUndo(string tag)
    {
        if (doc is null) return;
        ulong now = Time.GetTicksMsec();
        if (tag == lastUndoTag && now - lastUndoTime < 700) { lastUndoTime = now; return; }
        lastUndoTag = tag;
        lastUndoTime = now;
        undo.Add(Snapshot());
        if (undo.Count > 200) undo.RemoveAt(0);
        redo.Clear();
    }

    private string Snapshot() => animationIndex + "\n" + doc!.ToJson();

    private void Restore(string snapshot)
    {
        int split = snapshot.IndexOf('\n');
        doc = BoneRigDocument.FromJson(snapshot[(split + 1)..]);
        animationIndex = int.Parse(snapshot[..split]);
        canvas.Document = doc;
        timeline.Document = doc;
        if (doc.Bone(selected) is null) selected = doc.Bones.FirstOrDefault()?.Id;
        dirty = true;
        lastUndoTag = null;
        RefreshAll();
    }

    private void Undo()
    {
        if (undo.Count == 0 || doc is null) return;
        redo.Add(Snapshot());
        var snapshot = undo[^1];
        undo.RemoveAt(undo.Count - 1);
        Restore(snapshot);
        SetStatus("Desfeito.");
    }

    private void Redo()
    {
        if (redo.Count == 0 || doc is null) return;
        undo.Add(Snapshot());
        var snapshot = redo[^1];
        redo.RemoveAt(redo.Count - 1);
        Restore(snapshot);
        SetStatus("Refeito.");
    }

    private void MarkDirty()
    {
        dirty = true;
        RefreshView();
        RefreshInspector();
    }

    // ---------------------------------------------------------------- keys

    private RigKey? KeyAtFrame(string bone, int at) => Animation?.Track(bone)?.Keys.FirstOrDefault(k => k.Frame == at);

    private BonePose PoseNow(RigBone bone) => BoneRigDocument.Sample(bone, Animation, CurrentFrame);

    /// <summary>Writes a pose into the key at the current frame, creating it (and the track) if needed.</summary>
    private void SetPose(string boneId, BonePose pose)
    {
        if (doc?.Bone(boneId) is null || Animation is not { } animation) return;
        StopPlaying();
        int at = CurrentFrame;
        frame = at;
        var track = animation.EnsureTrack(boneId);
        var existing = track.Keys.FirstOrDefault(k => k.Frame == at);
        var ease = existing?.Ease ?? track.Keys.LastOrDefault(k => k.Frame < at)?.Ease ?? RigEase.EaseInOut;
        var key = pose.ToKey(at, ease);
        if (existing is not null) track.Keys.Remove(existing);
        track.Keys.Add(key);
        BoneRigDocument.SortKeys(track);
        MarkDirty();
    }

    private void InsertKey(string boneId, int at)
    {
        if (doc?.Bone(boneId) is not { } bone || Animation is null) return;
        PushUndo("insert-key");
        frame = at;
        SetPose(boneId, BoneRigDocument.Sample(bone, Animation, at));
        SetStatus($"Key em {Label(bone)} no frame {at}.");
    }

    private void KeyAllBones()
    {
        if (doc is null || Animation is null) return;
        PushUndo("key-all");
        int at = CurrentFrame;
        var poses = doc.Bones.ToDictionary(b => b.Id, b => BoneRigDocument.Sample(b, Animation, at));
        foreach (var (id, pose) in poses) SetPose(id, pose);
        SetStatus($"Key em todos os bones no frame {at}.");
    }

    private void DeleteKey()
    {
        if (selected is null || Animation?.Track(selected) is not { } track) return;
        var key = track.Keys.FirstOrDefault(k => k.Frame == CurrentFrame);
        if (key is null) { SetStatus("Não há key deste bone neste frame."); return; }
        PushUndo("delete-key");
        track.Keys.Remove(key);
        if (track.Keys.Count == 0) Animation.Tracks.Remove(track);
        MarkDirty();
        SetStatus($"Key apagada no frame {CurrentFrame}.");
    }

    private void MoveKey(string boneId, int from, int to)
    {
        if (Animation?.Track(boneId) is not { } track || track.Keys.FirstOrDefault(k => k.Frame == from) is not { } key) return;
        PushUndo("move-key");
        track.Keys.RemoveAll(k => k.Frame == to);
        key.Frame = to;
        BoneRigDocument.SortKeys(track);
        frame = to;
        MarkDirty();
        SetStatus($"Key movida: frame {from} → {to}.");
    }

    private void CopyKey()
    {
        if (SelectedBone is not { } bone || Animation is null) return;
        copiedKey = PoseNow(bone).ToKey(CurrentFrame, KeyAtFrame(bone.Id, CurrentFrame)?.Ease ?? RigEase.EaseInOut);
        SetStatus($"Pose de {Label(bone)} copiada.");
    }

    private void PasteKey()
    {
        if (selected is null || copiedKey is null) return;
        PushUndo("paste-key");
        SetPose(selected, new BonePose(copiedKey.Rotation, new(copiedKey.X, copiedKey.Y), new(copiedKey.ScaleX, copiedKey.ScaleY), copiedKey.Visible, copiedKey.Z));
        SetStatus("Pose colada no bone selecionado.");
    }

    private void CopyPose()
    {
        if (doc is null || Animation is null) return;
        copiedPose = doc.Bones.ToDictionary(b => b.Id, b => PoseNow(b).ToKey(CurrentFrame, KeyAtFrame(b.Id, CurrentFrame)?.Ease ?? RigEase.EaseInOut));
        SetStatus($"Pose completa do frame {CurrentFrame} copiada.");
    }

    private void PastePose()
    {
        if (doc is null || copiedPose is null) return;
        PushUndo("paste-pose");
        foreach (var (id, k) in copiedPose)
            if (doc.Bone(id) is not null) SetPose(id, new BonePose(k.Rotation, new(k.X, k.Y), new(k.ScaleX, k.ScaleY), k.Visible, k.Z));
        SetStatus($"Pose completa colada no frame {CurrentFrame}.");
    }

    // ---------------------------------------------------------------- animations

    private void NewAnimation(bool duplicate)
    {
        if (doc is null) return;
        PushUndo("anim");
        RigAnimation animation;
        if (duplicate && Animation is { } source)
        {
            animation = BoneRigDocument.FromJson(new BoneRigDocument { Bones = doc.Bones, Animations = [source] }.ToJson()).Animations[0];
            animation.Name = UniqueName(source.Name + "_copia");
        }
        else animation = new RigAnimation { Name = UniqueName("nova") };
        doc.Animations.Add(animation);
        animationIndex = doc.Animations.Count - 1;
        frame = 0;
        dirty = true;
        RefreshAll();
    }

    private string UniqueName(string stem)
    {
        string name = stem;
        for (int i = 2; doc!.Animations.Any(a => a.Name == name); i++) name = $"{stem}{i}";
        return name;
    }

    private void DeleteAnimation()
    {
        if (doc is null || Animation is null) return;
        PushUndo("anim");
        doc.Animations.RemoveAt(animationIndex);
        animationIndex = Math.Clamp(animationIndex - 1, 0, Math.Max(0, doc.Animations.Count - 1));
        frame = 0;
        dirty = true;
        RefreshAll();
        SetStatus("Animação apagada (Ctrl+Z desfaz).");
    }

    // ---------------------------------------------------------------- playback

    public override void _Process(double delta)
    {
        if (!playing || Animation is not { } animation) return;
        frame += (float)delta * animation.Fps;
        if (frame >= animation.Frames)
        {
            if (animation.Loop) frame %= animation.Frames;
            else { frame = animation.Frames - 1; StopPlaying(); }
        }
        RefreshView();
    }

    private void TogglePlay()
    {
        if (Animation is null) return;
        playing = !playing;
        if (!playing) frame = CurrentFrame;
        playButton.Text = playing ? "❚❚ Pausar" : "▶ Tocar";
        RefreshView();
        RefreshInspector();
    }

    private void StopPlaying()
    {
        if (!playing) return;
        playing = false;
        frame = CurrentFrame;
        playButton.Text = "▶ Tocar";
    }

    private void GoToFrame(int target)
    {
        StopPlaying();
        frame = Math.Clamp(target, 0, Math.Max(0, (Animation?.Frames ?? 1) - 1));
        RefreshView();
        RefreshInspector();
    }

    private void StepFrame(int delta)
    {
        int frames = Math.Max(1, Animation?.Frames ?? 1);
        GoToFrame(((CurrentFrame + delta) % frames + frames) % frames);
    }

    private void JumpKey(int direction)
    {
        if (Animation is null) return;
        var frames = (selected is not null && Animation.Track(selected) is { } track ? track.Keys : Animation.Tracks.SelectMany(t => t.Keys))
            .Select(k => k.Frame).Distinct().OrderBy(f => f).ToList();
        int? target = direction > 0 ? frames.Cast<int?>().FirstOrDefault(f => f > CurrentFrame) : frames.Cast<int?>().LastOrDefault(f => f < CurrentFrame);
        if (target is { } t) GoToFrame(t);
    }

    // ---------------------------------------------------------------- input

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true } key) return;
        if (key.Keycode == Key.Escape && !key.Echo)
        {
            CloseStudio();
            GetViewport().SetInputAsHandled();
        }
        else if (key.CtrlPressed && key.Keycode == Key.S && !key.Echo)
        {
            Save();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true } key) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        bool handled = true;
        switch (key.Keycode)
        {
            case Key.Z when key.CtrlPressed && key.ShiftPressed: Redo(); break;
            case Key.Z when key.CtrlPressed: Undo(); break;
            case Key.Y when key.CtrlPressed: Redo(); break;
            case Key.C when key.CtrlPressed && key.ShiftPressed: CopyPose(); break;
            case Key.V when key.CtrlPressed && key.ShiftPressed: PastePose(); break;
            case Key.C when key.CtrlPressed: CopyKey(); break;
            case Key.V when key.CtrlPressed: PasteKey(); break;
            case Key.Space when !key.Echo: TogglePlay(); break;
            case Key.Left when key.ShiftPressed: JumpKey(-1); break;
            case Key.Right when key.ShiftPressed: JumpKey(1); break;
            case Key.Left or Key.Comma: StepFrame(-1); break;
            case Key.Right or Key.Period: StepFrame(1); break;
            case Key.Home: GoToFrame(0); break;
            case Key.End: GoToFrame((Animation?.Frames ?? 1) - 1); break;
            case Key.K when key.ShiftPressed: KeyAllBones(); break;
            case Key.K: if (selected is not null) InsertKey(selected, CurrentFrame); break;
            case Key.Delete or Key.Backspace: DeleteKey(); break;
            case Key.O when !key.Echo: onionCheck.ButtonPressed = !onionCheck.ButtonPressed; break;
            case Key.H when !key.Echo: bonesCheck.ButtonPressed = !bonesCheck.ButtonPressed; break;
            case Key.B when !key.Echo: skeletonCheck.ButtonPressed = !skeletonCheck.ButtonPressed; break;
            case Key.F when !key.Echo: canvas.Fit(); break;
            default: handled = false; break;
        }
        if (handled) GetViewport().SetInputAsHandled();
    }

    // ---------------------------------------------------------------- refresh

    private static string Label(RigBone bone) => string.IsNullOrEmpty(bone.Label) ? bone.Id : bone.Label;

    private void SetStatus(string text, bool error = false)
    {
        statusLabel.Text = (dirty ? "● " : "") + text;
        statusLabel.AddThemeColorOverride("font_color", error ? IAPunkTheme.Coral : IAPunkTheme.Cyan);
        if (error) GD.PushWarning("BoneRigStudio: " + text);
    }

    private void RefreshAll()
    {
        updatingUi = true;
        animationOption.Clear();
        if (doc is not null) foreach (var a in doc.Animations) animationOption.AddItem(a.Name);
        if (Animation is not null) animationOption.Selected = animationIndex;
        updatingUi = false;
        RefreshAnimationFields();
        RefreshBoneTree();
        RefreshView();
        RefreshInspector();
    }

    private void RefreshAnimationFields()
    {
        updatingUi = true;
        bool has = Animation is not null;
        animationName.Text = Animation?.Name ?? "";
        fpsSpin.Value = Animation?.Fps ?? 24;
        framesSpin.Value = Animation?.Frames ?? 48;
        loopCheck.ButtonPressed = Animation?.Loop ?? true;
        animationName.Editable = has;
        fpsSpin.Editable = framesSpin.Editable = has;
        loopCheck.Disabled = !has;
        updatingUi = false;
    }

    private void RefreshBoneTree()
    {
        boneTree.Clear();
        if (doc is null) return;
        var root = boneTree.CreateItem();
        var items = new Dictionary<string, TreeItem>();
        foreach (var (bone, _) in doc.Hierarchy())
        {
            var parent = bone.Parent is not null && items.TryGetValue(bone.Parent, out var p) ? p : root;
            var item = boneTree.CreateItem(parent);
            item.SetText(0, Label(bone) + (bone.Visible ? "" : "  (oculto)"));
            item.SetTooltipText(0, $"{bone.Id} · {bone.Image}");
            item.SetMetadata(0, bone.Id);
            if (!bone.Visible) item.SetCustomColor(0, IAPunkTheme.Steel);
            items[bone.Id] = item;
            if (bone.Id == selected) item.Select(0);
        }
    }

    private void RefreshView()
    {
        canvas.Animation = Animation;
        canvas.Frame = frame;
        canvas.Selected = selected;
        canvas.QueueRedraw();
        timeline.Animation = Animation;
        timeline.Frame = frame;
        timeline.Selected = selected;
        timeline.QueueRedraw();
        frameLabel.Text = Animation is null ? "—" : $"Frame {CurrentFrame}/{Animation.Frames - 1} · {frame / Math.Max(1, Animation.Fps):0.00}s";
    }

    private void RefreshInspector()
    {
        updatingUi = true;
        var bone = SelectedBone;
        bool hasBone = bone is not null;
        RefreshSkeletonFields(bone);
        foreach (var c in new Control[] { boneLabel, parentOption, orderSpin, pivotXSpin, pivotYSpin, baseVisibleCheck })
            SetEnabled(c, hasBone);
        bool canKey = hasBone && Animation is not null;
        foreach (var c in new Control[] { rotSpin, xSpin, ySpin, sxSpin, sySpin, zSpin, keyVisibleCheck, easeOption })
            SetEnabled(c, canKey);
        if (bone is null || doc is null)
        {
            boneHeader.Text = "BONE — nenhum selecionado";
            keyHeader.Text = "KEY";
            updatingUi = false;
            return;
        }

        boneHeader.Text = $"BONE · {Label(bone)}";
        boneLabel.Text = bone.Label;
        parentOption.Clear();
        parentOption.AddItem("(raiz)");
        parentOption.SetItemMetadata(0, "");
        foreach (var other in doc.Hierarchy().Select(h => h.Bone).Where(b => b.Id != bone.Id && !doc.WouldCycle(bone.Id, b.Id)))
        {
            parentOption.AddItem(Label(other));
            parentOption.SetItemMetadata(parentOption.ItemCount - 1, other.Id);
            if (other.Id == bone.Parent) parentOption.Selected = parentOption.ItemCount - 1;
        }
        if (bone.Parent is null) parentOption.Selected = 0;
        orderSpin.Value = bone.Order;
        pivotXSpin.Value = bone.PivotX;
        pivotYSpin.Value = bone.PivotY;
        baseVisibleCheck.ButtonPressed = bone.Visible;

        var pose = PoseNow(bone);
        var key = Animation is null ? null : KeyAtFrame(bone.Id, CurrentFrame);
        keyHeader.Text = Animation is null ? "KEY — sem animação"
            : key is not null ? $"KEY no frame {CurrentFrame}" : $"Frame {CurrentFrame} · interpolado (editar cria key)";
        keyHeader.AddThemeColorOverride("font_color", key is not null ? IAPunkTheme.Hazard : IAPunkTheme.Muted);
        rotSpin.Value = pose.Rotation;
        xSpin.Value = pose.Offset.X;
        ySpin.Value = pose.Offset.Y;
        sxSpin.Value = pose.Scale.X;
        sySpin.Value = pose.Scale.Y;
        zSpin.Value = pose.Z;
        keyVisibleCheck.ButtonPressed = pose.Visible;
        easeOption.Selected = (int)(key?.Ease ?? Animation?.Track(bone.Id)?.Keys.LastOrDefault(k => k.Frame <= CurrentFrame)?.Ease ?? RigEase.EaseInOut);
        updatingUi = false;
    }

    private static void SetEnabled(Control control, bool enabled)
    {
        switch (control)
        {
            case SpinBox spin: spin.Editable = enabled; break;
            case LineEdit line: line.Editable = enabled; break;
            case BaseButton button: button.Disabled = !enabled; break;
        }
    }

    private void SelectBone(string? id)
    {
        if (id == selected) return;
        selected = id;
        RefreshBoneTree();
        RefreshView();
        RefreshInspector();
    }
}
