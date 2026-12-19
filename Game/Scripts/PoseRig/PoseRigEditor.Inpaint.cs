using Godot;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    private void OpenInpaint()
    {
        var document = Require();
        var original = source!;
        var cuts = layers!;
        int? sampleTime = preview ? time : null;
        var transforms = sampleTime is int at ? document.Sample(at) : null;
        (RigRaster Before, byte[] Mask)? prepared = null;
        _ = RunJob(async token =>
        {
            prepared = await Task.Run(() =>
            {
                var before = RigPixels.Render(document, cuts, transforms);
                return (before, SuggestInpaintMask(original, before, token));
            }, token);
        }, "Procurando áreas expostas na pose…", finish: () =>
        {
            if (prepared is not { } result) return;
            var dialog = new RigInpaintDialog { Name = "RigInpaintDialog", Visible = false };
            AddChild(dialog);
            dialog.Open(ProjectRoot, result.Before, result.Mask, layer => ApplyInpaint(document, sampleTime, layer));
            Say("Confira a máscara na janela de reconstrução.");
        });
    }

    private void ApplyInpaint(RigDocument expected, int? sampleTime, RigRaster layer)
    {
        if (!ReferenceEquals(expected, Require()) || layer.Size != new Vector2I(expected.Width, expected.Height))
            throw new InvalidOperationException("A pose mudou. Abra a reconstrução novamente para usar o rig atual.");
        byte[] mask = RigPixels.Mask(layer);
        var bounds = RigPixels.SubjectBounds(layer, mask);
        if (!bounds.HasArea()) throw new InvalidDataException("A reconstrução não contém pixels visíveis.");
        string id = Guid.NewGuid().ToString("N");
        var part = RigPart.Create("Reparo IA", (Vector2)bounds.Position + (Vector2)bounds.Size / 2, mask, id);
        assets.Add(id, layer);
        try { Commit(expected with { Parts = [.. expected.Parts, part] }); }
        catch
        {
            if (ReferenceEquals(expected, Require())) assets.Remove(id);
            throw;
        }
        Select(part.Id);
        if (sampleTime is int at) Scrub(at);
        Say("Camada Reparo IA adicionada · salve o rig para guardar a edição.");
    }

    private static byte[] SuggestInpaintMask(RigRaster original, RigRaster posed, CancellationToken token)
    {
        int width = posed.Width, height = posed.Height;
        var mask = new byte[width * height];
        // A narrow gap bracketed by the posed figure is a candidate when the original
        // sprite covered it. Open contours and intentional negative space need review.
        int maxGap = Math.Clamp(Math.Min(width, height) / 9, 4, 96);
        Scan(height, width, width, 1);
        Scan(width, height, 1, width);
        return mask;

        void Scan(int lines, int length, int lineStep, int pixelStep)
        {
            for (int line = 0; line < lines; line++)
            {
                token.ThrowIfCancellationRequested();
                int first = line * lineStep, lastOpaque = -1;
                for (int step = 0; step < length; step++)
                {
                    int i = first + step * pixelStep;
                    if (posed.Rgba[4 * i + 3] < 128) continue;
                    if (lastOpaque >= 0 && step - lastOpaque <= maxGap)
                    {
                        for (int gap = lastOpaque + 1; gap < step; gap++)
                        {
                            int p = first + gap * pixelStep;
                            if (original.Rgba[4 * p + 3] >= 128 && posed.Rgba[4 * p + 3] <= 40) mask[p] = 255;
                        }
                    }
                    lastOpaque = step;
                }
            }
        }
    }
}
