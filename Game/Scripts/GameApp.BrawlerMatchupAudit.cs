using Godot;
using System.Text.Json;
using Threadbound.Core.Duel;

public partial class GameApp
{
    private async System.Threading.Tasks.Task BrawlerMatchupAudit(string output)
    {
        Directory.CreateDirectory(output);
        resultsPath = output;
        var checks = new List<string>();
        void Need(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            checks.Add(message);
            GD.Print("BRAWLER_DUEL_CHECK " + message);
        }
        try
        {
            GetWindow().Size = new Vector2I(1440, 900);
            await Frames(8);
            await Click("DuelMode");
            await Frames(6);
            var pickGirl = FindButton("DuelPickBrawlerGirl");
            var pickReplicant = FindButton("DuelPickBrawlerReplicant");
            Need(pickGirl.IsVisibleInTree() && pickReplicant.IsVisibleInTree(), "Tela de seleção exibe Brawler Girl e BRAWLER Replicant");
            await Screenshot("01-selecionar-lutador");

            await Click("DuelPickBrawlerGirl");
            await Frames(12);
            var duel = duelView ?? throw new Exception("DuelView não abriu ao escolher Brawler Girl.");
            Need(duel.PlayerCharacterId == BrawlerGirlId && duel.EnemyCharacterId == BrawlerReplicantId, "Brawler Girl enfrenta BRAWLER Replicant");
            Need(duel.DisplaySnapshot.Player.Name == "BRAWLER ROBOT" && duel.DisplaySnapshot.Enemy.Name == "BRAWLER Replicant", "Nomes exibidos na luta conferem (ROBOT vs Replicant)");
            await Screenshot("02-girl-vs-replicant-inicio");

            async System.Threading.Tasks.Task<(int Frames, JsonElement Progress, float MaxShake)> RunSingleRound(DuelView view, int skillIndex, string clashShot, string attackShot)
            {
                view.BeginPresentationCapture();
                view.Select(skillIndex);
                await Frames(4);
                view.Confirm();
                bool capturedClash = false;
                bool capturedAttack = false;
                int attackSeenFrame = -1;
                float maxShake = 0;
                int f = 0;
                for (; view.Busy && f < 3600; f++)
                {
                    float shakeMag = view.CurrentShakeOffset.Length();
                    if (shakeMag > maxShake) maxShake = shakeMag;
                    var latest = view.RenderedCombatFrames.Count > 0 ? view.RenderedCombatFrames[^1] : null;
                    if (!capturedClash && view.SharedExchange is not null && f > 18)
                    {
                        await Screenshot(clashShot);
                        capturedClash = true;
                    }
                    if (!capturedAttack && latest?.Section == "Attack")
                    {
                        if (attackSeenFrame < 0) attackSeenFrame = f;
                        if (f - attackSeenFrame >= 16)
                        {
                            await Screenshot(attackShot);
                            capturedAttack = true;
                        }
                    }
                    await Frames(1);
                }
                view.EndPresentationCapture();
                return (f, JsonDocument.Parse(view.GetCombatProgress()).RootElement.Clone(), maxShake);
            }

            var match1R1 = await RunSingleRound(duel, 0, "03-girl-vs-replicant-clash", "03b-girl-vs-replicant-attack");
            Need(!duel.Busy, "Rodada 1 Girl vs Replicant concluiu dentro do tempo limite");
            Need(duel.RenderedCombatFrames.Count > 0, "Quadros de combate renderizados em Girl vs Replicant");
            Need(duel.Session.Journal.Any(e => e.Kind is "CoinRolled" or "Hit" or "ClashWon" or "Unopposed"), "Combate Girl vs Replicant gerou trocas e golpes reais");
            Need(match1R1.Progress.GetProperty("Frames").GetInt32() > 0, "Sprites de animação capturados em Girl vs Replicant");
            Need(match1R1.MaxShake >= 5f, $"Tela tremeu no impacto em Girl vs Replicant (pico {match1R1.MaxShake:0.0}px)");
            var m1First = duel.RenderedCombatFrames[0];
            float m1PlayerH = m1First.Player.Bounds.Bottom - m1First.Player.Bounds.Top;
            float m1EnemyH = m1First.Enemy.Bounds.Bottom - m1First.Enemy.Bounds.Top;
            float m1MaxFootDiff = duel.RenderedCombatFrames.Max(fr => MathF.Abs(fr.Player.Y - fr.Enemy.Y));
            float m1MinH = duel.RenderedCombatFrames.Min(fr => MathF.Min(fr.Player.Bounds.Bottom - fr.Player.Bounds.Top, fr.Enemy.Bounds.Bottom - fr.Enemy.Bounds.Top));
            float m1MaxH = duel.RenderedCombatFrames.Max(fr => MathF.Max(fr.Player.Bounds.Bottom - fr.Player.Bounds.Top, fr.Enemy.Bounds.Bottom - fr.Enemy.Bounds.Top));
            Need(m1MaxFootDiff <= 2f, $"Pés dos dois lutadores na mesma linha horizontal em Girl vs Replicant (desvio máx {m1MaxFootDiff:0.0}px)");
            Need(m1MinH >= 130f && m1MaxH <= 275f, $"Altura coerente em todos os frames de Girl vs Replicant ({m1MinH:0.0}px..{m1MaxH:0.0}px)");
            if (duel.Session.Phase == "Planning")
            {
                await RunSingleRound(duel, 0, "03c-girl-skill2-clash", "03d-girl-skill2-attack");
                Need(!duel.Busy, "Rodada 2 Girl vs Replicant concluiu dentro do tempo limite");
            }
            await Frames(16);
            await Screenshot("04-girl-vs-replicant-pos-rodada");
            int girlHpAfter = duel.DisplaySnapshot.Player.Hp;
            int replicantHpAfter = duel.DisplaySnapshot.Enemy.Hp;
            int girlRenderedFrames = duel.RenderedCombatFrames.Count;
            int frames = match1R1.Frames;
            var girlJournalKinds = duel.Session.Journal.Select(e => e.Kind).Distinct().ToArray();

            await Click("DuelTools");
            await Frames(6);
            FindButton("DuelExit").EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(10);
            await Click("MainDuel");
            await Frames(6);
            Need(FindButton("DuelPickBrawlerReplicant").IsVisibleInTree(), "Botão INICIAR BATALHA também abre seleção entre os dois lutadores");
            await Click("DuelPickBrawlerReplicant");
            await Frames(12);
            duel = duelView ?? throw new Exception("DuelView não abriu ao escolher BRAWLER Replicant.");
            Need(duel.PlayerCharacterId == BrawlerReplicantId && duel.EnemyCharacterId == BrawlerGirlId, "BRAWLER Replicant enfrenta Brawler Girl");
            Need(duel.DisplaySnapshot.Player.Name == "BRAWLER Replicant" && duel.DisplaySnapshot.Enemy.Name == "BRAWLER ROBOT", "Nomes exibidos na luta conferem (Replicant vs ROBOT)");
            await Screenshot("04b-replicant-vs-girl-inicio");

            var match2R1 = await RunSingleRound(duel, 0, "05-replicant-vs-girl-clash", "05b-replicant-vs-girl-attack");
            Need(!duel.Busy, "Rodada 1 Replicant vs Girl concluiu dentro do tempo limite");
            Need(duel.RenderedCombatFrames.Count > 0, "Quadros de combate renderizados em Replicant vs Girl");
            Need(duel.Session.Journal.Any(e => e.Kind is "CoinRolled" or "Hit" or "ClashWon" or "Unopposed"), "Combate Replicant vs Girl gerou trocas e golpes reais");
            Need(match2R1.Progress.GetProperty("Frames").GetInt32() > 0, "Sprites de animação capturados em Replicant vs Girl");
            Need(match2R1.MaxShake >= 5f, $"Tela tremeu no impacto em Replicant vs Girl (pico {match2R1.MaxShake:0.0}px)");
            var m2First = duel.RenderedCombatFrames[0];
            float m2PlayerH = m2First.Player.Bounds.Bottom - m2First.Player.Bounds.Top;
            float m2EnemyH = m2First.Enemy.Bounds.Bottom - m2First.Enemy.Bounds.Top;
            float m2MaxFootDiff = duel.RenderedCombatFrames.Max(fr => MathF.Abs(fr.Player.Y - fr.Enemy.Y));
            float m2MinH = duel.RenderedCombatFrames.Min(fr => MathF.Min(fr.Player.Bounds.Bottom - fr.Player.Bounds.Top, fr.Enemy.Bounds.Bottom - fr.Enemy.Bounds.Top));
            float m2MaxH = duel.RenderedCombatFrames.Max(fr => MathF.Max(fr.Player.Bounds.Bottom - fr.Player.Bounds.Top, fr.Enemy.Bounds.Bottom - fr.Enemy.Bounds.Top));
            Need(m2MaxFootDiff <= 2f, $"Pés dos dois lutadores na mesma linha horizontal em Replicant vs Girl (desvio máx {m2MaxFootDiff:0.0}px)");
            Need(m2MinH >= 130f && m2MaxH <= 275f, $"Altura coerente em todos os frames de Replicant vs Girl ({m2MinH:0.0}px..{m2MaxH:0.0}px)");
            if (duel.Session.Phase == "Planning")
            {
                await RunSingleRound(duel, 0, "05c-replicant-skill2-clash", "05d-replicant-skill2-attack");
                Need(!duel.Busy, "Rodada 2 Replicant vs Girl concluiu dentro do tempo limite");
            }
            await Frames(10);
            await Screenshot("06-replicant-vs-girl-pos-rodada");
            int revFrames = match2R1.Frames;
            int repRenderedFrames = duel.RenderedCombatFrames.Count;
            var repJournalKinds = duel.Session.Journal.Select(e => e.Kind).Distinct().ToArray();

            File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(new
            {
                passed = true,
                checks,
                match1 = new { frames, playerHp = girlHpAfter, enemyHp = replicantHpAfter, renderedFrames = girlRenderedFrames, maxShake = match1R1.MaxShake, playerHeight = m1PlayerH, enemyHeight = m1EnemyH, round1Progress = match1R1.Progress, journalKinds = girlJournalKinds },
                match2 = new { frames = revFrames, playerHp = duel.DisplaySnapshot.Player.Hp, enemyHp = duel.DisplaySnapshot.Enemy.Hp, renderedFrames = repRenderedFrames, maxShake = match2R1.MaxShake, playerHeight = m2PlayerH, enemyHeight = m2EnemyH, round1Progress = match2R1.Progress, journalKinds = repJournalKinds }
            }, DuelCatalog.Json));
            GD.Print("BRAWLER_MATCHUP_AUDIT_PASS " + checks.Count);
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), ex.ToString());
            GD.PushError(ex.ToString());
            GetTree().Quit(9);
        }
    }
}
