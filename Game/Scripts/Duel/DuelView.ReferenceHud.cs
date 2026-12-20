using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView
{
    private Control? referenceInput;
    private Button? referencePassives, playbackMode;
    private Button? referenceDirectorReturn;
    private Control? referencePlayerInfo, referenceEnemyInfo;
    private readonly List<Button> referencePassiveButtons = [];
    private CinemaPassiveData[] referencePassiveItems = [];
    private Button? originalCinematicSpeed;
    private readonly List<(Control Control, Node Parent, int Index)> adoptedHudControls = [];
    private Vector2 referenceViewportSize;
    private int referenceCardCount = -1;
    private DuelSession? dealtSession;
    private int dealtRound;
    private int referenceActionLimit = -1;
    private bool referencePassivesOpen;
    private bool referenceDragHooksWired;
    private int snapVfxSeedCounter = 101;
    private float prevDragCursorX;
    private Vector2 referencePointerGlobal;
    private bool hasReferencePointer;
    private AudioStreamPlayer? uiLockSfxPlayer, uiHeavySfxPlayer;
    private readonly Dictionary<string, CardVisualStyle> cardVisualCache = new(StringComparer.Ordinal);
    private readonly Dictionary<Button, bool> refUtilActiveState = [];
    private bool? refConfirmArmedState;
    private static StyleBoxFlat? utilNormalBox, utilHoverBox, utilPressedBox, utilActiveNormalBox, utilActiveHoverBox, utilDisabledBox;
    private static StyleBoxFlat? ctaArmedNormal, ctaArmedHover, ctaArmedPressed, ctaIdleNormal, ctaIdleHover, ctaIdlePressed;
    private bool ReferenceHudActive => referenceInput is not null;

    private static StyleBoxFlat MakeRefStyleBox(string fillHex, string borderHex, int left, int top, int right, int bottom, int tl, int tr, int br, int bl, float alpha = 1f) => new()
    {
        BgColor = new Color(fillHex, alpha),
        BorderColor = new Color(borderHex, alpha),
        BorderWidthLeft = left,
        BorderWidthTop = top,
        BorderWidthRight = right,
        BorderWidthBottom = bottom,
        CornerRadiusTopLeft = tl,
        CornerRadiusTopRight = tr,
        CornerRadiusBottomRight = br,
        CornerRadiusBottomLeft = bl,
        ContentMarginLeft = 8,
        ContentMarginRight = 8,
        ContentMarginTop = 1,
        ContentMarginBottom = 2
    };

    private void ApplyReferenceUtilityButtonStyle(Button? button, bool active, int fontSize = 15)
    {
        if (button is null) return;
        if (refUtilActiveState.TryGetValue(button, out bool prev) && prev == active) return;
        refUtilActiveState[button] = active;

        utilNormalBox ??= MakeRefStyleBox("1b212a", "535d68", 2, 2, 2, 3, 6, 2, 6, 2, 0.96f);
        utilHoverBox ??= MakeRefStyleBox("26303d", "7dd2e8", 2, 2, 2, 3, 6, 2, 6, 2, 0.98f);
        utilPressedBox ??= MakeRefStyleBox("141920", "3e4856", 2, 3, 2, 2, 6, 2, 6, 2, 0.98f);
        utilActiveNormalBox ??= MakeRefStyleBox("1d2b36", "7dd2e8", 5, 2, 2, 3, 6, 2, 6, 2, 0.98f);
        utilActiveHoverBox ??= MakeRefStyleBox("243644", "a6e6f7", 5, 2, 2, 3, 6, 2, 6, 2, 1f);
        utilDisabledBox ??= MakeRefStyleBox("161a20", "353c46", 2, 2, 2, 2, 6, 2, 6, 2, 0.55f);

        button.MouseDefaultCursorShape = CursorShape.PointingHand;
        button.AddThemeFontOverride("font", IAPunkBattleArt.Lettering);
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeStyleboxOverride("normal", active ? utilActiveNormalBox : utilNormalBox);
        button.AddThemeStyleboxOverride("hover", active ? utilActiveHoverBox : utilHoverBox);
        button.AddThemeStyleboxOverride("pressed", utilPressedBox);
        button.AddThemeStyleboxOverride("hover_pressed", utilPressedBox);
        button.AddThemeStyleboxOverride("disabled", utilDisabledBox);
        button.AddThemeStyleboxOverride("focus", active ? utilActiveHoverBox : utilHoverBox);

        Color textCol = active ? IAPunkTheme.Cyan : IAPunkBattleArt.Cream;
        button.AddThemeColorOverride("font_color", textCol);
        button.AddThemeColorOverride("font_hover_color", active ? new Color("d6f6ff") : new Color("fff8ea"));
        button.AddThemeColorOverride("font_pressed_color", new Color("c8d0dc"));
        button.AddThemeColorOverride("font_focus_color", textCol);
        button.AddThemeColorOverride("font_disabled_color", new Color("78828e"));
    }

    private void ApplyReferenceCtaStyle(Button button, bool armed, int fontSize = 27)
    {
        ctaArmedNormal ??= MakeRefStyleBox("f2b63d", "111318", 3, 3, 3, 5, 10, 3, 10, 3);
        ctaArmedHover ??= MakeRefStyleBox("ffe08a", "111318", 3, 3, 3, 5, 10, 3, 10, 3);
        ctaArmedPressed ??= MakeRefStyleBox("d69b24", "111318", 3, 4, 3, 3, 10, 3, 10, 3);
        ctaIdleNormal ??= MakeRefStyleBox("2b303a", "c8a858", 3, 3, 3, 4, 10, 3, 10, 3, 0.96f);
        ctaIdleHover ??= MakeRefStyleBox("373e4b", "f2b63d", 3, 3, 3, 4, 10, 3, 10, 3, 0.98f);
        ctaIdlePressed ??= MakeRefStyleBox("1f232b", "a68a44", 3, 4, 3, 3, 10, 3, 10, 3, 0.98f);

        button.MouseDefaultCursorShape = CursorShape.PointingHand;
        button.AddThemeFontOverride("font", IAPunkBattleArt.Lettering);
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeStyleboxOverride("normal", armed ? ctaArmedNormal : ctaIdleNormal);
        button.AddThemeStyleboxOverride("hover", armed ? ctaArmedHover : ctaIdleHover);
        button.AddThemeStyleboxOverride("pressed", armed ? ctaArmedPressed : ctaIdlePressed);
        button.AddThemeStyleboxOverride("hover_pressed", armed ? ctaArmedPressed : ctaIdlePressed);
        button.AddThemeStyleboxOverride("focus", armed ? ctaArmedHover : ctaIdleHover);
        button.AddThemeStyleboxOverride("disabled", armed ? ctaArmedPressed : ctaIdlePressed);
        button.AddThemeColorOverride("font_disabled_color", armed ? IAPunkTheme.Ink : IAPunkBattleArt.Cream);

        Color textCol = armed ? IAPunkTheme.Ink : IAPunkBattleArt.Cream;
        foreach (string key in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(key, textCol);
    }

    private static bool UsesReferenceLayout(CinematicHudSettings settings)
    {
        // Existing profiles with authored HUD layout or overlay media keep their renderer.
        static bool DefaultLayer(HudLayerSettings layer) =>
            layer.Visible && layer.X == 0 && layer.Y == 0 && layer.Width == 1 &&
            layer.Height == 1 && layer.Scale == 1 && layer.Opacity == 1;

        return settings.Enabled && settings.TopMedia.Frames.Count == 0 && settings.BottomMedia.Frames.Count == 0 &&
            settings.TopHeight == .115f && settings.BottomHeight == .20f && settings.CardWidth == .285f &&
            settings.CardHeight == .72f && settings.CoinDiameter == 112 && settings.CoinHeadGap == 32 &&
            DefaultLayer(settings.Planning) && DefaultLayer(settings.Frame) && DefaultLayer(settings.Coins) &&
            DefaultLayer(settings.Cards) && DefaultLayer(settings.Damage);
    }

    // Draw on the existing buttons. Focus and layout stay native; only a centred Scale is animated
    // (hover 1.04×, press 0.95×, quick spring on release). Control.Scale never changes container layout.
    private readonly List<ButtonMotion> buttonMotion = [];

    private sealed class ButtonMotion(Button button, bool primary)
    {
        public Button Button => button;
        private float hover, pressure, active, disabled, flash, arrival, release;
        private bool selected, shown;

        public void Confirm() => flash = 1;

        public void Tick(float dt, bool marked, bool reduced)
        {
            if (!button.Visible)
            {
                shown = selected = false;
                hover = pressure = active = disabled = flash = arrival = release = 0;
                if (button.Scale != Vector2.One) button.Scale = Vector2.One;
                return;
            }
            var previous = (hover, pressure, active, disabled, flash, arrival);
            if (shown && marked && !selected) Confirm();
            selected = marked;
            shown = true;
            float Approach(float value, bool on, float rate)
            {
                float target = on ? 1 : 0;
                return reduced || Math.Abs(value - target) < .005f ? target :
                    Mathf.Lerp(value, target, 1 - MathF.Exp(-dt * rate));
            }
            bool live = !button.Disabled;
            hover = Approach(hover, live && (button.IsHovered() || button.HasFocus()), 23);
            bool wasPressed = pressure > .5f;
            pressure = Approach(pressure, live && (button.ButtonPressed || button.IsPressed()), 40);
            if (wasPressed && pressure <= .5f && !reduced) release = 1;
            release = Math.Max(0, release - dt * 7.5f);
            active = Approach(active, live && marked, 22);
            disabled = Approach(disabled, !live, 19);
            arrival = reduced ? 1 : Math.Min(1, arrival + dt * 6);
            flash = reduced ? 0 : Math.Max(0, flash - dt * 3.6f);
            if (previous != (hover, pressure, active, disabled, flash, arrival)) button.QueueRedraw();
            ApplyTactileScale(reduced);
        }

        private void ApplyTactileScale(bool reduced)
        {
            float pop = MathF.Sin(release * MathF.PI) * .025f;              // short overshoot after release
            float k = reduced ? 1f : 1f + .04f * hover - .09f * pressure + pop;
            k = Math.Clamp(k, .94f, 1.06f);
            button.PivotOffset = button.Size * .5f;
            var target = new Vector2(k, k);
            if (button.Scale.DistanceSquaredTo(target) > 1e-7f) button.Scale = target;
        }

        public void Draw()
        {
            var size = button.Size;
            if (size.X < 40 || size.Y < 10) return;
            float arm = Math.Max(hover, active);
            float reveal = Mathf.SmoothStep(0, 1, arrival);
            float energy = Math.Max(arm, flash) * reveal;
            bool gold = primary && selected;
            Color tone = gold ? IAPunkBattleArt.Ink : primary ? IAPunkTheme.Amber : IAPunkTheme.Cyan;
            if (energy > .005f)
            {
                // Twin catches slide in and compress on press, clear of the label.
                float x = 8 + (primary ? 6 : 3) * hover + 4 * pressure;
                float y = size.Y * .5f + pressure * 1.5f;
                float span = (primary ? 8 : 4) * (.65f + .35f * energy - .24f * pressure);
                for (int side = -1; side <= 1; side += 2)
                {
                    float from = side < 0 ? x : size.X - x;
                    var tip = new Vector2(from - side * span * .7f, y);
                    Color ink = new(tone, energy);
                    button.DrawLine(new(from, y - span), tip, ink, 2.6f, true);
                    button.DrawLine(tip, new(from, y + span), ink, 2.6f, true);
                }
                float width = (size.X - 14) * (.25f + .75f * arm) * reveal;
                button.DrawRect(new Rect2((size.X-width)/2, size.Y-5, width, 2), new Color(tone, energy * .86f));
            }
            if (flash > 0)
            {
                float x = 4 + (size.X - 18) * (1 - flash * flash);
                button.DrawLine(new(x, size.Y - 4), new(x + 9, 4), new Color(Colors.White, .55f * flash), 7, true);
            }
            float shade = Math.Max(.17f * disabled, Math.Max(.26f * pressure, .36f * (1 - reveal)));
            if (shade > .005f)
                button.DrawRect(new Rect2(2, 2, size.X - 4, size.Y - 4), new Color(IAPunkBattleArt.Ink, shade));
        }
    }

    private void BuildReferenceHud()
    {
        if (ReferenceHudActive || cinemaHudView is null || (IsToolPreview && !ToolShowReferenceHud) || !UsesReferenceLayout(cinema.Profile.CinematicHud) ||
            !IAPunkBattleArt.Available) return;

        IAPunkBattleArt.PrepareDuelPanels();
        cinemaHudView.ReferenceSkin = true;
        var input = new Control { Name = "OficinaHudInput", MouseFilter = MouseFilterEnum.Ignore, Size = IAPunkHudSpace.DesignSize };
        referenceInput = input;
        cinemaHudView.AddChild(input);
        cinematicActions!.Hide();
        hudTop.Hide();
        hudFooter.Hide();
        clashBadge.Hide();

        void Adopt(Control control)
        {
            adoptedHudControls.Add((control, control.GetParent(), control.GetIndex()));
            control.Reparent(input, false);
            control.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
            control.CustomMinimumSize = Vector2.Zero;
            control.Scale = Vector2.One;
        }

        foreach (var button in cardButtons)
        {
            Adopt(button);
            button.TooltipText = "";
            foreach (var child in button.GetChildren().OfType<Control>()) child.Hide();
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                button.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            if (button is CinemaActionSlot slotBtn)
            {
                slotBtn.SuppressDefaultDragPreview = true;
                if (!referenceDragHooksWired)
                {
                    slotBtn.DragStarted += OnReferenceCardDragStarted;
                    slotBtn.DragEnded += OnReferenceDragEnded;
                }
            }
        }
        planningSlots!.Hide();
        foreach (var slot in slotButtons)
        {
            Adopt(slot);
            slot.Text = "";
            slot.TooltipText = "";
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                slot.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            slot.SuppressDefaultDragPreview = true;
            if (!referenceDragHooksWired)
            {
                slot.DragStarted += OnReferenceCardDragStarted;
                slot.DragEnded += OnReferenceDragEnded;
            }
        }
        referenceDragHooksWired = true;
        foreach (var control in new Control[] { intentInfo, confirm, retry, speed, pauseButton, skipButton, toolsButton })
            Adopt(control);
        intentInfo.SelfModulate = Colors.Transparent;

        referenceDirectorReturn = hudCommands.GetNodeOrNull<Button>("DuelDirectorPlanningReturn");
        if (referenceDirectorReturn is not null) Adopt(referenceDirectorReturn);
        if (v2PassivePanel is not null)
        {
            Adopt(v2PassivePanel);
            v2PassivePanel.Hide();
            referencePassives = new Button { Name = "OficinaPassivas", Text = "Passivas", TooltipText = "Ver progresso e recompensas das passivas" };
            referencePassives.Pressed += () => referencePassivesOpen = !referencePassivesOpen;
            referenceInput.AddChild(referencePassives);
        }

        playbackMode = new Button
        {
            Name = "DuelPlaybackMode", FocusMode = FocusModeEnum.None,
            TooltipText = "Alternar modo (T). No pausado, Espaço avança após cada moeda do Clash e antes do Dano (Cut-in)."
        };
        playbackMode.Pressed += ToggleStrikeMode;
        referenceInput.AddChild(playbackMode);

        refUtilActiveState.Clear();
        refConfirmArmedState = null;
        foreach (var util in new[] { speed, pauseButton, skipButton, toolsButton, referencePassives, playbackMode, referenceDirectorReturn })
            ApplyReferenceUtilityButtonStyle(util, false, 15);
        ApplyReferenceCtaStyle(confirm, true, 27);
        ApplyReferenceCtaStyle(retry, true, 24);
        foreach (var button in new[] { confirm, retry, speed, pauseButton, skipButton, toolsButton, referencePassives, playbackMode, referenceDirectorReturn })
        {
            if (button is null) continue;
            var motion = new ButtonMotion(button, button == confirm || button == retry);
            buttonMotion.Add(motion);
            button.Draw += motion.Draw;
            button.Pressed += motion.Confirm;
        }

        referencePassiveButtons.Clear();
        for (int i = 0; i < 2 * IAPunkHudSpace.MaxVisiblePassiveSlots; i++)
        {
            int idx = i;
            var pb = new Button
            {
                Name = $"OficinaPassivaSlot{i + 1}",
                Text = "",
                MouseFilter = MouseFilterEnum.Pass,
                FocusMode = FocusModeEnum.None
            };
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                pb.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            pb.Pressed += () => ActivateReferencePassiveSlot(idx);
            referenceInput.AddChild(pb);
            referencePassiveButtons.Add(pb);
        }

        referencePlayerInfo = new Control { MouseFilter = MouseFilterEnum.Pass };
        referenceEnemyInfo = new Control { MouseFilter = MouseFilterEnum.Pass };
        referenceInput.AddChild(referencePlayerInfo);
        referenceInput.AddChild(referenceEnemyInfo);
        originalCinematicSpeed = cinematicSpeedButton;
        cinematicSpeedButton = speed;
        RefreshSpeedMenu();
        RefreshReferenceGeometry();
    }

    private void SyncReferenceHudMode()
    {
        if (UsesReferenceLayout(cinema.Profile.CinematicHud))
        {
            BuildReferenceHud();
            return;
        }
        if (referenceInput is null || cinemaHudView is null) return;

        foreach (var motion in buttonMotion)
        {
            motion.Button.Draw -= motion.Draw;
            motion.Button.Pressed -= motion.Confirm;
            motion.Button.Scale = Vector2.One;
            motion.Button.QueueRedraw();
        }
        buttonMotion.Clear();
        for (int i = adoptedHudControls.Count - 1; i >= 0; i--)
        {
            var (control, parent, index) = adoptedHudControls[i];
            control.Reparent(parent, false);
            parent.MoveChild(control, index);
        }
        refUtilActiveState.Clear();
        refConfirmArmedState = null;
        foreach (var button in new[] { confirm, retry, speed, pauseButton, skipButton, toolsButton })
        {
            button.RemoveThemeFontOverride("font");
            button.RemoveThemeFontSizeOverride("font_size");
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                button.RemoveThemeStyleboxOverride(state);
            foreach (string key in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_disabled_color" })
                button.RemoveThemeColorOverride(key);
        }
        adoptedHudControls.Clear();
        speed.Disabled = false;
        referenceInput.Hide();
        referenceInput.QueueFree();
        referenceInput = null;
        playbackMode = referencePassives = referenceDirectorReturn = null;
        referencePlayerInfo = referenceEnemyInfo = null;
        referencePassiveButtons.Clear();
        referencePassiveItems = [];
        referencePassivesOpen = false;
        referenceCardCount = -1;
        referenceActionLimit = -1;
        cinemaHudView.ReferenceSkin = false;
        cinemaHudView.ReferenceDrag.Active = false;
        cinemaHudView.ReferenceDrag.Card = null;
        cinemaHudView.ReferenceSnapEffects.Clear();
        cinematicSpeedButton = originalCinematicSpeed;
        RefreshSpeedMenu();
        pauseButton.Text = paused ? "P · Seguir" : "P · Pausa";
        skipButton.Text = "S · Skip";
        pauseButton.Show();
        skipButton.Show();
        foreach (var button in cardButtons)
        {
            foreach (var child in button.GetChildren().OfType<Control>()) child.Show();
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                button.RemoveThemeStyleboxOverride(state);
            if (button is CinemaActionSlot cb) cb.SuppressDefaultDragPreview = false;
        }
        foreach (var slot in slotButtons)
        {
            slot.SuppressDefaultDragPreview = false;
            slot.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            slot.CustomMinimumSize = new Vector2(210, 43);
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                slot.RemoveThemeStyleboxOverride(state);
        }
        Array.Clear(hudCardStyles);
        hudTop.Show();
        hudFooter.Show();
        clashBadge.Show();
        planningSlots!.Show();
        toolsButton.Show();
        intentInfo.SelfModulate = Colors.White;
        intentInfo.Show();
        if (v2PassivePanel is not null) v2PassivePanel.Show();
        RefreshHudGeometry(true);
    }

    private void RefreshReferenceGeometry()
    {
        if (referenceInput is null) return;
        var space = IAPunkHudSpace.Fit(Size);
        int count = V2Hand().Length;
        int actionLimit = Math.Clamp(Session?.ActionLimit ?? 1, 1, 4);
        if (referenceViewportSize == Size && referenceCardCount == count && referenceActionLimit == actionLimit && referenceInput.Theme == hudRoot.Theme)
            return;
        referenceViewportSize = Size;
        referenceCardCount = count;
        referenceActionLimit = actionLimit;
        referenceInput.Theme = hudRoot.Theme;
        referenceInput.Position = space.Origin;
        referenceInput.Scale = Vector2.One * Math.Max(.01f, space.Scale);

        void Place(Control? node, Rect2 bounds)
        {
            if (node is null) return;
            node.CustomMinimumSize = Vector2.Zero;
            node.Position = bounds.Position;
            node.Size = bounds.Size;
        }

        for (int i = 0; i < cardButtons.Count; i++)
            Place(cardButtons[i], IAPunkHudSpace.CardSlot(i, count));

        for (int i = 0; i < slotButtons.Count; i++)
        {
            slotButtons[i].SizeFlagsHorizontal = SizeFlags.Fill;
            slotButtons[i].ClipText = true;
            Place(slotButtons[i], IAPunkHudSpace.ActionSocketRect(i, actionLimit));
        }
        Place(intentInfo, IAPunkHudSpace.EnemyHandStripRect);
        intentInfo.Text = "";
        Place(confirm, new Rect2(1450, 864, 206, 57));
        Place(retry, new Rect2(1450, 864, 206, 57));
        Place(speed, new Rect2(1450, 768, 206, 26));
        Place(pauseButton, new Rect2(1272, 864, 102, 38));
        Place(skipButton, new Rect2(1380, 864, 94, 38));
        Place(toolsButton, new Rect2(1450, 798, 206, 26));
        Place(referencePassives, new Rect2(1450, 828, 206, 26));
        Place(referenceDirectorReturn, new Rect2(16, 74, 152, 28));
        Place(v2PassivePanel, new Rect2(1220, 210, 292, 370));
        Place(referencePlayerInfo, new Rect2(6, 746, 540, 179));
        Place(referenceEnemyInfo, new Rect2(1146, 14, 520, 176));

        // Use the same room for camera tracking in planning and preserve dynamic combat expansion without resetting tracking.
        var layout = cinemaHudView!.ReferenceLayoutFor(Size);
        if (space.Arena.Size != planningArenaRect.Size) ResetTrackingCamera();
        planningArenaRect = space.Arena;
        arenaRect = layout.Arena;
    }

    private void UpdateReferenceHud(CinematicHudSettings settings)
    {
        if (referenceInput is null || cinemaHudView is null) return;

        var mosaic = cinema.Profile.Mosaic;
        bool planning = cinemaHud.Mode == "Planning" && Session.Phase == "Planning" && !Busy;
        // Resolve advances Session immediately. Keep the outgoing hand until the tray is off screen.
        bool incoming = cinemaHud.Mode == "Exiting" && Session.Phase == "Planning";
        // Recovery may still be presenting intermediate draws before RoundPrepared.
        var tray = (incoming ? Session.Journal[^1].State : displayed).V2!;
        bool refreshTray = planning || incoming;
        cinemaHudView.ReferenceReducedMotion = ReducedMotion;
        var layout = cinemaHudView.ReferenceLayoutFor(Size);
        arenaRect = layout.Arena;
        clashDirector?.Overlay.SetStageBounds(layout.BaseSpace.Bounds);

        bool showPlanningControls = planning && settings.Planning.Visible;
        planningSlots!.Visible = false;
        int actionLimit = refreshTray ? Math.Clamp(tray.ActionLimit, 1, 4)
            : cinemaHudView.ReferenceActionLimit;
        cinemaHudView.ReferenceActionLimit = actionLimit;
        for (int i = 0; i < slotButtons.Count; i++)
        {
            slotButtons[i].Visible = showPlanningControls && i < actionLimit;
            slotButtons[i].Text = "";
        }
        bool movingDock = (cinemaHud.Mode == "Entering" || incoming) && !paused &&
            layout.Retract < .53f && (!mosaic.Enabled || mosaic.HidePlanningInCombat);
        bool showDock = planning || movingDock;
        if (cinemaHud.Mode == "Entering" && cinemaHud.HudProgress == 0 && !ReducedMotion)
            foreach (var motion in buttonMotion)
                if (motion.Button == confirm) motion.Confirm();
        confirm.Visible = showDock && settings.Planning.Visible;
        retry.Visible = cinemaHud.Mode == "Ended" || !Busy && Session.Phase != "Planning";
        pauseButton.Text = paused ? "Seguir" : "Pausa";
        string winner = ShowingCoin ? SharedExchange?.Result.Actor ?? "" : "";
        bool hasExchangeReact = ShowingCoin && HasPendingExchangeReaction();
        bool hasPreDamageReact = ShowingPreDamage && HasPendingPreDamageReaction();
        if (ShowingCoin && SharedExchange is { } comparison)
        {
            cinemaHudView.StrikeHighlightCoin = true;
            cinemaHudView.StrikePlayer = winner == "player" || comparison.Rolls is [{ Actor: "player" }];
            cinemaHudView.CoinTie = winner.Length == 0 && comparison.Rolls.Length == 2;
            cinemaHudView.StrikePrompt = $"TROCA {comparison.Begin.Exchange:00}  ·  "
                + (comparison.Rolls is [{ Actor: "enemy" }] ? "—" : comparison.Result.PlayerPower.ToString())
                + " × " + (comparison.Rolls is [{ Actor: "player" }] ? "—" : comparison.Result.EnemyPower.ToString()) + "  ·  "
                + (winner == "player" ? "ALIADO VENCEU" : winner == "enemy" ? "RIVAL VENCEU" : comparison.Rolls.Length < 2 ? "SEM PAR · PRESERVADA" : "EMPATE");
            cinemaHudView.StrikeSubPrompt = hasExchangeReact
                ? "REAÇÃO À ESQUERDA  ·  ESPAÇO PARA SEGUIR"
                : "ESPAÇO  ·  CONTINUAR";
        }
        else if (waitingAfterReaction)
        {
            cinemaHudView.StrikeHighlightCoin = cinemaHudView.CoinTie = false;
            cinemaHudView.StrikePlayer = true;
            cinemaHudView.StrikePrompt = "PASSIVA ATIVADA";
            cinemaHudView.StrikeSubPrompt = "ESPAÇO  ·  CONTINUAR";
        }
        else if (ShowingPreDamage)
        {
            cinemaHudView.StrikeHighlightCoin = false;
            cinemaHudView.StrikePlayer = auraOwner == "player";
            cinemaHudView.CoinTie = false;
            string champion = auraOwner == "player" ? displayed.Player.Name : displayed.Enemy.Name;
            cinemaHudView.StrikePrompt = $"VITÓRIA NO CLASH  ·  {champion.ToUpperInvariant()}";
            cinemaHudView.StrikeSubPrompt = hasPreDamageReact
                ? "REAÇÃO À ESQUERDA  ·  ESPAÇO PARA SEGUIR"
                : "ESPAÇO  ·  INICIAR FASE DE DANO";
        }
        else
        {
            cinemaHudView.StrikeHighlightCoin = true;
            cinemaHudView.StrikePlayer = false;
            cinemaHudView.CoinTie = false;
            cinemaHudView.StrikePrompt = "";
            cinemaHudView.StrikeSubPrompt = "ESPAÇO  ·  CONTINUAR";
        }
        if (timedDecision > 0)
            cinemaHudView.StrikeSubPrompt = hasExchangeReact || hasPreDamageReact
                ? "REAÇÃO À ESQUERDA" : "MODO CONTÍNUO";
        skipButton.Text = "Pular";
        bool playbackControls = Busy && (paused || layout.TrayAlpha < .05f || mosaic.Enabled && !mosaic.HidePlanningInCombat);
        pauseButton.Visible = skipButton.Visible = playbackControls;
        speed.Visible = playbackControls || showDock || retry.Visible;
        toolsButton.Visible = showDock || retry.Visible;
        if (Busy) toolsDrawer.Hide();
        if (referencePassives is not null) referencePassives.Visible = showDock && settings.ShowPassivesPlanning;
        if (v2PassivePanel is not null) v2PassivePanel.Visible = referencePassivesOpen && planning && settings.ShowPassivesPlanning;
        if (referenceDirectorReturn is not null) referenceDirectorReturn.Visible = !Busy;

        UpdateReferencePassives(AtDecision || planning && settings.ShowPassivesPlanning, incoming && settings.ShowPassivesPlanning);

        if (referencePlayerInfo is not null) referencePlayerInfo.Visible = planning && settings.Planning.Visible;
        if (referenceEnemyInfo is not null) referenceEnemyInfo.Visible = planning && settings.Planning.Visible;

        if (refreshTray)
        {
            // Session.Round advances before playback. Only deal the incoming snapshot once
            // the planning dock actually returns, even if the hand kept the same cards.
            if ((planning || incoming && layout.Retract <= .36f)
                && (dealtSession != Session || dealtRound != Session.Round))
            {
                dealtSession = Session;
                dealtRound = Session.Round;
                cinemaHudView.DealAge = ReducedMotion ? 1 : 0;
            }
            var hand = incoming ? tray.Player.Cards.Where(c => c.State is CardZone.HAND or CardZone.SELECTED).Take(6).ToArray() : V2Hand();
            cinemaHudView.ReferenceHand = hand.Select((card, index) =>
            {
                int slotOrder = incoming ? 0 : Array.IndexOf(displayed.V2!.Player.Selected, card.Id) + 1;
                return BuildReferenceHandCard("player", card, tray.Player.Selected.Contains(card.Id),
                    !incoming && (cardButtons[index].IsHovered() || cardButtons[index].HasFocus()), slotOrder);
            }).ToArray();

            var builtSlots = new IAPunkHandCard?[4];
            for (int s = 0; !incoming && s < actionLimit && s < builtSlots.Length; s++)
            {
                string? cardId = slotCards[s];
                if (string.IsNullOrWhiteSpace(cardId)) continue;
                var inst = displayed.V2?.Player.Cards.FirstOrDefault(c => c.Id == cardId);
                if (inst is not null)
                    builtSlots[s] = BuildReferenceHandCard("player", inst, true, slotButtons[s].IsHovered(),
                        Array.IndexOf(displayed.V2!.Player.Selected, cardId) + 1);
            }
            cinemaHudView.ReferenceSlots = builtSlots;

            // The resolver pairs cards by selection order. Passive rewards can lead the queue.
            var enemy = tray.Enemy;
            cinemaHudView.ReferenceEnemyHand = enemy.Cards
                .Where(card => card.State is CardZone.HAND or CardZone.SELECTED)
                .Select(card =>
                {
                    int order = Array.IndexOf(enemy.Selected, card.Id) + 1;
                    return BuildReferenceHandCard("enemy", card, order > 0, false, order);
                })
                .OrderBy(card => card.Selected ? card.SlotOrder : int.MaxValue)
                .ToArray();
        }
        for (int i = 0; i < cardButtons.Count; i++)
            cardButtons[i].Visible = showPlanningControls && i < cinemaHudView.ReferenceHand.Length;

        intentInfo.Text = "";
        intentInfo.Visible = planning && settings.Planning.Visible && cinemaHudView.ReferenceEnemyHand.Length > 0;
        if (intentInfo.Visible)
        {
            var firstEnemySlot = IAPunkHudSpace.EnemyCardSlot(0, cinemaHudView.ReferenceEnemyHand.Length);
            intentInfo.Position = new Vector2(firstEnemySlot.Position.X, firstEnemySlot.Position.Y);
            intentInfo.Size = new Vector2(Math.Max(120f, 1140f - firstEnemySlot.Position.X), firstEnemySlot.Size.Y);
        }

        cinemaHudView.ReferenceNotice = planning ? notice : "";
        referencePlayerInfo!.TooltipText = displayed.Player.Name + "\n" + fighterStates[0].TooltipText;
        referenceEnemyInfo!.TooltipText = displayed.Enemy.Name + "\n" + fighterStates[1].TooltipText;
        bool outgoing = cinemaHud.Mode == "Entering";
        int selectedCount = outgoing ? cinemaHudView.ReferenceSlots.Count(c => c != null)
            : incoming ? 0 : Session.PlayerV2.Selected.Count;
        bool hasArmedCards = selectedCount > 0;
        if (refConfirmArmedState != hasArmedCards)
        {
            refConfirmArmedState = hasArmedCards;
            ApplyReferenceCtaStyle(confirm, hasArmedCards, hasArmedCards ? 27 : 25);
        }
        confirm.Text = hasArmedCards
            ? $"CLASH · {selectedCount}/{actionLimit}"
            : !Session.Player.CanAct(Session.Round) || cinemaHudView.ReferenceHand.Length == 0 ? "CONTINUAR"
            : notice == PassWarning ? "PASSAR TURNO" : "PASSAR?";

        ApplyReferenceUtilityButtonStyle(playbackMode, stepMode, 15);
        ApplyReferenceUtilityButtonStyle(toolsButton, toolsDrawer.Visible || (litAtmospherePanel?.Visible ?? false), 15);
        ApplyReferenceUtilityButtonStyle(referencePassives, referencePassivesOpen, 15);
        ApplyReferenceUtilityButtonStyle(pauseButton, paused, 16);

        // Keep real controls on their original dock and fade them before they cross the matte.
        float dockY = (layout.TraySpace.Origin.Y - layout.BaseSpace.Origin.Y) / Math.Max(.001f, layout.BaseSpace.Scale);
        float dockOpacity = movingDock ? 1 - Mathf.SmoothStep(.04f, .24f, layout.Retract) : 1;
        referenceInput.Modulate = new Color(1, 1, 1, dockOpacity);
        if (referencePassives != null) referencePassives.Disabled = movingDock;
        speed.Disabled = movingDock;
        float appear = paused || ReducedMotion ? 1 : Mathf.SmoothStep(.60f, .94f, cinemaHud.HudProgress);
        float playbackY = 880 + 80 * (1 - appear);
        if (playbackMode is not null)
        {
            playbackMode.Disabled = movingDock;
            playbackMode.Visible = !IsToolPreview && (showDock || playbackControls);
            playbackMode.Text = stepMode ? "Modo pausado" : "Modo contínuo";
            playbackMode.Position = playbackControls ? new Vector2(1090, playbackY) : new Vector2(1450, 738 + dockY);
            playbackMode.Size = new Vector2(playbackControls ? 176 : 206, playbackControls ? 38 : 26);
        }
        if (playbackControls)
        {
            float alpha = Math.Clamp(mosaic.Enabled ? mosaic.CompactControlsOpacity : .96f, .85f, 1f);
            bool docked = layout.TrayAlpha > .05f;
            pauseButton.Position = docked ? new Vector2(1450, 867) : new Vector2(1272, playbackY);
            pauseButton.Size = new Vector2(102, 38);
            skipButton.Position = docked ? new Vector2(1560, 867) : new Vector2(1380, playbackY);
            skipButton.Size = new Vector2(94, 38);
            speed.Position = docked ? new Vector2(1464, 800) : new Vector2(1480, playbackY);
            speed.Size = new Vector2(176, 38);
            pauseButton.Modulate = skipButton.Modulate = speed.Modulate = new Color(1f, 1f, 1f, alpha);
        }
        else if (retry.Visible)
        {
            speed.Position = new Vector2(1450, 780);
            speed.Size = new Vector2(206, 32);
            toolsButton.Position = new Vector2(1450, 818);
            toolsButton.Size = new Vector2(206, 32);
            retry.Position = new Vector2(1450, 864);
            retry.Size = new Vector2(206, 57);
            pauseButton.Modulate = skipButton.Modulate = speed.Modulate = Colors.White;
        }
        else
        {
            confirm.Position = new(1450, 864 + dockY);
            speed.Position = new(1450, 768 + dockY);
            speed.Size = new Vector2(206, 26);
            toolsButton.Position = new(1450, 798 + dockY);
            toolsButton.Size = new Vector2(206, 26);
            if (referencePassives is not null)
            {
                referencePassives.Position = new(1450, 828 + dockY);
                referencePassives.Size = new Vector2(206, 26);
            }
            pauseButton.Modulate = skipButton.Modulate = speed.Modulate = Colors.White;
        }
        UpdateCinemaHudData();
        cinemaHudView.QueueRedraw();
    }

    private void UpdateReferencePassives(bool visible, bool incoming)
    {
        if (cinemaHudView is null) return;
        if (!visible && !incoming)
        {
            foreach (var button in referencePassiveButtons) button.Hide();
            cinemaHudView.ReferenceHoveredPassiveIndex = -1;
            return;
        }
        var items = new List<CinemaPassiveData>();
        if (displayed?.V2 is { } v2)
        {
            var availableRewards = v2.Player.Cards
                .Where(c => c.State == CardZone.AVAILABLE)
                .ToList();

            foreach (var p in v2.Player.Passives)
            {
                if (AtDecision)
                {
                    bool ready = CanReactWith(p.Id);
                    items.Add(new CinemaPassiveData(p.Id, "player", p.Name, p.Description, p.Progress, p.Goal,
                        ready ? "AVAILABLE" : p.State, ready,
                        string.IsNullOrWhiteSpace(p.Icon) ? null : IAPunkBattleArt.LoadPortrait(p.Icon)));
                    continue;
                }
                Texture2D? icon = !string.IsNullOrWhiteSpace(p.Icon)
                    ? IAPunkBattleArt.LoadPortrait(p.Icon)
                    : null;
                string? rewardId = null;
                string? rewardName = null;
                if (availableRewards.FirstOrDefault(c => c.SourcePassive == p.Id) is { } reward)
                {
                    rewardId = reward.Id;
                    rewardName = catalog.Skill(reward.SkillId).Name;
                    availableRewards.Remove(reward);
                }
                items.Add(new CinemaPassiveData(p.Id, "player", p.Name, p.Description, p.Progress, p.Goal,
                    p.State, p.Manual, icon, rewardId, rewardName));
            }

            if (!AtDecision) foreach (var reward in availableRewards)
            {
                string skillName = catalog.Skill(reward.SkillId).Name;
                items.Add(new CinemaPassiveData("reward-" + reward.Id, "player", skillName,
                    "Carta desbloqueada por passiva. Clique para trazer para a mão.", 1, 1, "AVAILABLE",
                    true, null, reward.Id, skillName));
            }

            const int cap = IAPunkHudSpace.MaxVisiblePassiveSlots;
            if (items.Count > cap)
            {
                if (AtDecision) items = items.OrderByDescending(p => p.Manual).ToList();
                items.RemoveRange(cap, items.Count - cap);
            }
            foreach (var p in v2.Enemy.Passives.Take(cap))
            {
                Texture2D? icon = !string.IsNullOrWhiteSpace(p.Icon)
                    ? IAPunkBattleArt.LoadPortrait(p.Icon)
                    : null;
                items.Add(new CinemaPassiveData(p.Id, "enemy", p.Name, p.Description, p.Progress, p.Goal,
                    p.State, p.Manual, icon));
            }
        }

        referencePassiveItems = items.ToArray();
        cinemaHudView.ReferencePassives = referencePassiveItems;

        int hovered = -1;
        int slotCount = referencePassiveItems.Length;
        for (int i = 0; i < referencePassiveButtons.Count; i++)
        {
            var btn = referencePassiveButtons[i];
            btn.Visible = visible && i < slotCount;
            if (!btn.Visible) continue;

            var rect = cinemaHudView.ReferencePassiveRect(i);
            btn.Position = rect.Position;
            btn.Size = rect.Size;

            var p = referencePassiveItems[i];
            if (btn.IsHovered() || btn.HasFocus()) hovered = i;
            bool canReward = !AtDecision && p.RewardCardId is not null && V2Hand().Length < 6;
            bool canActivate = p.Actor == "player" && p.Manual && p.State == "AVAILABLE" && p.RewardCardId is null;
            btn.Disabled = !canReward && !canActivate;
            string owner = p.Actor == "player" ? displayed!.Player.Name : displayed!.Enemy.Name;
            string status = p.State == "AVAILABLE" ? "DISPONÍVEL" : p.State == "ACTIVATED" ? "ATIVADA" : "BLOQUEADA";
            string hint = canReward ? $"\nClique para enviar {p.RewardCardName} para a mão."
                : p.RewardCardId is not null ? "\nMão cheia." : canActivate ? "\nClique para ativar." : "";
            btn.TooltipText = HudTooltip($"{p.Name} ({owner})\n{p.Progress}/{p.Goal} · {status}\n{p.Description}{hint}");
        }
        cinemaHudView.ReferenceHoveredPassiveIndex = hovered;
    }

    private bool CanReactWith(string id) =>
        ((ShowingCoin && HasPendingExchangeReaction()) || (ShowingPreDamage && HasPendingPreDamageReaction()))
        && Session.PendingReaction!.EligiblePlayerPassives.Contains(id);

    private void ActivateReferencePassiveSlot(int index)
    {
        if (index < 0 || index >= referencePassiveItems.Length) return;
        var item = referencePassiveItems[index];
        if (Busy)
        {
            if (item.Actor == "player" && CanReactWith(item.Id)) ContinueFromPause(item.Id);
            return;
        }
        try
        {
            if (!string.IsNullOrWhiteSpace(item.RewardCardId))
            {
                Session.TakeAvailableCard("player", item.RewardCardId);
                displayed = Session.Snapshot();
                UpdateControls();
                return;
            }
            if (item.Actor == "player" && item.Manual && item.State == "AVAILABLE")
            {
                Session.ActivatePassive("player", item.Id);
                displayed = Session.Snapshot();
                UpdateControls();
            }
        }
        catch (Exception e)
        {
            notice = e.Message;
        }
    }

    private CardVisualStyle ResolveCardVisualStyle(string actor, string skillId)
    {
        string key = actor + ":" + skillId;
        if (cardVisualCache.TryGetValue(key, out var cached)) return cached;

        var doc = actor == "player" ? editorCharacter : enemyCharacter;
        CardVisualStyle style = new();
        if (doc is not null)
        {
            System.Text.Json.Nodes.JsonObject? matched = null;
            foreach (var node in doc["skills"]?.AsArray() ?? [])
            {
                if (node is not System.Text.Json.Nodes.JsonObject sk) continue;
                if (CharacterCombatV2.RuntimeId(doc, sk) == skillId ||
                    (sk["id"]?.GetValue<string>() == skillId))
                {
                    matched = sk;
                    break;
                }
            }
            style = CardVisualStyle.ReadFromSkill(matched, doc);
        }
        return cardVisualCache[key] = style;
    }

    private Texture2D? ResolveSkillThumbnailArt(string actor, string skillId)
    {
        string headsKey = DuelVisualLibrary.CoinKey(actor, skillId, 1, true);
        if (videoClips.TryGetValue(headsKey, out var hFrames) && hFrames.Length > 0)
            return hFrames[hFrames.Length <= 2 ? hFrames.Length - 1 : (hFrames.Length - 1) / 2];
        string vicKey = DuelVisualLibrary.VictoryKey(actor, skillId, 1);
        if (videoClips.TryGetValue(vicKey, out var vFrames) && vFrames.Length > 0) return vFrames[vFrames.Length / 2];
        return null;
    }

    private IAPunkHandCard BuildReferenceHandCard(string actor, CardInstanceView card, bool selected, bool focused, int slotOrder)
    {
        var skill = catalog.Skill(card.SkillId);
        return new IAPunkHandCard(skill.Name, skill.CoinCount, selected, focused)
        {
            Power = skill.BasePower,
            Description = skill.Description,
            Physical = skill.Physical,
            Affinity = skill.Affinity,
            HeadsMod = skill.HeadsModifier ?? skill.CoinPower,
            TailsMod = skill.TailsModifier,
            Retain = skill.Retain,
            Kind = skill.Kind,
            CardId = card.Id,
            SlotOrder = slotOrder,
            Visual = ResolveCardVisualStyle(actor, skill.Id),
            SkillArt = ResolveSkillThumbnailArt(actor, skill.Id)
        };
    }

    private void UpdateReferencePointer(Vector2 globalPos)
    {
        referencePointerGlobal = globalPos;
        hasReferencePointer = true;
    }

    private Vector2 GlobalToDesignPoint(Vector2 globalPos)
    {
        var space = IAPunkHudSpace.Fit(Size);
        return (globalPos - space.Origin) / MathF.Max(0.01f, space.Scale);
    }

    private IAPunkHandCard? FindHandCardByPayload(string payload)
    {
        if (cinemaHudView is null) return null;
        if (payload.StartsWith("card:", StringComparison.Ordinal))
        {
            string id = payload[5..];
            return cinemaHudView.ReferenceHand.FirstOrDefault(c => c.CardId == id);
        }
        if (payload.StartsWith("slot:", StringComparison.Ordinal) && int.TryParse(payload[5..], out int slotIdx))
        {
            return slotIdx >= 0 && slotIdx < cinemaHudView.ReferenceSlots.Length
                ? cinemaHudView.ReferenceSlots[slotIdx]
                : null;
        }
        return null;
    }

    private void OnReferenceCardDragStarted(string payload, Vector2 globalCenter)
    {
        if (!ReferenceHudActive || cinemaHudView is null) return;
        armedHand = -1;
        var card = FindHandCardByPayload(payload);
        if (card is null) return;
        Vector2 origin = GlobalToDesignPoint(globalCenter);
        cinemaHudView.ReferenceDrag.Active = true;
        cinemaHudView.ReferenceDrag.Payload = payload;
        cinemaHudView.ReferenceDrag.Card = card;
        cinemaHudView.ReferenceDrag.OriginDesignPos = origin;
        cinemaHudView.ReferenceDrag.CursorDesignPos = origin;
        cinemaHudView.ReferenceDrag.TiltRad = 0f;
        cinemaHudView.ReferenceDrag.HoveredSlotIndex = -1;
        cinemaHudView.ReferenceDrag.StartedAt = CinematicHudView.UiNow;
        cinemaHudView.ReferenceReturn = null;
        prevDragCursorX = origin.X;
        cinemaHudView.QueueRedraw();
    }

    private void OnReferenceDragEnded()
    {
        if (cinemaHudView is null) return;
        var drag = cinemaHudView.ReferenceDrag;
        // Released outside a valid socket (or cancelled): elastic flight back to the hand instead of vanishing.
        if (drag.Active && drag.Card is { } released && !ReducedMotion && !GetViewport().GuiIsDragSuccessful())
            cinemaHudView.ReferenceReturn = new ReferenceReturnFlight
            {
                Card = released,
                From = drag.CursorDesignPos,
                To = drag.OriginDesignPos,
                StartTilt = drag.TiltRad,
                StartedAt = CinematicHudView.UiNow
            };
        cinemaHudView.ReferenceDrag.Active = false;
        cinemaHudView.ReferenceDrag.Card = null;
        cinemaHudView.ReferenceDrag.HoveredSlotIndex = -1;
        cinemaHudView.QueueRedraw();
    }

    private void PlayUiLockSfx(bool removal)
    {
        if (Muted) return;
        string cue = removal ? "whoosh" : "block";
        if (MotionSoundSynth.Resolve(cue) is { } stream)
        {
            if (uiLockSfxPlayer is null || !IsInstanceValid(uiLockSfxPlayer))
            {
                uiLockSfxPlayer = new AudioStreamPlayer { VolumeDb = -10, MaxPolyphony = 4 };
                AddChild(uiLockSfxPlayer);
            }
            uiLockSfxPlayer.Stream = stream;
            uiLockSfxPlayer.Play();
        }
        if (!removal && MotionSoundSynth.Resolve("heavy") is { } thud)
        {
            if (uiHeavySfxPlayer is null || !IsInstanceValid(uiHeavySfxPlayer))
            {
                uiHeavySfxPlayer = new AudioStreamPlayer { VolumeDb = -16, MaxPolyphony = 4 };
                AddChild(uiHeavySfxPlayer);
            }
            uiHeavySfxPlayer.Stream = thud;
            uiHeavySfxPlayer.Play();
        }
    }

    private void TriggerReferenceSlotSnap(int slotIndex, string payload, bool isRemoval)
    {
        if (!ReferenceHudActive || cinemaHudView is null) return;
        int idx = Math.Clamp(slotIndex, 0, 3);
        int limit = Math.Clamp(Session?.ActionLimit ?? 1, 1, 4);
        Vector2 fromPos = IAPunkHudSpace.ActionSocketRect(idx, limit).GetCenter();
        if (cinemaHudView.ReferenceDrag.Active)
        {
            fromPos = cinemaHudView.ReferenceDrag.CursorDesignPos;
        }
        else if (payload.StartsWith("card:", StringComparison.Ordinal))
        {
            string id = payload[5..];
            var hand = V2Hand();
            int handIdx = Array.FindIndex(hand, c => c.Id == id);
            if (handIdx >= 0)
                fromPos = IAPunkHudSpace.CardSlot(handIdx, hand.Length).GetCenter();
        }

        // Rapid reorders must not leave a second copy flying toward the old socket.
        var effects = cinemaHudView.ReferenceSnapEffects;
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            var previous = effects[i];
            if (previous.SlotIndex == idx || previous.FlyingCard is { } old && slotCards[previous.SlotIndex] != old.CardId)
            {
                cinemaHudView.ReferenceSlotSnapProgress[previous.SlotIndex] = 0;
                effects.RemoveAt(i);
            }
        }
        cinemaHudView.ReferenceSlotSnapProgress[idx] = 1.0f;
        effects.Add(new ReferenceSocketSnapVfx
        {
            SlotIndex = idx,
            Age = 0f,
            Duration = 0.56f,
            FromDesignPos = fromPos,
            Seed = ++snapVfxSeedCounter,
            IsRemoval = isRemoval,
            FlyingCard = isRemoval ? null : cinemaHudView.ReferenceDrag.Card ?? FindHandCardByPayload(payload)
        });
        if (!isRemoval)
        {
            cinemaHudView.ReferenceDrag.Active = false;
            cinemaHudView.ReferenceDrag.Card = null;
            cinemaHudView.ReferenceDrag.HoveredSlotIndex = -1;
        }
        PlayUiLockSfx(isRemoval);
        cinemaHudView.QueueRedraw();
    }

    private void TickReferenceCardMotion(float dt)
    {
        if (!ReferenceHudActive || cinemaHudView is null) return;
        foreach (var motion in buttonMotion)
        {
            bool marked = motion.Button == confirm ? refConfirmArmedState == true :
                motion.Button == retry || refUtilActiveState.GetValueOrDefault(motion.Button);
            motion.Tick(dt, marked, ReducedMotion);
        }
        bool redraw = false;
        if (cinemaHudView.DealAge < 1)
        {
            if (ReducedMotion || cinemaHud.Mode == "Entering" || cinemaHudView.ReferenceDrag.Active)
                cinemaHudView.DealAge = 1;
            else if (!paused)
                cinemaHudView.DealAge = Math.Min(1, cinemaHudView.DealAge + dt);
            redraw = true;
        }
        float speedRate = ReducedMotion ? 1f : Math.Clamp(dt * 14f, 0.05f, 1f);

        for (int i = 0; i < cinemaHudView.ReferenceHoverAmounts.Length && i < cardButtons.Count; i++)
        {
            var button = cardButtons[i];
            bool live = button.Visible && !button.Disabled;
            bool hovered = live && (button.IsHovered() || button.HasFocus());
            ref var key = ref cinemaHudView.ReferenceCardMotion[i];
            bool selected = live && i < cinemaHudView.ReferenceHand.Length && cinemaHudView.ReferenceHand[i].Selected;
            var old = key;
            if (selected && !key.Selected) key.Pulse = 1;
            key.Selected = selected;
            key.Pulse = ReducedMotion || !selected ? 0 : Math.Max(0, key.Pulse - dt * 4);
            float down = live && button.ButtonPressed ? 1 : 0;
            key.Press = ReducedMotion ? 0 : Mathf.MoveToward(key.Press, down, dt * 16);
            redraw |= old != key;
            float target = hovered ? 1f : 0f;
            float curr = cinemaHudView.ReferenceHoverAmounts[i];
            if (MathF.Abs(curr - target) > 0.002f)
            {
                cinemaHudView.ReferenceHoverAmounts[i] = Mathf.Lerp(curr, target, speedRate);
                redraw = true;
            }
            else if (curr != target)
            {
                cinemaHudView.ReferenceHoverAmounts[i] = target;
                redraw = true;
            }
        }

        int hoveredSlot = -1;
        for (int i = 0; i < slotButtons.Count; i++)
        {
            if (slotButtons[i].Visible && slotButtons[i].IsHovered())
            {
                hoveredSlot = i;
                break;
            }
        }
        if (cinemaHudView.ReferenceHoveredSlotIndex != hoveredSlot)
        {
            cinemaHudView.ReferenceHoveredSlotIndex = hoveredSlot;
            redraw = true;
        }

        for (int i = 0; i < cinemaHudView.ReferenceSlotSnapProgress.Length; i++)
        {
            float v = cinemaHudView.ReferenceSlotSnapProgress[i];
            if (v > 0f)
            {
                cinemaHudView.ReferenceSlotSnapProgress[i] = MathF.Max(0f, v - dt * 2.8f);
                redraw = true;
            }
        }

        if (cinemaHudView.ReferenceSnapEffects.Count > 0)
        {
            for (int i = cinemaHudView.ReferenceSnapEffects.Count - 1; i >= 0; i--)
            {
                var fx = cinemaHudView.ReferenceSnapEffects[i];
                fx.Age += dt;
                if (fx.Age >= fx.Duration)
                    cinemaHudView.ReferenceSnapEffects.RemoveAt(i);
            }
            redraw = true;
        }

        if (cinemaHudView.ReferenceDrag.Active)
        {
            Vector2 mouse = hasReferencePointer ? referencePointerGlobal : GetViewport().GetMousePosition();
            Vector2 cursor = GlobalToDesignPoint(mouse);
            float vx = (cursor.X - prevDragCursorX) / MathF.Max(0.004f, dt);
            prevDragCursorX = cursor.X;
            float targetTilt = Math.Clamp(vx * 0.00022f, -0.22f, 0.22f);
            cinemaHudView.ReferenceDrag.CursorDesignPos = cursor;
            cinemaHudView.ReferenceDrag.TiltRad = Mathf.Lerp(cinemaHudView.ReferenceDrag.TiltRad, targetTilt, Math.Clamp(dt * 18f, 0.1f, 1f));

            int limit = Math.Clamp(Session?.ActionLimit ?? 1, 1, 4);
            int dropIdx = -1;
            for (int s = 0; s < limit; s++)
            {
                if (IAPunkHudSpace.ActionSocketRect(s, limit).Grow(18f).HasPoint(cursor))
                {
                    dropIdx = s;
                    break;
                }
            }
            cinemaHudView.ReferenceDrag.HoveredSlotIndex = dropIdx;
            redraw = true;
        }

        if (redraw) cinemaHudView.QueueRedraw();
    }
}

