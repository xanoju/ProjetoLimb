using Godot;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Environment = System.Environment;
using FileAccess = System.IO.FileAccess;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    internal async Task AuditInpaint(string directory, string file, string proof)
    {
        string priorHash = RigStore.Hash(file);
        OpenRig(file);
        var existing = Require();
        var rest = existing.Parts.ToDictionary(p => p.Id, p => p.Rest);
        Commit(existing with { Keys = [new(0, existing.Capture()), new(600, rest)] });
        Scrub(0);
        var initial = Require();
        var before = RigPixels.Render(initial, layers!, initial.Sample(0));
        CheckAudit(before.Rgba.SequenceEqual(RigRaster.Load(Path.Combine(proof, "danificado.png")).Rgba),
            "O rig reaberto reproduz o sprite danificado da prova");

        await AuditClick(inpaint);
        await AwaitRigJob();
        var dialog = GetNode<RigInpaintDialog>("RigInpaintDialog");
        var evidence = await dialog.AuditInpaint(directory, proof, ClickDialog, AtDialog, AuditCapture);
        CheckAudit(ReferenceEquals(initial, Require()), "Prévia e cancelamento mantêm o rig intacto");
        await ClickDialog(GuideButton(dialog, "Aplicar Reparo IA"));
        var repaired = Require();
        var part = repaired.Parts.Last();
        CheckAudit(part.Name == "Reparo IA" && part.AssetId is { } assetId && assets.ContainsKey(assetId) && !part.ClaimsOriginal,
            "Aplicação cria um PNG em camada independente");
        CheckAudit(preview && time == 0 && SameExistingRig(initial, repaired)
            && RigPixels.Render(repaired, layers!, repaired.Sample(0)).Rgba.SequenceEqual(evidence.After.Rgba),
            "Resultado da prévia corresponde ao rig na timeline e preserva as camadas e chaves anteriores");
        await AuditCapture(Path.Combine(directory, "06-camada-aplicada.png"));

        await AuditClick(undo);
        CheckAudit(ReferenceEquals(initial, Require()) && RigPixels.Render(initial, layers!).Rgba.SequenceEqual(before.Rgba), "Desfazer recupera o RGBA anterior");
        await AuditClick(redo);
        CheckAudit(ReferenceEquals(repaired, Require()) && RigPixels.Render(repaired, layers!).Rgba.SequenceEqual(evidence.After.Rgba),
            "Refazer recupera os pixels e a identidade da camada");
        await AuditClick(GuideButton(this, "Salvar rig"));
        string bundle = lastRigPath!;
        CheckAudit(bundle != file && File.Exists(bundle), "Salvar rig gravou uma nova cópia · " + status.Text);
        await AuditClick(reopen);
        CheckAudit(!ReferenceEquals(repaired, Require()) && Require().Parts.Last().Id == part.Id,
            "Última cópia reabriu a camada salva · " + status.Text);
        CheckAudit(SameExistingRig(initial, Require()) && RigPixels.Render(Require(), layers!).Rgba.SequenceEqual(evidence.After.Rgba),
            "Rig reaberto do disco mantém a composição, a pose e os pivôs");

        await AuditTab(2);
        await AuditClick(GuideButton(this, "Exportar pose PNG"));
        await AwaitRigJob();
        const string pngPrefix = "Pose PNG RGBA · ";
        CheckAudit(status.Text.StartsWith(pngPrefix), "Exportação PNG terminou · " + status.Text);
        string exported = status.Text[pngPrefix.Length..];
        CheckAudit(RigRaster.Load(exported).Rgba.SequenceEqual(evidence.After.Rgba), "PNG exportado tem o mesmo RGBA da prévia");

        await AuditClick(GuideButton(this, "PNG / sheet / GIF / APNG"));
        await AwaitRigJob();
        const string packagePrefix = "PNG, sheet, GIF e APNG · ";
        CheckAudit(status.Text.StartsWith(packagePrefix), "Exportação do pacote terminou · " + status.Text);
        string pack = status.Text[packagePrefix.Length..];
        CheckAudit(new[] { "frame-000.png", "spritesheet.png", "preview.gif", "preview.apng" }.All(name => File.Exists(Path.Combine(pack, name)))
            && RigRaster.Load(Path.Combine(pack, "frame-000.png")).Rgba.SequenceEqual(evidence.After.Rgba), "Primeiro PNG do pacote é igual à prévia");
        CheckAudit(RigStore.Hash(file) == priorHash, "O rig original de entrada manteve seu SHA-256");
        RigStore.WriteNew(Path.Combine(directory, "ui-verified.json"), new
        {
            bundle, exported, pack, priorHash, maskedPixels = evidence.Pixels, changedOutside = 0,
            suggestedPixels = evidence.Suggested, evidence.Progress, brush = true, erase = true,
            gpuLock = true, cancellation = true, missingWeight = true, undoRedo = true, reload = true,
            existingLayers = initial.Parts.Length, poses = initial.Poses.Length, keys = initial.Keys.Length,
            previewEqualsExport = true, rgbaSha256 = RigStore.Hash(evidence.After)
        });

        Task AtDialog(Vector2 point) => AuditAt(GetViewport(), (Vector2)dialog.Position + point);
        Task ClickDialog(Control control) => AtDialog(control.GetGlobalTransformWithCanvas() * (control.Size / 2));
    }

    private static bool SameExistingRig(RigDocument before, RigDocument after) =>
        JsonSerializer.Serialize(before, RigStore.Json) == JsonSerializer.Serialize(after with { Parts = after.Parts[..^1] }, RigStore.Json);
}

internal sealed partial class RigInpaintDialog
{
    internal async Task<(RigRaster After, int Pixels, int Suggested, string Progress)> AuditInpaint(string directory, string proof,
        Func<Control, Task> click, Func<Vector2, Task> at, Func<string, Task> capture)
    {
        int candidates = pixels;
        PoseRigEditor.CheckAudit(candidates > 0 && progress.Value == 0 && accept.Disabled, "Detecção propõe uma máscara na pose danificada");
        await Capture("01-sugestao");
        var buttons = maskTools.GetChildren().OfType<Button>().ToDictionary(b => b.Text);
        await click(buttons["Limpar"]);
        PoseRigEditor.CheckAudit(pixels == 0, "Limpar zera a máscara pelo botão");
        await BrushCenter();
        PoseRigEditor.CheckAudit(pixels > 0 && !generate.Disabled, "Pincel acionado por mouse pinta a máscara");
        await click(erase);
        PoseRigEditor.CheckAudit(erase.ButtonPressed, "Controle Apagar alterna o pincel");
        await BrushCenter();
        PoseRigEditor.CheckAudit(pixels == 0 && generate.Disabled, $"Borracha remove o traço e impede geração vazia · {pixels} pixels restantes");
        await click(erase);
        await click(buttons["Sugerir máscara"]);
        PoseRigEditor.CheckAudit(pixels == candidates, "Botão recupera a sugestão inicial");
        LoadMask(Path.Combine(proof, "mascara.png"));
        LoadReference(Path.Combine(proof, "referencia.png"));
        var request = JsonNode.Parse(File.ReadAllText(Path.Combine(proof, "request.json")))!;
        prompt.Text = request["text"]!.GetValue<string>();
        int maskCount = pixels;

        const string weight = "VSS_POSE_FLUX_UNET";
        string? savedWeight = Environment.GetEnvironmentVariable(weight);
        try
        {
            Environment.SetEnvironmentVariable(weight, Path.Combine(directory, "peso-ausente.safetensors"));
            await click(generate);
            await WaitFor(() => cancellation is null, "erro de peso ausente");
            PoseRigEditor.CheckAudit(status.Text.Contains("Peso local unet indisponível") && !generate.Disabled && accept.Disabled,
                "Erro do motor aparece no estágio de verificação e permite retentar");
            await Capture("02-erro-real");
        }
        finally { Environment.SetEnvironmentVariable(weight, savedWeight); }

        await click(generate);
        await WaitFor(() => lastStage.StartsWith("Carregando encoder Qwen") && cancellation is not null, "carregamento real do encoder");
        PoseRigEditor.CheckAudit(progress.Indeterminate && IsWorkerLocked(), "Carregamento sem percentual estimado e GPU exclusiva para o worker");
        await Capture("03-carregando");
        await click(cancel);
        await WaitFor(() => cancellation is null, "cancelamento do worker");
        PoseRigEditor.CheckAudit(status.Text.Contains("cancelada") && pixels == maskCount && accept.Disabled && !IsWorkerLocked(),
            "Cancelar preserva a máscara e só libera a trava após saída do worker");
        await Capture("04-cancelado");

        await click(generate);
        await WaitFor(() => !progress.Indeterminate && progress.Value is > 0 and < 100, "passo de inferência informado pelo worker");
        string progressText = status.Text;
        await Capture("05a-inferencia");
        await WaitFor(() => cancellation is null, "resultado do FLUX");
        PoseRigEditor.CheckAudit(patch is not null && progress.Value == 100 && !accept.Disabled && !showMask.ButtonPressed,
            "Prévia concluída com o resultado do FLUX · " + status.Text);
        var after = RigPixels.Overlay(before, patch!);
        int changed = 0;
        for (int i = 0; i < mask.Length; i++)
        {
            if (before.Rgba.AsSpan(i * 4, 4).SequenceEqual(after.Rgba.AsSpan(i * 4, 4))) continue;
            PoseRigEditor.CheckAudit(mask[i] != 0, "Nenhum pixel alterado fora da máscara");
            changed++;
        }
        PoseRigEditor.CheckAudit(changed > 0 && maskCount == pixels, "O resultado altera os pixels marcados");
        before.Save(Path.Combine(directory, "ui-antes.png"));
        after.Save(Path.Combine(directory, "ui-depois.png"));
        await Capture("05b-previa-real");
        return (after, pixels, candidates, progressText);

        Task Capture(string name) => capture(Path.Combine(directory, name + ".png"));
        Task BrushCenter() => at(input.GetGlobalTransformWithCanvas() * input.ImageRect.GetCenter());

        bool IsWorkerLocked()
        {
            string file = Path.Combine(project, "PrivateReview", "PoseRigStudio", "local-ai.lock");
            try { using var _ = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None); return false; }
            catch (IOException e) when ((e.HResult & 0xffff) is 32 or 33) { return true; }
        }

        async Task WaitFor(Func<bool> condition, string stage)
        {
            var watch = Stopwatch.StartNew();
            while (!condition() && watch.Elapsed < TimeSpan.FromMinutes(4))
            {
                if (cancellation is null && stage is "carregamento real do encoder" or "passo de inferência informado pelo worker") break;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            PoseRigEditor.CheckAudit(condition(), $"Esperado {stage} · {status.Text}");
        }
    }
}
