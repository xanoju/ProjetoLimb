using Godot;
using System.Text.Json.Nodes;

public partial class VideoSpriteStudioView
{
    private async Task RunWorkbenchAudit(string directory)
    {
        try
        {
            if(Directory.Exists(directory))throw new IOException("Use uma pasta de teste nova.");
            Directory.CreateDirectory(directory);
            var args=OS.GetCmdlineUserArgs();
            string rig=args.First(a=>a.StartsWith("--pose-rig-file="))["--pose-rig-file=".Length..];
            string proof=Path.Combine(ProjectRoot,"PrivateReview/PoseRigStudio/joints-study-20261111T005855540Z/revisao-v4");
            var initialFrames=Frames.ToJsonString();
            var initialSelected=Selected.ToJsonString();
            var result=await poseRig!.AuditWorkbench(directory,rig,proof);
            if(Frames.ToJsonString()!=initialFrames||Selected.ToJsonString()!=initialSelected)throw new InvalidDataException("A navegação do rig modificou a sequência do vídeo.");
            result["source_sequence_unchanged"]=true;
            result["media_checks"]=await AuditWorkbenchMedia(directory);
            File.WriteAllText(Path.Combine(directory,"results.json"),result.ToJsonString(CharacterLibrary.Pretty));
            GD.Print("POSE_RIG_WORKBENCH_PASS "+directory);
            GetTree().Quit();
        }
        catch(Exception error)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,"failure.log"),error.ToString());
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory,"failure.png"));
            GD.PushError(error.ToString());
            GetTree().Quit(12);
        }
    }

    private async Task RunSingleImageAudit(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) throw new IOException("Use uma pasta de teste nova.");
            Directory.CreateDirectory(directory);
            if (session is null || poseRig is null) throw new InvalidDataException("Sessão ou PoseRig ausente.");
            if (Frames.Count != 1) throw new InvalidDataException($"Esperado 1 frame, obtido {Frames.Count}.");
            string? timing = session["source"]?["timing"]?.GetValue<string>();
            if (timing != "single_image") throw new InvalidDataException($"Timing inesperado: {timing}.");
            if (Selected.Count != 1) throw new InvalidDataException($"Esperado frame 0 selecionado, obtido {Selected.Count}.");
            if (!poseRig.HasOpaqueSource) throw new InvalidDataException("Esperado opaqueSource=true para JPG opaco.");
            if (poseRig.WorkspaceStage != 1 || !poseRig.WorkspaceParts)
                throw new InvalidDataException($"Estágio inicial inesperado: stage={poseRig.WorkspaceStage}, parts={poseRig.WorkspaceParts}.");

            GetWindow().Size = new Vector2I(1920, 1080);
            for (int f = 0; f < 4; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var issuesStage2Parts = AuthoringUiEvidence.LayoutIssues(this);
            await AuthoringUiEvidence.Capture(this, directory, "02-separar-partes");

            poseRig.SetWorkspaceParts(false);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var issuesStage2Bg = AuthoringUiEvidence.LayoutIssues(this);
            await AuthoringUiEvidence.Capture(this, directory, "02-separar-fundo");
            poseRig.SetWorkspaceParts(true);

            poseRig.SetWorkspaceStage(0);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var issuesStage1 = AuthoringUiEvidence.LayoutIssues(this);
            await AuthoringUiEvidence.Capture(this, directory, "01-importar");

            if (Settings["output_size"]![0]!.GetValue<int>() != 320 || Settings["output_size"]![1]!.GetValue<int>() != 320)
                throw new InvalidDataException($"Esperado output_size=[320,320] para preservar resolução, obtido {Settings["output_size"]!.ToJsonString()}.");
            Set("output_size", new JsonArray(128, 128));
            if (sequenceUndo.Count == 0)
                throw new InvalidDataException("Esperado registro no histórico UndoSequenceAction.");
            UndoSequenceAction();
            if (Settings["output_size"]![0]!.GetValue<int>() != 320)
                throw new InvalidDataException("UndoSequenceAction não restaurou output_size=[320,320].");

            poseRig.SetWorkspaceStage(5);
            poseRig.SetWorkspaceSequence(true);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var issuesStage6Seq = AuthoringUiEvidence.LayoutIssues(this);
            await AuthoringUiEvidence.Capture(this, directory, "06-exportar-sequencia");
            poseRig.SetWorkspaceSequence(false);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var issuesStage6 = AuthoringUiEvidence.LayoutIssues(this);
            await AuthoringUiEvidence.Capture(this, directory, "06-exportar");

            // Test multi-image append + 1:1 overlaid proportion comparison
            string comparePngPath = Path.Combine(directory, "garoto-compare.png");
            using (var secondImg = Image.CreateEmpty(240, 380, false, Image.Format.Rgba8))
            {
                secondImg.Fill(new Color(0, 0, 0, 0));
                secondImg.FillRect(new Rect2I(70, 30, 100, 95), new Color(0.28f, 0.72f, 0.92f, 1));
                secondImg.FillRect(new Rect2I(60, 130, 120, 210), new Color(0.20f, 0.45f, 0.85f, 1));
                secondImg.SavePng(comparePngPath);
            }
            await AppendImages([comparePngPath]);
            if (Frames.Count != 2 || Selected.Count != 2)
                throw new InvalidDataException($"Esperado 2 frames após append, obtido frames={Frames.Count}, selected={Selected.Count}.");
            var candidates = ReadComparisonFrameCandidates();
            if (candidates.Length != 1)
                throw new InvalidDataException($"Esperado 1 candidato de comparação, obtido {candidates.Length}.");
            poseRig.LoadSingleImageIntoWorkspace();
            poseRig.SetWorkspaceStage(3);
            poseRig.LoadComparisonImage(candidates[0].File);
            SyncContextualWorkbench();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var issuesStage4Compare = AuthoringUiEvidence.LayoutIssues(this);
            await AuthoringUiEvidence.Capture(this, directory, "04-comparar");

            var allIssues = new JsonArray();
            foreach (var issue in issuesStage2Parts.Concat(issuesStage2Bg).Concat(issuesStage1).Concat(issuesStage6Seq).Concat(issuesStage6).Concat(issuesStage4Compare))
                allIssues.Add(issue);
            if (allIssues.Count > 0)
                throw new InvalidDataException("Problemas de layout: " + allIssues.ToJsonString());

            var report = new JsonObject
            {
                ["frame_count"] = Frames.Count,
                ["timing"] = session["source"]?["timing"]?.GetValue<string>(),
                ["selected_count"] = Selected.Count,
                ["initial_stage"] = 1,
                ["initial_parts"] = true,
                ["has_opaque_source"] = poseRig.HasOpaqueSource,
                ["comparison_candidates"] = candidates.Length,
                ["layout_issues"] = 0
            };
            File.WriteAllText(Path.Combine(directory, "results.json"), report.ToJsonString(CharacterLibrary.Pretty));
            GD.Print("SINGLE_IMAGE_AUDIT_PASS " + directory);
            GetTree().Quit();
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "failure.log"), error.ToString());
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, "failure.png"));
            GD.PushError(error.ToString());
            GetTree().Quit(12);
        }
    }
}
