using Godot;

public partial class GameApp
{
    private VfxStudioView? vfxStudio;

    private void ShowVfxStudio()
    {
        if (IsInstanceValid(vfxStudio))
        {
            vfxStudio!.GrabFocus();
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

        window.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
        window.Title = "Threadbound — VFX Studio (PixelFX)";
        navigation.Hide();
        scroll.Hide();
        if (backgroundDuel is not null)
        {
            backgroundDuel.Hide();
            backgroundDuel.SetProcess(false);
            backgroundDuel.SetProcessInput(false);
        }

        var studio = new VfxStudioView
        {
            Name = "VfxStudioView",
            FocusMode = FocusModeEnum.All
        };
        vfxStudio = studio;
        studio.Closed += () =>
        {
            if (vfxStudio != studio) return;
            vfxStudio = null;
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
