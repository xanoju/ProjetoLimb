using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CharacterStudio
{
    private CharacterFrameCanvas coinCanvas = null!;
    private CharacterFramesTimeline coinTimeline = null!;
    private ScrollContainer coinTimelineScroll = null!;
    private Label coinEmptyHint = null!, coinEditorHeading = null!, coinClockLabel = null!, coinPlayStateLabel = null!, coinContactModeHint = null!;
    private Label? coinClipDurationLabel;
    private Button coinPlayButton = null!, coinUndoButton = null!, coinRedoButton = null!;
    private OptionButton coinSpeedPicker = null!;
    private CheckBox coinMirrorCheck = null!;
    private VBoxContainer coinFrameInspector = null!;
    private SpinBox? coinFrameDurationControl;
    private readonly Dictionary<string, (long Stamp, long Length, Texture2D Texture)> coinFullSprites = new();
    private readonly List<string> coinUndo = [], coinRedo = [];
    private int coinSelectedFrame;
    private double coinTimeMs, coinPlaybackRate = 1.0;
    private bool coinPlaying, coinFilling, coinContactsOpen = true;
    private double coinImpactShakeAge = 10;
    private int coinLastImpactFrame = -1;
    private string coinSelectedGhost = "", coinSelectedEvent = "", coinFittedAnimation = "";

    private void ResetCoinEditorSelection()
    {
        coinPlaying = false;
        coinSelectedFrame = 0;
        coinTimeMs = 0;
        coinSelectedGhost = "";
        coinSelectedLight = "";
        coinSelectedEvent = "";
        coinFittedAnimation = "";
        coinLightDragBeforeJson = null;
        if (IsInstanceValid(coinCanvas))
        {
            coinCanvas.ContactTool = "";
            coinCanvas.LightPlacementPreset = "";
        }
        coinTimeline?.CancelInteraction();
    }

    private void ClearCoinHistory()
    {
        coinUndo.Clear();
        coinRedo.Clear();
        ResetCoinEditorSelection();
    }

    private Texture2D? FullSprite(string resource)
    {
        if (!resource.StartsWith("res://", StringComparison.Ordinal)) return null;
        string full = ProjectSettings.GlobalizePath(resource);
        if (!File.Exists(full)) return null;
        var metadata = SpriteSourceMetadata.Read(resource);
        if (coinFullSprites.TryGetValue(resource, out var known) && known.Stamp == metadata.Modified && known.Length == metadata.Length)
            return known.Texture;
        using var image = Image.LoadFromFile(full);
        if (image is null || image.IsEmpty()) return null;
        var texture = ImageTexture.CreateFromImage(image);
        coinFullSprites[resource] = (metadata.Modified, metadata.Length, texture);
        return texture;
    }

    private JsonObject EditableCoinAnimation()
    {
        if (Skill is not { } skill || selectedCoin >= skill["coins"]!.AsArray().Count)
            throw new InvalidOperationException("Selecione uma skill e uma moeda válidas.");
        var coin = skill["coins"]![selectedCoin]!.AsObject();
        if (side == "destroyed") EnsureDestroyed(coin);
        if (side == "victory") EnsureVictory(coin);
        return CharacterAnimationProfile.Editable(doc, "coin", S(skill, "id"), selectedCoin, side);
    }

    private void OpenCoinAnimationModal() => OpenCoinAnimationModal(openLitPanel: false);
    private void OpenCoinAnimationModal(bool openLitPanel)
    {
        if (Skill is not { } skill || selectedCoin >= skill["coins"]!.AsArray().Count)
        {
            Report("Selecione uma skill e uma moeda válidas.", true);
            return;
        }
        var anim = EditableCoinAnimation();
        string caption = $"{KindLabel(S(skill, "type"))} · Moeda {selectedCoin + 1} · {FaceLabel}";
        OpenAnimation(anim, caption, "idle", isCoin: true, openLitPanel: openLitPanel);
    }

    private void CoinEdit(Action change, bool refreshInspector = true)
    {
        if (coinFilling) return;
        string before = doc.ToJsonString();
        int beforeFrame = coinSelectedFrame;
        try
        {
            coinPlaying = false;
            change();
            var errors = CharacterAnimationProfile.Validate(doc);
            if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
            if (doc.ToJsonString() != before)
            {
                coinUndo.Add(before);
                coinRedo.Clear();
                Changed(false);
            }
            if (ActiveAnimation is { } anim && anim["frames"] is JsonArray fs && fs.Count > 0)
            {
                coinSelectedFrame = Math.Clamp(coinSelectedFrame, 0, fs.Count - 1);
                coinTimeMs = CharacterAnimationProfile.FrameStart(anim, coinSelectedFrame);
            }
            else
            {
                coinSelectedFrame = 0;
                coinTimeMs = 0;
            }
            RefreshCoinStripThumbnails();
            RefreshCoinAnimationPreview();
            if (refreshInspector) RefreshCoinFrameInspector();
            RefreshCoinPlaybackSummary();
        }
        catch (Exception e)
        {
            doc = JsonNode.Parse(before)!.AsObject();
            coinSelectedFrame = beforeFrame;
            Report(e.Message, true);
            RefreshSkillFrames();
        }
    }

    private void CoinHistory(bool redo)
    {
        coinTimeline.CancelInteraction();
        var from = redo ? coinRedo : coinUndo;
        var to = redo ? coinUndo : coinRedo;
        if (from.Count == 0) return;
        to.Add(doc.ToJsonString());
        doc = JsonNode.Parse(from[^1])!.AsObject();
        from.RemoveAt(from.Count - 1);
        coinSelectedGhost = coinSelectedLight = coinSelectedEvent = "";
        coinPlaying = false;
        coinFittedAnimation = "";
        coinLightDragBeforeJson = null;
        dirty = true;
        RefreshSkill();
        RefreshCards();
        Report(redo ? "Alteração refeita na moeda." : "Alteração desfeita na moeda.");
    }

    private void BuildEmbeddedCoinAnimationStudio(VBoxContainer page)
    {
        var header = StudioWorkbenchUi.Flow(page);
        coinEditorHeading = StudioWorkbenchUi.Banner(header, "ANIMAÇÃO E CONTATOS DA MOEDA", 19);
        coinEditorHeading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        coinMirrorCheck = new CheckBox { Name = "CECoinMirror", Text = "Espelhar", CustomMinimumSize = new(0, 44) };
        header.AddChild(coinMirrorCheck);
        coinMirrorCheck.Toggled += v =>
        {
            coinCanvas.Mirror = v;
            coinCanvas.QueueRedraw();
        };
        coinUndoButton = SheetButton(header, "↶", () => CoinHistory(false), "CECoinUndo");
        coinUndoButton.TooltipText = "Desfazer edição na animação da moeda.";
        coinRedoButton = SheetButton(header, "↷", () => CoinHistory(true), "CECoinRedo");
        coinRedoButton.TooltipText = "Refazer edição na animação da moeda.";

        var canvasPanel = StudioWorkbenchUi.Panel(page, "CECoinCanvasPanel", IAPunkTile.Clash, 8);
        canvasPanel.CustomMinimumSize = new(0, 236);
        var canvasHost = new Control { Name = "CECoinCanvasHost", ClipContents = true, CustomMinimumSize = new(360, 220), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        canvasPanel.AddChild(canvasHost);
        coinLitPreview = new CharacterLitPreviewStage { Name = "CECoinLitPreview" };
        canvasHost.AddChild(coinLitPreview);
        coinCanvas = new CharacterFrameCanvas
        {
            Name = "CECoinCanvas",
            CustomMinimumSize = new(360, 220),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Tool = "view",
            ShowContacts = true
        };
        canvasHost.AddChild(coinCanvas);
        coinCanvas.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        coinCanvas.ContactPlaced += PlaceCoinContact;
        coinCanvas.LightSelected += SelectCoinLight;
        coinCanvas.LightDragged += HandleCanvasLightDragged;
        coinCanvas.SpotAngleDragged += HandleCanvasSpotAngleDragged;
        coinCanvas.LightPlaceRequested += (preset, px) => AddPresetCoinLight(preset, px);

        coinEmptyHint = new Label
        {
            Name = "CECoinEmptyHint",
            Text = "Moeda sem sprites nesta variante.\nClique em '+ Sprites (PNG)' ou '+ Da biblioteca' abaixo para montar os frames.",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore
        };
        coinEmptyHint.AddThemeFontSizeOverride("font_size", 17);
        coinEmptyHint.AddThemeColorOverride("font_color", Dim);
        canvasHost.AddChild(coinEmptyHint);
        coinEmptyHint.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var playback = StudioWorkbenchUi.Flow(page);
        SheetButton(playback, "|◀", () => SelectCoinFrame(0), "CECoinRestart").TooltipText = "Primeiro frame.";
        SheetButton(playback, "◀|", () => StepCoinFrame(-1), "CECoinPrevFrame").TooltipText = "Frame anterior.";
        coinPlayButton = SheetButton(playback, "▶ Reproduzir", ToggleCoinPlayback, "CECoinPlay", true);
        coinPlayButton.TooltipText = "Executar ou pausar os frames desta moeda.";
        SheetButton(playback, "|▶", () => StepCoinFrame(1), "CECoinNextFrame").TooltipText = "Próximo frame.";
        coinSpeedPicker = new OptionButton { Name = "CECoinPreviewSpeed", CustomMinimumSize = new(86, 44) };
        foreach (string rateLabel in new[] { "0,25×", "0,5×", "1×", "2×" }) coinSpeedPicker.AddItem(rateLabel);
        coinSpeedPicker.Select(2);
        playback.AddChild(coinSpeedPicker);
        coinSpeedPicker.ItemSelected += i => coinPlaybackRate = new[] { .25, .5, 1, 2 }[(int)i];
        coinClockLabel = StudioWorkbenchUi.Text(playback, "0 / 0 ms · 0 frames", 16);
        coinClockLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        coinPlayStateLabel = StudioWorkbenchUi.Text(playback, "PAUSADA", 15);
        coinPlayStateLabel.AddThemeStyleboxOverride("normal", IAPunkTheme.InkedWell(horizontal: 10, vertical: 4, border: 2));
        coinPlayStateLabel.AddThemeColorOverride("font_color", IAPunkTheme.Cyan);

        BuildCoinLitPreviewToolbar(page);

        var frameTools = StudioWorkbenchUi.Flow(page);
        SheetButton(frameTools, "+ Sprites (PNG)", AddCoinPngFrames, "CECoinAddPngs");
        IAPunkWorkshopTheme.Emphasize((Button)frameTools.GetChild(frameTools.GetChildCount() - 1), IAPunkTile.Player);
        SheetButton(frameTools, "+ Da biblioteca", () => OpenCoinLibrarySprites(false), "CECoinAddLibrary");
        var pasteFromCoinBtn = SheetButton(frameTools, "Colar de outra moeda", () => OpenPasteFromOtherCoinModal(EditableCoinAnimation, RefreshSkillFrames, useCoinEdit: true), "CECoinPasteFromCoin");
        pasteFromCoinBtn.TooltipText = "Colar o grupo de sprites de outra moeda deste personagem como cópia independente.";
        SheetButton(frameTools, "Trocar PNG", ReplaceCoinFramePng, "CECoinReplacePng");
        SheetButton(frameTools, "Trocar da biblioteca", () => OpenCoinLibrarySprites(true), "CECoinReplaceLibrary");
        SheetButton(frameTools, "Duplicar frame", () =>
        {
            if (ActiveAnimation?["frames"] is not JsonArray fs || fs.Count == 0) return;
            CoinEdit(() => coinSelectedFrame = CharacterAnimationProfile.Duplicate(EditableCoinAnimation(), coinSelectedFrame));
        }, "CECoinDuplicateFrame");
        SheetButton(frameTools, "Remover frame", () =>
        {
            if (ActiveAnimation?["frames"] is not JsonArray fs || fs.Count == 0) return;
            CoinEdit(() =>
            {
                CharacterAnimationProfile.Remove(EditableCoinAnimation(), coinSelectedFrame);
                coinSelectedFrame = Math.Clamp(coinSelectedFrame, 0, Math.Max(0, ActiveAnimation!["frames"]!.AsArray().Count - 1));
            });
        }, "CECoinRemoveFrame");
        SheetButton(frameTools, "+ Fantasma", AddCoinGhost, "CECoinAddGhost");
        SheetButton(frameTools, "+ Luz Lit", () => AddPresetCoinLight("impact_flash"), "CECoinAddLight");
        IAPunkWorkshopTheme.Emphasize((Button)frameTools.GetChild(frameTools.GetChildCount() - 1), IAPunkTile.Clash);
        var zoom = new HSlider
        {
            Name = "CECoinTimelineZoom",
            MinValue = .05,
            MaxValue = 10,
            Step = .05,
            Value = 1,
            CustomMinimumSize = new(96, 40),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Zoom horizontal da timeline de frames."
        };
        frameTools.AddChild(zoom);
        zoom.ValueChanged += v =>
        {
            coinTimeline.Zoom = v;
            coinTimeline.QueueRedraw();
        };

        var timelinePanel = StudioWorkbenchUi.Panel(page, "CECoinTimelinePanel", IAPunkTile.Player, 8);
        coinTimelineScroll = new ScrollContainer
        {
            Name = "CECoinTimelineScroll",
            CustomMinimumSize = new(0, 196),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto
        };
        timelinePanel.AddChild(coinTimelineScroll);
        coinTimeline = new CharacterFramesTimeline
        {
            Name = "CECoinTimeline",
            Texture = FullSprite,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        coinTimelineScroll.AddChild(coinTimeline);
        coinTimelineScroll.Resized += () => coinTimeline.QueueRedraw();
        coinTimeline.FrameSelected += SelectCoinFrame;
        coinTimeline.FrameDurationPreview += PreviewCoinFrameDuration;
        coinTimeline.FrameDurationChanged += (i, ms) => CoinEdit(() => CharacterAnimationProfile.Duration(EditableCoinAnimation(), i, ms));
        coinTimeline.FrameMoved += (from, to) => CoinEdit(() =>
        {
            CharacterAnimationProfile.Move(EditableCoinAnimation(), from, to);
            coinSelectedFrame = to;
        });
        coinTimeline.GhostSelected += id =>
        {
            coinSelectedGhost = id;
            coinSelectedLight = "";
            coinSelectedEvent = "";
            RefreshCoinFrameInspector();
            RefreshCoinAnimationPreview();
        };
        coinTimeline.GhostChanged += (id, start, length) => CoinEdit(() =>
        {
            var anim = EditableCoinAnimation();
            var item = CharacterDirectorData.Ghosts(anim).Single(x => S(x.Layer, "id") == id);
            item.Layer["start_offset_ms"] = start - (item.Start - CharacterAnimationProfile.Number(item.Layer, "start_offset_ms", 0));
            item.Layer["duration_ms"] = Math.Round(length);
        });
        coinTimeline.LightSelected += SelectCoinLight;
        coinTimeline.LightChanged += HandleTimelineLightChanged;
        coinTimeline.EventSelected += id =>
        {
            coinSelectedEvent = id;
            coinSelectedGhost = "";
            coinSelectedLight = "";
            RefreshCoinFrameInspector();
        };
        coinTimeline.EventMoved += (id, at) => CoinEdit(() => CharacterAnimationProfile.SetEvent(EditableCoinAnimation(), id, at));
    }

    private void SelectCoinFrame(int index)
    {
        coinPlaying = false;
        if (ActiveAnimation is not { } anim || anim["frames"] is not JsonArray fs || fs.Count == 0)
        {
            coinSelectedFrame = 0;
            coinTimeMs = 0;
            RefreshCoinAnimationPreview();
            RefreshCoinFrameInspector();
            RefreshCoinPlaybackSummary();
            return;
        }
        coinSelectedFrame = Math.Clamp(index, 0, fs.Count - 1);
        coinTimeMs = CharacterAnimationProfile.FrameStart(anim, coinSelectedFrame);
        coinSelectedGhost = "";
        coinSelectedEvent = "";
        if (coinSelectedLight.Length > 0 && TrySelectedCoinLight() is { } selLight && S(selLight.Layer, "scope", "frame") == "frame" && selLight.FrameIndex != coinSelectedFrame)
            coinSelectedLight = "";
        RefreshCoinAnimationPreview();
        RefreshCoinFrameInspector();
        RefreshCoinPlaybackSummary();
    }

    private void StepCoinFrame(int delta)
    {
        if (ActiveAnimation?["frames"] is not JsonArray fs || fs.Count == 0) return;
        SelectCoinFrame(Math.Clamp(coinSelectedFrame + delta, 0, fs.Count - 1));
    }

    private void ToggleCoinPlayback()
    {
        if (ActiveAnimation is not { } anim || anim["frames"] is not JsonArray fs || fs.Count == 0)
        {
            Report("Adicione sprites à moeda antes de reproduzir.", true);
            return;
        }
        coinPlaying = !coinPlaying;
        if (coinPlaying && coinTimeMs >= CharacterAnimationProfile.Milliseconds(anim) - 1)
        {
            coinTimeMs = 0;
            coinSelectedFrame = 0;
        }
        RefreshCoinPlaybackSummary();
    }

    private void ProcessCoinAnimationPreview(double delta)
    {
        if (sheetPage != 2 || !IsInstanceValid(coinCanvas)) return;
        if (coinImpactShakeAge < 0.24 && IsInstanceValid(coinCanvas))
        {
            coinImpactShakeAge += delta;
            if (coinImpactShakeAge >= 0.24)
            {
                coinCanvas.ShakeOffset = Vector2.Zero;
            }
            else
            {
                float t = (float)Math.Clamp(coinImpactShakeAge / 0.24, 0, 1);
                float decay = (1 - t) * (1 - t);
                float age = (float)coinImpactShakeAge;
                coinCanvas.ShakeOffset = new Vector2(MathF.Sin(age * 92f + 1.1f) * 14f * decay, MathF.Cos(age * 127f) * 9f * decay);
            }
            SyncCoinLitPreview();
            coinCanvas.QueueRedraw();
        }
        if (!coinPlaying) return;
        if (ActiveAnimation is not { } anim || anim["frames"] is not JsonArray fs || fs.Count == 0)
        {
            coinPlaying = false;
            RefreshCoinPlaybackSummary();
            return;
        }
        double duration = Math.Max(1, CharacterAnimationProfile.Milliseconds(anim));
        coinTimeMs += delta * 1000 * coinPlaybackRate;
        if (coinTimeMs >= duration)
        {
            bool loop = CharacterAnimationProfile.Text(anim["director"], "loop", "false") == "true";
            if (loop) { coinTimeMs %= duration; coinLastImpactFrame = -1; }
            else
            {
                coinTimeMs = duration;
                coinPlaying = false;
                coinLastImpactFrame = -1;
            }
        }
        int frame = CharacterAnimationProfile.FrameAt(anim, coinTimeMs);
        bool isImpact = CharacterAnimationProfile.HasImpactFrame(anim, frame);
        if (isImpact && coinLastImpactFrame != frame)
        {
            coinLastImpactFrame = frame;
            coinImpactShakeAge = 0;
        }
        else if (!isImpact) coinLastImpactFrame = -1;
        if (frame != coinSelectedFrame)
        {
            coinSelectedFrame = frame;
            RefreshCoinAnimationPreview();
        }
        else RefreshCoinGhostPreview();
        SyncCoinLitPreview();
        coinTimeline.CursorMs = coinTimeMs;
        coinTimeline.QueueRedraw();
        RefreshCoinPlaybackSummary();
    }

    private void PreviewCoinFrameDuration(int index, int milliseconds)
    {
        if (index == coinSelectedFrame && IsInstanceValid(coinFrameDurationControl))
            coinFrameDurationControl!.SetValueNoSignal(milliseconds);
        if (IsInstanceValid(coinClipDurationLabel))
            coinClipDurationLabel!.Text = $"Clip: {coinTimeline.DisplayDurationMs:0} ms · alterar este frame preserva os demais.";
        if (IsInstanceValid(coinClockLabel) && ActiveAnimation?["frames"] is JsonArray fs)
            coinClockLabel.Text = $"{coinTimeMs:0} / {coinTimeline.DisplayDurationMs:0} ms · frame {coinSelectedFrame + 1}/{fs.Count}";
    }

    private void RefreshCoinAnimationEditor()
    {
        if (doc is null) return;
        RefreshCoinStripThumbnails();
        if (!IsInstanceValid(coinCanvas)) return;
        if (IsInstanceValid(coinEditorHeading))
            coinEditorHeading.Text = Skill is null ? "ANIMAÇÃO E CONTATOS DA MOEDA" : $"ANIMAÇÃO · {KindLabel(S(Skill, "type")).ToUpperInvariant()} · MOEDA {selectedCoin + 1} · {FaceLabel}";
        if (IsInstanceValid(coinContactModeHint))
        {
            bool isDefeat = side == "destroyed";
            coinContactModeHint.Text = isDefeat
                ? "DERROTA / DEFESA: marque o ponto VERMELHO (receptor) onde o golpe inimigo acerta."
                : "ATAQUE / VITÓRIA: marque o ponto AMARELO (ofensivo) onde este frame acerta o inimigo.";
            coinContactModeHint.AddThemeColorOverride("font_color", new Color(isDefeat ? "ff8b99" : "ffdc6a"));
        }
        RefreshCoinAnimationPreview();
        RefreshCoinFrameInspector();
        RefreshCoinPlaybackSummary();
    }

    private void RefreshCoinStripThumbnails()
    {
        if (Skill is not { } skill) return;
        var coins = skill["coins"]!.AsArray();
        for (int i = 0; i < coins.Count; i++)
        {
            if (skillStrip.FindChild("CECoinThumbnail" + i, true, false) is not Button btn) continue;
            var clip = FindAnimation(S(coins[i]!, side));
            var fs = clip?["frames"] as JsonArray;
            int count = fs?.Count ?? 0;
            double ms = clip is null ? 0 : CharacterAnimationProfile.Milliseconds(clip);
            if (btn.GetNodeOrNull<Label>("CoinMetaLabel") is { } meta)
                meta.Text = count > 0 ? $"{count}f · {ms:0} ms" : "Sem sprites";
        }
    }

    private void RefreshCoinAnimationPreview()
    {
        if (!IsInstanceValid(coinCanvas) || !IsInstanceValid(coinTimeline)) return;
        var anim = ActiveAnimation;
        var fs = anim?["frames"] as JsonArray;
        if (anim is null || fs is null || fs.Count == 0)
        {
            coinCanvas.Frame = null;
            coinCanvas.FrameData = null;
            coinCanvas.GhostLayers.Clear();
            coinCanvas.QueueRedraw();
            coinEmptyHint.Visible = true;
            coinTimeline.Animation = anim;
            coinTimeline.SelectedFrame = 0;
            coinTimeline.SelectedGhost = "";
            coinTimeline.CursorMs = 0;
            coinTimeline.QueueRedraw();
            return;
        }
        coinSelectedFrame = Math.Clamp(coinSelectedFrame, 0, fs.Count - 1);
        var frame = fs[coinSelectedFrame]!.AsObject();
        string sprite = S(frame, "sprite");
        var tex = FullSprite(sprite);
        coinCanvas.FitArea = CharacterFrameCanvas.SingleFrameFitArea(sprite);
        coinCanvas.Frame = tex;
        coinCanvas.FrameData = frame;
        if (tex is not null)
        {
            var origin = CharacterAnimationProfile.Origin(anim, frame);
            coinCanvas.Pivot = tex.GetSize() * new Vector2((float)origin.X, (float)origin.Y);
        }
        else coinCanvas.Pivot = null;
        coinEmptyHint.Visible = tex is null;
        coinTimeline.Animation = anim;
        coinTimeline.SelectedFrame = coinSelectedFrame;
        coinTimeline.SelectedGhost = coinSelectedGhost;
        coinTimeline.SelectedLight = coinSelectedLight;
        coinTimeline.CursorMs = coinTimeMs;
        coinTimeline.QueueRedraw();
        RefreshCoinGhostPreview();
        SyncCoinLitPreview();
        coinCanvas.QueueRedraw();
    }

    private void RefreshCoinGhostPreview()
    {
        if (!IsInstanceValid(coinCanvas)) return;
        coinCanvas.GhostLayers.Clear();
        if (ActiveAnimation is { } anim && anim["frames"] is JsonArray fs && fs.Count > 0 && coinCanvas.Frame is not null)
        {
            var size = coinCanvas.Frame.GetSize();
            var origin = coinCanvas.Pivot ?? size / 2;
            foreach (var item in CharacterDirectorData.Ghosts(anim))
            {
                double length = CharacterAnimationProfile.Number(item.Layer, "duration_ms", CharacterAnimationProfile.Number(item.Frame, "duration_ms", 120));
                if (coinTimeMs < item.Start || coinTimeMs >= item.Start + length) continue;
                string gSprite = S(item.Layer, "sprite");
                if (FullSprite(gSprite) is not { } tex) continue;
                var info = SpriteSourceMetadata.Read(gSprite);
                coinCanvas.GhostLayers.Add(AfterimageDrawing.Layer(item.Layer, tex, new(info.Used.Position, info.Used.Size), size, origin, S(item.Layer, "id") == coinSelectedGhost));
            }
        }
        coinCanvas.QueueRedraw();
    }

    private void RefreshCoinPlaybackSummary()
    {
        if (!IsInstanceValid(coinClockLabel) || doc is null) return;
        var anim = ActiveAnimation;
        int count = anim?["frames"]?.AsArray().Count ?? 0;
        double total = anim is null ? 0 : CharacterAnimationProfile.Milliseconds(anim);
        coinClockLabel.Text = count == 0 ? "0 / 0 ms · sem frames" : $"{coinTimeMs:0} / {total:0} ms · frame {coinSelectedFrame + 1}/{count}";
        coinPlayStateLabel.Text = coinPlaying ? "RODANDO" : "PAUSADA";
        coinPlayButton.Text = coinPlaying ? "Ⅱ Pausar" : "▶ Reproduzir";
        coinUndoButton.Disabled = coinUndo.Count == 0;
        coinRedoButton.Disabled = coinRedo.Count == 0;
    }

    private void AddCoinPngFrames() => ChoosePngs("Adicionar sprites PNG à moeda · na ordem de execução", files =>
    {
        if (files.Length == 0) return;
        var created = files.Select(source => new JsonObject
        {
            ["sprite"] = CopySprite(source),
            ["duration_ms"] = 120
        }).ToArray();
        CoinEdit(() =>
        {
            var anim = EditableCoinAnimation();
            var fs = anim["frames"]!.AsArray();
            int insertAt = fs.Count == 0 ? 0 : coinSelectedFrame + 1;
            CharacterAnimationProfile.Insert(anim, insertAt, created);
            coinSelectedFrame = insertAt;
            coinFittedAnimation = "";
        });
    });

    private void ReplaceCoinFramePng()
    {
        if (ActiveAnimation?["frames"] is not JsonArray fs || fs.Count == 0)
        {
            AddCoinPngFrames();
            return;
        }
        ChoosePngs("Substituir PNG do frame selecionado", files =>
        {
            if (files.Length == 0) return;
            string path = CopySprite(files[0]);
            CoinEdit(() =>
            {
                var anim = EditableCoinAnimation();
                var current = anim["frames"]![coinSelectedFrame]!.AsObject();
                var replacement = current.DeepClone().AsObject();
                replacement["sprite"] = path;
                CharacterAnimationProfile.Replace(anim, coinSelectedFrame, replacement);
                coinFittedAnimation = "";
            });
        }, multiple: false);
    }

    private void PlaceCoinContact(string kind, Vector2 point)
    {
        if (ActiveAnimation?["frames"] is not JsonArray fs || fs.Count == 0) return;
        CoinEdit(() =>
        {
            var frame = EditableCoinAnimation()["frames"]![coinSelectedFrame]!;
            frame["contacts"] ??= new JsonObject();
            frame["contacts"]![kind] = new JsonObject
            {
                ["x"] = Math.Round(point.X, 1),
                ["y"] = Math.Round(point.Y, 1),
                ["radius"] = CharacterAnimationProfile.Number(frame["contacts"]?[kind], "radius", 8)
            };
        });
        Report((kind == "offense" ? "Ponto amarelo (ataque)" : "Ponto vermelho (receptor)") + $" salvo no frame {coinSelectedFrame + 1}.");
    }

    private void AddCoinGhost()
    {
        if (ActiveAnimation?["frames"] is not JsonArray fs || fs.Count == 0) return;
        CoinEdit(() =>
        {
            var anim = EditableCoinAnimation();
            var frame = anim["frames"]![coinSelectedFrame]!.AsObject();
            string sprite = S(frame, "sprite");
            if (!sprite.StartsWith("res://", StringComparison.Ordinal) || !File.Exists(ProjectSettings.GlobalizePath(sprite)))
                throw new InvalidDataException("Defina um sprite PNG válido no frame antes de adicionar um fantasma.");
            var info = SpriteSourceMetadata.Read(sprite);
            var origin = CharacterAnimationProfile.Origin(anim, frame);
            var ghost = AfterimageDefinition.Create(sprite, coinSelectedFrame + 1, info.Width, info.Height, origin.X, origin.Y);
            ghost["duration_ms"] = CharacterAnimationProfile.Number(frame, "duration_ms", 120);
            ghost["start_offset_ms"] = 0;
            frame["ghosts"] ??= new JsonArray();
            frame["ghosts"]!.AsArray().Add(ghost);
            coinSelectedGhost = S(ghost, "id");
            coinSelectedEvent = "";
        });
    }

    private CharacterDirectorData.Ghost SelectedCoinGhost() =>
        CharacterDirectorData.Ghosts(ActiveAnimation!).Single(g => S(g.Layer, "id") == coinSelectedGhost);

    private SpinBox CoinInspectorNumber(Node parent, string label, double value, double min, double max, double step, Action<double> write, string name)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        var caption = StudioWorkbenchUi.Text(row, label, 16);
        caption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var spin = new SpinBox { Name = name, MinValue = min, MaxValue = max, Step = step, Value = value, CustomMinimumSize = new(116, 44) };
        row.AddChild(spin);
        spin.ValueChanged += v =>
        {
            if (!coinFilling) CoinEdit(() => write(v), false);
        };
        spin.GetLineEdit().TextSubmitted += _ => Callable.From(RefreshCoinFrameInspector).CallDeferred();
        return spin;
    }

    private void RefreshCoinFrameInspector()
    {
        if (!IsInstanceValid(coinFrameInspector)) return;
        bool was = coinFilling;
        coinFilling = true;
        coinFrameDurationControl = null;
        coinClipDurationLabel = null;
        ClearChildren(coinFrameInspector);
        try
        {
            var anim = ActiveAnimation;
            if (anim is null || anim["frames"] is not JsonArray fs || fs.Count == 0)
            {
                StudioWorkbenchUi.Text(coinFrameInspector, "Nenhum frame nesta moeda/variante. Use '+ Sprites (PNG)' ou 'Escolher animação pronta' para começar.", 17, true);
                return;
            }
            coinSelectedFrame = Math.Clamp(coinSelectedFrame, 0, fs.Count - 1);

            if (coinSelectedGhost.Length > 0 && CharacterDirectorData.Ghosts(anim).Any(g => S(g.Layer, "id") == coinSelectedGhost))
            {
                BuildCoinGhostInspector();
                return;
            }
            coinSelectedGhost = "";

            if (coinSelectedLight.Length > 0 && CharacterDirectorData.Lights(anim).Any(l => S(l.Layer, "id") == coinSelectedLight))
            {
                BuildCoinLightInspector(anim);
                return;
            }
            coinSelectedLight = "";

            if (coinSelectedEvent.Length > 0 && ChoreographySemantics.All.Any(e => e.Id == coinSelectedEvent))
            {
                var semantic = ChoreographySemantics.All.Single(e => e.Id == coinSelectedEvent);
                StudioWorkbenchUi.Heading(coinFrameInspector, semantic.Name.ToUpperInvariant(), 19);
                StudioWorkbenchUi.Text(coinFrameInspector, semantic.Meaning, 16, true);
                CoinInspectorNumber(coinFrameInspector, "Tempo · ms", CharacterAnimationProfile.EventTime(anim, coinSelectedEvent), 0, Math.Max(1, CharacterAnimationProfile.Milliseconds(anim) - 1), 1, v => CharacterAnimationProfile.SetEvent(EditableCoinAnimation(), coinSelectedEvent, v), "CEEventTime");
                SheetButton(coinFrameInspector, "Voltar ao frame", () => { coinSelectedEvent = ""; RefreshCoinFrameInspector(); }, "CEBackToFrame");
                return;
            }
            coinSelectedEvent = "";

            var frame = fs[coinSelectedFrame]!.AsObject();
            StudioWorkbenchUi.Heading(coinFrameInspector, $"FRAME {coinSelectedFrame + 1} / {fs.Count}", 20);
            var pathEdit = new LineEdit { Name = "CEFrameSpritePath", Text = S(frame, "sprite"), Editable = false, CustomMinimumSize = new(0, 44), TooltipText = S(frame, "sprite") };
            coinFrameInspector.AddChild(pathEdit);

            coinFrameDurationControl = CoinInspectorNumber(coinFrameInspector, "Duração · ms", CharacterAnimationProfile.Number(frame, "duration_ms", 120), 1, 120000, 1, v => CharacterAnimationProfile.Duration(EditableCoinAnimation(), coinSelectedFrame, (int)v), "CEFrameDuration");
            coinClipDurationLabel = StudioWorkbenchUi.Text(coinFrameInspector, $"Clip: {CharacterAnimationProfile.Milliseconds(anim):0} ms · alterar este frame preserva os demais.", 16, true);

            var impactsList = CharacterAnimationProfile.ImpactFrames(anim);
            bool hasImpactHere = impactsList.Contains(coinSelectedFrame);
            string impactText = hasImpactHere
                ? $"★ Remover impacto deste frame ({coinSelectedFrame + 1}/{fs.Count} · total {impactsList.Count})"
                : impactsList.Count > 0
                    ? $"★ Marcar impacto aqui também (atuais: {string.Join(", ", impactsList.Select(x => $"F{x + 1}"))})"
                    : "★ Vincular impacto a este frame";
            SheetButton(coinFrameInspector, impactText, () =>
            {
                bool added = false;
                CoinEdit(() =>
                {
                    var editable = EditableCoinAnimation();
                    added = CharacterAnimationProfile.ToggleImpactFrame(editable, coinSelectedFrame);
                });
                if (added)
                {
                    coinImpactShakeAge = 0;
                    coinLastImpactFrame = coinSelectedFrame;
                }
                else
                {
                    coinLastImpactFrame = -1;
                }
            }, "CEImpactHere");

            var contactHolder = new VBoxContainer();
            coinFrameInspector.AddChild(contactHolder);
            var contactToggle = new Button
            {
                Name = "CEGroup_coin_contacts",
                Text = (coinContactsOpen ? "▾  " : "▸  ") + "Contatos de colisão (PNG)",
                ToggleMode = true,
                ButtonPressed = coinContactsOpen,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new(0, 44)
            };
            IAPunkWorkshopTheme.StyleAccordion(contactToggle);
            contactHolder.AddChild(contactToggle);
            var contactBody = new VBoxContainer { Visible = coinContactsOpen };
            contactHolder.AddChild(contactBody);
            contactToggle.Toggled += v =>
            {
                coinContactsOpen = v;
                contactBody.Visible = v;
                contactToggle.Text = (v ? "▾  " : "▸  ") + "Contatos de colisão (PNG)";
            };

            var contactsOrder = side == "destroyed"
                ? new[] { ("receiver", "VERMELHO · ponto de derrota / dano", "ff455b"), ("offense", "AMARELO · ponto de ataque", "ffdc39") }
                : new[] { ("offense", "AMARELO · ponto de ataque", "ffdc39"), ("receiver", "VERMELHO · ponto de derrota / dano", "ff455b") };

            foreach (var (kind, title, hex) in contactsOrder)
            {
                string type = kind;
                bool activeTool = coinCanvas.ContactTool == type;
                Color tint = new Color(hex);
                var contactBtn = SheetButton(contactBody, (activeTool ? "● " : "") + title, () =>
                {
                    coinCanvas.ContactTool = type;
                    Report("Clique no frame ao lado para posicionar o marcador " + (type == "offense" ? "amarelo (ataque)." : "vermelho (receptor)."));
                    RefreshCoinFrameInspector();
                }, "CEContact_" + type);
                contactBtn.TooltipText = "Ativa o cursor de contato. Clique ou arraste sobre o sprite do frame.";
                contactBtn.SetMeta("iapunk_custom_tint", tint);
                contactBtn.AddThemeColorOverride("font_color", tint);
                if (activeTool)
                    contactBtn.AddThemeStyleboxOverride("normal", IAPunkTheme.InkedPlate(new Color(hex == "ffdc39" ? "3E3422" : "422229"), 12, 7, outline: tint));

                var contact = frame["contacts"]?[type];
                int texW = Math.Max(1, (int)(coinCanvas.Frame?.GetWidth() ?? 512));
                int texH = Math.Max(1, (int)(coinCanvas.Frame?.GetHeight() ?? 512));
                void SetContact(string key, double value)
                {
                    var f = EditableCoinAnimation()["frames"]![coinSelectedFrame]!;
                    f["contacts"] ??= new JsonObject();
                    f["contacts"]![type] ??= new JsonObject { ["x"] = texW / 2.0, ["y"] = texH / 2.0, ["radius"] = 8 };
                    f["contacts"]![type]![key] = value;
                }
                CoinInspectorNumber(contactBody, "X · px", CharacterAnimationProfile.Number(contact, "x", texW / 2.0), 0, texW, 1, v => SetContact("x", v), "CEContactX_" + type);
                CoinInspectorNumber(contactBody, "Y · px", CharacterAnimationProfile.Number(contact, "y", texH / 2.0), 0, texH, 1, v => SetContact("y", v), "CEContactY_" + type);
                CoinInspectorNumber(contactBody, "Raio · px", CharacterAnimationProfile.Number(contact, "radius", 8), 0, 2048, 1, v => SetContact("radius", v), "CEContactRadius_" + type);
                if (contact is not null)
                    SheetButton(contactBody, "Remover marcador " + (type == "offense" ? "amarelo" : "vermelho"), () => CoinEdit(() => EditableCoinAnimation()["frames"]![coinSelectedFrame]!["contacts"]!.AsObject().Remove(type)), "CERemoveContact_" + type);
            }

            var showContacts = new CheckBox { Name = "CEShowContacts", Text = "Mostrar marcadores", ButtonPressed = coinCanvas.ShowContacts, CustomMinimumSize = new(0, 44) };
            contactBody.AddChild(showContacts);
            showContacts.Toggled += v => { coinCanvas.ShowContacts = v; coinCanvas.QueueRedraw(); };
            SheetButton(contactBody, "Sair do modo contato", () => { coinCanvas.ContactTool = ""; RefreshCoinFrameInspector(); }, "CEContactSelect");

            var loop = new CheckBox { Name = "CECoinLoop", Text = "Loop da animação", ButtonPressed = CharacterAnimationProfile.Text(anim["director"], "loop", "false") == "true", CustomMinimumSize = new(0, 44) };
            coinFrameInspector.AddChild(loop);
            loop.Toggled += v => { if (!coinFilling) CoinEdit(() => CharacterAnimationProfile.Configure(EditableCoinAnimation())["loop"] = v, false); };
            var (curFrameScaleX, curFrameScaleY) = CharacterAnimationProfile.FrameScale(frame);
            CoinInspectorNumber(coinFrameInspector, "Escala X · Largura", curFrameScaleX, .25, 3, .05, v =>
            {
                var editable = EditableCoinAnimation()["frames"]![coinSelectedFrame]!.AsObject();
                var (_, sy) = CharacterAnimationProfile.FrameScale(editable);
                CharacterAnimationProfile.SetFrameScale(editable, (float)v, sy);
            }, "CECoinFrameScaleX");
            CoinInspectorNumber(coinFrameInspector, "Escala Y · Altura", curFrameScaleY, .25, 3, .05, v =>
            {
                var editable = EditableCoinAnimation()["frames"]![coinSelectedFrame]!.AsObject();
                var (sx, _) = CharacterAnimationProfile.FrameScale(editable);
                CharacterAnimationProfile.SetFrameScale(editable, sx, (float)v);
            }, "CECoinFrameScaleY");
            CoinInspectorNumber(coinFrameInspector, "Zoom da prévia", coinCanvas.Zoom, .25, 4, .05, v => { coinCanvas.Zoom = (float)v; SyncCoinLitPreview(); coinCanvas.QueueRedraw(); }, "CECoinCanvasZoom");

            AppendCoinLightsAccordion(anim);

            if (IsInstanceValid(sheetWorkbench)) AuthoringUiStyle.Apply(sheetWorkbench);
        }
        finally
        {
            coinFilling = was;
            if (IsInstanceValid(sheetWorkbench)) AuthoringUiStyle.Apply(sheetWorkbench);
        }
    }

    private void BuildCoinGhostInspector()
    {
        var item = SelectedCoinGhost();
        var g = item.Layer;
        StudioWorkbenchUi.Heading(coinFrameInspector, "FANTASMA / AFTERIMAGE", 19);
        void SetGhost(string key, double v) { EditableCoinAnimation(); SelectedCoinGhost().Layer[key] = v; }
        SheetButton(coinFrameInspector, "Trocar sprite de origem…", () => OpenCoinLibrarySprites(false, true), "CEGhostSource");
        foreach (var field in new[] { ("x", "X · px", -8192d, 8192d, 1d, 0d), ("y", "Y · px", -8192d, 8192d, 1d, 0d), ("sx", "Escala X", .05, 5d, .05, 1d), ("sy", "Escala Y", .05, 5d, .05, 1d), ("opacity", "Opacidade", 0d, 1d, .05, .35), ("order", "Ordem", -100d, 100d, 1d, -1d) })
        {
            var f = field;
            CoinInspectorNumber(coinFrameInspector, f.Item2, CharacterAnimationProfile.Number(g, f.Item1, f.Item6), f.Item3, f.Item4, f.Item5, v => SetGhost(f.Item1, v), "CEGhost_" + f.Item1);
        }
        CoinInspectorNumber(coinFrameInspector, "Início · ms", item.Start, 0, 120000, 1, v =>
        {
            var cur = SelectedCoinGhost();
            SetGhost("start_offset_ms", v - cur.Start + CharacterAnimationProfile.Number(cur.Layer, "start_offset_ms", 0));
        }, "CEGhostStart");
        CoinInspectorNumber(coinFrameInspector, "Duração · ms", CharacterAnimationProfile.Number(g, "duration_ms", 120), 1, 120000, 1, v => SetGhost("duration_ms", v), "CEGhostDuration");
        var tint = new ColorPickerButton { Name = "CEGhostTint", Color = new(S(g, "tint", "#ffffff")), CustomMinimumSize = new(0, 44) };
        coinFrameInspector.AddChild(tint);
        tint.ColorChanged += color => { if (!coinFilling) CoinEdit(() => { EditableCoinAnimation(); SelectedCoinGhost().Layer["tint"] = "#" + color.ToHtml(false); }, false); };
        SheetButton(coinFrameInspector, "Duplicar fantasma", () => CoinEdit(() =>
        {
            EditableCoinAnimation();
            var src = SelectedCoinGhost();
            var copy = src.Layer.DeepClone();
            copy!["id"] = Guid.NewGuid().ToString("N");
            src.Frame["ghosts"]!.AsArray().Add(copy);
            coinSelectedGhost = S(copy, "id");
        }), "CEDuplicateGhost");
        SheetButton(coinFrameInspector, "Remover fantasma", () => CoinEdit(() =>
        {
            EditableCoinAnimation();
            var src = SelectedCoinGhost();
            src.Frame["ghosts"]!.AsArray().Remove(src.Layer);
            coinSelectedGhost = "";
        }), "CERemoveGhost");
        SheetButton(coinFrameInspector, "Voltar ao frame", () => { coinSelectedGhost = ""; RefreshCoinFrameInspector(); }, "CEGhostBack");
    }

    private void OpenCoinLibrarySprites(bool replace, bool ghostSource = false)
    {
        var readyRoot = Path.Combine(GameRoot, "Animations/Ready");
        var ready = Directory.Exists(readyRoot)
            ? Directory.EnumerateFiles(readyRoot, "animation.json", SearchOption.AllDirectories).Order()
                .Select(f => (Name: S(CharacterAnimationImport.ReadValidated(f, GameRoot), "name", Path.GetFileName(Path.GetDirectoryName(f))!), File: f)).ToArray()
            : [];
        var sources = new List<(string Label, JsonArray Frames)>();
        foreach (var a in Animations.OfType<JsonObject>())
            if ((a["frames"] as JsonArray)?.Count > 0)
                sources.Add(("Ficha · " + S(a, "name", S(a, "id")), a["frames"]!.AsArray()));
        foreach (var entry in ready)
        {
            var frames = CharacterAnimationImport.ReadValidated(entry.File, GameRoot)["frames"]!.DeepClone().AsArray();
            foreach (var f in frames) f!.AsObject().Remove("ghosts");
            sources.Add(("Ready · " + entry.Name, frames));
        }
        if (sources.Count == 0) { Report("Nenhuma animação com frames na ficha ou em Animations/Ready.", true); return; }

        var dialog = new AcceptDialog
        {
            Name = "CESpritesLibraryDialog",
            Title = ghostSource ? "Sprite de origem do fantasma" : replace ? "Substituir sprite do frame" : "Adicionar frames da biblioteca",
            OkButtonText = replace ? "Substituir" : "Usar frames selecionados"
        };
        AddChild(dialog);
        var box = new VBoxContainer { CustomMinimumSize = new(640, 0) };
        dialog.AddChild(box);
        var source = new OptionButton { Name = "CELibrarySource", FitToLongestItem = false, ClipText = true, CustomMinimumSize = new(0, 44) };
        box.AddChild(source);
        foreach (var s in sources) source.AddItem(s.Label);
        var row = new HBoxContainer();
        box.AddChild(row);
        var list = new ItemList { Name = "CELibraryFrames", SelectMode = replace || ghostSource ? ItemList.SelectModeEnum.Single : ItemList.SelectModeEnum.Multi, CustomMinimumSize = new(360, 260), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(list);
        var previewHost = new Control { CustomMinimumSize = new(240, 240) };
        row.AddChild(previewHost);
        var mannequin = new MannequinBackdropControl { Role = "idle", Opacity = 0.30f, BottomMargin = 8f };
        previewHost.AddChild(mannequin);
        mannequin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var preview = new TextureRect { CustomMinimumSize = new(240, 240), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
        previewHost.AddChild(preview);
        preview.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        void Fill()
        {
            list.Clear();
            int n = 0;
            foreach (var f in sources[source.Selected].Frames)
                list.AddItem($"{++n:000} · {f!["duration_ms"]} ms · {Path.GetFileName(S(f, "sprite"))}");
            preview.Texture = null;
        }
        source.ItemSelected += _ => Fill();
        list.ItemSelected += i => preview.Texture = FullSprite(S(sources[source.Selected].Frames[(int)i]!, "sprite"));
        dialog.Confirmed += () =>
        {
            var indices = list.GetSelectedItems();
            if (indices.Length == 0) return;
            var picked = indices.Select(i => sources[source.Selected].Frames[i]!.DeepClone().AsObject()).ToArray();
            CoinEdit(() =>
            {
                var anim = EditableCoinAnimation();
                if (ghostSource)
                {
                    var layer = SelectedCoinGhost().Layer;
                    layer["sprite"] = S(picked[0], "sprite");
                    var info = SpriteSourceMetadata.Read(S(picked[0], "sprite"));
                    layer["source_size"] = new JsonArray(info.Width, info.Height);
                }
                else if (replace && anim["frames"]!.AsArray().Count > 0)
                {
                    CharacterAnimationProfile.Replace(anim, coinSelectedFrame, picked[0]);
                    coinFittedAnimation = "";
                }
                else
                {
                    int insertAt = anim["frames"]!.AsArray().Count == 0 ? 0 : coinSelectedFrame + 1;
                    CharacterAnimationProfile.Insert(anim, insertAt, picked);
                    coinSelectedFrame = insertAt;
                    coinFittedAnimation = "";
                }
            });
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;
        Fill();
        dialog.PopupCentered(new(700, 400));
    }

    private void BindExistingCoinClipDialog()
    {
        if (Skill is not { } sk || selectedCoin >= sk["coins"]!.AsArray().Count) return;
        var animations = Animations.OfType<JsonObject>().Where(a => (a["frames"] as JsonArray)?.Count > 0).ToArray();
        if (animations.Length == 0) { Report("Nenhuma animação com frames cadastrada nesta ficha.", true); return; }
        var dialog = new AcceptDialog { Name = "CEExistingClipDialog", Title = "Clips já cadastrados na ficha", OkButtonText = "Vincular à moeda" };
        AddChild(dialog);
        var list = new ItemList { Name = "CEExistingClips", CustomMinimumSize = new(560, 260) };
        dialog.AddChild(list);
        foreach (var a in animations) list.AddItem(S(a, "name", S(a, "id")) + " · " + a["frames"]!.AsArray().Count + " frames");
        int chosen = -1;
        list.ItemSelected += i => chosen = (int)i;
        dialog.Confirmed += () =>
        {
            if (chosen >= 0)
            {
                string id = S(animations[chosen], "id");
                CoinEdit(() =>
                {
                    var coin = sk["coins"]![selectedCoin]!.AsObject();
                    if (side == "destroyed") EnsureDestroyed(coin);
                    if (side == "victory") EnsureVictory(coin);
                    CharacterAnimationProfile.Bind(doc, "coin", S(sk, "id"), selectedCoin, side, id);
                    ResetCoinEditorSelection();
                });
                dialog.QueueFree();
            }
        };
        dialog.Canceled += dialog.QueueFree;
        dialog.PopupCentered(new(600, 340));
    }

    private void OpenCoinSequenceDialog()
    {
        if (Skill is not { } sk || selectedCoin >= sk["coins"]!.AsArray().Count) return;
        if (side is not ("heads" or "tails")) { Report("Sequência pós-Clash aplica-se às variantes CARA e COROA.", true); return; }
        var coin = sk["coins"]![selectedCoin]!.AsObject();
        var modal = Modal($"SEQUÊNCIA PÓS-CLASH · MOEDA {selectedCoin + 1} · {FaceLabel}", 980, 620, out var body);
        var list = Place(new ItemList { Name = "CESequenceList" }, body, 24, 82, 430, 420);
        var clipPicker = Place(new OptionButton { Name = "CESequenceSource", FitToLongestItem = false, ClipText = true }, body, 480, 118, 470, 44);
        Label(body, "Clip do trecho", 480, 82, 470, 32, 16, Gold);
        Label(body, "Intervalo antes (ms)", 480, 180, 240, 32, 16);
        var gap = Spin(body, 740, 178, 210, 0, 3000, v =>
        {
            if (coin[side + "_sequence"] is JsonArray seq && list.GetSelectedItems().FirstOrDefault(-1) is int idx && idx >= 0 && idx < seq.Count)
                CoinEdit(() => seq[idx]!["gap_ms"] = v, false);
        });
        Label(body, "Transição (ms)", 480, 232, 240, 32, 16);
        var trans = Spin(body, 740, 230, 210, 0, 1000, v =>
        {
            if (coin[side + "_sequence"] is JsonArray seq && list.GetSelectedItems().FirstOrDefault(-1) is int idx && idx >= 0 && idx < seq.Count)
                CoinEdit(() => seq[idx]!["transition_ms"] = v, false);
        });

        var animList = Animations.OfType<JsonObject>().Where(a => (a["frames"] as JsonArray)?.Count > 0).ToArray();
        foreach (var a in animList) clipPicker.AddItem(S(a, "name", S(a, "id")));
        int sel = 0;

        JsonArray EnsureSeq()
        {
            coin[side + "_sequence"] ??= new JsonArray(new JsonObject
            {
                ["id"] = CharacterAnimationProfile.NewId("segment"),
                ["animation"] = S(coin, side),
                ["impact"] = true,
                ["gap_ms"] = 0,
                ["transition_ms"] = 0
            });
            return coin[side + "_sequence"]!.AsArray();
        }

        void RefreshSeq()
        {
            list.Clear();
            var seq = coin[side + "_sequence"] as JsonArray;
            if (seq is null || seq.Count == 0)
            {
                list.AddItem("(Usando apenas o clip principal da moeda)");
                return;
            }
            sel = Math.Clamp(sel, 0, seq.Count - 1);
            foreach (var entry in seq)
            {
                var animObj = FindAnimation(S(entry!, "animation"));
                list.AddItem((CharacterAnimationProfile.Text(entry, "impact") == "true" ? "◆ " : "▰ ") + (animObj is null ? S(entry!, "animation") : S(animObj, "name", S(animObj, "id"))));
            }
            list.Select(sel);
            var cur = seq[sel]!;
            int ix = Array.FindIndex(animList, a => S(a, "id") == S(cur, "animation"));
            if (ix >= 0) clipPicker.Select(ix);
            filling = true;
            gap.Value = CharacterAnimationProfile.Number(cur, "gap_ms", 0);
            trans.Value = CharacterAnimationProfile.Number(cur, "transition_ms", 0);
            filling = false;
        }

        list.ItemSelected += i => { sel = (int)i; RefreshSeq(); };
        clipPicker.ItemSelected += i =>
        {
            if (coin[side + "_sequence"] is not JsonArray seq || sel >= seq.Count || (int)i >= animList.Length) return;
            CoinEdit(() => seq[sel]!["animation"] = S(animList[(int)i], "id"), false);
            RefreshSeq();
        };

        Btn(body, "+ Adicionar trecho", 480, 300, 225, 44, () =>
        {
            CoinEdit(() =>
            {
                var seq = EnsureSeq();
                seq.Add(new JsonObject
                {
                    ["id"] = CharacterAnimationProfile.NewId("segment"),
                    ["animation"] = S(seq[Math.Clamp(sel, 0, seq.Count - 1)]!, "animation"),
                    ["impact"] = false,
                    ["gap_ms"] = 0,
                    ["transition_ms"] = 0
                });
                sel = seq.Count - 1;
            }, false);
            RefreshSeq();
        });
        Btn(body, "Marcar como impacto", 725, 300, 225, 44, () =>
        {
            if (coin[side + "_sequence"] is not JsonArray seq || sel >= seq.Count) return;
            CoinEdit(() =>
            {
                foreach (var e in seq) e!["impact"] = false;
                seq[sel]!["impact"] = true;
            }, false);
            RefreshSeq();
        });
        Btn(body, "↑ Subir", 480, 360, 145, 44, () =>
        {
            if (coin[side + "_sequence"] is not JsonArray seq || sel <= 0) return;
            CoinEdit(() => { var item = seq[sel]; seq.RemoveAt(sel); seq.Insert(--sel, item); }, false);
            RefreshSeq();
        });
        Btn(body, "↓ Descer", 640, 360, 145, 44, () =>
        {
            if (coin[side + "_sequence"] is not JsonArray seq || sel >= seq.Count - 1) return;
            CoinEdit(() => { var item = seq[sel]; seq.RemoveAt(sel); seq.Insert(++sel, item); }, false);
            RefreshSeq();
        });
        Btn(body, "Remover", 800, 360, 150, 44, () =>
        {
            if (coin[side + "_sequence"] is not JsonArray seq) return;
            CoinEdit(() =>
            {
                if (seq.Count <= 1) { coin.Remove(side + "_sequence"); return; }
                seq.RemoveAt(sel);
                if (seq.All(e => CharacterAnimationProfile.Text(e, "impact") != "true")) seq[0]!["impact"] = true;
                sel = Math.Min(sel, seq.Count - 1);
            }, false);
            RefreshSeq();
        });
        Btn(body, "Concluir", 720, 540, 230, 44, () => CloseModal(modal), true);
        RefreshSeq();
    }
}
