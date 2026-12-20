using Godot;

namespace Threadbound.BoneRigStudio;

internal sealed partial class BoneRigStudioView
{
    /// <summary>
    /// <c>--bone-rig-studio-audit=&lt;dir&gt;</c>: copies the cyborg parts into an isolated folder, exercises keying, undo,
    /// key moves, save/reload, and captures the idle at several frames (never touching the real rig.json).
    /// </summary>
    internal async Task RunAudit(string outputDir)
    {
        try
        {
            Directory.CreateDirectory(outputDir);
            string isolated = Path.Combine(outputDir, "parts");
            if (Directory.Exists(isolated)) Directory.Delete(isolated, true);
            string source = BoneRigStore.Folder("cyborg");
            if (!Directory.Exists(source)) throw new Exception("Pasta Parts/cyborg ausente.");
            Directory.CreateDirectory(Path.Combine(isolated, "cyborg"));
            foreach (var file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(isolated, "cyborg", Path.GetFileName(file)));
            partsRootOverride = isolated;
            LoadCharacter("cyborg");
            await Frames(3);

            Check(doc is not null && doc.Bones.Count == 22, "22 bones, um por imagem");
            Check(doc!.Bones.All(b => b.Image is not null && canvas.Textures.ContainsKey(b.Image)), "Todas as texturas carregadas");
            Check(Animation?.Name == "idle" && Animation.Tracks.Count > 0, "Animação idle carregada");

            // Rest pose is exactly the source composite: every world transform is identity.
            var rest = doc.Evaluate(null, 0);
            Check(rest.Values.All(v => v.World.IsEqualApprox(Transform2D.Identity)), "Pose de descanso = identidade");

            // Child follows parent: rotating the torso moves the hand's pivot.
            var torso = doc.Bone("torso")!;
            var hand = doc.Bone("hand-right")!;
            var spun = doc.Evaluate(null, 0, new Dictionary<string, BonePose> { ["torso"] = BonePose.Rest(torso) with { Rotation = 30 } });
            Check((spun["hand-right"].World * hand.Pivot).DistanceTo(hand.Pivot) > 20, "Filho acompanha o pai");

            // Loop interpolation wraps from the last key to the first.
            var eye = doc.Bone("eye-left")!;
            Check(Mathf.IsEqualApprox(BoneRigDocument.Sample(eye, Animation, 40).Scale.Y, 0.1f), "Piscar no frame 40");
            var arm = doc.Bone("upper-arm-left")!;
            float wrapped = BoneRigDocument.Sample(arm, Animation, 47).Rotation;
            Check(wrapped < 0 && wrapped > -3, "Loop interpola da última key para a primeira");

            await Capture(outputDir, "01_idle_frame00.png");
            bonesCheck.ButtonPressed = false;
            foreach (int f in new[] { 0, 6, 12, 18, 24, 30, 36, 40 })
            {
                GoToFrame(f);
                await Frames(1);
                await Capture(outputDir, $"strip_{f:00}.png", canvasOnly: true);
            }
            bonesCheck.ButtonPressed = true;
            GoToFrame(24);
            await Capture(outputDir, "02_idle_frame24.png");
            onionCheck.ButtonPressed = true;
            await Capture(outputDir, "03_onion.png");
            onionCheck.ButtonPressed = false;
            skeletonCheck.ButtonPressed = true;
            SelectBone("forearm-right");
            await Capture(outputDir, "04_skeleton.png");
            skeletonCheck.ButtonPressed = false;

            // Keying through the inspector, undo/redo and key retiming.
            SelectBone("face");
            GoToFrame(12);
            Check(KeyAtFrame("face", 12) is null, "Sem key no frame 12 antes");
            rotSpin.Value = 15;
            Check(KeyAtFrame("face", 12) is { Rotation: 15 }, "Inspetor cria key");
            Undo();
            Check(KeyAtFrame("face", 12) is null, "Desfazer remove key");
            Redo();
            Check(KeyAtFrame("face", 12) is { Rotation: 15 }, "Refazer devolve key");
            MoveKey("face", 12, 16);
            Check(KeyAtFrame("face", 16) is { Rotation: 15 } && KeyAtFrame("face", 12) is null, "Mover key na timeline");
            GoToFrame(16);
            keyVisibleCheck.ButtonPressed = false;
            zSpin.Value = -500;
            var at16 = doc.Evaluate(Animation, 16);
            Check(!at16["face"].Pose.Visible && doc.DrawOrder(at16)[0].Id == "face", "Visibilidade e ordem por key");
            easeOption.Selected = (int)RigEase.Step;
            easeOption.EmitSignal(OptionButton.SignalName.ItemSelected, (int)RigEase.Step);
            Check(KeyAtFrame("face", 16)!.Ease == RigEase.Step, "Easing por key");
            await Capture(outputDir, "05_edited.png");

            // Save + reload round trip in the isolated folder.
            Check(Save(), "Salvar");
            string saved = doc.ToJson();
            LoadCharacter("cyborg");
            Check(doc.ToJson() == saved, "Recarregar igual ao salvo");
            Check(File.ReadAllText(Path.Combine(source, BoneRigStore.FileName)).Contains("\"idle\""), "rig.json real intacto");

            await AuditSkeletons(outputDir, isolated);

            GD.Print("BONE_RIG_STUDIO_AUDIT_PASS");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("BONE_RIG_STUDIO_AUDIT_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }

    /// <summary>
    /// <c>--bone-rig-render=&lt;dir&gt;[,character]</c>: saves every animation of a rig as PNG frames (bones hidden),
    /// sampled at each key frame and halfway between keys, as &lt;dir&gt;/&lt;animation&gt;/fNNN.png. Read-only.
    /// </summary>
    internal async Task RunRender(string argument)
    {
        try
        {
            string[] parts = argument.Split(',', 2);
            string outputDir = parts[0];
            LoadCharacter(parts.Length > 1 ? parts[1] : "cyborg");
            await Frames(3);
            bonesCheck.ButtonPressed = false;
            for (int index = 0; index < doc!.Animations.Count; index++)
            {
                animationIndex = index;
                RefreshAll();
                var animation = doc.Animations[index];
                var keys = animation.Tracks.SelectMany(t => t.Keys).Select(k => k.Frame).Append(0).Append(animation.Frames - 1)
                    .Where(f => f >= 0 && f < animation.Frames).Distinct().OrderBy(f => f).ToList();
                var samples = new SortedSet<int>(keys);
                for (int i = 1; i < keys.Count; i++) samples.Add((keys[i - 1] + keys[i]) / 2);
                string dir = Path.Combine(outputDir, animation.Name);
                Directory.CreateDirectory(dir);
                foreach (int f in samples)
                {
                    GoToFrame(f);
                    await Frames(1);
                    await Capture(dir, $"f{f:000}.png", canvasOnly: true);
                }
            }
            GD.Print("BONE_RIG_RENDER_DONE " + doc.Animations.Count);
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("BONE_RIG_RENDER_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception("Falhou: " + what);
        GD.Print("  ok · " + what);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Capture(string dir, string name, bool canvasOnly = false)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        if (canvasOnly)
        {
            var rect = canvas.GetGlobalRect();
            var scale = image.GetSize() / GetViewportRect().Size;
            image = image.GetRegion(new Rect2I((Vector2I)(rect.Position * scale), (Vector2I)(rect.Size * scale)));
        }
        image.SavePng(Path.Combine(dir, name));
    }
}
