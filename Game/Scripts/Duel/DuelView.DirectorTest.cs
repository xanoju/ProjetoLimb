using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView {
    // Only reachable by the explicitly launched test runner; normal mode cannot inject this fixture.
    public void RunDirectorDeathFixture() {
        if (!OS.GetCmdlineUserArgs().Contains("--coin-director-smoke")) throw new InvalidOperationException("Death fixture is test-only.");
        var data = DuelCatalog.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/duel.json")); data.Enemy.MaxHp = 1; data.Enemy.StaggerThresholds.Clear();
        RestartDirectedBattle(2048); Session = new DuelSession(data, 2048, new FixedFaceFixture("HTH"));
        displayed = Session.Snapshot(); shownIntent = Session.Intent; Selected = 0;
        StartDirectedPlayback(Session.Resolve("quick_cut"));
    }
}
