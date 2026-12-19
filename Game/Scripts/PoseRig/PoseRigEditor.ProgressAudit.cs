using Godot;
using Environment = System.Environment;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    internal async Task AuditProgress(string directory, CheckBox[] marks, string description, string? handRig, bool cacheOnly)
    {
        var cues = new List<object>();
        void Mark(string name) => cues.Add(new { name, frame = Engine.GetProcessFrames(), unix_ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        async Task Capture(string name)
        {
            Mark(name);
            await AuditCapture(Path.Combine(directory, name + ".png"));
        }

        try
        {
            await Task.Delay(1200);
            await AuditClick(GuideButton(this, "Usar frame selecionado"));
            var initial = Require();
            CheckAudit(initial.Parts.Length == 0 && source!.HasTransparency(), "Carrega o frame preparado da sessão");
            Mark("ajuda-inicio");
            await AuditClick(GuideButton(canvas.GetParent(), "? AJUDA"));
            var helpWindow = GetChildren().OfType<AcceptDialog>().Single(d => d.Title.Contains("Ajuda"));
            await Capture("01-ajuda");
            await Task.Delay(4000);
            var closeHelp = helpWindow.GetOkButton();
            await AuditAt(GetViewport(), (Vector2)helpWindow.Position + closeHelp.GetGlobalTransformWithCanvas() * (closeHelp.Size / 2));
            CheckAudit(!IsInstanceValid(helpWindow) || !helpWindow.Visible, "Ajuda fecha pelo botão Fechar");

            await AuditTab(3);
            await AuditClick(prompt);
            prompt.Text = description;
            Mark("novo-inicio");
            await AuditClick(GuideButton(this, "Identificar parte"));
            if (cacheOnly)
            {
                await AwaitRigJob();
                CheckAudit(samRun!.Frames[0].State == SamState.Cached && Require().Parts.Length == 1,
                    "Resposta validada do cache legado e camada aplicada · " + samStage.Text);
            }
            else
            {
                await AwaitProgress(() => samActive == 0 && samStage.Text.Contains("Carregando modelo"), "etapa real de carregamento");
                CheckAudit(samBar.Indeterminate && samMetrics.Text.Contains("0/1"), "Sem percentual estimado no carregamento");
                await Capture("02-carregando");
                await AwaitProgress(() => samActive == 0 && samStage.Text.Contains("Analisando o personagem"), "etapa real de inferência");
                CheckAudit(samBar.Indeterminate, "Sem percentual estimado na inferência");
                await Capture("03-inferencia");
                await AwaitRigJob();
                CheckAudit(samRun!.Frames[0].State == SamState.Done && Require().Parts.Length == 1,
                    "Inferência nova terminou e a camada foi aplicada · " + status.Text);
                await Capture("04-concluido");
                await Task.Delay(3000);
                Mark("cache-inicio");
                await AuditClick(undo);
                await AuditClick(GuideButton(this, "Identificar parte"));
                await AwaitRigJob();
                CheckAudit(samRun!.Frames[0].State == SamState.Cached && Require().Parts.Length == 1
                    && samStage.Text.Contains("RESULTADO RECUPERADO DO CACHE"), "Resposta validada do cache e camada aplicada");
            }
            await Capture("05-cache");
            await Task.Delay(2600);
            await AuditClick(undo);

            Mark("marcar-inicio");
            foreach (var mark in marks)
                if (!mark.ButtonPressed) await AuditClick(mark);
            await AuditClick(samMarked);
            CheckAudit(samMarked.ButtonPressed && marks.All(m => m.ButtonPressed), "Seleção real do lote pelas marcas da sequência");
            Mark("lote-inicio");
            await AuditClick(GuideButton(this, "Identificar parte"));
            await AwaitProgress(() => samActive == 1 && samRun!.Frames[0].State == SamState.Cached,
                "primeiro resultado salvo e segundo em andamento");
            CheckAudit(samBatchBar.Value is > 33 and < 34 && samMetrics.Text.Contains("2 de 3"), "Percentual calculado a partir do rig gravado");
            await Capture("06-lote-em-andamento");
            await AuditClick(samDetailsButton);
            CheckAudit(!samDetails.Visible && job is not null, "Painel responde durante o processamento");
            await AuditClick(samDetailsButton);

            await AwaitProgress(() => samActive == 2 && samRun!.Frames[1].Finished, "dois rigs persistidos antes do cancelamento");
            await AwaitProgress(() => samActive == 2 && samStage.Text.Contains("Verificando Python"), "worker do terceiro frame iniciado");
            var completed = samRun!.Frames.Take(2).Select(f => f.RigFile!).ToArray();
            await Capture("07-lote-dois-de-tres");
            Mark("cancelar-inicio");
            await AuditClick(samCancel);
            await AwaitRigJob();
            CheckAudit(samRun.Frames[2].State == SamState.Cancelled && samRun.Frames[2].RigFile is null
                && completed.All(File.Exists) && ReferenceEquals(initial, Require()), "Cancelar preserva os dois rigs e o rig ativo");
            await Capture("08-cancelado");
            await Task.Delay(3500);

            Mark("retomar-inicio");
            await AuditClick(samRetry);
            await AwaitRigJob();
            bool batchComplete = samRun.Frames.All(f => f.Finished);
            CheckAudit(completed.SequenceEqual(samRun.Frames.Take(2).Select(f => f.RigFile!)), "Retomada preserva o caminho dos rigs concluídos");
            if (batchComplete)
            {
                CheckAudit(samBatchBar.Value == 100, "O percentual final reflete os três rigs concluídos");
                await Capture("09-lote-concluido");
            }
            else
            {
                CheckAudit(cacheOnly && samStage.Text.Contains("VRAM"), "Retomada do frame pendente · " + samStage.Text);
                await Capture("09-lote-vram");
            }
            await AuditAt(samFrames.GetViewport(), samFrames.GetGlobalTransformWithCanvas() * new Vector2(26, 14));
            CheckAudit(!samOpen.Disabled, "O rig concluído está acessível na lista");
            await AuditClick(samOpen);
            CheckAudit(Require().Parts is [{ Name: var name }] && name == description && lastRigPath == completed[0], "Rig de lote reaberto pela interface");
            await Capture("10-rig-do-lote");
            await Task.Delay(2600);
            var output = samRun.Frames.Select(f => new { f.Label, state = f.State.ToString(), f.RigFile }).ToArray();

            Mark("erro-inicio");
            const string checkpoint = "VSS_POSE_SAM31_CHECKPOINT";
            string? originalCheckpoint = Environment.GetEnvironmentVariable(checkpoint);
            try
            {
                Environment.SetEnvironmentVariable(checkpoint, Path.Combine(directory, "checkpoint-ausente.safetensors"));
                await AuditClick(GuideButton(this, "Verificar motor local"));
                await AwaitRigJob();
                CheckAudit(samStage.Text.Contains("Falha na etapa “Verificando motor local”") && samRetry.Visible,
                    "Erro atribuído à etapa real de verificação");
                await Capture("11-erro");
                await Task.Delay(3200);
            }
            finally { Environment.SetEnvironmentVariable(checkpoint, originalCheckpoint); }
            Mark("diagnostico-retomar");
            await AuditClick(samRetry);
            await AwaitRigJob();
            CheckAudit(samStage.Text.Contains("Motor disponível") || cacheOnly && samStage.Text.Contains("VRAM disponível"),
                "Retentativa do diagnóstico com checkpoint restaurado");
            await Capture("12-diagnostico");
            await Task.Delay(3200);
            await AuditClick(samClose);

            if (handRig is not null)
            {
                Mark("mao-inicio");
                await AuditHandPractice(handRig, Capture);
            }

            RigStore.WriteNew(Path.Combine(directory, "progress-verified.json"), new
            {
                engine = "SAM 3.1 · Multiplex", description, newInference = !cacheOnly || batchComplete, verifiedCache = true,
                canceledFrame = 3, preservedRigs = completed, output, responsiveDuringInference = true,
                batchComplete, errorAndRetry = true, handUndoRedo = handRig is not null
            });
            Mark("fim");
        }
        finally { RigStore.WriteNew(Path.Combine(directory, "cues.json"), cues); }
    }

    private async Task AuditHandPractice(string path, Func<string, Task> capture)
    {
        OpenRig(path);
        await AuditTab(0);
        var hand = Require().Parts.Single(p => p.Name == "Mão direita");
        await AuditClick(Descendants(layerRows).OfType<Button>().Single(b => b.Text == hand.Name));
        await AuditClick(toolButtons[RigTool.Resize]);
        sx.Value = 1;
        await capture("13-mao-antes");
        await Task.Delay(2200);
        await AuditClick(sx.GetLineEdit());
        sx.Value = .8;
        await capture("14-mao-depois");
        CheckAudit(Math.Abs(Selected!.Transform.ScaleY - .8) < .001, "Escala proporcional da mão");
        await Task.Delay(2200);
        await AuditClick(undo);
        CheckAudit(Math.Abs(sx.Value - 1) < .001, "Desfazer a escala da mão");
        await capture("15-mao-desfeita");
        await Task.Delay(1800);
        await AuditClick(redo);
        CheckAudit(Math.Abs(sx.Value - .8) < .001, "Refazer a escala da mão");
        await capture("16-mao-refeita");
        await AuditTab(2);
        await AuditClick(poseName);
        poseName.Text = "Mão ajustada · tutorial";
        await AuditClick(GuideButton(this, "Nova pose"));
        await AuditClick(GuideButton(this, "Salvar rig"));
        await capture("17-mao-pose-salva");
        await Task.Delay(4200);
    }

    private static Button GuideButton(Node parent, string label) => Descendants(parent).OfType<Button>().First(b => b.Text == label);

    private async Task AuditTab(int index)
    {
        var tabs = controlPages.GetTabBar();
        await AuditAt(tabs.GetViewport(), tabs.GetGlobalTransformWithCanvas() * tabs.GetTabRect(index).GetCenter());
        CheckAudit(controlPages.CurrentTab == index, "Aba acessível pelo mouse");
    }

    private async Task AuditClick(Control control)
    {
        if(ContextualLayout)
        {
            for(int i=0;i<WorkspaceInspectors.Length;i++)
                if(WorkspaceInspectors[i].IsAncestorOf(control))SetWorkspaceStage(i);
            if(WorkspaceSequenceInspector.IsAncestorOf(control)||WorkspaceSequenceExport.IsAncestorOf(control))SetWorkspaceSequence(true);
            var ancestors=new List<Node>();
            for(Node? n=control.GetParent();n is not null;n=n.GetParent())ancestors.Add(n);
            foreach(var n in ancestors.AsEnumerable().Reverse())
                if(n is VBoxContainer&&n.GetParent() is VBoxContainer wrap&&wrap.GetChildCount()>0&&wrap.GetChild(0) is Button{ToggleMode:true} fold)
                    fold.ButtonPressed=true;
        }
        for (Node? current = control.GetParent(); current is not null; current = current.GetParent())
            if (current is ScrollContainer scroll) scroll.EnsureControlVisible(control);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CheckAudit(control.IsVisibleInTree(), "Controle visível na gravação · " + control.Name);
        await AuditAt(control.GetViewport(), control.GetGlobalTransformWithCanvas() * (control.Size / 2));
    }

    private async Task AuditAt(Viewport viewport, Vector2 point)
    {
        using var motion = new InputEventMouseMotion { Position = point, GlobalPosition = point };
        if(ContextualLayout&&OS.GetCmdlineUserArgs().Any(a=>a.StartsWith("--pose-workbench-audit=")))
        {
            // Keep one synthetic click together; native input must not interleave its press/release.
            using var down=new InputEventMouseButton{Position=point,GlobalPosition=point,ButtonIndex=MouseButton.Left,Pressed=true};
            using var up=new InputEventMouseButton{Position=point,GlobalPosition=point,ButtonIndex=MouseButton.Left};
            viewport.PushInput(motion,true);viewport.PushInput(down,true);viewport.PushInput(up,true);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);await Task.Delay(30);
            return;
        }
        viewport.PushInput(motion, true);
        await Task.Delay(130);
        using var press = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, Pressed = true };
        viewport.PushInput(press, true);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        using var release = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left };
        viewport.PushInput(release, true);
        await Task.Delay(400);
    }

    private async Task AwaitProgress(Func<bool> ready, string stage)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!ready() && job is not null && watch.Elapsed < TimeSpan.FromMinutes(3))
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CheckAudit(ready(), $"Esperado {stage} · {samStage.Text}");
    }
}
