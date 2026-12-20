using Godot;
using Threadbound.BoneRigStudio;

public partial class GameApp
{
    private BoneRigStudioView? boneRigStudio;

    private void ShowBoneRigStudio()
    {
        if (IsInstanceValid(boneRigStudio))
        {
            boneRigStudio!.GrabFocus();
            return;
        }

        if (duelView?.Busy == true) return;
        var window = GetWindow();
        var previousTitle = window.Title;
        var previousScaleMode = window.ContentScaleMode;
        var previousScaleSize = window.ContentScaleSize;
        var previousScaleAspect = window.ContentScaleAspect;
        bool navigationWasVisible = navigation.Visible, contentWasVisible = scroll.Visible;
        var backgroundDuel = IsInstanceValid(duelView) ? duelView : null;
        bool duelWasVisible = backgroundDuel?.Visible == true;
        bool duelWasProcessing = backgroundDuel?.IsProcessing() == true;
        bool duelWasTakingInput = backgroundDuel?.IsProcessingInput() == true;

        window.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        window.ContentScaleSize = new Vector2I(1440, 900);
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
        window.Title = "Threadbound — Rig de Bones";
        navigation.Hide();
        scroll.Hide();
        if (backgroundDuel is not null)
        {
            backgroundDuel.Hide();
            backgroundDuel.SetProcess(false);
            backgroundDuel.SetProcessInput(false);
        }

        var studio = new BoneRigStudioView
        {
            Name = "BoneRigStudioView",
            FocusMode = FocusModeEnum.All
        };
        boneRigStudio = studio;
        studio.Closed += () =>
        {
            if (boneRigStudio != studio) return;
            boneRigStudio = null;
            window.ContentScaleMode = previousScaleMode;
            window.ContentScaleSize = previousScaleSize;
            window.ContentScaleAspect = previousScaleAspect;
            window.Title = previousTitle;
            navigation.Visible = navigationWasVisible;
            scroll.Visible = contentWasVisible;
            if (IsInstanceValid(backgroundDuel))
            {
                backgroundDuel!.Visible = duelWasVisible;
                backgroundDuel.SetProcess(duelWasProcessing);
                backgroundDuel.SetProcessInput(duelWasTakingInput);
            }
        };
        AddChild(studio);
        studio.GrabFocus();
    }
}
