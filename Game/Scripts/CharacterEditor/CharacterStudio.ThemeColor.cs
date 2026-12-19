using Godot;
using Threadbound.Cinematics;
using Threadbound.Presentation;

public partial class CharacterStudio
{
    private void OpenThemeColorEditor()
    {
        var current = CharacterThemeColor.Read(doc, "player");
        string activeHex = current.Hex;
        bool auraEnabled = current.AuraEnabled;
        float auraIntensity = current.AuraIntensity;

        string idlePath = Idle?["frames"]?.AsArray().FirstOrDefault()?["sprite"]?.GetValue<string>() ?? "";
        Texture2D? idleTex = string.IsNullOrWhiteSpace(idlePath) ? null : Texture(idlePath);
        Texture2D? groundedIdleTex = idleTex;
        if (idleTex is not null && !string.IsNullOrWhiteSpace(idlePath))
        {
            var meta = SpriteSourceMetadata.Read(idlePath);
            if (meta.Used.HasArea())
                groundedIdleTex = new AtlasTexture { Atlas = idleTex, Region = new Rect2(meta.Used.Position, meta.Used.Size) };
        }

        var modal = Modal("COR BASE DO PERSONAGEM · AURA, FANTASMA E VENTO", 1260, 780, out var body);
        modal.Name = "CEThemeColorModal";

        // Left column: live 2-pass Rising Spiral Aura preview + synchronized FX chips
        var previewPanel = Panel(body, 24, 78, 468, 678, IAPunkTile.Tool);
        Label(previewPanel, "PRÉVIA AO VIVO · AURA ESPIRAL", 16, 12, 436, 28, 19, Gold);

        var auraPreview = Place(new RisingSpiralAuraPreviewControl
        {
            Name = "CEThemeAuraPreview",
            AuraColor = new Color(activeHex),
            Intensity = auraIntensity,
            Speed = 1.05f,
            AuraEnabled = auraEnabled
        }, previewPanel, 24, 48, 420, 444);
        auraPreview.Sprite = groundedIdleTex;

        Label(previewPanel, "EFEITOS SINCRONIZADOS NO DUELO", 16, 504, 436, 24, 15, Dim);

        var syncRow = Place(new HBoxContainer(), previewPanel, 20, 534, 428, 126);
        syncRow.AddThemeConstantOverride("separation", 10);

        PanelContainer MakeSyncCard(string title, out Control sampleBox, out Label detailLabel)
        {
            var card = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            card.AddThemeStyleboxOverride("panel", IAPunkTheme.InkedWell(horizontal: 6, vertical: 6));
            var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 4);
            card.AddChild(col);

            var lbl = new Label { Text = title, HorizontalAlignment = HorizontalAlignment.Center };
            lbl.AddThemeFontSizeOverride("font_size", 14);
            lbl.AddThemeColorOverride("font_color", Gold);
            col.AddChild(lbl);

            sampleBox = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            sampleBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color("0b0f17"), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
            col.AddChild(sampleBox);

            detailLabel = new Label { Text = activeHex, HorizontalAlignment = HorizontalAlignment.Center };
            detailLabel.AddThemeFontSizeOverride("font_size", 13);
            detailLabel.AddThemeColorOverride("font_color", Paper);
            col.AddChild(detailLabel);
            syncRow.AddChild(card);
            return card;
        }

        MakeSyncCard("Aura Espiral", out var auraChipBox, out var auraChipLabel);
        var auraTintFill = new ColorRect { Color = new Color(activeHex), MouseFilter = Control.MouseFilterEnum.Ignore };
        auraTintFill.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        auraChipBox.AddChild(auraTintFill);

        MakeSyncCard("Fantasma (Dash)", out var ghostBox, out var ghostLabel);
        var ghostSprite = new TextureRect
        {
            Texture = idleTex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Modulate = new Color(activeHex) with { A = 0.78f },
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        ghostSprite.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        ghostBox.AddChild(ghostSprite);

        MakeSyncCard("Vento / Mosaico", out var windBox, out var windLabel);
        var windCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        windCol.AddThemeConstantOverride("separation", 6);
        var windTopBar = new ColorRect { CustomMinimumSize = new(0, 14), Color = new Color(activeHex), MouseFilter = Control.MouseFilterEnum.Ignore };
        var windMidSpacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        var windBotBar = new ColorRect { CustomMinimumSize = new(0, 14), Color = new Color(activeHex), MouseFilter = Control.MouseFilterEnum.Ignore };
        windCol.AddChild(windTopBar);
        windCol.AddChild(windMidSpacer);
        windCol.AddChild(windBotBar);
        windBox.AddChild(windCol);

        // Right column: color swatches, custom picker, toggle, intensity
        var rightPanel = Panel(body, 512, 78, 724, 678, IAPunkTile.Rival);
        Label(rightPanel, "ESCOLHA A COR BASE DO PERSONAGEM", 22, 16, 680, 28, 20, Gold);
        var intro = Label(rightPanel, "A cor escolhida abaixo tinge automaticamente a Aura Espiral ao redor do lutador, o rastro fantasma no avanço e o efeito de vento direcional na tela de Mosaico.", 22, 48, 680, 54, 15, Paper);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        Label(rightPanel, "Paleta rápida (várias cores):", 22, 114, 680, 24, 16, Dim);
        var swatchGrid = Place(new GridContainer { Columns = 2 }, rightPanel, 22, 144, 680, 240);
        swatchGrid.AddThemeConstantOverride("h_separation", 12);
        swatchGrid.AddThemeConstantOverride("v_separation", 10);

        var swatchButtons = new List<(CharacterThemeSwatch Swatch, Button Btn, ColorRect Chip)>();
        ColorPickerButton customPicker = null!;
        Label hexLabel = null!;
        CheckBox auraCheck = null!;
        SpinBox intensitySpin = null!;
        bool syncLock = false;

        void RefreshUi(bool syncPicker = true)
        {
            syncLock = true;
            var col = new Color(activeHex);
            auraPreview.AuraColor = col;
            auraPreview.AuraEnabled = auraEnabled;
            auraPreview.Intensity = auraIntensity;
            auraPreview.SyncVisuals();

            auraTintFill.Color = auraEnabled ? col : new Color("2a303c");
            auraChipLabel.Text = auraEnabled ? $"{auraIntensity:0.0}×" : "Desligada";
            ghostSprite.Modulate = col with { A = 0.78f };
            ghostLabel.Text = activeHex;
            windTopBar.Color = col;
            windBotBar.Color = col;
            windLabel.Text = activeHex;

            if (hexLabel is not null) hexLabel.Text = $"Cor atual: {activeHex}";
            if (syncPicker && customPicker is not null) customPicker.Color = col;
            if (auraCheck is not null) auraCheck.ButtonPressed = auraEnabled;
            if (intensitySpin is not null) intensitySpin.Value = auraIntensity;

            foreach (var item in swatchButtons)
            {
                bool active = string.Equals(item.Swatch.Hex, activeHex, StringComparison.OrdinalIgnoreCase);
                IAPunkWorkshopTheme.StyleChoice(item.Btn, active, IAPunkTile.Clash);
            }
            syncLock = false;
        }

        foreach (var swatch in CharacterThemeColor.Presets)
        {
            var captured = swatch;
            var btn = new Button
            {
                Name = "CEThemeSwatch_" + swatch.Id,
                Text = "     " + swatch.Label,
                CustomMinimumSize = new(332, 50),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Alignment = HorizontalAlignment.Left
            };
            btn.AddThemeFontSizeOverride("font_size", 18);
            var chip = new ColorRect
            {
                Color = new Color(swatch.Hex),
                Position = new Vector2(10, 12),
                Size = new Vector2(24, 26),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            btn.AddChild(chip);
            btn.Pressed += () =>
            {
                activeHex = captured.Hex;
                RefreshUi();
            };
            swatchGrid.AddChild(btn);
            swatchButtons.Add((captured, btn, chip));
        }

        Label(rightPanel, "Cor personalizada (seletor livre):", 22, 404, 340, 28, 17, Paper);
        customPicker = new ColorPickerButton
        {
            Name = "CEThemeColorPicker",
            EditAlpha = false,
            Color = new Color(activeHex),
            CustomMinimumSize = new(132, 46)
        };
        Place(customPicker, rightPanel, 22, 438, 132, 46);
        customPicker.ColorChanged += c =>
        {
            if (syncLock) return;
            activeHex = "#" + c.ToHtml(false).ToUpperInvariant();
            RefreshUi(syncPicker: false);
        };

        hexLabel = Label(rightPanel, $"Cor atual: {activeHex}", 170, 444, 520, 34, 19, Gold);
        hexLabel.Name = "CEThemeHexLabel";

        auraCheck = new CheckBox
        {
            Name = "CEThemeAuraEnabled",
            Text = "Ativar Aura Espiral ao redor do personagem na batalha",
            ButtonPressed = auraEnabled
        };
        auraCheck.AddThemeFontSizeOverride("font_size", 18);
        Place(auraCheck, rightPanel, 22, 504, 680, 40);
        auraCheck.Toggled += on =>
        {
            if (syncLock) return;
            auraEnabled = on;
            RefreshUi();
        };

        Label(rightPanel, "Intensidade da Aura Espiral:", 22, 558, 300, 36, 18, Paper);
        intensitySpin = new SpinBox
        {
            Name = "CEThemeAuraIntensity",
            MinValue = CharacterThemeColor.MinIntensity,
            MaxValue = CharacterThemeColor.MaxIntensity,
            Step = 0.1,
            Value = auraIntensity,
            CustomMinimumSize = new(140, 44)
        };
        intensitySpin.GetLineEdit().AddThemeFontSizeOverride("font_size", 20);
        Place(intensitySpin, rightPanel, 332, 554, 150, 44);
        intensitySpin.ValueChanged += v =>
        {
            if (syncLock) return;
            auraIntensity = (float)v;
            RefreshUi();
        };

        var resetBtn = Btn(rightPanel, "Restaurar padrão", 22, 616, 200, 46, () =>
        {
            CharacterThemeColor.Clear(doc);
            Changed();
            RefreshSheetSummary();
            CloseModal(modal);
            Report("Cor base restaurada para o padrão do duelo.");
        });
        resetBtn.Name = "CEThemeReset";

        var cancelBtn = Btn(rightPanel, "Cancelar", 360, 616, 140, 46, () => CloseModal(modal));
        cancelBtn.Name = "CEThemeCancel";

        var applyBtn = Btn(rightPanel, "Aplicar na ficha", 514, 616, 188, 46, () =>
        {
            CharacterThemeColor.Write(doc, activeHex, auraEnabled, auraIntensity);
            Changed();
            RefreshSheetSummary();
            CloseModal(modal);
            Report($"Cor base {activeHex} aplicada. Salve a ficha para manter.");
        });
        applyBtn.Name = "CEThemeApply";
        IAPunkWorkshopTheme.Emphasize(applyBtn, IAPunkTile.Player);

        RefreshUi();
        AuthoringUiStyle.Apply(modal);
    }
}
