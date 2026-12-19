using Godot;
using System.Text.Json.Nodes;
using Threadbound.ArtStudio;
using Threadbound.Presentation;

public partial class CharacterStudio
{
    private void OpenCardVisualEditor()
    {
        if (Skill is not { } sk)
        {
            Report("Crie ou selecione uma skill primeiro para editar o visual da carta.", true);
            return;
        }

        CardVisualStyle style = CardVisualStyle.ReadFromSkill(sk, doc);
        bool updating = false;
        bool previewSelected = false;
        bool previewHovered = false;

        string skillTitle = S(sk, "name", "Carta");
        int coins = sk["coins"]?.AsArray().Count ?? 1;
        int power = sk["base_power"]?.GetValue<int>() ?? 0;
        bool isPassive = S(sk, "type") == "passive";
        string skillSpritePath = CharacterCombatV2.ResolvePassiveCardIcon(doc, sk);
        Texture2D? skillArtTex = string.IsNullOrWhiteSpace(skillSpritePath) ? null : Texture(skillSpritePath);

        var modal = Modal("VISUAL DA CARTA · FRAME, BORDA E NÚMEROS", 1380, 860, out var body);
        modal.Name = "CECardVisualModal";

        // Left live preview column
        var previewPanel = Panel(body, 24, 78, 444, 704, IAPunkTile.Tool);
        Label(previewPanel, "PRÉVIA AO VIVO", 16, 12, 412, 28, 19, Gold);

        var cardPreviewBox = Place(new CardVisualPreviewControl(), previewPanel, 82, 46, 280, 272);
        cardPreviewBox.Style = style;
        cardPreviewBox.SkillArt = skillArtTex;
        cardPreviewBox.CardName = skillTitle;
        cardPreviewBox.CoinCount = coins;
        cardPreviewBox.Power = power;
        cardPreviewBox.SlotNumber = selectedSkill + 1;
        cardPreviewBox.Passive = isPassive;

        var modeRow = Place(new HBoxContainer(), previewPanel, 24, 330, 396, 38);
        modeRow.AddThemeConstantOverride("separation", 8);
        Button? bNorm = null, bSel = null, bHov = null;
        void SyncPreviewButtons()
        {
            cardPreviewBox.Selected = previewSelected;
            cardPreviewBox.Hovered = previewHovered;
            cardPreviewBox.QueueRedraw();
            if (bNorm is not null) IAPunkWorkshopTheme.StyleChoice(bNorm, !previewSelected && !previewHovered, IAPunkTile.Tool);
            if (bSel is not null) IAPunkWorkshopTheme.StyleChoice(bSel, previewSelected, IAPunkTile.Clash);
            if (bHov is not null) IAPunkWorkshopTheme.StyleChoice(bHov, previewHovered, IAPunkTile.Player);
        }
        bNorm = new Button { Text = "Normal", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
        bSel = new Button { Text = "Selecionada", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
        bHov = new Button { Text = "Hover", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
        bNorm.Pressed += () => { previewSelected = false; previewHovered = false; SyncPreviewButtons(); };
        bSel.Pressed += () => { previewSelected = !previewSelected; SyncPreviewButtons(); };
        bHov.Pressed += () => { previewHovered = !previewHovered; SyncPreviewButtons(); };
        modeRow.AddChild(bNorm);
        modeRow.AddChild(bSel);
        modeRow.AddChild(bHov);

        Label(previewPanel, "PRÉVIA NO FRAME QUADRADO (BATALHA)", 16, 382, 412, 26, 15, Dim);
        var socketPreviewBox = Place(new SocketVisualPreviewControl(), previewPanel, 154, 410, 136, 136);
        socketPreviewBox.Style = style;
        socketPreviewBox.SkillArt = skillArtTex;
        socketPreviewBox.CardName = skillTitle;
        socketPreviewBox.CoinCount = coins;
        socketPreviewBox.Power = power;
        socketPreviewBox.SlotNumber = selectedSkill + 1;

        var summaryLbl = Label(previewPanel, "", 18, 554, 408, 46, 14, Paper);
        summaryLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        void RefreshPreview()
        {
            style.Clamp();
            cardPreviewBox.Style = style;
            cardPreviewBox.QueueRedraw();
            socketPreviewBox.Style = style;
            socketPreviewBox.QueueRedraw();
            string borderName = string.IsNullOrWhiteSpace(style.BorderTexturePath) ? style.FramePreset : Path.GetFileName(style.BorderTexturePath);
            summaryLbl.Text = $"Frame: {borderName} · Poder ({style.PowerX:0}, {style.PowerY:0}, {style.PowerScale:0.0}×) · Slot ({style.SlotNumberX:0}, {style.SlotNumberY:0})";
            SyncPreviewButtons();
        }

        // Right scrollable controls column
        var rightScroll = Place(new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        }, body, 488, 78, 868, 704);
        var fields = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        fields.AddThemeConstantOverride("separation", 10);
        rightScroll.AddChild(fields);

        var presetItems = new (string Id, string Label)[]
        {
            ("default", "Oficina Padrão (Osso e Nanquim)"),
            ("coral_plate", "Placa Coral Industrial"),
            ("hazard_steel", "Aço Perigo Âmbar"),
            ("cyan_plate", "Ciano Tático"),
            ("aged_bone", "Osso Envelhecido"),
            ("custom_border", "Borda Custom PNG")
        };

        OptionButton presetOpt = null!;
        SpinBox borderThickSpin = null!;
        ColorPickerButton borderTintPick = null!, bgColorPick = null!, accentColorPick = null!;
        CheckBox useSkillArtCheck = null!;
        CheckBox slotVisCheck = null!, powerVisCheck = null!;
        SpinBox slotXSpin = null!, slotYSpin = null!, slotScaleSpin = null!;
        ColorPickerButton slotColorPick = null!;
        SpinBox powerXSpin = null!, powerYSpin = null!, powerScaleSpin = null!;
        ColorPickerButton powerBgPick = null!, powerTextPick = null!;
        SpinBox titleXSpin = null!, titleYSpin = null!, titleScaleSpin = null!;
        ColorPickerButton titleColorPick = null!;
        SpinBox coinsXSpin = null!, coinsYSpin = null!, coinsScaleSpin = null!;

        void Commit()
        {
            style.Clamp();
            style.WriteTo(sk);
            Changed(rebuildCards: true);
            RefreshPreview();
        }

        void SyncControlsFromStyle()
        {
            updating = true;
            try
            {
                int idx = Array.FindIndex(presetItems, p => p.Id == style.FramePreset);
                presetOpt.Select(Math.Max(0, idx));
                borderThickSpin.Value = style.BorderThickness;
                borderTintPick.Color = ArtFilterShader.ParseColor(style.BorderTintHex, Colors.White);
                bgColorPick.Color = ArtFilterShader.ParseColor(style.BackgroundHex, new Color("29292B"));
                accentColorPick.Color = ArtFilterShader.ParseColor(style.AccentHex, IAPunkTheme.Amber);
                useSkillArtCheck.ButtonPressed = style.UseSkillSpriteArt;

                slotVisCheck.ButtonPressed = style.SlotNumberVisible;
                slotXSpin.Value = style.SlotNumberX;
                slotYSpin.Value = style.SlotNumberY;
                slotScaleSpin.Value = style.SlotNumberScale;
                slotColorPick.Color = ArtFilterShader.ParseColor(style.SlotNumberColorHex, IAPunkTheme.InkText);

                powerVisCheck.ButtonPressed = style.PowerVisible;
                powerXSpin.Value = style.PowerX;
                powerYSpin.Value = style.PowerY;
                powerScaleSpin.Value = style.PowerScale;
                powerBgPick.Color = ArtFilterShader.ParseColor(style.PowerBgHex, new Color("1D1E1F"));
                powerTextPick.Color = ArtFilterShader.ParseColor(style.PowerTextHex, Paper);

                titleXSpin.Value = style.TitleX;
                titleYSpin.Value = style.TitleY;
                titleScaleSpin.Value = style.TitleScale;
                titleColorPick.Color = ArtFilterShader.ParseColor(style.TitleColorHex, IAPunkTheme.InkText);

                coinsXSpin.Value = style.CoinsX;
                coinsYSpin.Value = style.CoinsY;
                coinsScaleSpin.Value = style.CoinsScale;
            }
            finally { updating = false; }
            RefreshPreview();
        }

        string EnsureResTexturePath(string diskPath)
        {
            string full = Path.GetFullPath(diskPath);
            string gamePrefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(GameRoot)) + Path.DirectorySeparatorChar;
            if (full.StartsWith(gamePrefix, StringComparison.OrdinalIgnoreCase))
                return "res://" + Path.GetRelativePath(GameRoot, full).Replace('\\', '/');

            string assetsDir = Path.Combine(Root, "assets");
            Directory.CreateDirectory(assetsDir);
            string ext = Path.GetExtension(full);
            if (string.IsNullOrEmpty(ext)) ext = ".png";
            string dest = Path.Combine(assetsDir, "card_" + Guid.NewGuid().ToString("N")[..10] + ext);
            File.Copy(full, dest, true);
            return "res://" + Path.GetRelativePath(GameRoot, dest).Replace('\\', '/');
        }

        VBoxContainer CardSection(string heading)
        {
            var boxPanel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            boxPanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(new Color("161A22"), IAPunkTheme.Steel, 10, 8));
            fields.AddChild(boxPanel);
            var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 8);
            boxPanel.AddChild(col);
            var h = new Label { Text = heading };
            h.AddThemeFontSizeOverride("font_size", 17);
            h.AddThemeColorOverride("font_color", IAPunkTheme.Hazard);
            col.AddChild(h);
            return col;
        }

        SpinBox MakeSpin(Control row, string lblText, double min, double max, double step, Action<double> onChange, string name = "")
        {
            var l = new Label { Text = lblText, VerticalAlignment = VerticalAlignment.Center };
            l.AddThemeFontSizeOverride("font_size", 15);
            row.AddChild(l);
            var sp = new SpinBox
            {
                MinValue = min,
                MaxValue = max,
                Step = step,
                CustomMinimumSize = new(96, 36),
                Name = string.IsNullOrEmpty(name) ? "CardSpin" : name
            };
            sp.GetLineEdit().AddThemeFontSizeOverride("font_size", 15);
            sp.ValueChanged += v => { if (!updating) onChange(v); };
            row.AddChild(sp);
            return sp;
        }

        ColorPickerButton MakeColor(Control row, string lblText, Action<Color> onChange)
        {
            var l = new Label { Text = lblText, VerticalAlignment = VerticalAlignment.Center };
            l.AddThemeFontSizeOverride("font_size", 15);
            row.AddChild(l);
            var cp = new ColorPickerButton { CustomMinimumSize = new(46, 36) };
            cp.ColorChanged += c => { if (!updating) onChange(c); };
            row.AddChild(cp);
            return cp;
        }

        // Section 1: Frame & Border
        var secFrame = CardSection("1. FRAME & BORDA DA CARTA");
        var presetRow = new HBoxContainer();
        presetRow.AddThemeConstantOverride("separation", 8);
        secFrame.AddChild(presetRow);
        var pLbl = new Label { Text = "Estilo de Frame:", CustomMinimumSize = new(135, 36), VerticalAlignment = VerticalAlignment.Center };
        pLbl.AddThemeFontSizeOverride("font_size", 15);
        presetRow.AddChild(pLbl);
        presetOpt = new OptionButton { Name = "CECardVisualPreset", CustomMinimumSize = new(280, 38), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        presetOpt.AddThemeFontSizeOverride("font_size", 15);
        foreach (var p in presetItems) presetOpt.AddItem(p.Label);
        presetOpt.ItemSelected += i =>
        {
            if (updating) return;
            style.FramePreset = presetItems[(int)i].Id;
            if (style.FramePreset != "custom_border" && style.FramePreset != "default")
            {
                style.AccentHex = style.FramePreset switch
                {
                    "coral_plate" => "#D96144",
                    "hazard_steel" => "#F2B63D",
                    "cyan_plate" => "#7DD2E8",
                    "aged_bone" => "#C8B084",
                    _ => style.AccentHex
                };
            }
            SyncControlsFromStyle();
            Commit();
        };
        presetRow.AddChild(presetOpt);

        // Border import + clear buttons
        var borderBtnRow = new HFlowContainer();
        borderBtnRow.AddThemeConstantOverride("h_separation", 8);
        borderBtnRow.AddThemeConstantOverride("v_separation", 6);
        secFrame.AddChild(borderBtnRow);
        var importBorderBtn = new Button { Text = "Importar borda PNG...", CustomMinimumSize = new(190, 38), Name = "CECardImportBorder" };
        importBorderBtn.Pressed += () => NativeFilePicker.Open(
            this,
            FileDialog.FileModeEnum.OpenFile,
            "Escolher borda PNG para a carta",
            ["*.png,*.webp,*.jpg ; Imagens (PNG, WEBP, JPG)"],
            files =>
            {
                if (files.Length == 0) return;
                style.BorderTexturePath = EnsureResTexturePath(files[0]);
                style.FramePreset = "custom_border";
                SyncControlsFromStyle();
                Commit();
            },
            scope: "art_kit_packs",
            forceInitialDir: ArtKitStore.DefaultKitPackDir);
        borderBtnRow.AddChild(importBorderBtn);

        var clearBorderBtn = new Button { Text = "Remover borda", CustomMinimumSize = new(140, 38) };
        clearBorderBtn.Pressed += () =>
        {
            style.BorderTexturePath = "";
            if (style.FramePreset == "custom_border") style.FramePreset = "default";
            SyncControlsFromStyle();
            Commit();
        };
        borderBtnRow.AddChild(clearBorderBtn);

        // KitLibrary border quick gallery
        var kitLib = ArtKitStore.LoadLibrary();
        if (kitLib.Pieces.Count > 0)
        {
            var kitLbl = new Label { Text = "Bordas e peças da Biblioteca Kit (clique para aplicar):" };
            kitLbl.AddThemeFontSizeOverride("font_size", 14);
            kitLbl.AddThemeColorOverride("font_color", IAPunkTheme.Cyan);
            secFrame.AddChild(kitLbl);

            var kitScroll = new ScrollContainer { CustomMinimumSize = new(0, 68), VerticalScrollMode = ScrollContainer.ScrollMode.Disabled };
            secFrame.AddChild(kitScroll);
            var kitRow = new HBoxContainer();
            kitRow.AddThemeConstantOverride("separation", 6);
            kitScroll.AddChild(kitRow);

            foreach (var piece in kitLib.Pieces.Take(16))
            {
                string pieceDisk = Path.Combine(ArtKitStore.KitLibraryDir, piece.File);
                string pieceRes = "res://Art/IAPunk/KitLibrary/" + piece.File.Replace('\\', '/');
                var tex = Texture(pieceRes) ?? ArtKitStore.LoadPieceTexture(piece);
                var kb = new Button
                {
                    CustomMinimumSize = new(84, 58),
                    TooltipText = $"{piece.Name} ({piece.Width}×{piece.Height})",
                    Icon = tex,
                    ExpandIcon = true
                };
                kb.Pressed += () =>
                {
                    style.BorderTexturePath = File.Exists(pieceDisk) ? EnsureResTexturePath(pieceDisk) : pieceRes;
                    style.FramePreset = "custom_border";
                    SyncControlsFromStyle();
                    Commit();
                };
                kitRow.AddChild(kb);
            }
        }

        var borderStyleRow = new HFlowContainer();
        borderStyleRow.AddThemeConstantOverride("h_separation", 10);
        borderStyleRow.AddThemeConstantOverride("v_separation", 6);
        secFrame.AddChild(borderStyleRow);
        borderThickSpin = MakeSpin(borderStyleRow, "Espessura:", 0.5, 2.0, 0.05, v => { style.BorderThickness = (float)v; Commit(); });
        borderTintPick = MakeColor(borderStyleRow, "Tint Borda:", c => { style.BorderTintHex = ArtFilterShader.FormatHex(c); Commit(); });
        bgColorPick = MakeColor(borderStyleRow, "Fundo Carta:", c => { style.BackgroundHex = ArtFilterShader.FormatHex(c); Commit(); });
        accentColorPick = MakeColor(borderStyleRow, "Destaque:", c => { style.AccentHex = ArtFilterShader.FormatHex(c); Commit(); });

        // Quick IAPunk swatches for Accent/Border
        foreach (var hex in new[] { "#F2B63D", "#D96144", "#7DD2E8", "#B86299", "#EAE0C8", "#535D68" })
        {
            var sw = new Button { Text = "", CustomMinimumSize = new(28, 32), TooltipText = "Aplicar destaque " + hex };
            Color sc = ArtFilterShader.ParseColor(hex, Colors.White);
            sw.AddThemeStyleboxOverride("normal", IAPunkTheme.Flat(sc, IAPunkTheme.Ink, 2, 2, 2));
            sw.Pressed += () =>
            {
                style.AccentHex = hex;
                SyncControlsFromStyle();
                Commit();
            };
            borderStyleRow.AddChild(sw);
        }

        // Art settings row
        var artRow = new HFlowContainer();
        artRow.AddThemeConstantOverride("h_separation", 8);
        artRow.AddThemeConstantOverride("v_separation", 6);
        secFrame.AddChild(artRow);
        useSkillArtCheck = new CheckBox { Text = "Usar sprite da skill no centro da carta" };
        useSkillArtCheck.Toggled += v => { if (!updating) { style.UseSkillSpriteArt = v; Commit(); } };
        artRow.AddChild(useSkillArtCheck);
        var importArtBtn = new Button { Text = "Arte PNG...", CustomMinimumSize = new(130, 36) };
        importArtBtn.Pressed += () => NativeFilePicker.Open(
            this,
            FileDialog.FileModeEnum.OpenFile,
            "Escolher arte central da carta",
            ["*.png,*.webp,*.jpg ; Imagens"],
            files =>
            {
                if (files.Length == 0) return;
                style.ArtTexturePath = EnsureResTexturePath(files[0]);
                SyncControlsFromStyle();
                Commit();
            },
            scope: "art_kit_packs",
            forceInitialDir: ArtKitStore.DefaultKitPackDir);
        artRow.AddChild(importArtBtn);
        var clearArtBtn = new Button { Text = "Limpar arte", CustomMinimumSize = new(118, 36) };
        clearArtBtn.Pressed += () =>
        {
            style.ArtTexturePath = "";
            style.UseSkillSpriteArt = false;
            SyncControlsFromStyle();
            Commit();
        };
        artRow.AddChild(clearArtBtn);

        // Section 2: Numbers & Text Positioning
        var secNumbers = CardSection("2. POSIÇÃO E ESTILO DOS NÚMEROS E TEXTO");
        var layoutPresetRow = new HFlowContainer();
        layoutPresetRow.AddThemeConstantOverride("h_separation", 8);
        layoutPresetRow.AddThemeConstantOverride("v_separation", 6);
        secNumbers.AddChild(layoutPresetRow);
        var lpLbl = new Label { Text = "Layouts rápidos:", VerticalAlignment = VerticalAlignment.Center };
        lpLbl.AddThemeFontSizeOverride("font_size", 15);
        layoutPresetRow.AddChild(lpLbl);
        foreach (var (lpId, lpText) in new[]
        {
            ("default", "Padrão"),
            ("power_top_right", "Poder Topo-Dir"),
            ("power_center_big", "Poder Central Grande"),
            ("compact_square", "Compacto Quadrado")
        })
        {
            string idCopy = lpId;
            var btn = new Button { Text = lpText, CustomMinimumSize = new(0, 36) };
            btn.Pressed += () =>
            {
                style.ApplyLayoutPreset(idCopy);
                SyncControlsFromStyle();
                Commit();
            };
            layoutPresetRow.AddChild(btn);
        }

        // Slot Number (01)
        var slotRow = new HFlowContainer();
        slotRow.AddThemeConstantOverride("h_separation", 8);
        slotRow.AddThemeConstantOverride("v_separation", 6);
        secNumbers.AddChild(slotRow);
        slotVisCheck = new CheckBox { Text = "Número do Slot (01)" };
        slotVisCheck.Toggled += v => { if (!updating) { style.SlotNumberVisible = v; Commit(); } };
        slotRow.AddChild(slotVisCheck);
        slotXSpin = MakeSpin(slotRow, "X:", -40, 190, 1, v => { style.SlotNumberX = (float)v; Commit(); });
        slotYSpin = MakeSpin(slotRow, "Y:", -30, 195, 1, v => { style.SlotNumberY = (float)v; Commit(); });
        slotScaleSpin = MakeSpin(slotRow, "Escala:", 0.6, 1.8, 0.05, v => { style.SlotNumberScale = (float)v; Commit(); });
        slotColorPick = MakeColor(slotRow, "Cor:", c => { style.SlotNumberColorHex = ArtFilterShader.FormatHex(c); Commit(); });

        // Power Number (PODER)
        var powRow = new HFlowContainer();
        powRow.AddThemeConstantOverride("h_separation", 8);
        powRow.AddThemeConstantOverride("v_separation", 6);
        secNumbers.AddChild(powRow);
        powerVisCheck = new CheckBox { Text = "Número de Poder" };
        powerVisCheck.Toggled += v => { if (!updating) { style.PowerVisible = v; Commit(); } };
        powRow.AddChild(powerVisCheck);
        powerXSpin = MakeSpin(powRow, "X:", -135, 70, 1, v => { style.PowerX = (float)v; Commit(); });
        powerYSpin = MakeSpin(powRow, "Y:", -120, 80, 1, v => { style.PowerY = (float)v; Commit(); }, "CECardVisualPowerY");
        powerScaleSpin = MakeSpin(powRow, "Escala:", 0.6, 1.8, 0.05, v => { style.PowerScale = (float)v; Commit(); });
        powerBgPick = MakeColor(powRow, "Fundo:", c => { style.PowerBgHex = ArtFilterShader.FormatHex(c); Commit(); });
        powerTextPick = MakeColor(powRow, "Texto:", c => { style.PowerTextHex = ArtFilterShader.FormatHex(c); Commit(); });

        // Title
        var titleRow = new HFlowContainer();
        titleRow.AddThemeConstantOverride("h_separation", 8);
        titleRow.AddThemeConstantOverride("v_separation", 6);
        secNumbers.AddChild(titleRow);
        var titleCap = new Label { Text = "Título:", CustomMinimumSize = new(115, 36), VerticalAlignment = VerticalAlignment.Center };
        titleCap.AddThemeFontSizeOverride("font_size", 15);
        titleRow.AddChild(titleCap);
        titleXSpin = MakeSpin(titleRow, "X:", -60, 60, 1, v => { style.TitleX = (float)v; Commit(); });
        titleYSpin = MakeSpin(titleRow, "Y:", -25, 170, 1, v => { style.TitleY = (float)v; Commit(); });
        titleScaleSpin = MakeSpin(titleRow, "Escala:", 0.65, 1.5, 0.05, v => { style.TitleScale = (float)v; Commit(); });
        titleColorPick = MakeColor(titleRow, "Cor:", c => { style.TitleColorHex = ArtFilterShader.FormatHex(c); Commit(); });

        // Coins row
        var coinsRow = new HFlowContainer();
        coinsRow.AddThemeConstantOverride("h_separation", 8);
        coinsRow.AddThemeConstantOverride("v_separation", 6);
        secNumbers.AddChild(coinsRow);
        var coinsCap = new Label { Text = "Moedas:", CustomMinimumSize = new(115, 36), VerticalAlignment = VerticalAlignment.Center };
        coinsCap.AddThemeFontSizeOverride("font_size", 15);
        coinsRow.AddChild(coinsCap);
        coinsXSpin = MakeSpin(coinsRow, "X:", -60, 60, 1, v => { style.CoinsX = (float)v; Commit(); });
        coinsYSpin = MakeSpin(coinsRow, "Y:", -150, 30, 1, v => { style.CoinsY = (float)v; Commit(); });
        coinsScaleSpin = MakeSpin(coinsRow, "Escala:", 0.6, 1.5, 0.05, v => { style.CoinsScale = (float)v; Commit(); });

        // Left action buttons (Apply all / Reset)
        Btn(previewPanel, "Aplicar a todas as cartas", 24, 606, 396, 40, () =>
        {
            style.Clamp();
            if (style.IsDefault()) doc.Remove("card_visual_default");
            else doc["card_visual_default"] = style.ToJsonObject();
            foreach (var node in Skills.OfType<JsonObject>())
                style.WriteTo(node);
            Changed(rebuildCards: true);
            Report("Visual da carta aplicado em todas as skills desta ficha.");
        }).Name = "CECardVisualApplyAll";

        Btn(previewPanel, "Restaurar visual padrão", 24, 654, 396, 38, () =>
        {
            style = new CardVisualStyle();
            SyncControlsFromStyle();
            Commit();
        }).Name = "CECardVisualReset";

        // Modal footer buttons
        Btn(body, "Salvar ficha", 880, 798, 210, 42, Save).Name = "CECardVisualSave";
        Btn(body, "Concluir", 1110, 798, 246, 42, () =>
        {
            RefreshCards();
            CloseModal(modal);
        }, true).Name = "CECardVisualDone";

        SyncControlsFromStyle();
    }

    private sealed partial class CardVisualPreviewControl : Control
    {
        internal CardVisualStyle Style { get; set; } = new();
        internal Texture2D? SkillArt { get; set; }
        internal string CardName { get; set; } = "CARTA";
        internal int CoinCount { get; set; } = 3;
        internal int Power { get; set; } = 4;
        internal int SlotNumber { get; set; } = 1;
        internal bool Selected { get; set; }
        internal bool Hovered { get; set; }
        internal bool Passive { get; set; }

        public override void _Draw()
        {
            var box = new Rect2(Vector2.Zero, Size).Grow(-6f);
            if (!box.HasArea()) return;
            var space = new IAPunkHudSpace(Vector2.Zero, 1f);
            IAPunkBattleArt.Card(
                this, space, box, SlotNumber, CardName, CoinCount, Selected, Hovered,
                Passive ? null : Power, passiveAccent: Passive, style: Style, skillArt: SkillArt,
                scaleBoost: Hovered ? 1.04f : 1f, shadowAlpha: Hovered ? 0.35f : 0f);
        }
    }

    private sealed partial class SocketVisualPreviewControl : Control
    {
        internal CardVisualStyle Style { get; set; } = new();
        internal Texture2D? SkillArt { get; set; }
        internal string CardName { get; set; } = "CARTA";
        internal int CoinCount { get; set; } = 3;
        internal int Power { get; set; } = 4;
        internal int SlotNumber { get; set; } = 1;

        public override void _Draw()
        {
            var box = new Rect2(Vector2.Zero, Size).Grow(-4f);
            if (!box.HasArea()) return;
            var card = new IAPunkHandCard(CardName, CoinCount, true, false)
            {
                Power = Power,
                SlotOrder = 1,
                Visual = Style,
                SkillArt = SkillArt
            };
            IAPunkBattleArt.ActionSocketSquare(
                this, new IAPunkHudSpace(Vector2.Zero, 1f), box, 0, card,
                false, false, false, 0f, 0f, 1f);
        }
    }
}
