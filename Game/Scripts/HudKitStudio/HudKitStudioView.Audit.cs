using Godot;
using Threadbound.ArtStudio;
using Threadbound.Presentation;

namespace Threadbound.HudKitStudio;

internal sealed partial class HudKitStudioView
{
    internal async Task RunAudit(string outputDir)
    {
        string backupLibDir = Path.Combine(outputDir, "_kit_lib");
        bool runSamLive = OS.GetCmdlineUserArgs().Contains("--sam31-live");
        try
        {
            Directory.CreateDirectory(outputDir);
            if (Directory.Exists(backupLibDir)) Directory.Delete(backupLibDir, true);
            customLibraryDir = backupLibDir;
            library = ArtKitStore.LoadLibrary(customLibraryDir);

            string defaultPackDir = ArtKitStore.DefaultKitPackDir;
            if (!defaultPackDir.EndsWith("Pack01_Industrial", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(defaultPackDir, "01_kit_vehicles_cars.png")))
                throw new Exception($"DefaultKitPackDir inesperado: '{defaultPackDir}'");

            GetWindow().Size = new Vector2I(1920, 1080);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            // F1 — Auto-Separar Ilhas de Alfa (with cyan boxes aligned + zero duplicates on 2nd run)
            TryLoadSourceFromRes("res://Art/IAPunk/UI/placas.png", "placas.png");
            RunAutoSlice();
            if (library.Pieces.Count != 4)
                throw new Exception($"Esperado 4 peças ao fatiar placas.png, obtido {library.Pieces.Count}");
            RunAutoSlice();
            if (library.Pieces.Count != 4)
                throw new Exception($"Deduplicação falhou ao refatiar placas.png (contagem={library.Pieces.Count})");
            if (cutCanvas.PreviewIslands.Count != 4 || cutCanvas.PreviewIslands[1].Position.Y <= cutCanvas.PreviewIslands[0].Position.Y)
                throw new Exception("Caixas ciano do AutoSlice não refletem as posições reais na imagem.");

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outputDir, "01_cut_autoslice_boxes.png"));

            // F2 — Corte Retangular Manual com caixa amarela visível e readout atualizado
            SetCutToolMode(CutToolMode.QuickRect, "Caixa Rápida");
            cutCanvas.PreviewIslands.Clear();
            cutCanvas.ActiveBox = new Rect2I(0, 0, 220, 218);
            UpdateCutPromptReadout();
            cutCanvas.RefreshOverlay();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outputDir, "02_cut_manual_box.png"));

            CropActiveBox();
            if (library.Pieces.Count != 5)
                throw new Exception("Esperado recorte manual do canto na biblioteca (5 peças).");

            // F4 — Regra Anti-Corte: barra larga (1655x218) entra inteira via AddPieceToHud em canvas 1200x260
            document = new HudCompositionDocument
            {
                Name = "barra_audit_iapunk",
                Width = 1200,
                Height = 260,
                ArtCategory = "hud_frame",
                NineSlice = new(44, 28, 44, 28)
            };
            var barPiece = library.Pieces[0];
            AddPieceToHud(barPiece);
            var barLayer = document.Layers[^1];
            float rightEdge = barLayer.X + barPiece.Width * barLayer.ScaleX;
            if (barLayer.ScaleX >= 0.99f || barLayer.X < 0f || rightEdge > document.Width + 0.5f)
                throw new Exception($"Auto-fit falhou: X={barLayer.X}, Scale={barLayer.ScaleX}, Right={rightEdge}");

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outputDir, "03_hud_autofit_full_bar.png"));

            // Anti-darkening regression: shader attached at Saturation=1.02 must preserve opaque pixel luminance within +-0.03
            string neutralPng = await ExportHudAsync(Path.Combine(outputDir, "_tmp_neutral.png"));
            document.GlobalFilter = new ArtFilterSettings { Saturation = 1.02f };
            RebuildComposerStage();
            string satPng = await ExportHudAsync(Path.Combine(outputDir, "03b_shader_sat102_check.png"));
            using (var imgNeutral = Image.LoadFromFile(neutralPng))
            using (var imgSat = Image.LoadFromFile(satPng))
            {
                float lumaNeutral = MeasureMeanOpaqueLuminance(imgNeutral);
                float lumaSat = MeasureMeanOpaqueLuminance(imgSat);
                if (MathF.Abs(lumaNeutral - lumaSat) > 0.03f)
                    throw new Exception($"Shader escureceu/alterou luminância fora da tolerância: neutro={lumaNeutral:F3}, sat102={lumaSat:F3}");
            }
            if (File.Exists(neutralPng)) File.Delete(neutralPng);
            document.GlobalFilter = new ArtFilterSettings();
            RebuildComposerStage();

            // F5 & F6 — Camadas Procedurais + Preset Frame Envelhecido sincronizando categoria & badge
            document.Layers.Clear();
            AddProceduralLayer("gradient_shape", "", "Chapa Base");
            document.Layers[^1].X = 24;
            document.Layers[^1].Y = 24;
            document.Layers[^1].ShapeWidth = 1152;
            document.Layers[^1].ShapeHeight = 212;

            AddPieceToHud(barPiece); // stays auto-fitted and centered!

            AddProceduralLayer("svg", HudLayerItem.DefaultSvgReticle, "Retícula SVG");
            document.Layers[^1].X = 36;
            document.Layers[^1].Y = 52;
            document.Layers[^1].SvgScale = 1.2f;

            AddProceduralLayer("pixel_grid", "", "Selo Pixel");
            document.Layers[^1].X = 1096;
            document.Layers[^1].Y = 100;
            document.Layers[^1].PixelSize = 7;

            SetFilterScope(global: true);
            filterPanel.ApplyPresetById("hud_envelhecido", notify: true);
            if (document.ArtCategory != "hud_aged")
                throw new Exception($"Categoria do HUD não sincronizou com preset: '{document.ArtCategory}'");

            var compliance = catalog.EvaluateCompliance(document.GlobalFilter, document.ArtCategory);
            if (!compliance.IsConsistent)
                throw new Exception("Compliance falhou para preset hud_envelhecido: " + string.Join("; ", compliance.Warnings));

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outputDir, "04_hud_full_composition_aged.png"));

            // Responsive check at smaller 1280x800 laptop window
            GetWindow().Size = new Vector2I(1280, 800);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outputDir, "04b_hud_compact_1280x800.png"));
            GetWindow().Size = new Vector2I(1920, 1080);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            // F7 — Exportação PNG verificada nos dois lados (esquerdo e direito da barra)
            string exportedPng = await ExportHudAsync(Path.Combine(outputDir, "exported_hud_frame.png"));
            using (var exportedImg = Image.LoadFromFile(exportedPng))
            {
                if (exportedImg is null || exportedImg.IsEmpty() || exportedImg.GetWidth() != 1200 || exportedImg.GetHeight() != 260)
                    throw new Exception("PNG exportado do HUD inválido.");

                int leftOpaque = 0, rightOpaque = 0;
                for (int y = 0; y < exportedImg.GetHeight(); y += 6)
                {
                    for (int x = 0; x < 240; x += 6)
                        if (exportedImg.GetPixel(x, y).A > 0.2f) leftOpaque++;
                    for (int x = 960; x < exportedImg.GetWidth(); x += 6)
                        if (exportedImg.GetPixel(x, y).A > 0.2f) rightOpaque++;
                }
                if (leftOpaque < 30 || rightOpaque < 30)
                    throw new Exception($"Barra exportada incompleta nos cantos (esq={leftOpaque}, dir={rightOpaque}).");
            }

            // F3 — Teste ao vivo de SAM 3.1 Multi-Instância dentro da própria UI do Godot
            if (runSamLive)
            {
                SwitchTab(compose: false);
                TryLoadSourceFromRes("res://Art/IAPunk/References/07_hud_frames_and_coins.jpg", "07_hud_frames_and_coins.jpg");
                cutCanvas.ActiveBox = null;
                cutCanvas.SamPoints.Clear();
                cutCanvas.PreviewIslands.Clear();
                cutNameEdit.Text = "frame_sam";
                samPromptEdit.Text = "rectangular frame";
                samAllInstancesCheck.ButtonPressed = true;
                samThresholdSlider.Value = 0.45;
                int beforeSamCount = library.Pieces.Count;

                await RunSam31CutAsync();

                var samPieces = library.Pieces.Skip(beforeSamCount).ToList();
                if (samPieces.Count < 2)
                    throw new Exception($"SAM 3.1 ao vivo no Godot extraiu apenas {samPieces.Count} frame(s), esperado >= 2.");

                document = new HudCompositionDocument
                {
                    Name = "sam31_frame_audit",
                    Width = 640,
                    Height = 460,
                    ArtCategory = "hud_frame"
                };
                AddPieceToHud(samPieces[0]);
                SetFilterScope(global: true);
                filterPanel.ApplyPresetById("hud_placa_padrao", notify: true);

                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outputDir, "05_sam31_live_in_godot.png"));
                await ExportHudAsync(Path.Combine(outputDir, "exported_sam31_hud.png"));
            }

            GD.Print("HUD_KIT_STUDIO_AUDIT_PASS");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("HUD_KIT_STUDIO_AUDIT_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }

    private static float MeasureMeanOpaqueLuminance(Image img)
    {
        double sum = 0.0;
        long count = 0;
        int w = img.GetWidth();
        int h = img.GetHeight();
        for (int y = 0; y < h; y += 2)
        {
            for (int x = 0; x < w; x += 2)
            {
                Color c = img.GetPixel(x, y);
                if (c.A <= 0.5f) continue;
                sum += 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                count++;
            }
        }
        return count == 0 ? 0f : (float)(sum / count);
    }
}
