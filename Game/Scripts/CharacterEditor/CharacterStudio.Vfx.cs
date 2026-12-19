using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CharacterStudio
{
    private string VfxFramesRoot => System.IO.Path.Combine(GameRoot, "Resources", "Vfx", "Frames");
    private string VfxExportsRoot => System.IO.Path.Combine(GameRoot, "Resources", "Vfx", "Exports");

    private void PickHitAudioFile(Action<string> onResolvedResPath)
    {
        string fallback = Directory.Exists(@"C:\Users\User\Downloads\audios de luta")
            ? @"C:\Users\User\Downloads\audios de luta"
            : @"C:\Users\User\Downloads";
        NativeFilePicker.Open(
            this,
            FileDialog.FileModeEnum.OpenFile,
            "Escolher som de golpe (WAV / OGG / MP3)",
            ["*.wav,*.ogg,*.mp3 ; Áudio (WAV, OGG, MP3)"],
            files =>
            {
                if (files.Length == 0) return;
                string resPath = CopyAudioCue(files[0]);
                onResolvedResPath(resPath);
            },
            scope: "audio",
            fallbackDir: fallback,
            size: new Vector2I(920, 650));
    }

    private void OpenSeparatedVfxPickerDialog(
        JsonObject animation,
        Func<int> getSelectedFrame,
        Action<string> onApplied)
    {
        PixelFxBridge.EnsureExportedFramesSliced(VfxExportsRoot, VfxFramesRoot);

        var fs = animation["frames"] as JsonArray;
        if (fs is null || fs.Count == 0)
        {
            Report("Importe sprites do personagem antes de colocar VFX.", true);
            return;
        }

        var modal = Modal("VFX SEPARADOS · COLOCAR PODER NO SPRITE", 1040, 680, out var body);
        modal.Name = "CEVfxPickerShade";
        body.Name = "CEVfxPickerDialog";

        Label(body, "Selecione um pacote de VFX (frames separados) ou abra outra pasta de PNGs. Os frames escolhidos serão inseridos dentro dos sprites.", 24, 62, 992, 26, 13, Dim);

        Label(body, "PACOTES DE VFX (Frames separados)", 24, 96, 330, 24, 13, Gold);
        var packList = Place(new ItemList { Name = "CEVfxPackList", CustomMinimumSize = new(330, 420) }, body, 24, 124, 330, 444);
        packList.AddThemeFontSizeOverride("font_size", 14);

        Label(body, "FRAMES DO VFX (clique / Ctrl / Shift para selecionar)", 372, 96, 400, 24, 13, Gold);
        var frameList = Place(new ItemList
        {
            Name = "CEVfxFrameList",
            SelectMode = ItemList.SelectModeEnum.Multi,
            IconMode = ItemList.IconModeEnum.Top,
            MaxColumns = 5,
            FixedColumnWidth = 82,
            FixedIconSize = new Vector2I(52, 52),
            SameColumnWidth = true
        }, body, 372, 124, 444, 368);
        frameList.AddThemeFontSizeOverride("font_size", 11);

        var selectAllBtn = Btn(body, "Selecionar todos", 372, 500, 158, 34, () =>
        {
            for (int i = 0; i < frameList.ItemCount; i++) frameList.Select(i, false);
        });
        selectAllBtn.Name = "CEVfxSelectAll";
        var clearSelBtn = Btn(body, "Limpar seleção", 538, 500, 160, 34, () => frameList.DeselectAll());
        clearSelBtn.Name = "CEVfxClearSel";

        var previewPanel = Panel(body, 830, 124, 186, 210);
        var previewImg = new TextureRect
        {
            Name = "CEVfxLivePreview",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest
        };
        previewPanel.AddChild(previewImg);
        previewImg.Position = new Vector2(8, 8);
        previewImg.Size = new Vector2(170, 166);
        var previewCounter = Label(previewPanel, "0 frames", 8, 178, 170, 24, 12, Gold);
        previewCounter.HorizontalAlignment = HorizontalAlignment.Center;

        Label(body, "Aplicar:", 830, 344, 186, 22, 12, Dim);
        var modeOpt = Place(new OptionButton { Name = "CEVfxInsertMode", ClipText = true, FitToLongestItem = false }, body, 830, 366, 186, 34);
        modeOpt.AddItem("Sequência nos frames");
        modeOpt.AddItem("Só no frame atual");

        Label(body, "Âncora inicial:", 830, 404, 186, 22, 12, Dim);
        var anchorOpt = Place(new OptionButton { Name = "CEVfxAnchorMode", ClipText = true, FitToLongestItem = false }, body, 830, 426, 186, 34);
        anchorOpt.AddItem("Ponto Amarelo");
        anchorOpt.AddItem("Centro do Sprite");

        Label(body, "Camada / Blend:", 830, 464, 186, 22, 12, Dim);
        var layerOpt = Place(new OptionButton { Name = "CEVfxLayerMode", ClipText = true, FitToLongestItem = false }, body, 830, 486, 186, 34);
        layerOpt.AddItem("Frente · Aditivo");
        layerOpt.AddItem("Frente · Normal");
        layerOpt.AddItem("Atrás · Aditivo");
        layerOpt.AddItem("Atrás · Normal");

        Label(body, "Escala:", 830, 526, 70, 34, 13, Dim);
        var scaleSpin = Place(new SpinBox { Name = "CEVfxInitialScale", MinValue = 0.2, MaxValue = 5.0, Step = 0.1, Value = 1.0 }, body, 902, 526, 114, 34);

        var packs = new List<(string Label, string Dir, string[] Pngs)>();
        void ScanVfxRoot()
        {
            packs.Clear();
            if (Directory.Exists(VfxFramesRoot))
            {
                foreach (string dir in Directory.GetDirectories(VfxFramesRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    var pngs = Directory.GetFiles(dir, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
                    if (pngs.Length > 0)
                        packs.Add((Path.GetFileName(dir), dir, pngs));
                }
            }
        }
        ScanVfxRoot();

        string[] currentFiles = [];
        int previewTick = 0;

        void PopulatePackFrames(string[] pngPaths)
        {
            currentFiles = pngPaths;
            frameList.Clear();
            for (int i = 0; i < pngPaths.Length; i++)
            {
                string fp = pngPaths[i];
                string rel = "res://" + Path.GetRelativePath(GameRoot, fp).Replace('\\', '/');
                Texture2D? icon = fp.StartsWith(GameRoot, StringComparison.OrdinalIgnoreCase)
                    ? FrameVfxDrawing.LoadTexture(rel)
                    : LoadLooseImageTexture(fp);
                frameList.AddItem($"{i + 1:00}", icon);
                frameList.SetItemTooltip(i, Path.GetFileName(fp));
                frameList.Select(i, false);
            }
            previewTick = 0;
            previewCounter.Text = $"{pngPaths.Length} frames";
            if (pngPaths.Length > 0)
            {
                string firstRel = "res://" + Path.GetRelativePath(GameRoot, pngPaths[0]).Replace('\\', '/');
                previewImg.Texture = pngPaths[0].StartsWith(GameRoot, StringComparison.OrdinalIgnoreCase)
                    ? FrameVfxDrawing.LoadTexture(firstRel)
                    : LoadLooseImageTexture(pngPaths[0]);
            }
            else previewImg.Texture = null;
        }

        for (int i = 0; i < packs.Count; i++)
            packList.AddItem($"{packs[i].Label} ({packs[i].Pngs.Length}f)");

        packList.ItemSelected += ix =>
        {
            int idx = (int)ix;
            if (idx >= 0 && idx < packs.Count)
                PopulatePackFrames(packs[idx].Pngs);
        };
        if (packs.Count > 0)
        {
            packList.Select(0);
            PopulatePackFrames(packs[0].Pngs);
        }

        var animTimer = new Godot.Timer { WaitTime = 0.08, OneShot = false, Autostart = true };
        modal.AddChild(animTimer);
        animTimer.Timeout += () =>
        {
            if (!IsInstanceValid(previewImg) || currentFiles.Length == 0) return;
            var sel = frameList.GetSelectedItems();
            int[] pool = sel.Length > 0 ? sel : Enumerable.Range(0, currentFiles.Length).ToArray();
            if (pool.Length == 0) return;
            int pick = pool[previewTick % pool.Length];
            previewTick++;
            string fp = currentFiles[pick];
            string rel = "res://" + Path.GetRelativePath(GameRoot, fp).Replace('\\', '/');
            previewImg.Texture = fp.StartsWith(GameRoot, StringComparison.OrdinalIgnoreCase)
                ? FrameVfxDrawing.LoadTexture(rel)
                : LoadLooseImageTexture(fp);
            previewCounter.Text = $"{pool.Length} sel. · frame {pick + 1}/{currentFiles.Length}";
        };

        var browseBtn = Btn(body, "Abrir pasta / PNGs externos…", 24, 586, 290, 44, () =>
        {
            string startDir = Directory.Exists(VfxFramesRoot) ? VfxFramesRoot : GameRoot;
            NativeFilePicker.Open(
                this,
                FileDialog.FileModeEnum.OpenFiles,
                "Selecionar sprites separados de VFX (PNG)",
                ["*.png ; Sprites VFX PNG"],
                files =>
                {
                    if (files.Length == 0) return;
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    PopulatePackFrames(files);
                    Report($"Carregados {files.Length} sprite(s) VFX. Clique em 'Colocar VFX no Sprite' para inserir.");
                },
                scope: "vfx",
                fallbackDir: startDir,
                size: new Vector2I(920, 650));
        });
        browseBtn.Name = "CEVfxBrowseExternal";

        var openFolderBtn = Btn(body, "Abrir pasta no Explorer", 324, 586, 220, 44, () =>
        {
            if (Directory.Exists(VfxFramesRoot))
                OS.ShellOpen(VfxFramesRoot);
        });
        openFolderBtn.Name = "CEVfxOpenFolder";

        var applyBtn = Btn(body, "✦ Colocar VFX no Sprite", 720, 586, 296, 44, () =>
        {
            var selIdx = frameList.GetSelectedItems();
            if (selIdx.Length == 0)
            {
                Report("Selecione ao menos um frame do VFX.", true);
                return;
            }
            int charIdx = Math.Clamp(getSelectedFrame(), 0, fs.Count - 1);
            bool sequence = modeOpt.Selected == 0;
            bool preferYellow = anchorOpt.Selected == 0;
            int layerMode = layerOpt.Selected;
            int order = layerMode >= 2 ? -1 : 1;
            string blend = (layerMode % 2 == 0) ? "add" : "normal";
            double scale = scaleSpin.Value;

            string firstCreatedId = "";
            CharacterAnimationProfile.Configure(animation);

            for (int k = 0; k < selIdx.Length; k++)
            {
                int targetFrameIdx = sequence ? charIdx + k : charIdx;
                if (targetFrameIdx >= fs.Count) break;

                string srcPath = currentFiles[selIdx[k]];
                string resSprite = ToResVfxSpritePath(srcPath);
                var targetFrame = fs[targetFrameIdx]!.AsObject();
                var (defX, defY) = DefaultVfxAnchor(targetFrame, preferYellow);
                var layerObj = FrameVfxDefinition.Create(resSprite, defX, defY, scale, scale, 1.0, order, blend, 0.0);
                targetFrame["vfx"] ??= new JsonArray();
                targetFrame["vfx"]!.AsArray().Add(layerObj);
                if (firstCreatedId.Length == 0) firstCreatedId = S(layerObj, "id");
            }

            CloseModal(modal);
            onApplied(firstCreatedId);
        }, true);
        applyBtn.Name = "CEVfxApply";
    }

    private string ToResVfxSpritePath(string filePath)
    {
        string full = Path.GetFullPath(filePath);
        string gameFull = Path.GetFullPath(GameRoot);
        if (full.StartsWith(gameFull, StringComparison.OrdinalIgnoreCase))
            return "res://" + Path.GetRelativePath(gameFull, full).Replace('\\', '/');
        return CopySprite(filePath);
    }

    private static (double X, double Y) DefaultVfxAnchor(JsonObject frame, bool preferYellow)
    {
        if (preferYellow && frame["contacts"]?["offense"] is JsonObject off)
            return (CharacterAnimationProfile.Number(off, "x", 0), CharacterAnimationProfile.Number(off, "y", 0));
        string sprite = frame["sprite"]?.ToString() ?? "";
        if (sprite.StartsWith("res://", StringComparison.Ordinal))
        {
            var meta = SpriteSourceMetadata.Read(sprite);
            if (meta.Used.HasArea())
                return (meta.Used.GetCenter().X, meta.Used.GetCenter().Y);
            if (meta.Width > 0 && meta.Height > 0)
                return (meta.Width * 0.5, meta.Height * 0.5);
        }
        return (256, 256);
    }

    private static readonly Dictionary<string, Texture2D> LooseVfxThumbCache = new(StringComparer.OrdinalIgnoreCase);

    private static Texture2D? LoadLooseImageTexture(string fullPath)
    {
        if (!File.Exists(fullPath)) return null;
        if (LooseVfxThumbCache.TryGetValue(fullPath, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;
        using var img = Image.LoadFromFile(fullPath);
        if (img is null || img.IsEmpty()) return null;
        var tex = ImageTexture.CreateFromImage(img);
        LooseVfxThumbCache[fullPath] = tex;
        return tex;
    }
}
