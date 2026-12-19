using Godot;
using System.Text.Json.Nodes;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    private string? PoseId => poses.Selected >= 0 ? poses.GetSelectedMetadata().AsString() : null;
    private RigPose? CurrentPose => Document?.Poses.FirstOrDefault(p => p.Id == PoseId);
    private int SelectedKey => keys.GetSelectedId();

    private void FillPoseLists()
    {
        string? poseId = PoseId;
        int key = SelectedKey;
        poses.Clear();
        keys.Clear();
        if (Document is not { } document) return;
        foreach (var pose in document.Poses)
        {
            poses.AddItem(pose.Name);
            poses.SetItemMetadata(poses.ItemCount - 1, pose.Id);
            if (pose.Id == poseId) poses.Select(poses.ItemCount - 1);
        }
        foreach (var frame in document.Keys)
        {
            keys.AddItem($"{frame.Milliseconds} ms", frame.Milliseconds);
            if (frame.Milliseconds == key) keys.Select(keys.ItemCount - 1);
        }
    }

    private string PoseName(string fallback)
    {
        string name = poseName.Text.Trim();
        return name.Length == 0 ? fallback : name;
    }

    private void CreatePose()
    {
        var d = Require();
        string name = PoseName($"Pose {d.Poses.Length + 1}");
        AddPose(new RigPose(Guid.NewGuid().ToString("N"), name, preview ? new(d.Sample(time)) : d.Capture()));
    }

    private void DuplicatePose()
    {
        if (CurrentPose is not { } pose) return;
        AddPose(pose with { Id = Guid.NewGuid().ToString("N"), Name = PoseName(Abbreviate(pose.Name + " · cópia")) });
    }

    private void AddPose(RigPose pose)
    {
        var document = Require();
        Commit(document with { Poses = [..document.Poses, pose] });
        poses.Select(poses.ItemCount - 1);
        Say($"Pose guardada no rig · {pose.Name}");
    }

    private void ApplyPose()
    {
        if (CurrentPose is not { } pose) return;
        Commit(Require().Apply(pose.Parts));
        Say($"Pose aplicada · {pose.Name}");
    }

    private void Restore()
    {
        Require();
        Edit(d => d with { Parts = d.Parts.Select(p => p with { Transform = p.Rest }).ToArray() });
        Say("Posição original restaurada · as poses continuam na lista.");
    }

    private void UpdatePose()
    {
        if (CurrentPose is not { } pose) return;
        var doc = Require();
        var capture = preview ? new Dictionary<string, PartTransform>(doc.Sample(time)) : doc.Capture();
        Commit(doc with { Poses = doc.Poses.Select(p => p.Id == pose.Id ? p with { Parts = capture } : p).ToArray() });
    }

    private void RenamePose()
    {
        if (CurrentPose is { } pose) Edit(d => d with { Poses = d.Poses.Select(p => p.Id == pose.Id ? p with { Name = PoseName(p.Name) } : p).ToArray() });
    }

    private void DeletePose()
    {
        if (CurrentPose is { } pose) Edit(d => d with { Poses = d.Poses.Where(p => p.Id != pose.Id).ToArray() });
    }

    private void ExportPose()
    {
        var d = Require();
        var pose = CurrentPose ?? new RigPose(Guid.NewGuid().ToString("N"), PoseName("Pose atual"), preview ? new(d.Sample(time)) : d.Capture());
        string file = Path.Combine(RigStore.Folder(ProjectRoot, "pose-dados"), "pose.json");
        RigStore.WriteNew(file, new RigPoseFile(1, d.SourceSha256, pose));
        Say($"Pose JSON exportada · {file}");
    }

    private void ImportPose()
    {
        var d = Require();
        Choose(["*.json ; Pose do rig"], file => {
            var data = RigStore.Read<RigPoseFile>(file, 4 * 1024 * 1024);
            if (data.Version != 1 || data.SourceSha256 != Require().SourceSha256 || !ReferenceEquals(d, Require()) || data.Pose is null)
                throw new InvalidDataException("A pose precisa pertencer à origem e às camadas deste rig.");
            AddPose(data.Pose with { Id = Guid.NewGuid().ToString("N") });
        });
    }

    private void Scrub(int value)
    {
        if (history is null) return;
        time = Math.Clamp(value, 0, history.Current.DurationMs);
        preview = true;
        Refresh(false);
    }

    private void Stop()
    {
        playing = preview = false;
        time = 0;
        Refresh(false);
    }

    private void Play()
    {
        var document = Require();
        if (document.Keys.Length == 0) throw new InvalidOperationException("Grave pelo menos um keyframe.");
        if (job is not null) return;
        playing = !playing;
        preview = true;
        if (time >= document.DurationMs) time = 0;
        playTime = time;
        Refresh(false);
    }

    public override void _Process(double delta)
    {
        RefreshSamProgress();
        if (!playing || !canvas.IsVisibleInTree() || Document is not { } document) return;
        playTime += delta * 1000;
        if (playTime >= document.DurationMs)
        {
            if (document.Loop) playTime %= document.DurationMs;
            else { playTime = document.DurationMs; playing = false; }
        }
        int index = (int)(playTime * document.Fps / 1000);
        int sampleTime = playing ? (int)(index * 1000d / document.Fps) : document.DurationMs;
        if (time != sampleTime || !playing) Scrub(sampleTime);
    }

    private void CaptureKey()
    {
        var d = EditAtCursor();
        var key = new RigKey(time, d.Capture());
        Commit(d with { Keys = d.Keys.Where(k => k.Milliseconds != time).Append(key).OrderBy(k => k.Milliseconds).ToArray() });
        SelectKey(time);
        Say($"Keyframe salvo · {time} ms");
    }

    private void SelectKey(int milliseconds)
    {
        int index = keys.GetItemIndex(milliseconds);
        if (index >= 0) keys.Select(index);
    }

    private void MoveKey()
    {
        int selected = SelectedKey;
        if (selected < 0 || time == selected) return;
        var d = Require();
        if (d.Keys.Any(k => k.Milliseconds == time)) throw new InvalidOperationException("Já existe uma chave no tempo de destino.");
        Commit(d with { Keys = d.Keys.Select(k => k.Milliseconds == selected ? k with { Milliseconds = time } : k).OrderBy(k => k.Milliseconds).ToArray() });
        SelectKey(time);
    }

    private void DeleteKey()
    {
        int selected = SelectedKey;
        if (selected >= 0) Edit(d => d with { Keys = d.Keys.Where(k => k.Milliseconds != selected).ToArray() });
    }

    private void Replace()
    {
        var target = ReadSelected?.Invoke() ?? throw new InvalidOperationException("Selecione um frame da sequência.");
        Confirm($"Substituir a imagem da instância selecionada (origem {target.SourceIndex + 1}) pela pose? Duração e fonte permanecem disponíveis.", () => QueueExport("replace", target));
    }

    private void SavePosePngAs()
    {
        Require();
        NativeFilePicker.Open(this, FileDialog.FileModeEnum.SaveFile, "Salvar imagem PNG (RGBA)", ["*.png ; Imagem PNG (RGBA)"], files =>
        {
            string path = files[0];
            string savePath = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? path : path + ".png";
            Guard(() =>
            {
                var document = Require();
                if (preview) document = document.Apply(document.Sample(time));
                var cut = layers!;
                _ = RunJob(async token =>
                {
                    await Task.Run(() => RigPixels.Render(document, cut).Save(savePath), token);
                    Say("Imagem PNG salva · " + savePath);
                }, "Salvando imagem PNG…");
            });
        }, currentFile: "imagem-editada.png", size: new Vector2I(900, 590));
    }

    private void QueueExport(string mode, RigSourceLink? target = null)
    {
        bool sending = mode is "replace" or "append" or "append-animation";
        if (sending) target ??= ReadSelected?.Invoke() ?? throw new InvalidOperationException("Selecione um frame da sequência.");
        var document = Require();
        bool animation = mode == "append-animation" || mode is "pack" or "ready" && document.Keys.Length > 0;
        if (mode == "append-animation" && document.Keys.Length == 0) throw new InvalidOperationException("Grave pelo menos um keyframe.");
        if (preview && !animation) document = document.Apply(document.Sample(time));
        var cut = layers!;
        var captured = target;
        _ = RunJob(async token =>
        {
            var output = await Task.Run(() => RigStore.Export(ProjectRoot, document, cut, animation, captured?.Duration ?? 100, token), token);
            token.ThrowIfCancellationRequested();
            if (!alive) return;
            if (captured is { } link)
            {
                Send?.Invoke(link, output, mode == "replace", document.SourceSha256);
                Say($"Enviei {output.Frames.Length} frame(s) para SUA SEQUÊNCIA · clique Preparar sprites para exportar a sequência.");
            }
            else if (mode == "pack" || mode == "ready")
            {
                var result = await VideoSpriteBackend.Run(ProjectRoot, new JsonObject
                {
                    ["op"] = "pose-rig-package", ["frames"] = Path.Combine(output.Directory, "frames.json"),
                    ["ready"] = mode == "ready", ["name"] = PoseName("Pose do rig")
                }, cancellation: token);
                Say(mode == "ready" ? $"Nova animação pronta · {result["id"]}" : $"PNG, sheet, GIF e APNG · {result["directory"]}");
            }
            else Say($"Pose PNG RGBA · {output.Frames[0].File}");
        }, "Renderizando a pose ou a timeline…");
    }

    private async Task RunJob(Func<CancellationToken, Task> run, string message, Action? finish = null,
        Action<Exception>? stopped = null, Button? cancel = null)
    {
        if (job is not null) { Say("Uma tarefa já está em andamento.", true); return; }
        using var cancellation = new CancellationTokenSource();
        job = cancellation;
        var cancelButton = cancel ?? cancelJob;
        cancelButton.Visible = true;
        playing = false;
        Say(message);
        Refresh(false);
        try
        {
            await run(cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            job = null;
            if (alive) finish?.Invoke();
        }
        catch (Exception e)
        {
            if (alive)
            {
                if (stopped is not null) stopped(e);
                else if (e is OperationCanceledException) Say("Tarefa cancelada.");
                else Say(e.Message, true);
            }
        }
        finally
        {
            job = null;
            if (alive) { cancelButton.Visible = false; Refresh(false); }
        }
    }
}
