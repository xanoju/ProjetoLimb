using Godot;
using System.Text.Json.Nodes;
using Threadbound.PoseRig;

public partial class VideoSpriteStudioView
{
    private PoseRigEditor? poseRig;
    private PanelContainer? poseViewport;
    private int poseTab;

    private void BuildPoseRigTab(TabContainer tabs)
    {
        poseTab = tabs.GetTabCount();
        var margin = new MarginContainer { Name = "ARTICULAÇÃO 2D" };
        foreach (string side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride("margin_" + side, 6);
        tabs.AddChild(margin);
        poseRig = new PoseRigEditor
        {
            ContextualLayout = true,
            ProjectRoot = ProjectRoot, ReadSelected = ReadRigFrame, ReadMarked = ReadMarkedRigFrames,
            ReadComparisonFrames = ReadComparisonFrameCandidates,
            Send = ReceiveRigFrames, OpenBackgroundCut = OpenSpriteEngine,
            ReadSpriteSize = ReadSelectedSpriteSize, WriteSpriteSize = ApplySelectedSpriteSize
        };
        AddChild(poseRig);
        poseViewport = At(new PanelContainer { Name = "PoseRigArena", Visible = false, ClipContents = true }, this, 16, 92, 1042, 591);
        poseViewport.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Player, 25, 20));
        var content = new VBoxContainer();
        poseViewport.AddChild(content);
        poseRig.Attach(content);
        IAPunkWorkshopTheme.Emphasize(B(this, "ARTICULAÇÃO 2D", 642, 25, 193, () => tabs.CurrentTab = poseTab));
        if (OS.GetCmdlineUserArgs().Contains("--pose-rig-tutorial-pointer")) AddChild(new RigTutorialPointer());
    }

    private void RefreshPoseRigTab()
    {
        if (HasWorkbench)
        {
            int tab = studioTabs.CurrentTab;
            if (tab == poseTab) poseRig!.SetWorkspaceStage(3);
            else if (tab == 2) poseRig!.SetWorkspaceParts(false);
            else { poseRig!.SetWorkspaceSequence(true); poseRig.SetWorkspaceStage(4); }
            return;
        }
        if (poseViewport is null) return;
        poseViewport.Visible = studioTabs.CurrentTab == poseTab;
        if (poseViewport.Visible) playSource = playOutput = false;
    }

    private RigSourceLink ReadRigFrame()
    {
        EnsureRigSequence();
        return ReadRigFrameAt(slot);
    }

    private (int Slot, RigSourceLink Link)[] ReadMarkedRigFrames()
    {
        EnsureRigSequence();
        return Enumerable.Range(0, Selected.Count)
            .Where(i => Selected[i]?["marked"]?.GetValue<bool>() == true)
            .Select(i => (i, ReadRigFrameAt(i))).ToArray();
    }

    private (string Label, string File)[] ReadComparisonFrameCandidates()
    {
        if (session is null || Selected.Count == 0) return [];
        EnsureSequenceInstances();
        var list = new List<(string Label, string File)>();
        for (int i = 0; i < Selected.Count; i++)
        {
            if (i == slot) continue;
            int sourceIndex = Selected[i]!["source_index"]!.GetValue<int>();
            string? file = RigFrameFile(i) ?? InstancePreviewFile(i, sourceIndex);
            string? raw = Frames[sourceIndex]?["file"]?.GetValue<string>();
            bool cutout = !string.IsNullOrEmpty(file) && File.Exists(file);
            if (!cutout) file = raw;
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) continue;
            list.Add(($"Frame {i + 1}{(cutout ? " (sem fundo)" : "")}", file));
        }
        return list.ToArray();
    }

    private void EnsureRigSequence()
    {
        if (busy || SequenceLocked) throw new InvalidOperationException("Aguarde ou cancele o processamento do Studio.");
        if (session is null || Selected.Count == 0) throw new InvalidOperationException("Selecione um frame em SUA SEQUÊNCIA.");
        EnsureSequenceInstances();
    }

    private RigSourceLink ReadRigFrameAt(int position)
    {
        var selected = Selected[position]!;
        int sourceIndex = selected["source_index"]!.GetValue<int>();
        var prepared = result?["frames"]?[position];
        var file = prepared?["base_file"]?.GetValue<string>() ?? prepared?["file"]?.GetValue<string>() ?? InstancePreviewFile(position, sourceIndex);
        var anchor = Settings["origin"]!.AsArray();
        return new(sessionPath, maskSessionGeneration, SInstance(selected), sourceIndex, file,
            selected["duration_ms"]!.GetValue<int>(), new RigPoint(anchor[0]!.GetValue<float>(), anchor[1]!.GetValue<float>()));
    }

    private void ReceiveRigFrames(RigSourceLink expected, RigExport export, bool replace, string sourceHash)
    {
        var current = ReadRigFrame();
        if (expected.Session != current.Session || expected.Generation != current.Generation || expected.Instance != current.Instance
            || expected.SourceIndex != current.SourceIndex || expected.Duration != current.Duration)
            throw new InvalidOperationException("A seleção mudou durante a exportação. O PNG foi salvo. Envie novamente a partir do frame desejado.");

        var origin = export.Origin ?? expected.Origin;
        void Assign(JsonNode frame, RigFrameExport file)
        {
            frame["pose_rig"] = new JsonObject
            {
                ["file"] = file.File, ["sha256"] = file.Sha256, ["source_sha256"] = sourceHash,
                ["origin"] = new JsonArray(origin.X, origin.Y)
            };
        }

        if (replace)
        {
            Assign(Selected[slot]!, export.Frames.Single());
        }
        else
        {
            int insertion = Selected.Count;
            foreach (var frame in export.Frames)
            {
                var next = new JsonObject
                {
                    ["source_index"] = expected.SourceIndex, ["instance_id"] = Guid.NewGuid().ToString("N"),
                    ["duration_ms"] = frame.DurationMs
                };
                Assign(next, frame);
                Selected.Add(next);
            }
            slot = insertion;
        }

        undoTransforms.Clear();
        redoTransforms.Clear();
        Invalidate();
        FillChosen();
        SelectChosen(slot);
    }

    private string? RigFrameFile(int position) =>
        session is not null && position >= 0 && position < Selected.Count
            ? Selected[position]?["pose_rig"]?["file"]?.GetValue<string>() : null;

    private string RigFrameCaption(int position) => RigFrameFile(position) is not null ? " · rig" : "";

    private (double ScaleX, double ScaleY) ReadSelectedSpriteSize()
    {
        if (session is null || Selected.Count == 0) return (100.0, 100.0);
        int i = Math.Clamp(slot, 0, Selected.Count - 1);
        var n = Selected[i]?["transform"];
        return (T(n, "sx", 1.0) * 100.0, T(n, "sy", 1.0) * 100.0);
    }

    private void ApplySelectedSpriteSize(double scaleXPercent, double scaleYPercent, bool applyAll)
    {
        if (session is null || Selected.Count == 0) return;
        double sxVal = Math.Clamp(scaleXPercent / 100.0, 0.05, 5.0);
        double syVal = Math.Clamp(scaleYPercent / 100.0, 0.05, 5.0);
        if (result is not null && result["frames"]!.AsArray().Any(f => f?["base_file"] is null))
        {
            Say("Render antigo com correções já incorporadas: prepare novamente para aplicar novo tamanho.", true);
            return;
        }
        undoTransforms.Push(Selected.DeepClone().AsArray());
        redoTransforms.Clear();
        int current = Math.Clamp(slot, 0, Selected.Count - 1);
        void WriteAt(int index)
        {
            var old = Selected[index]?["transform"];
            Selected[index]!["transform"] = new JsonObject
            {
                ["x"] = T(old, "x", 0),
                ["y"] = T(old, "y", 0),
                ["sx"] = sxVal,
                ["sy"] = syVal
            };
        }
        if (applyAll)
        {
            for (int i = 0; i < Selected.Count; i++) WriteAt(i);
            Say($"Tamanho {scaleXPercent:0}% × {scaleYPercent:0}% aplicado para todos os {Selected.Count} sprites da sequência.");
        }
        else
        {
            WriteAt(current);
            Say($"Tamanho do sprite {current + 1} ajustado para {scaleXPercent:0}% × {scaleYPercent:0}%.");
        }
        if (result is not null)
        {
            transformDirty = true;
            apply.Disabled = true;
        }
        RefreshTransform();
        ShowOutput();
    }

    private void OpenPoseRigFromArguments()
    {
        if (poseRig is null) return;
        var args = OS.GetCmdlineUserArgs();
        var audit = args.FirstOrDefault(arg => arg.StartsWith("--pose-rig-audit=", StringComparison.Ordinal));
        if (audit is not null)
        {
            LaunchPoseRigAudit(audit["--pose-rig-audit=".Length..], args);
            return;
        }
        if (!args.Contains("--pose-rig")) return;
        studioTabs.CurrentTab = poseTab;
        var file = args.FirstOrDefault(arg => arg.StartsWith("--pose-rig-file=", StringComparison.Ordinal));
        if (file is not null) poseRig.OpenExisting(file["--pose-rig-file=".Length..]);
    }
}
