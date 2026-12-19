using Godot;
using System.Text.Json.Nodes;
using Threadbound.PoseRig;

public partial class VideoSpriteStudioView
{
    private void LaunchPoseRigAudit(string name, string[] args)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^PoseRig-Validation-[A-Za-z0-9-]+$"))
            throw new ArgumentException("Pasta de auditoria inválida.");
        if (args.FirstOrDefault(a => a.StartsWith("--pose-rig-joints-proof=", StringComparison.Ordinal)) is { } joints)
        {
            _ = AuditPoseRigJoints(Path.Combine(ProjectRoot, "PrivateReview", name), joints["--pose-rig-joints-proof=".Length..]);
            return;
        }
        if (args.FirstOrDefault(a => a.StartsWith("--pose-rig-inpaint-proof=", StringComparison.Ordinal)) is { } proof)
        {
            var rig = args.First(a => a.StartsWith("--pose-rig-file=", StringComparison.Ordinal));
            _ = AuditPoseRigInpaint(Path.Combine(ProjectRoot, "PrivateReview", name), rig["--pose-rig-file=".Length..], proof["--pose-rig-inpaint-proof=".Length..]);
            return;
        }
        if (args.Contains("--pose-rig-progress-audit"))
        {
            _ = AuditPoseRigProgress(Path.Combine(ProjectRoot, "PrivateReview", name), args);
            return;
        }
        string character = args.First(a => a.StartsWith("--pose-rig-kind=", StringComparison.Ordinal))["--pose-rig-kind=".Length..];
        if (character is not ("capuz" or "paladino")) throw new ArgumentException("Personagem de auditoria inválido.");
        string image = args.First(a => a.StartsWith("--pose-rig-source=", StringComparison.Ordinal))["--pose-rig-source=".Length..];
        _ = AuditPoseRig(Path.Combine(ProjectRoot, "PrivateReview", name, character), image, character == "capuz");
    }

    private async Task AuditPoseRigJoints(string directory, string proof)
    {
        if (Directory.Exists(directory))
        {
            GD.PushError("A auditoria de articulações precisa de uma pasta nova.");
            GetTree().Quit(11);
            return;
        }
        Directory.CreateDirectory(directory);
        try
        {
            studioTabs.CurrentTab = poseTab;
            await poseRig!.AuditJoints(directory, proof);
            GD.Print("POSE_RIG_JOINTS_PASS " + directory);
            GetTree().Quit();
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(directory, "failure.log"), error.ToString());
            GD.PushError(error.ToString());
            GetTree().Quit(11);
        }
    }

    private async Task AuditPoseRigInpaint(string directory, string rig, string proof)
    {
        if (Directory.Exists(directory))
        {
            GD.PushError("A auditoria de reparo precisa de uma pasta nova.");
            GetTree().Quit(11);
            return;
        }
        Directory.CreateDirectory(directory);
        try
        {
            studioTabs.CurrentTab = poseTab;
            await poseRig!.AuditInpaint(directory, rig, proof);
            GD.Print("POSE_RIG_INPAINT_PASS " + directory);
            GetTree().Quit();
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(directory, "failure.log"), error.ToString());
            GD.PushError(error.ToString());
            GetTree().Quit(11);
        }
    }

    private async Task AuditPoseRigProgress(string directory, string[] args)
    {
        if (Directory.Exists(directory))
        {
            GD.PushError("A auditoria de progresso precisa de uma pasta nova.");
            GetTree().Quit(11);
            return;
        }
        Directory.CreateDirectory(directory);
        try
        {
            PoseRigEditor.CheckAudit(session is not null && Selected.Count >= 4, "Sessão com quatro frames para o lote");
            string StableSelection() => string.Join("\n", Selected.Select(node =>
            {
                var frame = node!.DeepClone().AsObject();
                frame.Remove("marked");
                return frame.ToJsonString();
            }));
            string original = StableSelection();
            int impact = Settings["impact_index"]!.GetValue<int>();
            studioTabs.CurrentTab = poseTab;
            SelectChosen(0);
            var marks = new[] { 0, 1, 3 }.Select(i => chosenButtons[i].GetChildren().OfType<CheckBox>().Single()).ToArray();
            var handRig = args.FirstOrDefault(a => a.StartsWith("--pose-rig-file=", StringComparison.Ordinal));
            var text = args.FirstOrDefault(a => a.StartsWith("--pose-rig-prompt=", StringComparison.Ordinal));
            await poseRig!.AuditProgress(directory, marks, text?["--pose-rig-prompt=".Length..] ?? "gold helmet",
                handRig?["--pose-rig-file=".Length..], args.Contains("--pose-rig-progress-cache-only"));
            PoseRigEditor.CheckAudit(StableSelection() == original && Settings["impact_index"]!.GetValue<int>() == impact,
                "Lote preserva os frames, a ordem, os timings e o impacto da sequência de origem");
            GD.Print("POSE_RIG_PROGRESS_PASS " + directory);
            GetTree().Quit();
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(directory, "failure.log"), error.ToString());
            GD.PushError(error.ToString());
            GetTree().Quit(11);
        }
    }

    private async Task AuditPoseRig(string directory, string png, bool red)
    {
        if (Directory.Exists(directory))
        {
            GD.PushError("A pasta de auditoria já existe. Use um nome novo para preservar a evidência anterior.");
            GetTree().Quit(11);
            return;
        }
        Directory.CreateDirectory(directory);
        try
        {
            string sourceHash = RigStore.Hash(png);
            await Import([png]);
            if (session is null) throw new InvalidDataException("A importação do PNG falhou.");
            AddCurrent();
            studioTabs.CurrentTab = poseTab;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (OS.GetCmdlineUserArgs().Contains("--pose-rig-sam-only"))
            {
                await poseRig!.AuditSam(directory, true);
                GD.Print("POSE_RIG_SAM_UI_PASS " + directory);
                GetTree().Quit();
                return;
            }
            var audit = await poseRig!.Audit(directory, red);

            string sources = Frames.ToJsonString();
            int duration = Selected[0]!["duration_ms"]!.GetValue<int>();
            Settings["segmentation"] = "alpha";
            Settings["impact_index"] = 0;
            var rig = RigStore.Load(audit.Bundle).Document;
            Settings["output_size"] = new JsonArray(rig.Width, rig.Height);
            await PrepareAsync();
            if (result is null) throw new InvalidDataException("Falha ao preparar a referência.");
            var originalRendered = RigRaster.Load(result["frames"]![0]!["file"]!.ToString());

            ReceiveRigFrames(ReadRigFrame(), audit.Pose, false, rig.SourceSha256);
            PoseRigEditor.CheckAudit(Selected.Count == 2 && RigFrameFile(1) == audit.Pose.Frames[0].File, "Anexar instância");
            string instance = SInstance(Selected[1]);
            Selected[1]!["marked"] = true;
            var replacing = ReadRigFrame();
            ReceiveRigFrames(replacing, new RigExport(audit.Animation.Directory, [audit.Animation.Frames[2]]), true, rig.SourceSha256);
            PoseRigEditor.CheckAudit(Selected.Count == 2 && SInstance(Selected[1]) == instance && Selected[1]!["marked"]!.GetValue<bool>()
                && Selected[1]!["duration_ms"]!.GetValue<int>() == 100, "Substituir imagem preserva ID, marca e duração");
            SelectChosen(0);
            ReceiveRigFrames(ReadRigFrame(), audit.Animation, false, rig.SourceSha256);
            PoseRigEditor.CheckAudit(Selected.Count == 6 && Settings["impact_index"]!.GetValue<int>() == 0
                && Selected[0]!["duration_ms"]!.GetValue<int>() == duration, "Ordem, impacto e timing originais");
            await PrepareAsync();
            if (result is null) throw new InvalidDataException("Falha ao preparar sequência com poses.");
            var mixed = result["frames"]!.AsArray();
            var after = RigRaster.Load(mixed[0]!["file"]!.ToString());
            PoseRigEditor.CheckAudit(after.Rgba.SequenceEqual(originalRendered.Rgba), "Frame comum inalterado ao misturar poses");
            for (int i = 1; i < mixed.Count; i++)
            {
                var derived = RigRaster.Load(RigFrameFile(i)!);
                var baked = RigRaster.Load(mixed[i]!["file"]!.ToString());
                PoseRigEditor.CheckAudit(derived.Rgba.SequenceEqual(baked.Rgba), "RGBA preparado igual à pose salva");
            }
            string savedSession = sessionPath;
            await LoadSessionAsync(savedSession);
            PoseRigEditor.CheckAudit(Selected.Count == 6 && result is not null && Frames.ToJsonString() == sources
                && RigFrameFile(1) == audit.Animation.Frames[2].File && RigStore.Hash(png) == sourceHash, "Sessão reaberta e fonte preservada");

            var character = new JsonObject { ["animations"] = new JsonArray(new JsonObject { ["id"] = "rig-audit" }), ["skills"] = new JsonArray() };
            CharacterAnimationImport.Apply(character, "rig-audit", audit.Ready, Path.Combine(ProjectRoot, "Game"));
            PoseRigEditor.CheckAudit(character["animations"]![0]!["frames"]!.AsArray().Count == 4, "Ready aplicado à ficha em memória");

            var report = new JsonObject
            {
                ["passed"] = true, ["source_sha256"] = sourceHash, ["bundle"] = audit.Bundle,
                ["session"] = savedSession, ["sequence_manifest"] = manifestPath, ["ready"] = audit.Ready,
                ["pose"] = audit.Pose.Frames[0].File, ["timeline"] = audit.Animation.Directory,
                ["checks"] = new JsonArray("recorte RGBA e pixels originais", "pincel, Undo/Redo, restaurar",
                    "dividir, combinar, duplicar, ordem, clonar, grupo", "pivô e hierarquia",
                    "escala proporcional, opacidade, espelho, movimento", "interpolação e reprodução",
                    "salvar e reabrir", "exportar e importar em memória", "anexar, substituir e preparar a sequência")
            };
            File.WriteAllText(Path.Combine(directory, "result.json"), report.ToJsonString(CharacterLibrary.Pretty));
            GD.Print("POSE_RIG_AUDIT_PASS " + directory);
            GetTree().Quit();
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(directory, $"failure-{Guid.NewGuid():N}.log"), error.ToString());
            GD.PushError(error.ToString());
            GetTree().Quit(11);
        }
    }
}
