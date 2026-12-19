using Godot;
using System.Text.Json.Nodes;

public partial class VfxStudioView
{
    public async Task RunAudit(string auditDir)
    {
        try
        {
            Directory.CreateDirectory(auditDir);
            bridge.PresetsDir = Path.Combine(auditDir, "presets");
            bridge.ExportsDir = Path.Combine(auditDir, "exports");
            bridge.FramesDir = Path.Combine(auditDir, "frames");
            var aura = new VfxPresetData { Name = "AuraVitoriaClash", EffectId = "holy/clash-victory", Seed = 17 };
            bridge.SavePreset(aura);
            var auraSheet = bridge.ExportSpriteSheet(aura);
            if (auraSheet.Loop || auraSheet.FrameCount < 2 || !File.Exists(Path.Combine(bridge.FramesDir, aura.Name, "000.png")))
                throw new Exception("A aura não foi exportada em quadros individuais.");

            var window = GetWindow();
            window.Size = new Vector2I(1920, 1080);
            await AuthoringUiEvidence.Settle(this, 10);

            if (bridge.Effects.Count < 240)
                throw new Exception($"Catálogo incompleto: {bridge.Effects.Count} efeitos (esperado >= 240).");
            if (bridge.Categories.Count < 21)
                throw new Exception($"Categorias incompletas: {bridge.Categories.Count} (esperado >= 21).");

            var issues1080 = AuthoringUiEvidence.LayoutIssues(this);
            if (issues1080.Count > 0)
                throw new Exception("Problemas de layout em 1920x1080: " + string.Join("; ", issues1080));

            // 1) Melee sword-slash + mannequin idle backdrop
            SelectOptionByTextOrMeta(mannequinModeSelect, 1); // Parado (idle)
            zoomSpin.Value = 3.5;
            if (!SelectEffectById("melee/sword-slash"))
                throw new Exception("Efeito melee/sword-slash não encontrado.");
            await AuthoringUiEvidence.Click(this, playBtn);
            await AuthoringUiEvidence.Settle(this, 10);
            await SaveAuditShot(auditDir, "01-vfx-studio-melee.png");

            // 2) Filter plasma -> plasma-explosion + arcane palette + seed 42 + flip
            SelectOptionByTextOrMeta(mannequinModeSelect, 0); // Oculto
            searchInput.Text = "plasma";
            searchInput.EmitSignal(LineEdit.SignalName.TextChanged, "plasma");
            await AuthoringUiEvidence.Settle(this, 4);
            if (filteredEffects.Count == 0 || !filteredEffects.Any(e => e.Id == "explosions/plasma-explosion"))
                throw new Exception("Filtro 'plasma' não retornou explosions/plasma-explosion.");

            SelectEffectById("explosions/plasma-explosion");
            SelectOptionByMetadata(paletteSelect, "arcane");
            seedSpin.Value = 42;
            if (!flipCheck.ButtonPressed)
                await AuthoringUiEvidence.Click(this, flipCheck);
            zoomSpin.Value = 3.0;
            await AuthoringUiEvidence.Click(this, playBtn);
            await AuthoringUiEvidence.Settle(this, 14);
            await SaveAuditShot(auditDir, "02-vfx-studio-explosion-arcane.png");

            // 3) Save preset, reset params, reload preset and verify restored state
            presetNameInput.Text = "AuditArcaneBlast";
            await AuthoringUiEvidence.Click(this, FindChildButton("VfxSavePreset"));
            await AuthoringUiEvidence.Click(this, FindChildButton("VfxResetParams"));
            if (current.Seed != -1 || current.Flip || current.PalettePreset != "")
                throw new Exception("Reset de parâmetros não restaurou valores padrão.");

            if (presetList.ItemCount < 1)
                throw new Exception("Preset salvo não apareceu na lista VfxPresetList.");
            presetList.Select(0);
            await AuthoringUiEvidence.Click(this, FindChildButton("VfxLoadPreset"));
            await AuthoringUiEvidence.Settle(this, 6);
            if (current.EffectId != "explosions/plasma-explosion" || current.PalettePreset != "arcane" || current.Seed != 42 || !current.Flip)
                throw new Exception($"Preset recarregado divergiu: effect={current.EffectId}, pal={current.PalettePreset}, seed={current.Seed}, flip={current.Flip}");

            // 4) Export PNG + JSON Sprite Sheet and SpriteFrames .tres
            await AuthoringUiEvidence.Click(this, FindChildButton("VfxExportSheet"));
            await AuthoringUiEvidence.Click(this, FindChildButton("VfxExportTres"));
            await AuthoringUiEvidence.Settle(this, 4);

            string exportFolder = Path.Combine(bridge.ExportsDir, "AuditArcaneBlast");
            string pngPath = Path.Combine(exportFolder, "AuditArcaneBlast.png");
            string jsonPath = Path.Combine(exportFolder, "AuditArcaneBlast.json");
            string tresPath = Path.Combine(exportFolder, "AuditArcaneBlast.tres");
            foreach (string f in new[] { pngPath, jsonPath, tresPath })
            {
                if (!File.Exists(f) || new FileInfo(f).Length == 0)
                    throw new Exception($"Arquivo exportado ausente ou vazio: {f}");
            }

            using (var sheetImg = Image.LoadFromFile(pngPath))
            {
                if (sheetImg is null || sheetImg.GetWidth() <= 0 || sheetImg.GetHeight() <= 0)
                    throw new Exception("PNG exportado não pôde ser lido como imagem válida.");
            }
            var sheetJson = JsonNode.Parse(File.ReadAllText(jsonPath))!.AsObject();
            if ((sheetJson["frame_count"]?.GetValue<int>() ?? 0) <= 0)
                throw new Exception("JSON exportado sem frame_count válido.");
            string tresHead = File.ReadAllText(tresPath);
            if (!tresHead.Contains("type=\"SpriteFrames\"", StringComparison.Ordinal))
                throw new Exception(".tres exportado não contém cabeçalho SpriteFrames válido.");

            // 5) Act preview (boneco + alvo) on melee/sword-slash
            searchInput.Text = "";
            searchInput.EmitSignal(LineEdit.SignalName.TextChanged, "");
            await AuthoringUiEvidence.Settle(this, 4);
            SelectOptionByMetadata(paletteSelect, "");
            if (flipCheck.ButtonPressed)
                await AuthoringUiEvidence.Click(this, flipCheck);
            SelectEffectById("melee/sword-slash");
            zoomSpin.Value = 3.0;
            if (!actToggleBtn.ButtonPressed)
                await AuthoringUiEvidence.Click(this, actToggleBtn);
            await AuthoringUiEvidence.Click(this, playBtn);
            await AuthoringUiEvidence.Settle(this, 36);
            await SaveAuditShot(auditDir, "03-vfx-studio-act-preview.png");

            // 6) Verify responsive layout at 1366x768
            window.Size = new Vector2I(1366, 768);
            await AuthoringUiEvidence.Settle(this, 10);
            var issues768 = AuthoringUiEvidence.LayoutIssues(this);
            if (issues768.Count > 0)
                throw new Exception("Problemas de layout em 1366x768: " + string.Join("; ", issues768));

            GD.Print($"VFX_STUDIO_AUDIT_PASS effects={bridge.Effects.Count} categories={bridge.Categories.Count} export={exportFolder}");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("VFX_STUDIO_AUDIT_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }

    private Button FindChildButton(string name) =>
        AuthoringUiEvidence.Walk(this).OfType<Button>().FirstOrDefault(b => b.Name == name)
        ?? throw new Exception($"Botão não encontrado: {name}");

    private static void SelectOptionByTextOrMeta(OptionButton option, int idx)
    {
        option.Select(idx);
        option.EmitSignal(OptionButton.SignalName.ItemSelected, idx);
    }

    private static void SelectOptionByMetadata(OptionButton option, string metadata)
    {
        for (int i = 0; i < option.ItemCount; i++)
        {
            if (option.GetItemMetadata(i).AsString() == metadata)
            {
                option.Select(i);
                option.EmitSignal(OptionButton.SignalName.ItemSelected, i);
                return;
            }
        }
        throw new Exception($"Metadata de opção não encontrada: {metadata}");
    }

    private async Task SaveAuditShot(string dir, string fileName)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string path = Path.Combine(dir, fileName);
        Error err = GetViewport().GetTexture().GetImage().SavePng(path);
        if (err != Error.Ok)
            throw new Exception($"Falha ao salvar screenshot {path}: {err}");
    }
}
