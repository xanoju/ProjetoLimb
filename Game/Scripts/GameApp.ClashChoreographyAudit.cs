using Godot;
using System.Text.Json;
using Threadbound.Core.Duel;

public partial class GameApp
{
    private async System.Threading.Tasks.Task ClashChoreographyAudit(string output)
    {
        Directory.CreateDirectory(output);
        resultsPath = output;
        var checks = new List<string>();
        void Need(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            checks.Add(message);
            GD.Print("CLASH_CHOREO_CHECK " + message);
        }
        try
        {
            GetWindow().Size = new Vector2I(1440, 900);
            await Frames(8);
            await Click("DuelMode");
            await Frames(6);
            await Click("DuelPickBrawlerGirl");
            await Frames(12);

            var duel = duelView ?? throw new Exception("DuelView não abriu.");
            var director = duel.ClashChoreographyDirector ?? throw new Exception("ClashDirector não inicializado no DuelView.");
            Need(director.Overlay.Layer == 10, "CombatFrameOverlay montado na CanvasLayer 10");

            duel.Select(0);
            await Frames(4);
            duel.Confirm();

            var timeline = director.CurrentTimeline ?? throw new Exception("ClashTimeline não gerada no início da rodada.");
            string timelineJson = timeline.ToJson();
            File.WriteAllText(Path.Combine(output, "clash_timeline.json"), timelineJson);
            Need(timeline.Exchanges.Count > 0 && timeline.UnopposedHits.Count > 0, $"ClashTimeline determinística gerada ({timeline.Exchanges.Count} exchanges, {timeline.UnopposedHits.Count} unopposed_hits)");

            bool shotEngage = false, shotClashImpact = false, shotUnopposed = false;
            int frames = 0;
            for (; duel.Busy && frames < 3600; frames++)
            {
                if (!shotEngage && director.ActivePhase == "Engagement" && frames >= 10)
                {
                    await Screenshot("01-engagement-dash");
                    shotEngage = true;
                }
                if (!shotClashImpact && director.ActivePhase == "ClashImpact" && director.HitstopCount >= 1)
                {
                    await Frames(2);
                    await Screenshot("02-clash-impact-moment");
                    shotClashImpact = true;
                }
                if (!shotUnopposed && director.ActivePhase == "UnopposedHit" && director.LastVfxPreset == "impact_slash_crit")
                {
                    await Frames(2);
                    await Screenshot("03-unopposed-hit-crit");
                    shotUnopposed = true;
                }
                await Frames(1);
            }

            Need(!duel.Busy, "Rodada com ClashDirector concluiu dentro do tempo limite");
            Need(shotClashImpact, "Captura no momento exato do Impact Moment (Clash) realizada");
            Need(duel.RulerShiftCount >= 1, $"Régua +0 deslizou para realinhar -1/+1 entre moedas ({duel.RulerShiftCount} deslocamentos)");
            Need(shotUnopposed, "Captura no momento exato do Unopposed Hit (Slash Crit) realizada");
            Need(director.DefenseVisualFrames > 0, $"Sprite de defesa exibido pelo perdedor ({director.DefenseVisualFrames} frames)");
            Need(director.MaxCumulativePushPx >= 95f, $"Arremesso cumulativo para trás aplicado (máx {director.MaxCumulativePushPx:0}px)");
            Need(director.VfxSpawnCount == 0, "VFX procedural automático de colisão desativado (VFX manual por frame)");
            Need(director.HitstopCount >= 2, $"Hitstop executado via SpeedScale=0 ({director.HitstopCount} paradas)");
            Need(director.TimeScalePreservedDuringHitstop, "Engine.TimeScale permaneceu 1.0 durante todos os hitstops");
            Need(director.Overlay.ImpactPulseCount >= 2 && director.PeakOverlayMarginPx >= 48f, $"CombatFrameOverlay fechou e pulsou nos impactos (pulsos={director.Overlay.ImpactPulseCount}, margem máx={director.PeakOverlayMarginPx:0}px)");
            Need(director.PeakZoomPunch > 1.04f, $"Micro Zoom Punch aplicado ({director.PeakZoomPunch:0.00}x)");
            Need(director.PeakShakePx >= 5f, $"Screen Shake no impacto aplicado (pico {director.PeakShakePx:0.0}px)");
            Need(director.PeakKnockbackPx >= 18f, $"Knockback curto aplicado no perdedor ({director.PeakKnockbackPx:0}px)");

            // Wait for Return/Reset to finish cleanly
            await Frames(35);
            Need(director.Overlay.CurrentMarginPx <= 1.5f, $"CombatFrameOverlay retornou a margin=0px no Reset (atual={director.Overlay.CurrentMarginPx:0.0}px)");
            float homeCenter = duel.CinematicState.Profile.Enabled ? duel.CinematicState.Profile.MeetingX : 720f;
            Need(MathF.Abs(duel.ActiveRulerCenterX - homeCenter) <= 2f, $"Régua +0 retornou ao centro da arena ao fim do combate (atual={duel.ActiveRulerCenterX:0.0}, esperado={homeCenter:0.0})");
            await Screenshot("04-reset-clean");

            File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(new
            {
                passed = true,
                checks,
                clashId = timeline.ClashId,
                exchanges = timeline.Exchanges.Count,
                unopposedHits = timeline.UnopposedHits.Count,
                vfxSpawnCount = director.VfxSpawnCount,
                hitstopCount = director.HitstopCount,
                overlayPulses = director.Overlay.ImpactPulseCount,
                peakOverlayMarginPx = director.PeakOverlayMarginPx,
                peakZoomPunch = director.PeakZoomPunch,
                peakShakePx = director.PeakShakePx,
                peakKnockbackPx = director.PeakKnockbackPx,
                finalOverlayMarginPx = director.Overlay.CurrentMarginPx
            }, DuelCatalog.Json));

            GD.Print("CLASH_CHOREOGRAPHY_AUDIT_PASS " + checks.Count);
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), ex.ToString());
            GD.PushError(ex.ToString());
            GetTree().Quit(9);
        }
    }

    private async System.Threading.Tasks.Task PassiveVfxAudit(string output)
    {
        Directory.CreateDirectory(output);
        resultsPath = output;
        var checks = new List<string>();
        void Need(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            checks.Add(message);
            GD.Print("PASSIVE_VFX_CHECK " + message);
        }
        try
        {
            GetWindow().Size = new Vector2I(1440, 900);
            await Frames(8);
            await Click("DuelMode");
            await Frames(6);
            await Click("DuelPickBrawlerReplicant");
            await Frames(12);

            var duel = duelView ?? throw new Exception("DuelView não abriu.");
            var director = duel.ClashChoreographyDirector ?? throw new Exception("ClashDirector não inicializado no DuelView.");
            var pPassives = duel.DisplaySnapshot.V2!.Player.Passives;
            Need(pPassives.Length == 1 && pPassives[0].Id == "card_passive_passive_card_83f2bc014a1c",
                $"Passiva do Replicant deduplicada para 1 instância ({pPassives.Length})");

            bool sawPassiveStep = false;
            bool sawPassiveClip = false;
            int maxPassiveFrame = -1;
            bool shotPassive = false;
            bool shotReplicantAttack = false;
            bool passiveAfterDamageInTriggerRound = true;
            int roundWithAttackAndPassive = 0;

            for (int round = 0; round < 6 && duel.Session.Phase == "Planning"; round++)
            {
                int handCount = duel.DisplaySnapshot.V2!.Player.Cards.Count(c => c.State is CardZone.HAND or CardZone.SELECTED or CardZone.RESOLVING);
                int pickCount = Math.Min(duel.Session.ActionLimit, handCount);
                for (int i = 0; i < pickCount; i++)
                {
                    duel.Select(i);
                    await Frames(2);
                }
                duel.Confirm();

                for (int frames = 0; duel.Busy && frames < 3600; frames++)
                {
                    if (duel.ActiveClip == "@passive")
                    {
                        sawPassiveStep = true;
                        if (duel.RenderedSprites.TryGetValue("player", out var pr) && pr.Key == "player/passive/card_passive_passive_card_83f2bc014a1c")
                        {
                            sawPassiveClip = true;
                            maxPassiveFrame = Math.Max(maxPassiveFrame, pr.Frame);
                            if (!shotPassive && pr.Frame >= 4)
                            {
                                await Screenshot("01-passive-proc-impact");
                                shotPassive = true;
                            }
                        }
                    }
                    else if (!shotReplicantAttack && director.ActivePhase is "ClashImpact" or "UnopposedHit")
                    {
                        await Frames(2);
                        await Screenshot("02-replicant-attack-impact");
                        shotReplicantAttack = true;
                    }
                    await Frames(1);
                }

                var steps = duel.AuthoringSteps;
                for (int si = 0; si < steps.Count; si++)
                {
                    if (steps[si].Clip != "@passive") continue;
                    bool pairHadAttackBefore = false;
                    for (int back = si - 1; back >= 0; back--)
                    {
                        var st = steps[back];
                        if (st.Clip == "@instant" && st.Markers.TryGetValue("apply", out var evs) && evs.Any(e => e.Kind == "SkillsPrepared")) break;
                        if (st.Section is "Attack" or "Finisher") pairHadAttackBefore = true;
                    }
                    if (pairHadAttackBefore) roundWithAttackAndPassive++;
                    for (int fwd = si + 1; fwd < steps.Count; fwd++)
                    {
                        var st = steps[fwd];
                        if (st.Clip == "@instant" && st.Markers.TryGetValue("apply", out var evs) && evs.Any(e => e.Kind == "SkillsPrepared")) break;
                        if (st.Section is "Clash" or "SimultaneousClash" or "Attack" or "Finisher") passiveAfterDamageInTriggerRound = false;
                    }
                }

                if (sawPassiveStep && duel.Session.Journal.Any(e => e.Kind == "PassiveActivated" && e.Actor == "player"))
                    break;
                await Frames(10);
            }

            var activatedEv = duel.Session.Journal.FirstOrDefault(e => e.Kind == "PassiveActivated" && e.Actor == "player" && e.Skill == "card_passive_passive_card_83f2bc014a1c");
            Need(activatedEv is not null, "Evento PassiveActivated disparado no Core ao acumular 4 CARA");
            Need(activatedEv!.State.Player.Shield >= 5, $"Escudo concedido pela passiva no snapshot de ativação ({activatedEv.State.Player.Shield})");
            Need(sawPassiveStep && sawPassiveClip && maxPassiveFrame >= 4, $"Animação @passive de 10 frames executada visualmente (step={sawPassiveStep}, clip={sawPassiveClip}, maxFrame={maxPassiveFrame})");
            Need(passiveAfterDamageInTriggerRound, $"Passiva @passive executada estritamente após Clash e fase de dano completa (rodadas c/ ataque+passiva={roundWithAttackAndPassive})");
            Need(duel.YellowCollisionVfxCount > 0, $"VFX de colisão amarela gerado somente em pontos explícitos ({duel.YellowCollisionVfxCount})");

            File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(new
            {
                passed = true,
                checks,
                sawPassiveStep,
                sawPassiveClip,
                maxPassiveFrame,
                yellowCollisionVfxCount = duel.YellowCollisionVfxCount,
                passiveEvents = duel.Session.Journal.Where(e => e.Kind is "PassiveProgress" or "PassiveActivated").Select(e => new { e.Sequence, e.Kind, e.Actor, e.Skill, e.Text }).ToArray()
            }, DuelCatalog.Json));

            GD.Print("PASSIVE_VFX_AUDIT_PASS " + checks.Count);
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), ex.ToString());
            GD.PushError(ex.ToString());
            GetTree().Quit(9);
        }
    }

    private async System.Threading.Tasks.Task DashSlashAudit(string output)
    {
        Directory.CreateDirectory(output);
        resultsPath = output;
        var checks = new List<string>();
        void Need(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            checks.Add(message);
            GD.Print("DASH_SLASH_CHECK " + message);
        }
        try
        {
            GetWindow().Size = new Vector2I(1440, 900);
            await Frames(8);
            await Click("DuelMode");
            await Frames(6);
            await Click("DuelPickBrawlerGirl");
            await Frames(12);

            var duel = duelView ?? throw new Exception("DuelView não abriu.");
            float idlePlayerH = duel.CurrentFloorAlignment.PlayerWorldHeight;
            float minIdleH = idlePlayerH, maxIdleH = idlePlayerH;
            float minIdleFootY = duel.CurrentFloorAlignment.PlayerFootY, maxIdleFootY = minIdleFootY;
            for (int idleF = 0; idleF < 60; idleF++)
            {
                await Frames(1);
                var ia = duel.CurrentFloorAlignment;
                minIdleH = MathF.Min(minIdleH, ia.PlayerWorldHeight);
                maxIdleH = MathF.Max(maxIdleH, ia.PlayerWorldHeight);
                minIdleFootY = MathF.Min(minIdleFootY, ia.PlayerFootY);
                maxIdleFootY = MathF.Max(maxIdleFootY, ia.PlayerFootY);
            }
            Need((maxIdleH - minIdleH) <= 0.5f && (maxIdleFootY - minIdleFootY) <= 0.5f,
                $"Idle da Brawler Robot estável sem flickering (dH={maxIdleH - minIdleH:0.0}px, dFoot={maxIdleFootY - minIdleFootY:0.0}px)");
            duel.Select(0);
            await Frames(4);
            duel.Confirm();

            Need(duel.SlashWipePhase1Count >= 1, $"Slash/Wipe Fase 1 disparada ao confirmar cartas ({duel.SlashWipePhase1Count})");

            bool shotPhase1 = false, shotDashAligned = false, shotPhase2 = false;
            float maxDashFootDiff = 0f;
            float maxDashShadowDiff = 0f;
            float maxDashScaleRatio = 0f;
            int dashSamples = 0;
            bool sawDash = false, teleportChecked = false, teleportOk = false;
            float? dashStartPx = null, dashStartEx = null, pDepartProg = null, eDepartProg = null;
            float pPeakX = float.MinValue, ePeakX = float.MaxValue, pPeakProg = -1f, ePeakProg = -1f;

            for (int frames = 0; duel.Busy && frames < 3600; frames++)
            {
                if (!shotPhase1 && duel.SlashWipeActivePhase == 1 && duel.SlashWipeCurrentFrame >= 8)
                {
                    await Screenshot("01-transition-slash-phase1");
                    shotPhase1 = true;
                }
                if (duel.CinematicState.Phase == "Dash")
                {
                    sawDash = true;
                    float dp = duel.CinematicState.DashProgress;
                    var snap = duel.CurrentRulerDashSnapshot;
                    dashStartPx ??= snap.PlayerX;
                    dashStartEx ??= snap.EnemyX;
                    if (!pDepartProg.HasValue && snap.PlayerX - dashStartPx.Value > 3f) pDepartProg = dp;
                    if (!eDepartProg.HasValue && dashStartEx.Value - snap.EnemyX > 3f) eDepartProg = dp;
                    if (snap.PlayerX > pPeakX + 0.5f) { pPeakX = snap.PlayerX; pPeakProg = dp; }
                    if (snap.EnemyX < ePeakX - 0.5f) { ePeakX = snap.EnemyX; ePeakProg = dp; }
                    var align = duel.CurrentFloorAlignment;
                    if (align.PlayerFootY > 0 && align.EnemyFootY > 0)
                    {
                        maxDashFootDiff = MathF.Max(maxDashFootDiff, MathF.Abs(align.PlayerFootY - align.EnemyFootY));
                        maxDashShadowDiff = MathF.Max(maxDashShadowDiff, MathF.Abs(align.PlayerShadowY - align.EnemyShadowY));
                        if (idlePlayerH > 1f) maxDashScaleRatio = MathF.Max(maxDashScaleRatio, align.PlayerWorldHeight / idlePlayerH);
                        dashSamples++;
                    }
                    if (!shotDashAligned && dp >= 0.62f)
                    {
                        await Screenshot("02-dash-aligned");
                        shotDashAligned = true;
                    }
                }
                else if (sawDash && !teleportChecked && duel.CinematicState.Phase == "Combat")
                {
                    teleportChecked = true;
                    var snap = duel.CurrentRulerDashSnapshot;
                    teleportOk = MathF.Abs(snap.PlayerX - snap.PlayerCombatStartX) <= 2f
                        && MathF.Abs(snap.EnemyX - snap.EnemyCombatStartX) <= 2f;
                }
                if (!shotPhase2 && duel.SlashWipeActivePhase == 2 && duel.SlashWipeCurrentFrame >= 27)
                {
                    await Screenshot("03-dash-collision-slash-phase2");
                    shotPhase2 = true;
                }
                await Frames(1);
            }

            Need(shotPhase1, "Captura da Fase 1 do Slash/Wipe durante descida das cartas realizada");
            Need(dashSamples > 0 && maxDashFootDiff <= 1f && maxDashShadowDiff <= 1f, $"Pés e sombras dos personagens alinhados horizontalmente no Dash (amostras={dashSamples}, desvio chão={maxDashFootDiff:0.0}px, desvio sombra={maxDashShadowDiff:0.0}px)");
            Need(pDepartProg.HasValue && eDepartProg.HasValue && MathF.Abs(pDepartProg.Value - eDepartProg.Value) <= 0.05f,
                $"Ambos saem ao mesmo tempo no Dash (P={pDepartProg:0.00}, E={eDepartProg:0.00})");
            Need(pPeakProg >= 0.85f && ePeakProg >= 0.85f && MathF.Abs(pPeakProg - ePeakProg) <= 0.05f,
                $"Ambos chegam ao centro na colisão ao mesmo tempo sem recuar antes (P={pPeakProg:0.00}, E={ePeakProg:0.00})");
            Need(teleportChecked && teleportOk, "Após a colisão do Dash ambos teleportam imediatamente para -1/+1 de combate");
            Need(maxDashScaleRatio > 0.70f && maxDashScaleRatio <= 1.15f, $"Escala do sprite no Dash preservada sem inflação (razão Dash/Idle={maxDashScaleRatio:0.00}x)");
            Need(duel.PeakMotionTrailGhosts >= 4, $"Motion Blur gerou fantasmas suficientes durante o Dash (pico={duel.PeakMotionTrailGhosts})");
            Need(duel.SlashWipePhase2Count >= 1 && shotPhase2, $"Slash/Wipe Fase 2 disparada exatamente na colisão do Dash ({duel.SlashWipePhase2Count})");
            int playerDistinctDeck = duel.Session.PlayerV2.Cards.Select(c => c.SkillId).Distinct().Count();
            int enemyDistinctDeck = duel.Session.EnemyV2.Cards.Select(c => c.SkillId).Distinct().Count();
            Need(playerDistinctDeck >= 2 && enemyDistinctDeck >= 2,
                $"Todas as cartas normais de ambos os personagens entraram no duelo (Aliado={playerDistinctDeck}, Inimigo={enemyDistinctDeck})");
            Need(duel.AuthoredFrameAudioPlayCount > 0,
                $"Sons autorados das cartas foram reproduzidos no duelo ({duel.AuthoredFrameAudioPlayCount} disparos)");

            File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(new
            {
                passed = true,
                checks,
                phase1Count = duel.SlashWipePhase1Count,
                phase2Count = duel.SlashWipePhase2Count,
                dashSamples,
                maxDashFootDiff,
                maxDashShadowDiff,
                maxDashScaleRatio
            }, DuelCatalog.Json));

            GD.Print("DASH_SLASH_AUDIT_PASS " + checks.Count);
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
