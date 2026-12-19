using Godot;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    internal async Task AuditJoints(string directory, string proof)
    {
        string rigFile = Path.Combine(proof, "rig-preparado", "rig.json");
        string rigHash = RigStore.Hash(rigFile);
        var data = JsonNode.Parse(File.ReadAllText(Path.Combine(proof, "plan.json")))!.AsObject();
        OpenRig(rigFile);
        var initial = Require();
        var initialLayers = layers!;
        var reference = RigPixels.Render(initial, initialLayers);
        var output = new List<object>();

        await AuditClick(completeJoints);
        await AwaitRigJob();
        var dialog = GetNode<RigJointDialog>("RigJointDialog");
        await AuditCapture(Path.Combine(directory, "01-analise-de-camadas.png"));
        string[] order = ["Torso e saiote", "Braço direito", "Espada", "Perna direita", "Perna esquerda"];

        for (int i = 0; i < order.Length; i++)
        {
            var entry = data[order[i]]!.AsObject();
            string id = entry["id"]!.GetValue<string>();
            int index = Array.FindIndex(initial.Parts, p => p.Id == id);
            var list = Descendants(dialog).OfType<ItemList>().Single();
            var position = list.GetItemRect(index).GetCenter();
            await AuditAt(GetViewport(), (Vector2)dialog.Position + list.GetGlobalTransformWithCanvas() * position);
            CheckAudit(list.GetSelectedItems() is [int selected] && selected == index, "Parte selecionada com o mouse · " + order[i]);
            await ClickDialog(dialog, GuideButton(dialog, "Revisar parte"));
            var review = GetNode<RigInpaintDialog>("RigJointReview");
            var beforeApproval = Require();
            if (i == 0)
            {
                await ClickDialog(review, GuideButton(review, "Fechar"));
                CheckAudit(ReferenceEquals(beforeApproval, Require()), "Fechar uma revisão não altera o rig");
                await ClickDialog(dialog, GuideButton(dialog, "Revisar parte"));
                review = GetNode<RigInpaintDialog>("RigJointReview");
            }
            string name = $"parte-{i + 1:00}";
            var generated = await review.AuditGenerateJoint(entry, directory, name, c => ClickDialog(review, c), AuditCapture);
            CheckAudit(ReferenceEquals(beforeApproval, Require()), "Prévia sem aprovar mantém o rig · " + order[i]);
            await ClickDialog(review, GuideButton(review, "Aprovar parte"));
            var current = Require();
            var part = current.Parts[index];
            CheckAudit(part.CompletionAssetId is not null && current.Parts.Count(p => p.CompletionAssetId is not null) == i + 1,
                "Aprovação independente · " + order[i] + " · " + status.Text);
            CheckAudit(part with { CompletionAssetId = null } == initial.Parts[index], "Identidade e recorte da parte preservados");
            var materialized = RigPixels.Materialize(layers!.Parts[id], current.Width, current.Height);
            CheckAudit(materialized.Rgba.SequenceEqual(generated.After.Rgba), "Camada renderizada corresponde à prévia aprovada");
            output.Add(new { part.Name, part.Id, part.CompletionAssetId, generated.Pixels, generated.Metrics });
        }

        var completed = Require();
        CheckAudit(RigPixels.Render(completed, layers!).Rgba.SequenceEqual(reference.Rgba), "A composição da pose neutra é idêntica em RGBA");
        CheckAudit(JsonSerializer.Serialize(initial, RigStore.Json) == JsonSerializer.Serialize(completed with
        {
            Parts = completed.Parts.Select(p => p with { CompletionAssetId = null }).ToArray()
        }, RigStore.Json), "IDs, máscaras, transformações, hierarquia, poses e chaves preexistentes intactos");
        await AuditCapture(Path.Combine(directory, "07-cinco-partes-aprovadas.png"));
        await ClickDialog(dialog, GuideButton(dialog, "Fechar"));
        await AuditClick(undo);
        CheckAudit(Require().Parts.Count(p => p.CompletionAssetId is not null) == 4, "Undo retira apenas a última aprovação");
        await AuditClick(redo);
        CheckAudit(ReferenceEquals(completed, Require()), "Redo recupera o mesmo complemento");

        var poses = DemoPoses(completed);
        const int interval = 2100;
        var keys = new List<RigKey> { new(0, completed.Capture()), new(600, completed.Capture()) };
        for (int i = 0; i < poses.Length; i++)
        {
            keys.Add(new(i * interval + 1600, poses[i].Parts));
            keys.Add(new((i + 1) * interval + 200, poses[i].Parts));
        }
        var demo = completed with { Poses = [.. completed.Poses, .. poses], Keys = [.. keys], DurationMs = 11700, Fps = 15, Loop = false };
        Commit(demo);

        await AuditClick(completeJoints);
        await AwaitRigJob();
        dialog = GetNode<RigJointDialog>("RigJointDialog");
        var completedRows = Descendants(dialog).OfType<ItemList>().Single();
        CheckAudit(Enumerable.Range(0, completedRows.ItemCount).Count(i => completedRows.GetItemText(i).EndsWith("Completada")) == 5,
            "A análise reutiliza as camadas completadas");
        await ClickDialog(dialog, GuideButton(dialog, "Salvar rig e PNGs"));
        await AwaitRigJob();
        string savedFile = lastRigPath!;
        CheckAudit(File.Exists(savedFile) && File.Exists(Path.Combine(Path.GetDirectoryName(savedFile)!, "camadas-rgba", "parts.json")), "Rig e PNGs alinhados salvos");
        await ClickDialog(dialog, GuideButton(dialog, "Fechar"));
        await AuditClick(reopen);
        CheckAudit(!ReferenceEquals(demo, Require()) && JsonSerializer.Serialize(demo, RigStore.Json) == JsonSerializer.Serialize(Require(), RigStore.Json),
            "Reabertura preserva partes, poses, chaves e complementos");
        CheckAudit(RigStore.Hash(rigFile) == rigHash, "Rig de entrada preservado");
        Select(null);
        ChooseTool(RigTool.Select);
        canvas.FullCanvas();

        string beforeDir = Path.Combine(directory, "antes"), afterDir = Path.Combine(directory, "depois");
        Directory.CreateDirectory(beforeDir);
        Directory.CreateDirectory(afterDir);
        reference.Save(Path.Combine(directory, "repouso.png"));
        for (int i = 0; i < poses.Length; i++)
        {
            int ms = i * interval + 1700;
            Scrub(ms);
            var positions = Require().Sample(ms);
            var before = RigPixels.Render(initial, initialLayers, positions);
            var after = RigPixels.Render(Require(), layers!, positions);
            before.Save(Path.Combine(beforeDir, $"pose-{i + 1:00}.png"));
            after.Save(Path.Combine(afterDir, $"pose-{i + 1:00}.png"));
            await AuditCapture(Path.Combine(directory, $"pose-{i + 1:00}-studio.png"));
        }
        var animation = await Task.Run(() => RigStore.Export(ProjectRoot, Require(), layers!, true, 100, CancellationToken.None));
        var baseAnimation = await Task.Run(() => RigStore.Export(ProjectRoot, demo, initialLayers, true, 100, CancellationToken.None));
        RigStore.WriteNew(Path.Combine(directory, "joints-verified.json"), new
        {
            savedFile, rigHash, approved = output, poses = poses.Select(p => p.Name), animation, baseAnimation,
            sameVisiblePixels = true, exactRest = true, undoRedo = true, reload = true, approvalPerPart = true
        });

        Task ClickDialog(Window window, Control control) => AuditAt(GetViewport(),
            (Vector2)window.Position + control.GetGlobalTransformWithCanvas() * (control.Size / 2));
    }

    private static RigPose[] DemoPoses(RigDocument rig)
    {
        string Id(string name) => rig.Parts.Single(p => p.Name == name).Id;
        string arm = Id("Braço direito"), weapon = Id("Espada"), right = Id("Perna direita"), left = Id("Perna esquerda");
        return [
            Pose("Braço levantado", 65, -115), Pose("Braço abaixado", 12, -48),
            Pose("Braço rotacionado", -16, -5), Pose("Espada reposicionada", 4, -43),
            Pose("Pernas movimentadas", 26, -78, 16, -14)
        ];

        RigPose Pose(string name, float armAngle, float bladeAngle, float rightAngle = 0, float leftAngle = 0)
        {
            var parts = rig.Capture();
            parts[arm] = parts[arm] with { Rotation = armAngle };
            parts[weapon] = parts[weapon] with { Rotation = bladeAngle };
            parts[right] = parts[right] with { Rotation = rightAngle };
            parts[left] = parts[left] with { Rotation = leftAngle };
            return new(Guid.NewGuid().ToString("N"), name, parts);
        }
    }
}

internal sealed partial class RigInpaintDialog
{
    internal async Task<(RigRaster After, int Pixels, string Metrics)> AuditGenerateJoint(JsonObject entry, string directory, string name,
        Func<Control, Task> click, Func<string, Task> capture)
    {
        string folder = entry["dir"]!.GetValue<string>();
        LoadMask(Path.Combine(folder, "mascara.png"));
        prompt.Text = entry["prompt"]!.GetValue<string>();
        PoseRigEditor.CheckAudit(pixels == entry["pixels"]!.GetValue<int>() && !generate.Disabled, "Máscara revisada dentro do limite do Studio");
        await click(generate);
        var watch = Stopwatch.StartNew();
        while (cancellation is not null && watch.Elapsed < TimeSpan.FromMinutes(5))
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        PoseRigEditor.CheckAudit(patch is not null && !accept.Disabled, "Resultado real do FLUX · " + status.Text);
        var after = RigPixels.Overlay(before, patch!);
        int added = 0;
        for (int p = 0; p < mask.Length; p++)
        {
            if (before.Rgba.AsSpan(p * 4, 4).SequenceEqual(after.Rgba.AsSpan(p * 4, 4))) continue;
            if (before.Rgba[p * 4 + 3] != 0 || mask[p] == 0) throw new InvalidDataException("A geração alterou pixels originais ou fora da máscara.");
            added++;
        }
        PoseRigEditor.CheckAudit(added > 0, "A parte recebeu RGBA oculto");
        before.Save(Path.Combine(directory, name + "-antes.png"));
        after.Save(Path.Combine(directory, name + "-depois.png"));
        await capture(Path.Combine(directory, name + "-revisao.png"));
        return (after, added, Path.Combine(Path.GetDirectoryName(metrics.TooltipText)!, "metricas.json"));
    }
}
