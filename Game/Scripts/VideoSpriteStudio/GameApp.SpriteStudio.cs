using Godot;

public partial class GameApp
{
    private VideoSpriteStudioView? spriteStudio;

    // The main-menu entry is independent from CharacterStudio and its live draft.
    // Opening the Studio from a sheet still uses CharacterStudio.OpenVideoStudio.
    private void ShowVideoSpriteStudio()
    {
        if (IsInstanceValid(spriteStudio))
        {
            spriteStudio!.GrabFocus();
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
        window.Title = "Threadbound — Editor de sprites";
        navigation.Hide();
        scroll.Hide();
        if (backgroundDuel is not null)
        {
            backgroundDuel.Hide();
            backgroundDuel.SetProcess(false);
            backgroundDuel.SetProcessInput(false);
        }

        var studio = new VideoSpriteStudioView
        {
            Name = "SpriteStudio",
            FocusMode = FocusModeEnum.All,
            ProjectRoot = ProjectSettings.GlobalizePath("res://../"),
            TargetCaption = "Sprites independentes · biblioteca de animações",
            AllowApplyToAnimation = false,
            InitialSession = OS.GetCmdlineUserArgs()
                .FirstOrDefault(a => a.StartsWith("--video-studio-session=", StringComparison.Ordinal))
                ?["--video-studio-session=".Length..] ?? ""
        };
        spriteStudio = studio;
        studio.Closed += () =>
        {
            if (spriteStudio != studio) return;
            spriteStudio = null;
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
