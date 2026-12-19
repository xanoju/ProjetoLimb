using Godot;
using System.Text.Json;
using Threadbound.Presentation;

public partial class GameApp
{
    private async System.Threading.Tasks.Task RunMosaicTransitionAudit(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        resultsPath = outputDir;
        var checks = new List<string>();

        void Need(bool ok, string msg)
        {
            if (!ok) throw new Exception(msg);
            checks.Add(msg);
            GD.Print("MOSAIC_AUDIT_CHECK: " + msg);
        }

        try
        {
            GetWindow().Size = new Vector2I(1440, 900);
            await Frames(8);

            // 1. Open main Combat Manager (CombatDirectorV6) -> open "Transição & Mosaico" inspector & test live transition
            ShowCombatManager();
            await Frames(10);
            var v6 = directorV6 ?? throw new Exception("CombatDirectorV6 não abriu.");
            Need(v6.Profile.Ally.Character == "paladino_duelo",
                $"Aliado padrão do CombatDirectorV6 é BRAWLER Replicant (paladino_duelo, atual={v6.Profile.Ally.Character})");
            v6.OpenMosaicInspector();
            await Frames(6);
            Need(v6.FindChild("V6MosaicPreset", true, false) is not null, "Categoria Transição & Mosaico montada no CombatDirectorV6");

            await Click("V6MosaicTestTransition");
            await Frames(18);
            await Screenshot("mosaic_01_director_v6_live");

            // 2. Open Full Simulator / Fullscreen tab (CombatManagerView) from V6
            await Click("V6MosaicOpenFull");
            await Frames(10);
            var cm = combatManager ?? throw new Exception("CombatManagerView não abriu.");
            Need(cm.FindChild("TRANSIÇÃO & MOSAICO", true, false) is not null, "Aba dedicada TRANSIÇÃO & MOSAICO montada no Gerenciador de Combate");

            // Click Impact (J -> I) inside simulator & capture
            var impactBtn = cm.FindChildren("*", "Button", true, false).OfType<Button>().First(b => b.Text == "Impacto (J → I)");
            impactBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(14);
            await Screenshot("mosaic_01b_manager_tab");

            // Test Fullscreen Preview + preset switch
            cm.OpenMosaicFullscreenPreview();
            await Frames(14);
            var fsModal = cm.FindChild("MosaicFullscreenModal", true, false);
            Need(fsModal is not null, "Prévia em Tela Cheia aberta no Gerenciador de Combate");
            var defBtn = cm.FindChildren("*", "Button", true, false).OfType<Button>().First(b => b.Text == "Defesa J");
            defBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(14);
            await Screenshot("mosaic_02_fullscreen_defense");

            var hitBtn = cm.FindChildren("*", "Button", true, false).OfType<Button>().First(b => b.Text == "Impacto J→I");
            hitBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(10);
            await Screenshot("mosaic_02b_fullscreen_impact");

            cm.CloseMosaicFullscreenPreview();
            await Frames(4);
            Need(cm.FindChild("MosaicFullscreenModal", true, false) is null, "Prévia em Tela Cheia fechada sem vazamentos");
            cm.QueueFree();
            combatManager = null;
            await Frames(4);

            // 2. Real Duel Mode transition & diagonal action orientation
            await Click("DuelMode");
            await Frames(6);
            await Click("DuelPickBrawlerGirl");
            await Frames(14);

            var duel = duelView ?? throw new Exception("DuelView não abriu.");
            var director = duel.ClashChoreographyDirector ?? throw new Exception("ClashDirector não inicializado.");
            Need(duel.CurrentTopScale > 0.99f && duel.CurrentTrayAlpha > 0.99f && duel.CurrentClashAlpha <= 0.01f,
                $"Planejamento preserva HUD completa sem painel central de clash (topScale={duel.CurrentTopScale:0.00}, planningAlpha={duel.CurrentPlanningAlpha:0.00}, clashAlpha={duel.CurrentClashAlpha:0.00})");
            Need(duel.CurrentPlayerVitalsRect.Position.Y > duel.CurrentEnemyVitalsRect.Position.Y + 300f
                && duel.CurrentPlayerVitalsRect.GetCenter().X < duel.CurrentEnemyVitalsRect.GetCenter().X - 400f,
                $"HP Jogador na base esquerda e HP Rival no topo direito (pVitals={duel.CurrentPlayerVitalsRect}, eVitals={duel.CurrentEnemyVitalsRect})");
            Need(duel.CurrentPlayerPortraitRect.End.X <= duel.CurrentPlayerVitalsRect.Position.X + 12f
                && duel.CurrentEnemyPortraitRect.Position.X >= duel.CurrentEnemyVitalsRect.End.X - 12f,
                "Retrato Jogador na extrema esquerda e Retrato Rival na extrema direita acoplados às placas");
            float planningArenaH = duel.CurrentArenaRect.Size.Y;
            await Screenshot("mosaic_03_duel_planning");

            for (int c = 0; c < Math.Max(1, duel.Session.ActionLimit); c++)
            {
                duel.Select(c);
                await Frames(2);
            }
            await Click("DuelConfirm");

            bool verifiedHiddenTray = false;
            bool verifiedConnectedClash = false;
            bool capturedAdvance = false;
            bool capturedDiagonalImpact = false;
            bool verifiedDefenseSlope = false;
            float maxExpandedArenaH = planningArenaH;
            float minTopScale = duel.CurrentTopScale;
            float peakAbsSlope = 0f;
            float peakMosaicBlend = 0f;

            for (int f = 0; f < 3600 && duel.Busy; f++)
            {
                await Frames(1);
                float h = duel.CurrentArenaRect.Size.Y;
                if (h > maxExpandedArenaH) maxExpandedArenaH = h;
                if (duel.CurrentTopScale < minTopScale) minTopScale = duel.CurrentTopScale;
                if (director.Overlay.ActiveBlend > peakMosaicBlend) peakMosaicBlend = director.Overlay.ActiveBlend;
                float absSlope = MathF.Abs(director.Overlay.CurrentTopSlope);
                if (absSlope > peakAbsSlope) peakAbsSlope = absSlope;

                if (!verifiedHiddenTray && duel.IsPlanningTrayHiddenInCombat && duel.CurrentPlanningAlpha <= 0.01f)
                {
                    verifiedHiddenTray = true;
                }
                if (!verifiedConnectedClash
                    && duel.CurrentClashAlpha >= 0.90f
                    && duel.CurrentPlayerClashCardRect.End.X < duel.CurrentClashPanelRect.Position.X + 4f
                    && duel.CurrentEnemyClashCardRect.Position.X > duel.CurrentClashPanelRect.End.X - 4f)
                {
                    verifiedConnectedClash = true;
                }
                if (!capturedAdvance && duel.IsPlanningTrayHiddenInCombat && duel.CurrentClashAlpha >= 0.95f && f >= 18)
                {
                    capturedAdvance = true;
                    await Screenshot("mosaic_04_duel_combat_expanded");
                }
                if (!verifiedDefenseSlope && director.Overlay.CurrentAction == CombatMosaicActionKind.Defense && absSlope > 0.08f)
                {
                    verifiedDefenseSlope = true;
                }
                if (!capturedDiagonalImpact && director.Overlay.CurrentAction == CombatMosaicActionKind.Impact && absSlope > 0.14f)
                {
                    await Frames(2);
                    await Screenshot("mosaic_05_duel_diagonal_impact");
                    capturedDiagonalImpact = true;
                }
            }

            Need(verifiedHiddenTray, "Interface de planejamento superior e inferior desapareceu ao iniciar CLASH");
            Need(verifiedConnectedClash, "Painel central de CLASH apareceu no combate com cartas conectadas à esquerda e à direita");
            Need(minTopScale <= 0.78f, $"HUD superior reduziu no combate para aproveitar o cenário (minTopScale={minTopScale:0.00})");
            Need(maxExpandedArenaH >= planningArenaH + 180f,
                $"Arena expandiu após ocultar interface de cartas ({planningArenaH:0}px -> {maxExpandedArenaH:0}px)");
            Need(peakMosaicBlend >= 0.85f && peakAbsSlope >= 0.14f,
                $"Mosaico dinâmico com leve desfoque e cortes diagonais rodou no combate (blend={peakMosaicBlend:0.00}, slopeMax={peakAbsSlope:0.00})");
            Need(capturedAdvance && capturedDiagonalImpact, "Capturas da expansão em combate e corte diagonal de impacto realizadas");

            // Wait for recovery / return transition to Planning
            for (int f = 0; f < 240 && (duel.Busy || director.Overlay.ActiveBlend > 0.06f); f++)
                await Frames(1);
            await Frames(10);

            Need(duel.CurrentTopScale >= 0.98f && duel.CurrentPlanningAlpha >= 0.98f && duel.CurrentClashAlpha <= 0.05f && director.Overlay.ActiveBlend <= 0.05f,
                $"Retorno restaurou Planejamento limpo sem painel de clash (topScale={duel.CurrentTopScale:0.00}, planningAlpha={duel.CurrentPlanningAlpha:0.00}, clashAlpha={duel.CurrentClashAlpha:0.00}, mosaicBlend={director.Overlay.ActiveBlend:0.00})");
            await Screenshot("mosaic_06_duel_returned_planning");

            if (IsInstanceValid(duel))
            {
                RemoveChild(duel);
                duel.QueueFree();
            }
            duelView = null;
            await Frames(2);

            // 3. Responsiveness & freeze regression stress test (NextMarker / Seek / SeekLocal / Mosaic live spinboxes)
            ShowCombatManager();
            await Frames(8);
            var v6Stress = directorV6 ?? throw new Exception("CombatDirectorV6 não reabriu para stress test.");
            var stress = v6Stress.RunInteractiveResponsivenessStress();
            await Frames(4);
            Need(stress.AllyId == "paladino_duelo" && stress.Cues > 0 && stress.ElapsedMs < 5000.0,
                $"Stress NextMarker/Seek/Mosaic sem travamento ({stress.ElapsedMs:0.0}ms, cues={stress.Cues}, ally={stress.AllyId})");
            if (IsInstanceValid(v6Stress))
            {
                RemoveChild(v6Stress);
                v6Stress.QueueFree();
                directorV6 = null;
            }
            await Frames(2);

            File.WriteAllText(Path.Combine(outputDir, "results.json"), JsonSerializer.Serialize(new
            {
                passed = true,
                checks,
                planningArenaH,
                maxExpandedArenaH,
                minTopScale,
                peakAbsSlope,
                peakMosaicBlend,
                verifiedDefenseSlope
            }, CombatCinemaProfile.Json));

            GD.Print("MOSAIC_TRANSITION_AUDIT_PASS " + outputDir);
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outputDir, "results.json"), JsonSerializer.Serialize(new
            {
                passed = false,
                error = ex.ToString(),
                checks
            }, CombatCinemaProfile.Json));
            GD.PushError(ex.ToString());
            GetTree().Quit(9);
        }
    }
}
