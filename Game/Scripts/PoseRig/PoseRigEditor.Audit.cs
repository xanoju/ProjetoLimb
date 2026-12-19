using Godot;
using System.Text.Json.Nodes;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    internal async Task<(string Bundle, RigExport Pose, RigExport Animation, string Ready)> Audit(string directory, bool red)
    {
        LoadSelected();
        var original = source!;
        var initial = Require();
        string before = Path.Combine(directory, "original.png");
        original.Save(before);
        if (red && OS.GetCmdlineUserArgs().Contains("--pose-rig-test-sam"))
            await AuditSam(directory, false);

        SelectPreset(1);
        AuditPress("+ Camada");
        var headStart = red ? new Vector2(570, 321) : new Vector2(477, 347);
        var headEnd = red ? new Vector2(744, 515) : new Vector2(600, 484);
        AuditDrag(RigTool.Rectangle, headStart, headEnd);
        string head = Selected!.Id;
        CheckAudit(layers!.Parts.TryGetValue(head, out var headCut) && headCut.Bounds.Size.X > 100, "Recorte da cabeça");
        VerifyRest(original);
        AuditLayerImport(directory, original, headCut!);
        byte[] baseMask = (byte[])Selected.Mask.Clone();

        var stroke = red ? new Vector2(642, 415) : new Vector2(550, 421);
        AuditDrag(RigTool.Erase, stroke, stroke + new Vector2(3, 0));
        CheckAudit(!Selected!.Mask.SequenceEqual(baseMask), "Pincel de apagar");
        AuditPress("↶ Desfazer");
        CheckAudit(Selected.Mask.SequenceEqual(baseMask), "Undo da máscara");
        AuditPress("↷ Refazer");
        CheckAudit(!Selected.Mask.SequenceEqual(baseMask), "Redo da máscara");
        AuditDrag(RigTool.Restore, stroke, stroke + new Vector2(3, 0));
        CheckAudit(Selected.Mask.SequenceEqual(baseMask), "Restaurar do original");

        AuditDrag(RigTool.Split, stroke, stroke + new Vector2(3, 0));
        CheckAudit(Require().Parts.Length == 2, "Divisão da máscara");
        AuditPress("Combinar com camada de baixo");
        CheckAudit(Require().Parts.Length == 1 && Selected!.Id == head && Selected.Mask.SequenceEqual(baseMask), "Combinação de camadas");
        AuditPress("Duplicar");
        CheckAudit(Require().Parts.Length == 2 && Selected!.AssetId is not null, "Duplicação com asset independente");
        Order(-1);
        CheckAudit(Require().Parts[0].AssetId is not null, "Ordem da camada duplicada");
        AuditPress("Excluir");
        Select(head);
        CheckAudit(Require().Parts.Length == 1, "Exclusão de camada");
        AuditDrag(RigTool.Stamp, stroke, stroke);
        AuditDrag(RigTool.Stamp, stroke + new Vector2(8, 0), stroke + new Vector2(8, 0));
        CheckAudit(Selected!.AssetId is not null, "Clonagem de pixels para reparo");
        AuditPress("↶ Desfazer");

        SelectPreset(3);
        AuditPress("+ Camada");
        AuditDrag(RigTool.Rectangle, red ? new Vector2(596, 556) : new Vector2(486, 518), red ? new Vector2(694, 633) : new Vector2(605, 646));
        string torso = Selected!.Id;
        Select(head);
        int bone = Enumerable.Range(0, parent.ItemCount).Single(i => parent.GetItemMetadata(i).AsString() == torso);
        parent.Select(bone);
        parent.EmitSignal(OptionButton.SignalName.ItemSelected, (long)bone);
        CheckAudit(Selected!.ParentId == torso, "Hierarquia configurada no seletor");

        var pivot = red ? new Vector2(647, 502) : new Vector2(536, 474);
        AuditDrag(RigTool.Pivot, Selected.Transform.Pivot.Vector, pivot);
        CheckAudit(Selected!.Transform.Pivot.Vector.DistanceTo(pivot) < .1f, "Pivô movido pelo mouse");
        VerifyRest(original);

        partName.Text = red ? "Capuz" : "Elmo";
        groupName.Text = "Superior";
        AuditPress("Aplicar nomes");
        GroupVisibility();
        CheckAudit(!Selected.Visible, "Visibilidade por grupo");
        GroupVisibility();

        poseName.Text = "Original";
        CreatePose();
        CaptureKey();
        compare.SetPressedNoSignal(true);
        canvas.Compare = true;
        canvas.QueueRedraw();
        await AuditCapture(Path.Combine(directory, "studio-original.png"));
        compare.SetPressedNoSignal(false);
        canvas.Compare = false;

        Select(torso);
        x.Value = 7;
        CheckAudit(Math.Abs(Require().Matrices()[head].Origin.X - 7) < .001f, "Transformação do pai move a cabeça");
        Undo();
        Select(head);
        proportional.SetPressedNoSignal(true);
        width.Value = PartSize.X * .96;
        CheckAudit(Math.Abs(Selected!.Transform.ScaleX - Selected.Transform.ScaleY) < .001f
            && Selected.Transform.ScaleX < .99f, "Largura e trava de proporção");
        flipX.ButtonPressed = true;
        CheckAudit(Selected.Transform.FlipX, "Espelho X");
        Undo();
        opacity.Value = 75;
        CheckAudit(Math.Abs(Selected.Transform.Opacity - .75f) < .001f, "Opacidade");
        Undo();

        AuditDrag(RigTool.Move, stroke, stroke + new Vector2(5, 2));
        CheckAudit(Selected!.Transform.Offset.Vector.DistanceTo(new Vector2(5, 2)) < .1f, "Translação pelo mouse");

        rotation.Value = red ? -4 : 4;
        CheckAudit(Math.Abs(Selected.Transform.Rotation) > 3, "Rotação numérica");
        CheckAudit(!Require().Matrices()[head].IsEqualApprox(Transform2D.Identity), "Matriz modificada");
        poseName.Text = red ? "Capuz em guarda" : "Paladino · olhar adiante";
        CreatePose();
        fps.Value = 8;
        duration.Value = 500;
        time = 250;
        CaptureKey();
        time = 500;
        ApplyOriginal();
        CaptureKey();
        int[] times = Require().FrameTimes();
        CheckAudit(times.SequenceEqual([0, 125, 250, 375]), "Tempos de amostragem");
        CheckAudit(Math.Abs(Require().Sample(125)[head].Rotation - (red ? -2 : 2)) < .01f, "Interpolação entre poses");
        Scrub(250);
        await AuditCapture(Path.Combine(directory, "studio-articulado.png"));
        Commit(Require().Apply(Require().Sample(250)));
        string bundle = RigStore.Save(ProjectRoot, Require(), original, assets);
        string jsonBefore = System.Text.Json.JsonSerializer.Serialize(Require(), RigStore.Json);
        OpenRig(bundle);
        CheckAudit(System.Text.Json.JsonSerializer.Serialize(Require(), RigStore.Json) == jsonBefore, "Rig preservado ao reabrir");

        Play();
        await ToSignal(GetTree().CreateTimer(.18), SceneTreeTimer.SignalName.Timeout);
        CheckAudit(time > 0, "Reprodução real da timeline");
        Stop();
        var current = Require().Apply(Require().Sample(250));
        var pose = RigStore.Export(ProjectRoot, current, layers!, false, 100, default);
        var moved = RigRaster.Load(pose.Frames[0].File);
        CheckAudit(moved.Size == original.Size && RigStore.Hash(moved) != initial.SourceSha256, "Pose RGBA no canvas original");
        moved.Save(Path.Combine(directory, "articulado.png"));
        if (!red)
            for (int py = 800; py < 1160; py++)
            for (int px = 360; px < 830; px++)
            {
                int at = (py * original.Width + px) * 4;
                if (original.Rgba[at + 3] != 0)
                    CheckAudit(original.Rgba.AsSpan(at, 4).SequenceEqual(moved.Rgba.AsSpan(at, 4)), "Pixels da espada preservados");
            }

        var animation = RigStore.Export(ProjectRoot, Require(), layers!, true, 100, default);
        var pack = await VideoSpriteBackend.Run(ProjectRoot, new JsonObject { ["op"] = "pose-rig-package", ["frames"] = Path.Combine(animation.Directory, "frames.json") });
        File.WriteAllText(Path.Combine(directory, "formats.json"), pack.ToJsonString(RigStore.Json));
        var ready = await VideoSpriteBackend.Run(ProjectRoot, new JsonObject
        {
            ["op"] = "pose-rig-package", ["frames"] = Path.Combine(animation.Directory, "frames.json"),
            ["ready"] = true, ["name"] = red ? "Pose & Rig · Capuz (auditoria)" : "Pose & Rig · Paladino (auditoria)"
        });
        string readyManifest = ready["manifest"]!.GetValue<string>();
        var readyData = CharacterAnimationImport.ReadValidated(readyManifest, Path.Combine(ProjectRoot, "Game"));
        CheckAudit(readyData["frames"]!.AsArray().Count == times.Length, "Pacote aceito pelo Character Editor");
        return (bundle, pose, animation, readyManifest);
    }

    private async Task AwaitRigJob()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (job is not null && watch.Elapsed < TimeSpan.FromMinutes(3))
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CheckAudit(job is null, "Tarefa local terminou");
    }

    internal async Task AuditSam(string directory, bool load)
    {
        if (load) LoadSelected();
        controlPages.CurrentTab = 3;
        prompt.Text = "head";
        AuditPress("Identificar parte");
        await AwaitRigJob();
        CheckAudit(Require().Parts is [{ Name: "head" }] && layers!.Parts.Count == 1, "Máscara SAM aplicada pela interface · " + status.Text);
        string completed = status.Text;
        await AuditCapture(Path.Combine(directory, "studio-sam.png"));
        Undo();
        prompt.Text = "right gauntlet";
        AuditPress("Identificar parte");
        CheckAudit(job is not null, "Processo SAM iniciado sob demanda");
        AuditPress("Cancelar");
        await AwaitRigJob();
        CheckAudit(Require().Parts.Length == 0 && status.Text.Contains("cancelada"), "Cancelamento sem aplicar máscara");
        controlPages.CurrentTab = 0;
        RigStore.WriteNew(Path.Combine(directory, "sam-ui.json"), new { engine = provider.GetItemText(provider.Selected), completed, canceled = true });
    }

    private void AuditLayerImport(string directory, RigRaster original, RigCutout cut)
    {
        string folder = Path.Combine(directory, "parts");
        Directory.CreateDirectory(Path.Combine(folder, "cropped"));
        string name = "01_elmo.png";
        cut.Raster.Save(Path.Combine(folder, "cropped", name));
        string file = Path.Combine(folder, "parts.json");
        File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new
        {
            canvas = new { w = original.Width, h = original.Height }, draw_order = "back_to_front",
            parts = new[] { new { name = "Elmo externo", file = name, z = 1, x = cut.Bounds.Position.X, y = cut.Bounds.Position.Y,
                w = cut.Bounds.Size.X, h = cut.Bounds.Size.Y, pivot_guess = new[] { cut.Bounds.GetCenter().X, cut.Bounds.GetCenter().Y } } }
        }, RigStore.Json));
        ImportParts(file);
        CheckAudit(Selected?.AssetId is not null && layers!.Parts[Selected.Id].Bounds == cut.Bounds, "parts.json com PNG recortado");
        Undo();
        string aligned = Path.Combine(folder, "aligned.png");
        RigPixels.Materialize(cut, original.Width, original.Height).Save(aligned);
        ImportAligned([aligned]);
        CheckAudit(Selected?.AssetId is not null && layers!.Parts[Selected.Id].Bounds == cut.Bounds, "PNG alinhado importado");
        Undo();
    }

    private void ApplyOriginal() => Commit(Require().Apply(Require().Poses.First().Parts));

    private void SelectPreset(int index)
    {
        presets.Select(index);
        presets.EmitSignal(OptionButton.SignalName.ItemSelected, (long)index);
    }

    private void AuditPress(string title)
    {
        var button = title=="↶ Desfazer"?undo:title=="↷ Refazer"?redo:Descendants(this).OfType<Button>().First(b => b.Text == title);
        if (button.Disabled) throw new InvalidOperationException("Botão indisponível: " + title);
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private static IEnumerable<Node> Descendants(Node root)
    {
        if(root is RigInpaintDialog inline&&inline.UiSettingsRoot is{} settings)
        {
            yield return settings;
            foreach(var sub in Descendants(settings))yield return sub;
        }
        if(root is RigJointDialog joints&&joints.UiRoot!=root)root=joints.UiRoot;
        else if(root is RigInpaintDialog repair&&repair.UiRoot!=root)root=repair.UiRoot;
        foreach (var child in root.GetChildren())
        {
            yield return child;
            foreach (var sub in Descendants(child)) yield return sub;
        }
    }

    private void AuditDrag(RigTool mode, Vector2 from, Vector2 to)
    {
        ChooseTool(mode);
        var start = canvas.CanvasPoint(from);
        var end = canvas.CanvasPoint(to);
        using var press = new InputEventMouseButton { Position = start, ButtonIndex = MouseButton.Left, Pressed = true };
        using var move = new InputEventMouseMotion { Position = end, Relative = end - start, ButtonMask = MouseButtonMask.Left };
        using var release = new InputEventMouseButton { Position = end, ButtonIndex = MouseButton.Left, Pressed = false };
        canvas._GuiInput(press); canvas._GuiInput(move); canvas._GuiInput(release);
    }

    private void VerifyRest(RigRaster original)
    {
        var composed = RigPixels.Render(Require(), layers!);
        for (int i = 0; i < original.Rgba.Length; i += 4)
            if (original.Rgba[i + 3] != composed.Rgba[i + 3] || original.Rgba[i + 3] > 0 && !original.Rgba.AsSpan(i, 4).SequenceEqual(composed.Rgba.AsSpan(i, 4)))
                throw new InvalidDataException("A pose neutra mudou pixels visíveis do original.");
    }

    internal static void CheckAudit(bool condition, string name)
    {
        if (!condition) throw new InvalidDataException("Falha no teste do rig · " + name);
    }

    private async Task AuditCapture(string file)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        if (image.SavePng(file) != Error.Ok) throw new IOException("Falha ao salvar captura.");
    }
}
