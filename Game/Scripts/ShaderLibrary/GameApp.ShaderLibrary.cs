using Godot;
using Threadbound.ShaderLibrary;

public partial class GameApp
{
    private ShaderLibraryView? shaderLibrary;

    private void ShowShaderLibrary()
    {
        if (IsInstanceValid(shaderLibrary))
        {
            shaderLibrary!.GrabFocus();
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
        window.Title = "Threadbound — Biblioteca de Efeitos";
        navigation.Hide();
        scroll.Hide();
        if (backgroundDuel is not null)
        {
            backgroundDuel.Hide();
            backgroundDuel.SetProcess(false);
            backgroundDuel.SetProcessInput(false);
        }

        var view = new ShaderLibraryView { Name = "ShaderLibraryView", FocusMode = FocusModeEnum.All };
        shaderLibrary = view;
        view.Closed += () =>
        {
            if (shaderLibrary != view) return;
            shaderLibrary = null;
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
        AddChild(view);
        view.GrabFocus();
    }
}
