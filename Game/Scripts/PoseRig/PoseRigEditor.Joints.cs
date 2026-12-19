using Godot;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    private void OpenJoints()
    {
        if(ContextualLayout&&GetNodeOrNull<RigJointDialog>("RigJointDialog") is{} current)
        {
            current.ShowReviewList(true);SetWorkspaceStage(2);return;
        }
        var document = Require();
        var original = source!;
        var rasterAssets = new Dictionary<string, RigRaster>(assets);
        RigJointCandidate[] candidates = [];
        _ = RunJob(async token =>
        {
            candidates = await Task.Run(() =>
            {
                var visible = RigPixels.Cut(document, original, rasterAssets, includeCompletions: false);
                return RigJointPlanner.Analyze(document, visible, token);
            }, token);
        }, "Analisando as sobreposições na pose de origem…", finish: () =>
        {
            if (!ReferenceEquals(document, Require())) return;
            var dialog = new RigJointDialog { Name = "RigJointDialog", Visible = false };
            AddChild(dialog);
            dialog.Open(candidates, candidate => ReviewJoint(dialog, candidate), () => SaveJoints(dialog), () =>
            {
                controlPages.CurrentTab = 3;
                provider.Select(0);
                Say("SAM 3.1 selecionado. Identifique as partes que ainda faltam.");
            },ContextualLayout?WorkspaceReviewCanvas:null,()=>
            {
                workspaceCompletionOpen=workspaceReviewOpen=false;
                if(ContextualLayout)ApplyWorkspaceContext();
            });
            if(ContextualLayout){workspaceCompletionOpen=true;ApplyWorkspaceContext();}
        });
    }

    private void ReviewJoint(RigJointDialog owner, RigJointCandidate candidate)
    {
        if (candidate is not { Visible: { } visible, Suggested: { } suggested, Allowed: { } allowed }) return;
        var document = Require();
        var part = document.Parts.First(p => p.Id == candidate.Part.Id);
        if (part.CompletionAssetId is not null || part.Locked || !ReferenceEquals(part.Mask, candidate.Part.Mask))
            throw new InvalidOperationException("A camada mudou. Reabra a análise das articulações.");
        Select(part.Id);
        var isolated = RigPixels.Materialize(visible, document.Width, document.Height);
        string term = Names.FirstOrDefault(n => n.Display == part.Name).Prompt ?? part.Name;
        string instruction = $"Complete the hidden section of this isolated {term}. Continue the existing shapes, scale, outlines and materials. Paint one connected part on the same plain gray background. Leave empty space around it and omit the objects that covered it.";
        var review = new RigInpaintDialog { Name = "RigJointReview", Visible = false };
        AddChild(review);
        owner.ShowReviewList(false);
        review.TreeExited += () => { if (alive && IsInstanceValid(owner)) owner.ShowReviewList(true); };
        review.Open(ProjectRoot, isolated, RigJointPlanner.Weights(suggested, isolated.Width * isolated.Height), layer =>
        {
            CommitJoint(document, part, allowed, layer);
            owner.MarkApproved(part.Id);
        }, new(part.Name, instruction, allowed),ContextualLayout?new RigReviewPlacement(WorkspaceReviewCanvas,WorkspaceReviewInspector,()=>
        {
            workspaceReviewOpen=false;ApplyWorkspaceContext();
        }):null);
        if(ContextualLayout){workspaceReviewOpen=true;ApplyWorkspaceContext();}
    }

    private void CommitJoint(RigDocument expected, RigPart part, byte[] allowed, RigRaster completion)
    {
        if (!ReferenceEquals(expected, Require()) || completion.Size != new Vector2I(expected.Width, expected.Height))
            throw new InvalidOperationException("O rig mudou durante a revisão. Inicie uma nova análise.");
        int pixels = 0;
        for (int i = 0; i < completion.Rgba.Length / 4; i++)
        {
            if (completion.Rgba[i * 4 + 3] == 0) continue;
            if (!RigPixels.Bit(allowed, i)) throw new InvalidDataException("O complemento ultrapassa a área de oclusão.");
            pixels++;
        }
        if (pixels == 0) throw new InvalidDataException("A reconstrução ficou vazia.");
        int? cursor = preview ? time : null;
        string asset = Guid.NewGuid().ToString("N");
        assets.Add(asset, completion);
        try { Commit(expected.Update(part with { CompletionAssetId = asset })); }
        catch
        {
            if (ReferenceEquals(expected, Require())) assets.Remove(asset);
            throw;
        }
        Select(part.Id);
        if (cursor is int at) Scrub(at);
        Say($"{part.Name} completada · {pixels:N0} pixels novos acompanham a camada.");
    }

    private void RemoveJointCompletion()
    {
        if (!Editable(out var part) || part.CompletionAssetId is null) return;
        int? cursor = preview ? time : null;
        ChangePart(part with { CompletionAssetId = null });
        if (cursor is int at) Scrub(at);
        Say("Complemento removido. Desfazer recupera a camada completada.");
    }

    private void SaveJoints(RigJointDialog dialog)
    {
        var document = Require();
        var original = source!;
        var cuts = layers!;
        var rasterAssets = new Dictionary<string, RigRaster>(assets);
        string? path = null;
        dialog.Saving(true);
        _ = RunJob(async token =>
        {
            path = await Task.Run(() =>
            {
                string file = RigStore.Save(ProjectRoot, document, original, rasterAssets);
                RigStore.ExportLayers(file, document, cuts, token);
                return file;
            }, token);
        }, "Salvando rig e camadas independentes…", finish: () =>
        {
            lastRigPath = path;
            saved = document;
            if (IsInstanceValid(dialog)) dialog.Saving(false, "Rig salvo com PNGs alinhados em camadas-rgba.", path);
            Say($"Rig salvo · {path}");
        }, stopped: error => { if (IsInstanceValid(dialog)) dialog.Saving(false, error.Message); });
    }
}
