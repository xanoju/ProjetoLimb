using Godot;
using Threadbound.Presentation;

public partial class DuelView
{
    private async Task AuditBattleHudCards()
    {
        string outDir = OS.GetCmdlineUserArgs()
            .FirstOrDefault(a => a.StartsWith("--battle-hud-card-audit=", StringComparison.Ordinal))?["--battle-hud-card-audit=".Length..]
            ?? ProjectSettings.GlobalizePath("res://../PrivateReview/battle_hud_card_audit");
        Directory.CreateDirectory(outDir);

        async Task Frames(int n = 2)
        {
            for (int i = 0; i < n; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        async Task Shot(string filename)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var err = image.SavePng(Path.Combine(outDir, filename));
            if (err != Error.Ok)
                throw new Exception($"Falha ao salvar captura {filename}: {err}");
        }

        void PressKey(Key key)
        {
            GetViewport().PushInput(new InputEventKey { Keycode = key, Pressed = true }, true);
            GetViewport().PushInput(new InputEventKey { Keycode = key, Pressed = false }, true);
        }

        async Task Click(Control target)
        {
            Vector2 p = target.GetGlobalRect().GetCenter();
            GetViewport().PushInput(new InputEventMouseMotion { Position = p, GlobalPosition = p }, true);
            foreach (bool pressed in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton { Position = p, GlobalPosition = p,
                    ButtonIndex = MouseButton.Left, Pressed = pressed }, true);
            await Frames(3);
        }

        bool stepped = OS.GetCmdlineUserArgs().Contains("--audit-step-mode");
        bool reduced = OS.GetCmdlineUserArgs().Contains("--audit-reduced-motion");
        bool playback = OS.GetCmdlineUserArgs().Contains("--capture-clash");
        async Task PlayRound(int round)
        {
            var hud = cinemaHudView!;
            int hand = hud.ReferenceHand.Length, enemy = hud.ReferenceEnemyHand.Length;
            var shots = new HashSet<string>();
            float peak = 0f;
            int impactFrames = 0;
            int pauses = 0, auras = 0;
            int firstEvent = Session.Journal.Count;
            PressKey(Key.Enter);
            if (!Busy) throw new Exception("Enter não iniciou a rodada.");
            int resolved = Session.Journal.Count;
            PressKey(Key.Space);
            if (Session.Journal.Count != resolved) throw new Exception("Confirmação duplicou a rodada.");
            for (int guard = 0; guard < 6000 && (Busy || cinemaHud.Mode != "Planning"); guard++)
            {
                if (!playback && Busy && !paused && guard % 12 == 0) SkipAnimation();
                await Frames(1);
                if (!playback) continue;
                if (auraOwner.Length > 0 && shots.Add($"aura-{cinemaHud.Clash}"))
                {
                    auras++;
                    if (activeStep?.Section == "Attack" || victoryCueRemaining <= 0)
                        throw new Exception("Aura sobreposta à fase de dano.");
                    int damageEvents = presented.Count(e => e.Kind == "Hit");
                    if (presented.Last(e => e.Kind == "ClashWon").Actor != auraOwner)
                        throw new Exception("Aura no lutador errado.");
                    string actor = auraOwner;
                    for (int n = 0; n < 40 && victoryAura!.Get("_t").AsDouble() < .085; n++) await Frames(1);
                    if (auraOwner != actor || !victoryAura!.IsVisibleInTree())
                        throw new Exception("Aura não ficou visível durante a vitória.");
                    if (activeStep?.Section == "Attack" || presented.Count(e => e.Kind == "Hit") != damageEvents)
                        throw new Exception("Dano iniciou antes de concluir a aura.");
                    await Shot($"r{round}-par{cinemaHud.Clash}-aura-{actor}.png");
                }
                if (waitingForCoin)
                {
                    if (!stepped || !paused || SharedExchange is not { } comparison || activeRig is null)
                        throw new Exception("Pausa fora da comparação de moedas.");
                    int delivered = presented.Count;
                    double pos = activeRig.PlaybackPosition;
                    int hp = displayed.Player.Hp + displayed.Enemy.Hp;
                    await Frames(18);
                    if (!SharedRevealed || pos < comparison.Contact || activeRig.PlaybackPosition != pos
                        || presented.Count != delivered || displayed.Player.Hp + displayed.Enemy.Hp != hp)
                        throw new Exception("Resultado não ficou estável na pausa.");
                    foreach (var roll in comparison.Rolls)
                    {
                        var shown = roll.Actor == "player" ? hud.Data?.PlayerCoin : hud.Data?.EnemyCoin;
                        if (shown?.Heads != roll.Roll!.Heads || shown.Spinning)
                            throw new Exception("Face incorreta na comparação pausada.");
                    }
                    if (comparison.Rolls.Length < 2 && !hud.StrikePrompt.Contains("SEM PAR"))
                        throw new Exception("Moeda sem par rotulada como empate.");
                    if (comparison.Rolls.Length == 2 && comparison.Result.Actor == "" && !hud.StrikePrompt.Contains("EMPATE"))
                        throw new Exception("Empate não identificado.");
                    GD.Print($"COIN_RESULT {comparison.Id} winner={comparison.Result.Actor} sums={comparison.Result.PlayerPower}x{comparison.Result.EnemyPower}");
                    await Shot($"r{round}-moeda-{++pauses}.png");
                    if (round == 2 && pauses == 1) PressKey(Key.T);
                    else PressKey(Key.Space);
                    if (paused || waitingForCoin) throw new Exception("Resultado não foi liberado.");
                    if (stepped && !stepMode) PressKey(Key.T);
                }
                if (waitingForPreDamage)
                {
                    if (!stepped || !paused || auraOwner.Length == 0 || activeStep?.Section == "Attack")
                        throw new Exception("Pausa pré-dano fora da janela de vitória.");
                    await Frames(6);
                    await Shot($"r{round}-par{cinemaHud.Clash}-predamage.png");
                    PressKey(Key.Space);
                    if (paused || waitingForPreDamage) throw new Exception("Pausa pré-dano não foi liberada.");
                }
                if (cinemaHud.Mode == "Entering" && cinema.Phase == "Normal" && RulerChoreographyEnabled &&
                    (Math.Abs(rulerPlayerX - RulerHomeX(true)) > 1 || Math.Abs(rulerEnemyX - RulerHomeX(false)) > 1))
                    throw new Exception("Lutador saiu da posição antes do dash.");
                if (cinemaHud.Mode == "Entering" && CurrentTrayAlpha > .1f &&
                    (hud.ReferenceActionLimit != round || hud.ReferenceHand.Length != hand || hud.ReferenceEnemyHand.Length != enemy))
                    throw new Exception("A bandeja antecipou a próxima rodada.");
                if (cinemaHud.Mode == "Exiting" && CurrentTrayAlpha > .2f &&
                    !hud.ReferenceEnemyHand.Where(c => c.Selected).Select(c => c.CardId).SequenceEqual(Session.EnemyV2.Selected))
                    throw new Exception("A bandeja retornou com intenções desatualizadas.");
                float pulse = ContactPulse;
                if (pulse > .01f)
                {
                    impactFrames++;
                    if (!arenaRect.HasPoint(ArenaPoint(contactWorld)))
                        throw new Exception("Ponto de impacto fora da arena.");
                    foreach (var b in new[] { arenaPlacement.Player.Bounds, arenaPlacement.Enemy.Bounds })
                    {
                        var screen = arenaRect.Grow(1);
                        if (!screen.HasPoint(ArenaPoint(new(b.Left, b.Top))) || !screen.HasPoint(ArenaPoint(new(b.Right, b.Bottom))))
                            throw new Exception($"A câmera cortou o lutador durante o impacto na rodada {round}.");
                    }
                }
                if (reduced && (pulse > 0 || clashDirector is { } cd && (cd.ShakeOffset != Vector2.Zero || cd.ZoomPunchScale != 1f)))
                    throw new Exception("Tremor ou clarão no movimento reduzido.");
                peak = Math.Max(peak, pulse);
                string? moment = pulse > .35f && !shots.Contains($"r{round}-par{cinemaHud.Clash}-contato") ? "contato"
                    : pulse > .06f && pulse < .24f && !shots.Contains($"r{round}-par{cinemaHud.Clash}-recuo") ? "recuo"
                    : cinemaHud.Mode == "Entering" && CurrentTrayAlpha > .5f ? "saida"
                    : cinemaHud.Mode == "Entering" && CurrentClashAlpha > .65f ? "entrada"
                    : cinemaHud.Mode == "Exiting" && CurrentTrayAlpha > .3f ? "retorno"
                    : SlashWipeActivePhase == 2 && SlashWipeCurrentFrame > 32 ? "corte"
                    : SlashWipeActivePhase == 2 ? "colisao"
                    : cinema.Phase == "Dash" ? "dash"
                    : cinemaHud.ShowTotal(hud.Settings) ? "dano"
                    : hud.Data?.PlayerCoin?.Spinning == true ? "giro"
                    : hud.Data?.PlayerCoin?.Heads != null ? "face" : null;
                if (moment is null) continue;
                string key = $"r{round}-par{cinemaHud.Clash}-{moment}";
                if (!shots.Add(key)) continue;
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var frame = GetViewport().GetTexture().GetImage();
                if (frame.SavePng(Path.Combine(outDir, key + ".png")) != Error.Ok)
                    throw new Exception("Falha ao capturar " + key);
            }
            if (Busy || cinemaHud.Mode != "Planning") throw new Exception("O combate não retornou ao planejamento.");
            if (playback)
            {
                int comparisons = Session.Journal.Skip(firstEvent).Count(e => e.Kind == "ExchangeResolved");
                int wins = Session.Journal.Skip(firstEvent).Count(e => e.Kind == "ClashWon");
                GD.Print($"AURA {auras}/{wins} PAUSE {pauses}/{comparisons}");
                if (auras != wins || pauses != (stepped ? comparisons : 0)) throw new Exception("Contagem de pausas ou vitórias incorreta.");
                GD.Print($"ROUND {round} | peak={peak:F2} | samples={impactFrames} | reduced={ReducedMotion} | viewport={GetViewportRect().Size}");
                if (!reduced && peak < .1f) throw new Exception("Nenhum impacto capturado.");
                if (ContactPulse != 0f) throw new Exception("Luz residual após o combate.");
            }
            if (SlashWipeActivePhase != 0) throw new Exception("Corte residual no planejamento.");
        }

        try
        {
            if (!playback) GetWindow().Size = new Vector2I(1920, 1080);
            StartNew(771);
            if (reduced != ReducedMotion) PressKey(Key.M);
            if (reduced != ReducedMotion) throw new Exception("Atalho de movimento reduzido não respondeu.");
            SetSpeedLevel(playback ? 3 : 5);
            await Frames(12);

            if (!ReferenceHudActive || cinemaHudView is null)
                throw new Exception("HUD de referência (Oficina) não está ativa no duelo V2.");

            // 1. Turno 1 -> 1 frame quadrado visível
            var visTurn1 = slotButtons.Where(b => b.Visible).ToList();
            if (Session.Round != 1 || Session.ActionLimit != 1 || visTurn1.Count != 1)
                throw new Exception($"Turno 1 deve exibir exatamente 1 frame quadrado (Round={Session.Round}, Limit={Session.ActionLimit}, Vis={visTurn1.Count}).");
            if (Math.Abs(visTurn1[0].Size.X - visTurn1[0].Size.Y) > 1.5f)
                throw new Exception($"Frame de encaixe precisa ser quadrado, obtido {visTurn1[0].Size}.");
            for (int i = 0; i < referencePassiveItems.Length; i++)
            {
                var button = referencePassiveButtons[i];
                var item = referencePassiveItems[i];
                if (!button.Visible || (button.GetGlobalRect().GetCenter().X < Size.X * .5f) != (item.Actor == "player"))
                    throw new Exception("Lado incorreto da passiva " + item.Name);
                Rect2 portrait = item.Actor == "player" ? CurrentPlayerPortraitRect : CurrentEnemyPortraitRect;
                var passive = button.GetGlobalRect();
                if (Math.Abs(portrait.GetCenter().X - passive.GetCenter().X) > 4 ||
                    (item.Actor == "player" ? passive.End.Y > portrait.Position.Y : passive.Position.Y < portrait.End.Y))
                    throw new Exception("Passiva desalinhada com seu retrato.");
                if (item.Actor == "enemy" && !button.Disabled) throw new Exception("Passiva rival clicável.");
            }
            if (stepMode != stepped) await Click(playbackMode!);
            if (stepMode != stepped) throw new Exception("Clique não alterou o modo.");
            if (UseSpeedPreferences && DuelPlaybackPreferences.Load(SpeedPreferencePath).PauseBeforeStrike != stepped)
                throw new Exception("Preferência de reprodução não foi salva.");
            await Shot("01_turn1_one_square_frame.png");
            int eventCount = Session.Journal.Count;
            PressKey(Key.Space);
            await Frames();
            if (Busy || Session.Journal.Count != eventCount || notice != PassWarning)
                throw new Exception("A primeira confirmação vazia deve preservar o turno.");
            await Shot("01b_confirmar_passe.png");

            PressKey(Key.Escape);
            if (notice == PassWarning || Busy) throw new Exception("Esc não cancelou a confirmação de passe.");
            PressKey(Key.Space);
            PressKey(Key.Key1);
            if (notice != "" || !Session.PlayerV2.Selected.SequenceEqual([V2Hand()[0].Id]))
                throw new Exception("A tecla 1 não substituiu o aviso pela seleção.");
            await Click(slotButtons[0]);
            if (Session.PlayerV2.Selected.Count != 0) throw new Exception("O primeiro clique não retirou a carta.");
            PressKey(Key.Key1);
            PressKey(Key.Key2);
            if (!Session.PlayerV2.Selected.SequenceEqual([V2Hand()[0].Id]))
                throw new Exception("Seleção acima do limite substituiu a primeira carta.");
            await Click(slotButtons[0]);
            if (Session.PlayerV2.Selected.Count != 0) throw new Exception("Carta recusada ficou pendente.");
            await Frames(24);

            // 2. Hover na carta 0 -> elevação + painel descritivo flutuante
            Vector2 card0Center = cardButtons[0].GetGlobalRect().GetCenter();
            GetViewport().PushInput(new InputEventMouseMotion { Position = card0Center, GlobalPosition = card0Center }, true);
            for (int n = 0; n < 36 && cinemaHudView.ReferenceHoverAmounts[0] < .95f; n++) await Frames(1);
            if (cinemaHudView.ReferenceHoverAmounts[0] < 0.65f)
                throw new Exception($"Hover suave na carta 1 não atingiu elevação esperada ({cinemaHudView.ReferenceHoverAmounts[0]:F2}).");
            await Shot("02_card_hover_info.png");

            // 2b. Hover na primeira carta do rival -> mesmo painel descritivo, abrindo para baixo
            if (cinemaHudView.ReferenceEnemyHand.Length > 0)
            {
                var hudSpace = IAPunkHudSpace.Fit(Size);
                Vector2 enemyCenter = GlobalPosition + hudSpace.Point(IAPunkHudSpace.EnemyCardSlot(0, cinemaHudView.ReferenceEnemyHand.Length).GetCenter());
                GetViewport().PushInput(new InputEventMouseMotion { Position = enemyCenter, GlobalPosition = enemyCenter }, true);
                for (int n = 0; n < 36 && cinemaHudView.ReferenceEnemyHoverAmounts[0] < .95f; n++) await Frames(1);
                if (cinemaHudView.ReferenceEnemyHoverAmounts[0] < 0.65f)
                    throw new Exception($"Hover na carta 1 do rival não abriu o painel ({cinemaHudView.ReferenceEnemyHoverAmounts[0]:F2}).");
                await Shot("02b_enemy_card_hover_info.png");
                GetViewport().PushInput(new InputEventMouseMotion { Position = card0Center, GlobalPosition = card0Center }, true);
                for (int n = 0; n < 36 && cinemaHudView.ReferenceEnemyHoverAmounts[0] > .01f; n++) await Frames(1);
            }

            // 3. Clique e arraste da carta 0 até o frame quadrado 0 (sem soltar ainda)
            Vector2 slot0Center = slotButtons[0].GetGlobalRect().GetCenter();
            Vector2 step1 = card0Center + new Vector2(0f, -26f);
            Vector2 step2 = card0Center.Lerp(slot0Center, 0.55f);
            Input.ParseInputEvent(new InputEventMouseButton { Position = card0Center, GlobalPosition = card0Center, ButtonIndex = MouseButton.Left, Pressed = true });
            await Frames(2);
            Input.ParseInputEvent(new InputEventMouseMotion { Position = step1, GlobalPosition = step1, Relative = step1 - card0Center, ButtonMask = MouseButtonMask.Left });
            await Frames(2);
            Input.ParseInputEvent(new InputEventMouseMotion { Position = step2, GlobalPosition = step2, Relative = step2 - step1, ButtonMask = MouseButtonMask.Left });
            await Frames(2);
            Input.ParseInputEvent(new InputEventMouseMotion { Position = slot0Center, GlobalPosition = slot0Center, Relative = slot0Center - step2, ButtonMask = MouseButtonMask.Left });
            await Frames(5);
            if (!cinemaHudView.ReferenceDrag.Active || cinemaHudView.ReferenceDrag.HoveredSlotIndex != 0)
                throw new Exception($"Arraste ativo ou alvo do quadrado não detectado (Active={cinemaHudView.ReferenceDrag.Active}, HoveredSlot={cinemaHudView.ReferenceDrag.HoveredSlotIndex}).");
            await Shot("03_card_dragging_over_socket.png");

            // 4. Solta no quadrado -> animação de encaixe + VFX procedural determinístico
            Input.ParseInputEvent(new InputEventMouseButton { Position = slot0Center, GlobalPosition = slot0Center, ButtonIndex = MouseButton.Left, Pressed = false });
            await Frames(3);
            if (!Session.PlayerV2.Selected.SequenceEqual([V2Hand()[0].Id]))
                throw new Exception("Drop da carta no frame quadrado não selecionou a carta esperada.");
            if (cinemaHudView.ReferenceSnapEffects.Count == 0)
                throw new Exception("VFX de encaixe da carta não foi disparado ao soltar.");
            await Shot("04_card_snap_vfx_burst.png");

            await Frames(30);
            await Shot("05_turn1_slotted_settled.png");

            // 5. Avançar para o Turno 2 -> verificar 2 frames quadrados e encaixar 2 cartas
            await PlayRound(1);
            if (Session.Round != 2 || Session.ActionLimit != 2 || Session.Phase != "Planning")
                throw new Exception($"Esperado Turno 2 em Planning (Round={Session.Round}, Limit={Session.ActionLimit}, Phase={Session.Phase}).");
            await Frames(12);
            if (slotButtons.Count(b => b.Visible) != 2)
                throw new Exception($"Turno 2 deve exibir 2 frames quadrados (Vis={slotButtons.Count(b => b.Visible)}).");

            var choices = Session.EnemyV2.Selected.ToArray();
            if (choices.Length < 2) throw new Exception("Fixture sem duas ações rivais para testar a ordem.");
            foreach (var order in new[] { choices.Reverse().ToArray(), choices })
            {
                Session.SelectCards("enemy", order);
                displayed = Session.Snapshot();
                UpdateControls();
                await Frames();
                var rival = cinemaHudView.ReferenceEnemyHand;
                if (!rival.Take(order.Length).Select(c => c.CardId).SequenceEqual(order)
                    || !rival.Where(c => c.Selected).Select(c => c.SlotOrder).SequenceEqual(Enumerable.Range(1, order.Length)))
                    throw new Exception("A ordem exibida do rival difere da fila de resolução.");
            }

            async Task DragControl(Control from, Control to, bool cancel = false)
            {
                Vector2 s = from.GetGlobalRect().GetCenter();
                Vector2 e = to.GetGlobalRect().GetCenter();
                Vector2 k = s + new Vector2(0f, -24f);
                Input.ParseInputEvent(new InputEventMouseMotion { Position = s, GlobalPosition = s });
                Input.ParseInputEvent(new InputEventMouseButton { Position = s, GlobalPosition = s, ButtonIndex = MouseButton.Left, Pressed = true });
                await Frames(2);
                Input.ParseInputEvent(new InputEventMouseMotion { Position = k, GlobalPosition = k, Relative = k - s, ButtonMask = MouseButtonMask.Left });
                await Frames(2);
                Input.ParseInputEvent(new InputEventMouseMotion { Position = e, GlobalPosition = e, Relative = e - k, ButtonMask = MouseButtonMask.Left });
                await Frames(3);
                if (cancel)
                {
                    if (!GetViewport().GuiIsDragging()) throw new Exception("Arraste não iniciou.");
                    PressKey(Key.Enter);
                    if (Busy || notice == PassWarning) throw new Exception("Enter durante arraste iniciou confirmação.");
                    PressKey(Key.Escape);
                    if (GetViewport().GuiIsDragging()) throw new Exception("Esc não cancelou o arraste.");
                }
                Input.ParseInputEvent(new InputEventMouseButton { Position = e, GlobalPosition = e, ButtonIndex = MouseButton.Left, Pressed = false });
                await Frames(6);
            }

            PressKey(Key.Key1);
            await Click(slotButtons[1]);
            if (cinemaHudView.ReferenceSlots[0] != null || cinemaHudView.ReferenceSlots[1]?.SlotOrder != 1)
                throw new Exception("Um espaço vazio adiantou a numeração da ação.");
            if (cinemaHudView.ReferenceSnapEffects.Any(fx => fx.FlyingCard is { } c && c.CardId != slotCards[fx.SlotIndex]))
                throw new Exception("Uma carta continuou voando para um encaixe antigo.");
            await Frames(24);
            await Shot("05b_acao_sem_par.png");
            await Click(slotButtons[1]);
            await DragControl(cardButtons[0], slotButtons[0], cancel: true);
            if (cinemaHudView.ReferenceDrag.Active || Session.PlayerV2.Selected.Count != 0)
                throw new Exception("O cancelamento aplicou o drop.");
            await DragControl(cardButtons[0], referencePlayerInfo!);
            if (cinemaHudView.ReferenceDrag.Active || Session.PlayerV2.Selected.Count != 0)
                throw new Exception("Um drop fora da sequência alterou a seleção.");
            await DragControl(cardButtons[0], slotButtons[0]);
            await DragControl(cardButtons[1], slotButtons[1]);
            await Frames(24);
            if (Session.PlayerV2.Selected.Count != 2)
                throw new Exception($"Turno 2 deve permitir encaixar 2 cartas (Selected={Session.PlayerV2.Selected.Count}).");
            await Shot("06_turn2_two_square_frames.png");
            var before = Session.PlayerV2.Selected.ToArray();
            await DragControl(slotButtons[0], slotButtons[1]);
            if (!Session.PlayerV2.Selected.SequenceEqual(before.Reverse()))
                throw new Exception("A troca entre encaixes não preservou a ordem escolhida.");
            await DragControl(slotButtons[1], slotButtons[0]);
            if (!Session.PlayerV2.Selected.SequenceEqual(before))
                throw new Exception("A ordem original não foi restaurada.");

            // 6. Avançar para o Turno 3 -> verificar 3 frames quadrados
            SetSpeedLevel(5);
            await PlayRound(2);
            if (stepMode && UseSpeedPreferences && !DuelPlaybackPreferences.Load(SpeedPreferencePath).PauseBeforeStrike)
                throw new Exception("A troca de velocidade apagou o modo pausado.");
            if (Session.Round != 3 || Session.ActionLimit != 3 || Session.Phase != "Planning")
                throw new Exception($"Esperado Turno 3 em Planning (Round={Session.Round}, Limit={Session.ActionLimit}, Phase={Session.Phase}).");
            await Frames(12);
            if (slotButtons.Count(b => b.Visible) != 3)
                throw new Exception($"Turno 3 deve exibir 3 frames quadrados (Vis={slotButtons.Count(b => b.Visible)}).");
            await DragControl(cardButtons[0], slotButtons[0]);
            await DragControl(cardButtons[1], slotButtons[1]);
            if (cardButtons[2].Visible) await DragControl(cardButtons[2], slotButtons[2]);
            await Frames(24);
            await Shot("07_turn3_three_square_frames.png");

            for (int i = 0; i < Session.ActionLimit; i++)
                if (slotCards[i] != null) await Click(slotButtons[i]);
            int beforePass = Session.Journal.Count;
            PressKey(Key.Space);
            if (Busy || notice != PassWarning) throw new Exception("Passe sem aviso na rodada 3.");
            await Click(confirm);
            if (!Busy || Session.Journal.Count <= beforePass) throw new Exception("Passe confirmado não iniciou o turno.");
            if (stepped)
            {
                for (int i = 0; i < 3500 && Busy; i++)
                {
                    if (auraOwner != "" || waitingForCoin || waitingForPreDamage) throw new Exception("Pausa ou aura sem Clash.");
                    await Frames(1);
                }
                if (Busy) throw new Exception("Dano sem oposição não terminou.");
                PressKey(Key.T);
                if (stepMode) throw new Exception("T não mudou o modo.");
                GD.Print("UNOPPOSED_WITHOUT_COIN_PAUSE_PASS");
            }
            for (int i = 0; i < 600 && Busy; i++) { if (i % 12 == 0) SkipAnimation(); await Frames(1); }
            if (Busy || Session.Round != 4) throw new Exception("Passe não concluiu a rodada 3.");

            for (int turn = 0; turn < 20 && Session.Phase == "Planning"; turn++)
            {
                for (int i = 0; i < 300 && cinemaHud.Mode != "Planning"; i++) await Frames(1);
                PressKey(Key.Space);
                if (!Busy && notice == PassWarning) PressKey(Key.Space);
                if (!Busy) throw new Exception("Turno não iniciou na sequência até o fim.");
                for (int i = 0; i < 600 && Busy; i++) { if (i % 12 == 0) SkipAnimation(); await Frames(1); }
                if (Busy) throw new Exception("Turno não terminou.");
            }
            await Frames(60);
            if (cinemaHud.Mode != "Ended" || !retry.Visible || confirm.Visible)
                throw new Exception($"Fim de duelo inválido ({cinemaHud.Mode}, {Session.Phase}).");
            await Shot("08_fim.png");
            await Click(retry);
            await Frames(15);
            if (!PlanningInputReady || Session.Round != 1 || Session.PlayerV2.Selected.Count != 0
                || !confirm.Visible || retry.Visible || notice != "")
                throw new Exception("Novo duelo não restaurou o planejamento inicial.");
            await Shot("09_reinicio.png");
            GD.Print("BATTLE_HUD_CARD_AUDIT_PASS");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("BATTLE_HUD_CARD_AUDIT_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }
}
