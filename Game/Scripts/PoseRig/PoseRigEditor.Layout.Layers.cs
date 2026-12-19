using Godot;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    private void FillWorkspaceLayerRows()
    {
        foreach (var child in layerRows.GetChildren()) { layerRows.RemoveChild(child); child.QueueFree(); }
        if (Document is null) { Note(layerRows, "Abra um rig ou use um frame da sequência."); return; }
        foreach (var part in Document.Parts.Reverse())
        {
            var row = StudioWorkbenchUi.Row(layerRows);
            row.CustomMinimumSize = new Vector2(0, 42);
            var thumbnail = new TextureRect { Texture = canvas.Thumbnail(part.Id), CustomMinimumSize = new Vector2(30, 36),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(thumbnail);
            string caption = part.Name + (part.Locked ? " ▣" : "");
            var choose = WorkButton(row, caption, () => Select(part.Id), "Layer_" + part.Id,
                part.Name + (part.Group.Length == 0 ? "" : " · grupo " + part.Group)+(part.CompletionAssetId is null?"":" · complemento IA salvo"));
            choose.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            choose.CustomMinimumSize = new Vector2(0, 38);
            choose.AddThemeStyleboxOverride("normal",IAPunkTheme.Flat(new Color("293137"),new Color("626e73"),5,5,2));
            if (part.Id == selection)
                choose.AddThemeStyleboxOverride("normal", IAPunkTheme.Flat(new Color("24434c"), StudioWorkbenchUi.Cyan, 5, 5, 2));
            var visible = WorkButton(row, "◉", () =>
            {
                var current = Require().Parts.Single(p => p.Id == part.Id);
                ChangePart(current with { Visible = !current.Visible });
            }, "LayerVisibility_" + part.Id, part.Visible ? "Ocultar camada" : "Mostrar camada");
            visible.CustomMinimumSize = new Vector2(32, 36);
            visible.AddThemeStyleboxOverride("normal",IAPunkTheme.Flat(new Color("293137"),new Color("626e73"),3,3,1));
            visible.AddThemeStyleboxOverride("hover",IAPunkTheme.Flat(new Color("35464d"),StudioWorkbenchUi.Cyan,3,3,1));
            visible.Disabled = part.Locked;
            visible.Modulate = part.Visible ? Colors.White : new Color(.55f,.55f,.55f);
        }
    }
}
