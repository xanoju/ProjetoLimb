using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    private static readonly float[] SpeedMultipliers = [.125f, .25f, .5f, .625f, .75f];
    private static readonly string[] SpeedLabels = ["0,125×", "0,25×", "0,5× · Normal", "0,625×", "0,75×"];
    private Button? cinematicSpeedButton;
    private PanelContainer speedPanel = null!;
    private readonly Button[] speedLevels = new Button[5];
    private string? SpeedPreferenceOverride=>OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--duel-preferences="))?["--duel-preferences=".Length..];
    private bool UseSpeedPreferences=>!IsToolPreview&&(!V2AuditRun||SpeedPreferenceOverride is not null);
    private string SpeedPreferencePath=>SpeedPreferenceOverride??ProjectSettings.GlobalizePath("user://duel-presentation.json");

    private void BuildSpeedMenu() {
        speedPanel = new PanelContainer {
            Name = "DuelSpeedMenu", Position = new Vector2(760, 65), Size = new Vector2(510, 105),
            Visible = false, MouseFilter = MouseFilterEnum.Stop
        };
        speedPanel.AddThemeStyleboxOverride("panel", GameApp.Box("#101a28", "#c3a573"));
        controls.AddChild(speedPanel);
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 10); margin.AddThemeConstantOverride("margin_right", 10);
        margin.AddThemeConstantOverride("margin_top", 7); margin.AddThemeConstantOverride("margin_bottom", 7);
        speedPanel.AddChild(margin);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 5); margin.AddChild(box);
        box.AddChild(GameApp.Text("VELOCIDADE DA LUTA · ESCOLHA DE 1 A 5", 13, new Color("e9c985")));
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 5); box.AddChild(row);
        for (int i = 0; i < speedLevels.Length; i++) {
            int level = i + 1;
            var item = new Button {
                Name = "DuelSpeed" + level, Text = level + "\n" + SpeedLabels[i],
                CustomMinimumSize = new Vector2(85, 49), SizeFlagsHorizontal = SizeFlags.ExpandFill,
                FocusMode = FocusModeEnum.All, TooltipText = "Velocidade " + level + " (" + SpeedLabels[i] + ")"
            };
            item.AddThemeFontSizeOverride("font_size", 13);
            item.AddThemeColorOverride("font_color", new Color("e9d9b8"));
            item.AddThemeStyleboxOverride("hover", GameApp.Box("#263443", "#e2bd76"));
            item.AddThemeStyleboxOverride("pressed", GameApp.Box("#354253", "#f4dba1"));
            item.Pressed += () => SetSpeedLevel(level);
            speedLevels[i] = item; row.AddChild(item);
        }
        if(UseSpeedPreferences){try{var prefs=DuelPlaybackPreferences.Load(SpeedPreferencePath);SpeedLevel=prefs.SpeedLevel;stepMode=prefs.PauseBeforeStrike;}catch(Exception e){GD.PushWarning(e.Message);}}
        RefreshSpeedMenu();
    }
    private void SetSpeedLevel(int level) {
        if (level is < 1 or > 5) throw new ArgumentOutOfRangeException(nameof(level));
        SpeedLevel = level;
        SavePlaybackPreferences();
        RefreshSpeedMenu();
        speedPanel.Hide();
        if (SharedExchange is not null) SyncEvent("SpeedChanged", "ui", SharedTime, "both");
    }
    private void SavePlaybackPreferences()
    {
        if (!UseSpeedPreferences) return;
        try { new DuelPlaybackPreferences(SpeedLevel: SpeedLevel, PauseBeforeStrike: stepMode).Save(SpeedPreferencePath); }
        catch (Exception e) { GD.PushWarning("Preferências de reprodução: " + e.Message); }
    }
    private void RefreshSpeedMenu() {
        string value = SpeedLabels[SpeedLevel - 1];
        if (ReferenceHudActive) value = value.Split('·')[0].TrimEnd();
        string caption = "Vel. " + SpeedLevel + " · " + value;
        speed.Text = caption;
        if (cinematicSpeedButton is not null) cinematicSpeedButton.Text = caption;
        for (int i = 0; i < speedLevels.Length; i++)
            speedLevels[i].AddThemeStyleboxOverride("normal", i + 1 == SpeedLevel
                ? GameApp.Box("#38402d", "#e9c985") : GameApp.Box("#141b25", "#495064"));
    }
}
