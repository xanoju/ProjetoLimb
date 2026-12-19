using Godot;
using System.Text.Json.Nodes;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class CharacterStudio
{
    private CharacterLitPreviewStage? coinLitPreview;
    private CheckBox? coinLitToggle, coinLitNormalToggle, coinLitShadowsToggle, coinLitRimToggle;
    private HSlider? coinLitAmbientSlider;
    private string coinSelectedLight = "";
    private string? coinLightDragBeforeJson;
    private bool coinLightsOpen = true;
    private Func<bool, bool>? activeModalUndoHandler;
    private Action<double>? activeModalProcessCallback;

    public override void _Input(InputEvent e)
    {
        if (!IsVisibleInTree()) return;
        if (e is not InputEventKey key || !key.Pressed || key.Echo) return;
        if (!key.CtrlPressed && !key.MetaPressed) return;
        var focus = GetViewport()?.GuiGetFocusOwner();
        if (focus is LineEdit or TextEdit) return;

        bool redo = key.Keycode == Key.Y || (key.Keycode == Key.Z && key.ShiftPressed);
        bool undo = key.Keycode == Key.Z && !key.ShiftPressed;
        if (!undo && !redo) return;

        if (activeModalUndoHandler is not null && activeModalUndoHandler(redo))
        {
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (InlineSpriteModalOnly) return;
        if (sheetPage == 2)
        {
            CoinHistory(redo: redo);
            GetViewport()?.SetInputAsHandled();
        }
    }

    private void BuildCoinLitPreviewToolbar(VBoxContainer page)
    {
        var bar = StudioWorkbenchUi.Flow(page);
        bar.Name = "CECoinLitBar";

        coinLitToggle = new CheckBox { Name = "CECoinLitEnabled", Text = "Prévia Lit", ButtonPressed = true, CustomMinimumSize = new(0, 40) };
        coinLitToggle.TooltipText = "Ativa iluminação dinâmica 2D, relevo normal map e sombras no preview.";
        coinLitToggle.Toggled += v =>
        {
            if (coinLitPreview is null) return;
            coinLitPreview.PreviewEnabled = v;
            SyncCoinLitPreview();
            coinCanvas.QueueRedraw();
        };
        bar.AddChild(coinLitToggle);

        var ambLbl = StudioWorkbenchUi.Text(bar, "Ambiente", 15);
        ambLbl.VerticalAlignment = VerticalAlignment.Center;
        coinLitAmbientSlider = new HSlider
        {
            Name = "CECoinLitAmbient",
            MinValue = 0.15,
            MaxValue = 1.0,
            Step = 0.02,
            Value = 0.56,
            CustomMinimumSize = new(110, 40),
            TooltipText = "Escurece ou clareia o estúdio para destacar luzes e sombras."
        };
        coinLitAmbientSlider.ValueChanged += _ => SyncCoinLitPreview();
        bar.AddChild(coinLitAmbientSlider);

        coinLitNormalToggle = new CheckBox { Name = "CECoinLitNormals", Text = "Normal Map", ButtonPressed = true, CustomMinimumSize = new(0, 40) };
        coinLitNormalToggle.Toggled += _ => SyncCoinLitPreview();
        bar.AddChild(coinLitNormalToggle);

        coinLitShadowsToggle = new CheckBox { Name = "CECoinLitShadows", Text = "Sombras", ButtonPressed = true, CustomMinimumSize = new(0, 40) };
        coinLitShadowsToggle.Toggled += _ => SyncCoinLitPreview();
        bar.AddChild(coinLitShadowsToggle);

        coinLitRimToggle = new CheckBox { Name = "CECoinLitRim", Text = "Luz Borda", ButtonPressed = true, CustomMinimumSize = new(0, 40) };
        coinLitRimToggle.Toggled += _ => SyncCoinLitPreview();
        bar.AddChild(coinLitRimToggle);
    }

    private static void ConfigureStageFromAnimationMeta(
        CharacterLitPreviewStage stage,
        JsonObject? anim,
        bool previewOn,
        bool normalOn,
        bool shadowsOn,
        bool rimOn,
        float ambientBrightness)
    {
        var litMeta = anim?["lit"];
        bool animNormal = litMeta?["normal_map_enabled"]?.ToString() != "false";
        bool animShadows = litMeta?["cast_shadows"]?.ToString() != "false";
        float normalStrength = (float)CharacterAnimationProfile.Number(litMeta, "normal_strength", 1.35);
        float specStrength = (float)CharacterAnimationProfile.Number(litMeta, "specular_strength", 0.45);

        stage.PreviewEnabled = previewOn;
        stage.UseNormalMap = normalOn && animNormal;
        stage.NormalStrength = normalStrength;
        stage.SpecularStrength = specStrength;
        stage.CastShadows = shadowsOn && animShadows;
        stage.RimLightEnabled = rimOn;
        stage.AmbientBrightness = ambientBrightness;
    }

    private void SyncCoinLitPreview()
    {
        if (coinLitPreview is null || !IsInstanceValid(coinLitPreview) || !IsInstanceValid(coinCanvas)) return;
        var anim = ActiveAnimation;
        var fs = anim?["frames"] as JsonArray;
        string spritePath = "";
        if (fs is not null && fs.Count > 0)
        {
            int idx = Math.Clamp(coinSelectedFrame, 0, fs.Count - 1);
            spritePath = S(fs[idx]!, "sprite");
        }

        coinCanvas.AnimationData = anim;
        coinCanvas.FrameIndex = coinSelectedFrame;
        coinCanvas.TimeMs = coinTimeMs;
        coinCanvas.SelectedLightId = coinSelectedLight;

        ConfigureStageFromAnimationMeta(
            coinLitPreview,
            anim,
            previewOn: (coinLitToggle?.ButtonPressed ?? true) && sheetPage == 2,
            normalOn: coinLitNormalToggle?.ButtonPressed ?? true,
            shadowsOn: coinLitShadowsToggle?.ButtonPressed ?? true,
            rimOn: coinLitRimToggle?.ButtonPressed ?? true,
            ambientBrightness: (float)(coinLitAmbientSlider?.Value ?? 0.56));
        coinLitPreview.SetPreviewActive(sheetPage == 2);
        coinLitPreview.Sync(coinCanvas, anim, coinSelectedFrame, coinTimeMs, spritePath);
    }

    private CharacterDirectorData.SkillLight? TrySelectedCoinLight()
    {
        if (ActiveAnimation is not { } anim || string.IsNullOrEmpty(coinSelectedLight)) return null;
        return CharacterDirectorData.Lights(anim).FirstOrDefault(l => S(l.Layer, "id") == coinSelectedLight);
    }

    private CharacterDirectorData.SkillLight SelectedCoinLight() =>
        CharacterDirectorData.Lights(ActiveAnimation!).Single(l => S(l.Layer, "id") == coinSelectedLight);

    private void SelectCoinLight(string id)
    {
        coinPlaying = false;
        coinSelectedLight = id;
        coinSelectedGhost = "";
        coinSelectedEvent = "";
        if (ActiveAnimation is { } anim && CharacterDirectorData.Lights(anim).FirstOrDefault(l => S(l.Layer, "id") == id) is { } found)
        {
            coinSelectedFrame = Math.Clamp(found.FrameIndex, 0, Math.Max(0, anim["frames"]!.AsArray().Count - 1));
            string scope = S(found.Layer, "scope", "frame");
            coinTimeMs = scope == "range"
                ? found.Start + 1.0
                : CharacterAnimationProfile.FrameStart(anim, coinSelectedFrame);
        }
        RefreshCoinAnimationPreview();
        RefreshCoinFrameInspector();
        RefreshCoinPlaybackSummary();
    }

    private static JsonObject CreateLightForFrame(JsonObject frame, string presetId, Texture2D? frameTex, Vector2? customPixel = null)
    {
        double texW = Math.Max(1.0, frameTex?.GetWidth() ?? 512);
        double texH = Math.Max(1.0, frameTex?.GetHeight() ?? 512);
        double px = customPixel?.X ?? CharacterAnimationProfile.Number(frame["contacts"]?["offense"], "x", texW * 0.55);
        double py = customPixel?.Y ?? CharacterAnimationProfile.Number(frame["contacts"]?["offense"], "y", texH * 0.45);
        double frameDur = CharacterAnimationProfile.Number(frame, "duration_ms", 120);
        var light = SkillLightDefinition.Create(presetId, px, py, frameDur, texW, texH);
        frame["lights"] ??= new JsonArray();
        frame["lights"]!.AsArray().Add(light);
        return light;
    }

    private void AddPresetCoinLight(string presetId, Vector2? customPixel = null)
    {
        if (ActiveAnimation?["frames"] is not JsonArray fs || fs.Count == 0)
        {
            Report("Adicione sprites à moeda antes de criar luzes.", true);
            return;
        }
        CoinEdit(() =>
        {
            var anim = EditableCoinAnimation();
            var frame = anim["frames"]![coinSelectedFrame]!.AsObject();
            var light = CreateLightForFrame(frame, presetId, coinCanvas.Frame, customPixel);
            coinSelectedLight = S(light, "id");
            coinSelectedGhost = "";
            coinSelectedEvent = "";
            string scope = S(light, "scope", "frame");
            coinTimeMs = CharacterAnimationProfile.FrameStart(anim, coinSelectedFrame) + (scope == "range" ? 1.0 : 0.0);
        });
        Report("Luz Lit adicionada ao frame " + (coinSelectedFrame + 1) + ". Arraste os círculos sobre o sprite para reposicionar.");
    }

    private void HandleCanvasLightDragged(string lightId, string handle, Vector2 pixel, bool commit)
    {
        if (ActiveAnimation is not { } anim) return;
        coinLightDragBeforeJson ??= doc.ToJsonString();

        void ApplyCoord(JsonObject target)
        {
            if (handle == "end") { target["end_x"] = Math.Round(pixel.X, 1); target["end_y"] = Math.Round(pixel.Y, 1); }
            else { target["x"] = Math.Round(pixel.X, 1); target["y"] = Math.Round(pixel.Y, 1); }
        }

        if (!commit)
        {
            var item = CharacterDirectorData.Lights(anim).FirstOrDefault(x => S(x.Layer, "id") == lightId);
            if (item is null) return;
            ApplyCoord(item.Layer);
            SyncCoinLitPreview();
            coinCanvas.QueueRedraw();
            return;
        }

        string before = coinLightDragBeforeJson!;
        coinLightDragBeforeJson = null;
        doc = JsonNode.Parse(before)!.AsObject();
        CoinEdit(() =>
        {
            var editable = EditableCoinAnimation();
            var item = CharacterDirectorData.Lights(editable).Single(x => S(x.Layer, "id") == lightId);
            ApplyCoord(item.Layer);
        });
    }

    private void HandleCanvasSpotAngleDragged(string lightId, float angleDeg, bool commit)
    {
        if (ActiveAnimation is not { } anim) return;
        coinLightDragBeforeJson ??= doc.ToJsonString();

        if (!commit)
        {
            var item = CharacterDirectorData.Lights(anim).FirstOrDefault(x => S(x.Layer, "id") == lightId);
            if (item is null) return;
            item.Layer["angle_deg"] = Math.Round(angleDeg, 1);
            SyncCoinLitPreview();
            coinCanvas.QueueRedraw();
            return;
        }

        string before = coinLightDragBeforeJson!;
        coinLightDragBeforeJson = null;
        doc = JsonNode.Parse(before)!.AsObject();
        CoinEdit(() =>
        {
            var editable = EditableCoinAnimation();
            var item = CharacterDirectorData.Lights(editable).Single(x => S(x.Layer, "id") == lightId);
            item.Layer["angle_deg"] = Math.Round(angleDeg, 1);
        });
    }

    private void HandleTimelineLightChanged(string lightId, double startMs, double durationMs)
    {
        CoinEdit(() =>
        {
            var anim = EditableCoinAnimation();
            var item = CharacterDirectorData.Lights(anim).Single(x => S(x.Layer, "id") == lightId);
            double frameStart = CharacterAnimationProfile.FrameStart(anim, item.FrameIndex);
            item.Layer["scope"] = "range";
            item.Layer["start_offset_ms"] = Math.Round(startMs - frameStart);
            item.Layer["duration_ms"] = Math.Clamp(Math.Round(durationMs), 1, 120000);
            coinSelectedLight = lightId;
            coinTimeMs = Math.Max(0, startMs + 1.0);
        });
    }

    private SpinBox LitInspectorNumber(Node parent, string label, double value, double min, double max, double step, Action<double> write, Func<bool> isFilling, Action<bool, Action> applyEdit, Action? rebuildUi, string name)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        var caption = StudioWorkbenchUi.Text(row, label, 15);
        caption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var spin = new SpinBox { Name = name, MinValue = min, MaxValue = max, Step = step, Value = value, CustomMinimumSize = new(118, 40) };
        row.AddChild(spin);
        spin.ValueChanged += v =>
        {
            if (!isFilling()) applyEdit(false, () => write(v));
        };
        spin.GetLineEdit().TextSubmitted += _ =>
        {
            if (rebuildUi is not null) Callable.From(rebuildUi).CallDeferred();
        };
        return spin;
    }

    private OptionButton LitInspectorOption(Node parent, string label, (string Value, string Text)[] options, string current, Action<string> write, Func<bool> isFilling, Action<bool, Action> applyEdit, string name)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        var cap = StudioWorkbenchUi.Text(row, label, 15);
        cap.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var opt = new OptionButton { Name = name, FitToLongestItem = false, ClipText = true, CustomMinimumSize = new(176, 40) };
        row.AddChild(opt);
        int selectedIdx = 0;
        for (int i = 0; i < options.Length; i++)
        {
            opt.AddItem(options[i].Text);
            if (options[i].Value == current) selectedIdx = i;
        }
        opt.Select(selectedIdx);
        opt.ItemSelected += i =>
        {
            if (!isFilling() && (int)i >= 0 && (int)i < options.Length)
                applyEdit(true, () => write(options[(int)i].Value));
        };
        return opt;
    }

    /// <summary>
    /// Shared Lit authoring panel body used in both the inline coin inspector and the Skill Animation Modal (`CEAnimationModal`).
    /// </summary>
    private void PopulateSkillLightInspectorBody(
        Control container,
        JsonObject anim,
        int selectedFrameIndex,
        Texture2D? frameTex,
        string selectedLightId,
        Func<bool> isFilling,
        Action<bool, Action> applyEdit,
        Action<string> addPreset,
        Action<string> selectLight,
        Action<string> deleteLight,
        Action<string> duplicateLight,
        Action? rebuildUi,
        string idPrefix)
    {
        StudioWorkbenchUi.Text(container, "Presets rápidos (1 clique no frame atual):", 15, true);
        var presetFlow = StudioWorkbenchUi.Flow(container);
        foreach (var (presetId, presetLabel) in SkillLightDefinition.Presets)
        {
            string pid = presetId;
            var pbtn = SheetButton(presetFlow, "+ " + presetLabel, () => addPreset(pid), idPrefix + "Preset_" + pid);
            pbtn.CustomMinimumSize = new(0, 40);
            pbtn.AddThemeFontSizeOverride("font_size", 16);
        }

        var clipLights = CharacterDirectorData.Lights(anim).ToArray();
        if (clipLights.Length == 0)
        {
            StudioWorkbenchUi.Text(container, $"Nenhuma luz neste clip (frame atual: {selectedFrameIndex + 1}). Clique em um preset acima.", 15, true);
        }
        else
        {
            StudioWorkbenchUi.Text(container, $"Luzes no clip ({clipLights.Length}) · clique para selecionar/arrastar:", 15, true);
            foreach (var item in clipLights)
            {
                string lid = S(item.Layer, "id");
                bool isSel = lid == selectedLightId;
                string lName = S(item.Layer, "name", "Luz");
                string lType = S(item.Layer, "type", "point").ToUpperInvariant();
                string lScope = S(item.Layer, "scope", "frame") == "range"
                    ? $"{CharacterAnimationProfile.Number(item.Layer, "duration_ms", 120):0}ms"
                    : $"f{item.FrameIndex + 1}";
                var row = new HBoxContainer();
                container.AddChild(row);
                var selBtn = SheetButton(row, (isSel ? "▶ " : "") + $"{lName} [{lType} · {lScope}]", () => selectLight(lid), idPrefix + "Select_" + lid, isSel);
                selBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                selBtn.CustomMinimumSize = new(0, 40);
                selBtn.AddThemeFontSizeOverride("font_size", 16);
                var delBtn = SheetButton(row, "×", () => deleteLight(lid), idPrefix + "Del_" + lid);
                delBtn.CustomMinimumSize = new(42, 40);
                delBtn.AddThemeFontSizeOverride("font_size", 18);
            }
        }

        var selectedItem = clipLights.FirstOrDefault(x => S(x.Layer, "id") == selectedLightId);
        if (selectedItem?.Layer is { } l)
        {
            container.AddChild(new HSeparator());
            string type = S(l, "type", "point");
            string scope = S(l, "scope", "frame");
            StudioWorkbenchUi.Heading(container, "EDITAR LUZ · " + S(l, "name", "LUZ").ToUpperInvariant(), 18);
            StudioWorkbenchUi.Text(container, $"Frame {selectedItem.FrameIndex + 1} · Arraste o círculo direto sobre o sprite ao lado!", 14, true);

            void SetLight(string key, JsonNode? value)
            {
                var found = CharacterDirectorData.Lights(anim).FirstOrDefault(x => S(x.Layer, "id") == selectedLightId);
                if (found?.Layer is null) return;
                found.Layer[key] = value;
            }

            LitInspectorOption(container, "Tipo", new[]
            {
                ("point", "Point (Radial)"),
                ("line", "Line (Corte / Feixe)"),
                ("spot", "Spot (Cone Direcional)")
            }, type, v => SetLight("type", v), isFilling, applyEdit, idPrefix + "Type");

            LitInspectorOption(container, "Modo Blend", new[]
            {
                ("add", "Aditiva (Brilho)"),
                ("subtract", "Subtrativa (Sombra)")
            }, S(l, "blend", "add"), v => SetLight("blend", v), isFilling, applyEdit, idPrefix + "Blend");

            LitInspectorOption(container, "Escopo Timeline", new[]
            {
                ("frame", "Apenas este frame"),
                ("range", "Intervalo (multi-frame)")
            }, scope, v =>
            {
                SetLight("scope", v);
                var cur = CharacterDirectorData.Lights(anim).FirstOrDefault(x => S(x.Layer, "id") == selectedLightId);
                if (v == "range" && cur?.Layer is not null && CharacterAnimationProfile.Number(cur.Layer, "duration_ms", 0) <= 1)
                    cur.Layer["duration_ms"] = CharacterAnimationProfile.Number(cur.Frame, "duration_ms", 120);
            }, isFilling, applyEdit, idPrefix + "Scope");

            LitInspectorOption(container, "Curva", new[]
            {
                ("constant", "Constante"),
                ("impact_pulse", "Pulso de Impacto"),
                ("fade_in", "Fade In"),
                ("fade_out", "Fade Out"),
                ("flash", "Flash Rápido")
            }, S(l, "curve", "constant"), v => SetLight("curve", v), isFilling, applyEdit, idPrefix + "Curve");

            LitInspectorOption(container, "Máscara (Alvo)", new[]
            {
                ("all", "Tudo (Arena + Lutadores)"),
                ("fighters", "Só Lutadores"),
                ("attacker", "Só Atacante"),
                ("target", "Só Alvo"),
                ("arena", "Só Arena")
            }, S(l, "mask", "all"), v => SetLight("mask", v), isFilling, applyEdit, idPrefix + "Mask");

            var colorRow = new HBoxContainer();
            container.AddChild(colorRow);
            var colorLbl = StudioWorkbenchUi.Text(colorRow, "Cor da luz", 15);
            colorLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var colorBtn = new ColorPickerButton
            {
                Name = idPrefix + "Color",
                Color = LitNodeFactory.ParseHex(S(l, "color", "#ffd98a"), Colors.White),
                CustomMinimumSize = new(118, 40)
            };
            colorRow.AddChild(colorBtn);
            colorBtn.ColorChanged += c => { if (!isFilling()) applyEdit(false, () => SetLight("color", "#" + c.ToHtml(false))); };

            LitInspectorNumber(container, "Energia", CharacterAnimationProfile.Number(l, "energy", 2.5), 0, 32, 0.1, v => SetLight("energy", Math.Round(v, 2)), isFilling, applyEdit, rebuildUi, idPrefix + "Energy");
            LitInspectorNumber(container, "Raio · px", CharacterAnimationProfile.Number(l, "radius", 240), 8, 4096, 4, v => SetLight("radius", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "Radius");
            LitInspectorNumber(container, "Altura 3D", CharacterAnimationProfile.Number(l, "height", 70), 1, 2048, 2, v => SetLight("height", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "Height");
            LitInspectorNumber(container, "Bloom impacto", CharacterAnimationProfile.Number(l, "bloom_boost", 0.35), 0, 4, 0.05, v => SetLight("bloom_boost", Math.Round(v, 2)), isFilling, applyEdit, rebuildUi, idPrefix + "Bloom");

            if (scope == "range")
            {
                LitInspectorNumber(container, "Offset início · ms", CharacterAnimationProfile.Number(l, "start_offset_ms", 0), -60000, 60000, 5, v => SetLight("start_offset_ms", Math.Round(v)), isFilling, applyEdit, rebuildUi, idPrefix + "StartOffset");
                LitInspectorNumber(container, "Duração · ms", CharacterAnimationProfile.Number(l, "duration_ms", 120), 10, 120000, 10, v => SetLight("duration_ms", Math.Round(v)), isFilling, applyEdit, rebuildUi, idPrefix + "Duration");
            }

            LitInspectorNumber(container, "X · px", CharacterAnimationProfile.Number(l, "x", frameTex?.GetWidth() * 0.5 ?? 256), -4096, 8192, 1, v => SetLight("x", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "X");
            LitInspectorNumber(container, "Y · px", CharacterAnimationProfile.Number(l, "y", frameTex?.GetHeight() * 0.5 ?? 256), -4096, 8192, 1, v => SetLight("y", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "Y");

            if (type == "line")
            {
                LitInspectorNumber(container, "Fim X · px", CharacterAnimationProfile.Number(l, "end_x", 320), -4096, 8192, 1, v => SetLight("end_x", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "EndX");
                LitInspectorNumber(container, "Fim Y · px", CharacterAnimationProfile.Number(l, "end_y", 256), -4096, 8192, 1, v => SetLight("end_y", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "EndY");
            }
            else if (type == "spot")
            {
                LitInspectorNumber(container, "Ângulo (°)", CharacterAnimationProfile.Number(l, "angle_deg", 0), -360, 360, 1, v => SetLight("angle_deg", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "Angle");
                LitInspectorNumber(container, "Meio-cone (°)", CharacterAnimationProfile.Number(l, "cone_deg", 42), 1, 89, 1, v => SetLight("cone_deg", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "Cone");
            }

            var shadowsCheck = new CheckBox
            {
                Name = idPrefix + "Shadows",
                Text = "Projetar sombras reais",
                ButtonPressed = l["shadows"]?.ToString() != "false",
                CustomMinimumSize = new(0, 40)
            };
            shadowsCheck.Toggled += v => { if (!isFilling()) applyEdit(false, () => SetLight("shadows", v)); };
            container.AddChild(shadowsCheck);

            LitInspectorNumber(container, "Suavidade sombra", CharacterAnimationProfile.Number(l, "shadow_softness", 28), 0, 256, 2, v => SetLight("shadow_softness", Math.Round(v, 1)), isFilling, applyEdit, rebuildUi, idPrefix + "Softness");

            var actions = StudioWorkbenchUi.Flow(container);
            var dupBtn = SheetButton(actions, "Duplicar luz", () => duplicateLight(selectedLightId), idPrefix + "Dup");
            dupBtn.CustomMinimumSize = new(0, 40); dupBtn.AddThemeFontSizeOverride("font_size", 16);
            var rmBtn = SheetButton(actions, "Remover luz", () => deleteLight(selectedLightId), idPrefix + "Rm");
            rmBtn.CustomMinimumSize = new(0, 40); rmBtn.AddThemeFontSizeOverride("font_size", 16);
            var doneBtn = SheetButton(actions, "Fechar luz", () => selectLight(""), idPrefix + "Back");
            doneBtn.CustomMinimumSize = new(0, 40); doneBtn.AddThemeFontSizeOverride("font_size", 16);
        }

        container.AddChild(new HSeparator());
        StudioWorkbenchUi.Text(container, "Material Lit dos sprites neste clip:", 15, true);
        anim["lit"] ??= new JsonObject();
        var litMeta = anim["lit"]!.AsObject();
        var matNorm = new CheckBox
        {
            Name = idPrefix + "AnimNormalMap",
            Text = "Normal Map automático neste clip",
            ButtonPressed = litMeta["normal_map_enabled"]?.ToString() != "false",
            CustomMinimumSize = new(0, 40)
        };
        matNorm.Toggled += v => { if (!isFilling()) applyEdit(false, () => { anim["lit"] ??= new JsonObject(); anim["lit"]!["normal_map_enabled"] = v; }); };
        container.AddChild(matNorm);

        LitInspectorNumber(container, "Força do relevo (Normal)", CharacterAnimationProfile.Number(litMeta, "normal_strength", 1.35), 0, 3, 0.05, v =>
        {
            anim["lit"] ??= new JsonObject();
            anim["lit"]!["normal_strength"] = Math.Round(v, 2);
        }, isFilling, applyEdit, rebuildUi, idPrefix + "AnimNormalStrength");

        LitInspectorNumber(container, "Brilho especular", CharacterAnimationProfile.Number(litMeta, "specular_strength", 0.45), 0, 1.5, 0.05, v =>
        {
            anim["lit"] ??= new JsonObject();
            anim["lit"]!["specular_strength"] = Math.Round(v, 2);
        }, isFilling, applyEdit, rebuildUi, idPrefix + "AnimSpecularStrength");

        var matShad = new CheckBox
        {
            Name = idPrefix + "AnimCastShadows",
            Text = "Projetar sombra do corpo (LightOccluder2D)",
            ButtonPressed = litMeta["cast_shadows"]?.ToString() != "false",
            CustomMinimumSize = new(0, 40)
        };
        matShad.Toggled += v => { if (!isFilling()) applyEdit(false, () => { anim["lit"] ??= new JsonObject(); anim["lit"]!["cast_shadows"] = v; }); };
        container.AddChild(matShad);
    }

    private void AppendCoinLightsAccordion(JsonObject anim)
    {
        var holder = new VBoxContainer();
        coinFrameInspector.AddChild(holder);
        var toggle = new Button
        {
            Name = "CEGroup_coin_lights",
            Text = (coinLightsOpen ? "▾  " : "▸  ") + "Iluminação Lit (Sprites & Skills)",
            ToggleMode = true,
            ButtonPressed = coinLightsOpen,
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new(0, 44)
        };
        IAPunkWorkshopTheme.StyleAccordion(toggle);
        holder.AddChild(toggle);
        var body = new VBoxContainer { Visible = coinLightsOpen };
        body.AddThemeConstantOverride("separation", 6);
        holder.AddChild(body);
        toggle.Toggled += v =>
        {
            coinLightsOpen = v;
            body.Visible = v;
            toggle.Text = (v ? "▾  " : "▸  ") + "Iluminação Lit (Sprites & Skills)";
        };

        PopulateSkillLightInspectorBody(
            body, anim, coinSelectedFrame, coinCanvas.Frame, coinSelectedLight,
            () => coinFilling,
            (refresh, act) => CoinEdit(() => { EditableCoinAnimation(); act(); }, refresh),
            pid => AddPresetCoinLight(pid),
            SelectCoinLight,
            lid => CoinEdit(() =>
            {
                EditableCoinAnimation();
                var found = CharacterDirectorData.Lights(ActiveAnimation!).FirstOrDefault(x => S(x.Layer, "id") == lid);
                if (found?.Frame["lights"] is JsonArray arr) arr.Remove(found.Layer);
                if (coinSelectedLight == lid) coinSelectedLight = "";
            }),
            lid => CoinEdit(() =>
            {
                EditableCoinAnimation();
                var src = CharacterDirectorData.Lights(ActiveAnimation!).FirstOrDefault(x => S(x.Layer, "id") == lid);
                if (src is null) return;
                var copy = src.Layer.DeepClone()!.AsObject();
                copy["id"] = CharacterAnimationProfile.NewId("light");
                copy["x"] = Math.Round(CharacterAnimationProfile.Number(copy, "x", 0) + 24, 1);
                copy["name"] = S(copy, "name", "Luz") + " (cópia)";
                src.Frame["lights"]!.AsArray().Add(copy);
                coinSelectedLight = S(copy, "id");
            }),
            RefreshCoinFrameInspector,
            "CEInlineLight");
    }

    private void BuildCoinLightInspector(JsonObject anim)
    {
        PopulateSkillLightInspectorBody(
            coinFrameInspector, anim, coinSelectedFrame, coinCanvas.Frame, coinSelectedLight,
            () => coinFilling,
            (refresh, act) => CoinEdit(() => { EditableCoinAnimation(); act(); }, refresh),
            pid => AddPresetCoinLight(pid),
            id => { if (string.IsNullOrEmpty(id)) { coinSelectedLight = ""; RefreshCoinAnimationPreview(); RefreshCoinFrameInspector(); } else SelectCoinLight(id); },
            lid => CoinEdit(() =>
            {
                EditableCoinAnimation();
                var found = CharacterDirectorData.Lights(ActiveAnimation!).FirstOrDefault(x => S(x.Layer, "id") == lid);
                if (found?.Frame["lights"] is JsonArray arr) arr.Remove(found.Layer);
                if (coinSelectedLight == lid) coinSelectedLight = "";
            }),
            lid => CoinEdit(() =>
            {
                EditableCoinAnimation();
                var src = CharacterDirectorData.Lights(ActiveAnimation!).FirstOrDefault(x => S(x.Layer, "id") == lid);
                if (src is null) return;
                var copy = src.Layer.DeepClone()!.AsObject();
                copy["id"] = CharacterAnimationProfile.NewId("light");
                copy["x"] = Math.Round(CharacterAnimationProfile.Number(copy, "x", 0) + 24, 1);
                copy["name"] = S(copy, "name", "Luz") + " (cópia)";
                src.Frame["lights"]!.AsArray().Add(copy);
                coinSelectedLight = S(copy, "id");
            }),
            RefreshCoinFrameInspector,
            "CECoinLight");

        if (coinSelectedLight.Length > 0) SyncCoinLitPreview();
    }
}
