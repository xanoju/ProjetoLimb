using Godot;

namespace Threadbound.BoneRigStudio;

internal sealed partial class BoneRigStudioView
{
    /// <summary>Part of <c>--bone-rig-studio-audit</c>: new skeletons without sprites (humanoid and empty), in the isolated folder.</summary>
    private async Task AuditSkeletons(string outputDir, string isolated)
    {
        int cyborgAnimations = doc!.Animations.Count;

        // Dialog screenshot.
        OpenNewSkeletonDialog();
        await Frames(2);
        await Capture(outputDir, "10_dialogo_novo_esqueleto.png");
        foreach (var d in GetChildren().OfType<ConfirmationDialog>()) d.QueueFree();
        await Frames(1);

        // Humanoid template: same 22 ids as the cyborg, no sprites, cyborg animations play on it.
        BoneRigTemplates.CreateOnDisk("humano", SkeletonTemplate.Humanoid, true, isolated);
        RefreshCharacterList();
        LoadCharacter("humano");
        await Frames(2);
        Check(doc.Bones.Count == 22 && doc.Bones.All(b => !canvas.HasSprite(b)), "Humanoide: 22 ossos sem sprite");
        Check(doc.Animations.Count == cyborgAnimations, "Humanoide trouxe as animações do cyborg");
        Check(Characters().Contains("humano"), "Personagem sem PNG aparece na lista");
        Check(canvas.HitTest(new Vector2(487, 240)) == "torso", "Clique na forma seleciona o osso");
        skeletonCheck.ButtonPressed = true;
        SelectBone("upper-arm-right");
        await Capture(outputDir, "11_humanoide_esqueleto.png");
        skeletonCheck.ButtonPressed = false;
        bonesCheck.ButtonPressed = false;
        foreach (var name in new[] { "idle", "combo_m1", "dash" })
        {
            animationIndex = doc.Animations.FindIndex(a => a.Name == name);
            if (animationIndex < 0) continue;
            RefreshAll();
            var keys = Animation!.Tracks.SelectMany(t => t.Keys).Select(k => k.Frame).Distinct().OrderBy(f => f).ToList();
            foreach (int f in keys.Where((_, i) => i % Math.Max(1, keys.Count / 4) == 0).Take(4))
            {
                GoToFrame(f);
                await Frames(1);
                await Capture(outputDir, $"12_humanoide_{name}_f{f:000}.png", canvasOnly: true);
            }
        }
        bonesCheck.ButtonPressed = true;

        // A PNG named after a bone dresses it on reload.
        File.Copy(Path.Combine(isolated, "cyborg", "10-torso.png"), Path.Combine(isolated, "humano", "10-torso.png"));
        File.Copy(Path.Combine(isolated, "cyborg", "17-face.png"), Path.Combine(isolated, "humano", "17-face.png"));
        LoadCharacter("humano");
        await Frames(2);
        Check(doc.Bone("torso")!.Image == "10-torso.png" && canvas.HasSprite(doc.Bone("torso")!), "PNG com o nome do osso veste o osso");
        Check(doc.Bones.Count == 22, "Vestir não cria osso novo");
        animationIndex = 0;
        RefreshAll();
        await Capture(outputDir, "13_humanoide_meio_vestido.png");

        // Empty template: build a tail, rename, remove, undo.
        BoneRigTemplates.CreateOnDisk("criatura", SkeletonTemplate.Empty, false, isolated);
        RefreshCharacterList();
        LoadCharacter("criatura");
        Check(doc.Bones.Count == 1 && doc.Animations.Count == 1, "Vazio: só a raiz e o idle");
        SelectBone("raiz");
        AddChildBone();
        AddChildBone();
        AddChildBone();
        Check(doc.Bones.Count == 4 && doc.Bone("osso3")!.Parent == "osso2", "Osso filho encadeia");
        boneIdEdit.Text = "cauda";
        RenameBoneId("cauda");
        Check(doc.Bone("cauda") is not null && doc.Bones.Count(b => b.Parent == "cauda") == 0 && doc.Bone("osso3") is null, "Renomear ID");
        SelectBone("osso2");
        shapeRadiusSpin.Value = 22;
        Check(doc.Bone("osso2")!.Shape!.Radius == 22, "Espessura pelo inspetor");
        SelectBone("osso1");
        RemoveBone();
        Check(doc.Bone("osso1") is null && doc.Bone("osso2")!.Parent == "raiz", "Remover passa filhos ao avô");
        Undo();
        Check(doc.Bone("osso1") is not null && doc.Bone("osso2")!.Parent == "osso1", "Desfazer remoção");
        skeletonCheck.ButtonPressed = true;
        SelectBone("cauda");
        await Capture(outputDir, "14_vazio_cauda.png");
        skeletonCheck.ButtonPressed = false;
        Check(Save(), "Salvar esqueleto vazio");
        string saved = doc.ToJson();
        LoadCharacter("criatura");
        Check(doc.ToJson() == saved, "Recarregar esqueleto vazio igual");
        Check(!File.ReadAllText(Path.Combine(isolated, "cyborg", BoneRigStore.FileName)).Contains("\"shape\""), "rig do cyborg sem campo shape");
    }

    private IReadOnlyList<string> Characters() => BoneRigStore.Characters(partsRootOverride);
}
