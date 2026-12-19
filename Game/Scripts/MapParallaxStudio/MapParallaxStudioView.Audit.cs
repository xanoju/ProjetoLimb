using Godot;
using Threadbound.ArtStudio;
using Threadbound.Presentation;

namespace Threadbound.MapParallaxStudio;

internal sealed partial class MapParallaxStudioView
{
    internal async Task RunAudit(string outputDir)
    {
        string auditKitDir = Path.Combine(outputDir, "_kit_lib");
        string tempArenaSlug = "_AuditParallaxArena";


        try
        {
            Directory.CreateDirectory(outputDir);
            if (Directory.Exists(auditKitDir)) auditKitDir += "_" + Guid.NewGuid().ToString("N");
            customLibraryDir = auditKitDir;
            library = ArtKitStore.LoadLibrary(customLibraryDir);

            // Seed shared kit library cleanly from placas.png in isolated audit folder
            string placasDisk = ProjectSettings.GlobalizePath("res://Art/IAPunk/UI/placas.png");
            using (var srcImg = Image.LoadFromFile(placasDisk))
            {
                if (srcImg is null || srcImg.IsEmpty())
                    throw new Exception("placas.png indisponível para auditoria.");
                ArtKitStore.AutoSliceIslands(srcImg, "estrutura", "building", "placas.png", customDir: customLibraryDir);
            }
            library = ArtKitStore.LoadLibrary(customLibraryDir);
            RefreshLibraryList();

            GetWindow().Size = new Vector2I(1920, 1080);
            document.ArenaId = tempArenaSlug;
            arenaIdEdit.Text = tempArenaSlug;

            // Layer 0 (sky): bright IAPunk industrial dusk atmosphere + far preset
            var farPreset = catalog.FindPreset("mapa_fundo_distante") ?? throw new Exception("Preset mapa_fundo_distante ausente.");
            document.Layers[0].LayerFilter = farPreset.Filter.Clone();

            // Layer 2 (mid_structures): midground buildings via StampPieceOnActiveLayer + preset
            var midPreset = catalog.FindPreset("mapa_plano_medio") ?? throw new Exception("Preset mapa_plano_medio ausente.");
            selectedLayerIndex = 2;
            document.Layers[2].LayerFilter = midPreset.Filter.Clone();
            StampPieceOnActiveLayer(library.Pieces[0], x: 180f, y: 510f);
            StampPieceOnActiveLayer(library.Pieces[Math.Min(1, library.Pieces.Count - 1)], x: 640f, y: 540f);

            // Layer 4 (fg_framing): foreground framing piece + synced preset
            var fgPreset = catalog.FindPreset("mapa_primeiro_plano") ?? throw new Exception("Preset mapa_primeiro_plano ausente.");
            selectedLayerIndex = 4;
            document.Layers[4].LayerFilter = fgPreset.Filter.Clone();
            StampPieceOnActiveLayer(library.Pieces[0], x: 120f, y: 780f);

            foreach (var idx in new[] { 0, 2, 4 })
            {
                var rep = catalog.EvaluateCompliance(document.Layers[idx].LayerFilter, document.Layers[idx].ArtCategory);
                if (!rep.IsConsistent)
                    throw new Exception($"Compliance falhou na camada {idx}: {string.Join("; ", rep.Warnings)}");
            }

            RebuildStage();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outputDir, "01_map_sky_and_layers.png"));

            // Sweep parallax camera pan & zoom and confirm yellow selection box tracks Layer 4
            panSlider.Value = 0.65;
            zoomSlider.Value = 1.15;
            if (SelectedPiece is not { } selPiece)
                throw new Exception("Peça selecionada ausente na camada frontal.");
            var boundsAtPan = PieceStageBounds(ActiveLayer, selPiece);
            var localBounds = PieceLocalBounds(selPiece);
            if (MathF.Abs(boundsAtPan.Position.X - localBounds.Position.X) < 50f)
                throw new Exception("Caixa de seleção não acompanhou o deslocamento Parallax.");

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outputDir, "02_map_pan_zoom_aligned.png"));

            // Configure map battle lighting + cold atmospheric particles before exporting
            int moon = Array.FindIndex(DuelLitAtmosphere.Presets, p => p.Id == "luar_prateado");
            int cold = Array.FindIndex(BattleAtmosphereParticles.Presets, p => p.Id == "luar_frio");
            mapLightingPresetOpt.EmitSignal(OptionButton.SignalName.ItemSelected, moon + 1);
            mapParticlesPresetOpt.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
            if (document.BattleParticles != null || InheritedMapParticles().PresetId != "luar_frio")
                throw new Exception("Partículas automáticas não acompanharam o luar.");
            mapParticlesPresetOpt.EmitSignal(OptionButton.SignalName.ItemSelected, cold + 1);
            if (document.BattleParticles?.PresetId != "luar_frio")
                throw new Exception("O seletor não aplicou as partículas do mapa.");

            // Export full 5-layer arena and validate via live IAPunkParallaxArena.TryLoad
            string manifestPath = await ExportParallaxArenaAsync(outputDir);
            var arena = IAPunkParallaxArena.TryLoad(manifestPath);
            if (arena is null || arena.Layers.Length != 5)
                throw new Exception("IAPunkParallaxArena.TryLoad falhou ao carregar a arena exportada.");
            if (arena.LightingPresetId != "luar_prateado" || arena.BattleParticles?.PresetId != "luar_frio")
                throw new Exception("Arena exportada não preservou lighting_preset / particles.");

            // Exercise the real controls on the same artwork with a new in-memory document.
            panSlider.Value = 0;
            zoomSlider.Value = 1;
            var source = IAPunkParallaxArena.TryLoad(IAPunkArt.ParallaxArena)!;
            document = new MapCompositionDocument { ArenaId = "previa" };
            arenaIdEdit.Text = document.ArenaId;
            for (int i = 0; i < Math.Min(5, source.Layers.Length); i++)
            {
                string id = "sample_" + i;
                var layer = document.Layers[i];
                library.Pieces.Add(new KitPieceEntry { Id = id, Name = id, Width = 2048, Height = 1080 });
                pieceTextures[id] = source.Layers[i].Texture;
                layer.Items.Add(new MapPlacedPiece { KitPieceId = id, X = 0, Y = 0 });
            }
            selectedLayerIndex = 0;
            selectedPieceIndex = -1;
            string originalLayers = System.Text.Json.JsonSerializer.Serialize(document.Layers);
            inspectorTabs.CurrentTab = 1;

            async Task Capture(string name)
            {
                for (int n = 0; n < 6; n++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var screen = GetViewport().GetTexture().GetImage();
                screen.SavePng(Path.Combine(outputDir, name + ".png"));
                if (climateSurface == null || climateSurface.GetParent() != stageCanvas.ContentRoot ||
                    previewWorld?.GetViewport() == GetViewport() || inspectorTabs.GetGlobalRect().End.X > GetViewportRect().End.X + 1)
                    throw new Exception("Prévia sem isolamento ou painel fora da tela.");
            }

            foreach (var item in Periods)
            {
                periodButtons[Array.IndexOf(Periods, item)].EmitSignal(BaseButton.SignalName.Pressed);
                await Capture(item.Key);
                var snapshot = ClimateSnapshot();
                if (snapshot.LightingPresetId != item.Light || snapshot.BattleParticles?.PresetId != item.Air)
                    throw new Exception("Preset incompleto " + item.Key);
                string path = await ExportParallaxArenaAsync(outputDir);
                var check = IAPunkParallaxArena.TryResolve(path);
                if (check?.LightingPresetId != item.Light || check.Layers.Length != (IsRain(item.Air) ? 7 : 5))
                    throw new Exception("Pacote incompatível " + item.Key);
                if (IsRain(item.Air) && (check.BattleParticles?.Enabled != false || check.Layers[^1].AmbientDriftX >= 0))
                    throw new Exception("Chuva sem deriva ou com faíscas residuais.");
                GD.Print($"MAP_PACKAGE {item.Key} {path}");
                if (item.Key == "entardecer" || item.Key == "tempestade")
                {
                    string profile = WritePreviewProfile(path);
                    if (CombatCinemaStore.Load(profile).Background != Path.GetFullPath(path).Replace('\\', '/'))
                        throw new Exception("Perfil de prévia apontou para outra arena.");
                }
            }
            mapParticlesPresetOpt.EmitSignal(OptionButton.SignalName.ItemSelected, Array.IndexOf(ParticleChoices, "chuva_leve"));
            rainDirection.Select(1);
            periodButtons[4].EmitSignal(BaseButton.SignalName.Pressed);
            GetWindow().Size = new Vector2I(1280, 720);
            await Capture("noite-chuva");
            if (!RainActive || period?.Key != "noite" || document.BattleParticles?.PresetId != "chuva_leve")
                throw new Exception("Período sobrescreveu a escolha manual.");
            string manual = await ExportParallaxArenaAsync(outputDir);
            if (IAPunkParallaxArena.TryLoad(manual)?.Layers.Last().AmbientDriftX is not > 0)
                throw new Exception("Direção de chuva incorreta.");
            mapParticlesPresetOpt.EmitSignal(OptionButton.SignalName.ItemSelected, Array.IndexOf(ParticleChoices, "desligado"));
            if (previewAir!.Visible) throw new Exception("Partículas ainda visíveis.");
            periodButtons[1].EmitSignal(BaseButton.SignalName.Pressed);
            ImportClimate(Path.Combine(Path.GetDirectoryName(manual)!, "clima.json"));
            if (period?.Key != "noite" || !RainActive || rainDirection.Selected != 1)
                throw new Exception("Falha ao importar clima independente.");
            if (System.Text.Json.JsonSerializer.Serialize(document.Layers) != originalLayers)
                throw new Exception("O clima alterou alguma camada de autoria.");
            inspectorTabs.CurrentTab = 0;
            if (climateSurface != null || !stageOverlay.Visible) throw new Exception("A prévia permaneceu na montagem.");
            await ExportWithDialog(outputDir);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var complete = GetChildren().OfType<AcceptDialog>().FirstOrDefault(d => d.Title == "Pacote exportado");
            if (complete == null || !complete.Visible) throw new Exception("Falha na confirmação de exportação.");
            complete.EmitSignal(AcceptDialog.SignalName.CustomAction, new StringName("profile"));
            if (!complete.DialogText.Contains("--cinematic-profile=")) throw new Exception(complete.DialogText);
            complete.Hide();
            complete.QueueFree();
            GD.Print("MAP_CLIMATE_AUDIT_PASS");
            GD.Print("MAP_PARALLAX_STUDIO_AUDIT_PASS");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("MAP_PARALLAX_STUDIO_AUDIT_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }
}
