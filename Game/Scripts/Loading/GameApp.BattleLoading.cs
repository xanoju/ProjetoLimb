using Godot;
using Threadbound.Loading;

public partial class GameApp
{
    private BattleLoadingScreen? battleLoading;

    /// <summary>Menu path into Duel Mode: loading screen first, then the duel built from preloaded sprites.</summary>
    private void ShowDuelWithLoading() =>
        LoadBattle(selectedDuelCharacter, selectedDuelEnemy ?? PairedDuelEnemy(selectedDuelCharacter), ShowDuel);

    /// <summary>
    /// Shows the VS loading screen for the two fighters (resolved like the duel resolves them), preloads their
    /// images listed in <c>CharacterLibrary/Loading/&lt;id&gt;.json</c>, then runs <paramref name="start"/>.
    /// Automated audits keep calling <see cref="ShowDuel"/> directly and skip this screen.
    /// </summary>
    private void LoadBattle(string? player, string? enemy, Action start)
    {
        if (IsInstanceValid(battleLoading) || IsInstanceValid(duelView)) return;
        string playerId = ResolveAvailableCombatCharacter(player);
        string enemyId = ResolveAvailableCombatCharacter(enemy, playerId);
        var screen = new BattleLoadingScreen { Name = "BattleLoading", PlayerId = playerId, EnemyId = enemyId };
        battleLoading = screen;
        screen.Finished += () =>
        {
            if (battleLoading != screen) return;
            battleLoading = null;
            RemoveChild(screen);
            screen.QueueFree();
            start();
        };
        AddChild(screen);
    }
}

public partial class GameApp
{
    /// <summary>
    /// <c>--battle-loading-audit=&lt;dir&gt;</c>: opens the duel through the loading screen, captures it mid-load,
    /// checks the manifests exist and that the duel took its sprites from memory, then quits.
    /// </summary>
    private async Task BattleLoadingAudit(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string library = ProjectSettings.GlobalizePath("res://CharacterLibrary");
            selectedDuelCharacter = BrawlerGirlId;
            selectedDuelEnemy = BrawlerReplicantId;
            for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (OS.GetCmdlineUserArgs().Contains("--battle-loading-baseline"))
            {
                ulong b = Time.GetTicksMsec();
                ShowDuel();
                GD.Print($"BATTLE_LOADING_BASELINE_DUEL_BUILD_MS={Time.GetTicksMsec() - b}");
                GetTree().Quit(0);
                return;
            }
            ulong t0 = Time.GetTicksMsec();
            ShowDuelWithLoading();
            if (!IsInstanceValid(battleLoading)) throw new Exception("Loading screen não abriu.");
            for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "01_loading.png"));
            for (int i = 0; i < 90 && IsInstanceValid(battleLoading); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (IsInstanceValid(battleLoading))
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "01b_loading_mid.png"));
            }
            while (IsInstanceValid(battleLoading)) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            for (int i = 0; i < 20 && !IsInstanceValid(duelView); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInstanceValid(duelView)) throw new Exception("Duelo não abriu depois do loading.");
            ulong opened = Time.GetTicksMsec();
            foreach (string id in new[] { BrawlerGirlId, BrawlerReplicantId })
                if (!File.Exists(CharacterLoadManifests.PathFor(library, id))) throw new Exception("Manifesto ausente: " + id);
            GD.Print($"BATTLE_LOADING_AUDIT total_ms={opened - t0} hits={SpriteMemoryCache.Hits} misses={SpriteMemoryCache.Misses}");
            if (SpriteMemoryCache.Hits == 0) throw new Exception("O duelo não usou nenhum sprite pré-carregado.");
            for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "02_duel.png"));
            GD.Print("BATTLE_LOADING_AUDIT_PASS");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("BATTLE_LOADING_AUDIT_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }
}
