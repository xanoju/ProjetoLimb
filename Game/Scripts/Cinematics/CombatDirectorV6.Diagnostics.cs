using System.Text.Json;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    public string VerifySpriteCaches()=>duel.VerifyPreparedSprites();
    public string ReadSpriteMetadata(string path)=>JsonSerializer.Serialize(SpriteSourceMetadata.Read(path));
    // Measures work inside the game, excluding HTTP/debugger transport latency.
    // This probe only refreshes presentation; it never resolves a Core turn.
    public double MeasureUiCommand(string operation) {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        switch(operation) {
            case "refresh":RefreshSelection();break;
            case "validate":CombatActorVisuals.ValidateEncounter(Profile);break;
            case "rebuild":RecreateDuel(false);RefreshSelection();break;
            default:throw new ArgumentException("Use refresh, validate or rebuild.");
        }
        return watch.Elapsed.TotalMilliseconds;
    }
    // The same validated loader is used by the file picker and local automation.
    public string LoadChoreographyPreset(string path, bool markSaved = true) {
        string before = Serialize();
        var loaded = CombatCinemaStore.Load(path);
        if (LockedRoster is {} roster) {
            loaded.Ally.Character = roster.Player;
            loaded.Enemy.Character = roster.Enemy;
        }
        CombatActorVisuals.ValidateEncounter(loaded);
        Profile = loaded;
        undo.Add(before);
        redo.Clear();
        drafts.Clear();
        rebuildDelay = -1;
        if (markSaved) { saved = Serialize(); presetName.Text=Path.GetFileNameWithoutExtension(path); }
        RecreateDuel(false);
        RefreshSelection();
        return Serialize();
    }

    // Read-only diagnostic data; never samples RNG or resolves a combat action.
    public string GetUiDiagnostics() => JsonSerializer.Serialize(new {
        Profile,
        SelectedActor = selectedActor,
        PlayerSkill = PlayerSkillIndex,
        EnemySkill = EnemySkillIndex,
        Coin = coinIndex + 1,
        Variant = variant,
        SelectedBlock = selectedBlock,
        SelectedMarker = selectedMarker,
        Started = started,
        Playing = playing,
        Dirty = Serialize() != saved,
        Time = duel.PreviewTime,
        CoreJournal = duel.Session.Journal,
        Cues = duel.PreviewCues,
        PlayerRecipe = Recipe("player"),
        EnemyRecipe = Recipe("enemy"),
        RenderedSprites = duel.RenderedSprites
    }, CombatCinemaProfile.Json);
}
