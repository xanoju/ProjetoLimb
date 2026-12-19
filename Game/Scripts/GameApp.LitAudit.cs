using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class GameApp
{
    private async System.Threading.Tasks.Task RunLitSkillsAudit(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        resultsPath = outputDir;
        var checks = new List<string>();
        void Need(bool ok, string msg)
        {
            if (!ok) throw new Exception("LIT_AUDIT_FAIL: " + msg);
            checks.Add(msg);
            GD.Print("LIT_AUDIT_CHECK: " + msg);
        }

        try
        {
            GetWindow().Size = new Vector2I(1920, 1080);
            await Frames(8);

            // 1. Open CharacterStudio -> Skills -> Animation Modal -> Luzes Lit
            ShowCharacterEditor();
            await Frames(10);
            var studio = characterStudio ?? throw new Exception("CharacterStudio not mounted");

            await Click("CEPage2");
            await Frames(6);
            await Click("CEOpenCoinLit");
            await Frames(8);

            var modal = studio.FindChildren("*", "Control", true, false).FirstOrDefault(n => n.Name == "CEAnimationModal") as Control
                ?? throw new Exception("CEAnimationModal did not open");
            var litPanel = modal.FindChild("CELitConfigPanel", true, false) as Control
                ?? throw new Exception("CELitConfigPanel missing");
            Need(litPanel.Visible, "CELitConfigPanel opened on Skill Coin animation modal");

            var previewCanvas = modal.FindChild("CEModalPreviewCanvas", true, false) as CharacterFrameCanvas
                ?? throw new Exception("CEModalPreviewCanvas missing");
            var litStage = modal.FindChild("CEModalLitPreview", true, false) as CharacterLitPreviewStage
                ?? throw new Exception("CEModalLitPreview missing");

            Need(litStage.IsVisibleInTree() && previewCanvas.LitPreviewActive, "CharacterLitPreviewStage active inside CEModalPreviewHost");
            Need(previewCanvas.Frame is not null, "Skill frame sprite loaded");

            // Verify Normal Map + Specular + LightOccluder2D generation
            var canvasTex = LitSpriteAssetCache.GetCanvasTexture(previewCanvas.Frame!, "lit_audit_sprite_probe", 1.35f, false, 0.45f, true);
            Need(canvasTex.NormalTexture is not null && canvasTex.SpecularTexture is not null, "CanvasTexture generated NormalTexture + SpecularTexture");
            var occPoly = LitSpriteAssetCache.GetOccluder(previewCanvas.Frame!, "lit_audit_sprite_probe");
            Need(occPoly is not null && occPoly.Polygon.Length >= 3, $"LightOccluder2D generated contour polygon ({occPoly?.Polygon.Length ?? 0} vertices)");

            // Add 4 distinct Lit presets (Point, Line, Subtract, Spot)
            foreach (var preset in new[] { "impact_flash", "neon_slash", "shadow_aura", "spotlight" })
            {
                await Click("CEModalLightPreset_" + preset);
                await Frames(4);
            }

            int countAfterAdd = SkillLightDefinition.ActiveLights(previewCanvas.AnimationData!, previewCanvas.FrameIndex, previewCanvas.TimeMs).Count;
            var allClipLights = CharacterDirectorData.Lights(previewCanvas.AnimationData!).ToArray();
            Need(allClipLights.Length >= 4 && countAfterAdd >= 3, $"Added 4 presets (clip total={allClipLights.Length}, active={countAfterAdd})");

            // Verify Ctrl+Z undo & Ctrl+Y redo cleanly
            var undoEvDown = new InputEventKey { Keycode = Key.Z, CtrlPressed = true, Pressed = true };
            var undoEvUp = new InputEventKey { Keycode = Key.Z, CtrlPressed = true, Pressed = false };
            GetViewport().PushInput(undoEvDown, true); await Frames(1);
            GetViewport().PushInput(undoEvUp, true); await Frames(4);
            int countAfterUndo = CharacterDirectorData.Lights(previewCanvas.AnimationData!).Count();
            Need(countAfterUndo == allClipLights.Length - 1, $"Ctrl+Z undid last light ({allClipLights.Length} -> {countAfterUndo})");

            var redoEvDown = new InputEventKey { Keycode = Key.Y, CtrlPressed = true, Pressed = true };
            var redoEvUp = new InputEventKey { Keycode = Key.Y, CtrlPressed = true, Pressed = false };
            GetViewport().PushInput(redoEvDown, true); await Frames(1);
            GetViewport().PushInput(redoEvUp, true); await Frames(4);
            int countAfterRedo = CharacterDirectorData.Lights(previewCanvas.AnimationData!).Count();
            Need(countAfterRedo == allClipLights.Length, $"Ctrl+Y redid last light ({countAfterUndo} -> {countAfterRedo})");

            // Warm WorldSDF & capture CharacterStudio screenshot
            await Frames(36);
            await Screenshot("lit_01_character_studio");

            // Close modal and CharacterStudio via real UI close button
            await Click("CEModalDone");
            await Frames(4);
            if (IsInstanceValid(characterStudio))
            {
                await Click("CEClose");
                await Frames(3);
                if (studio.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Text == "Confirmar" && b.IsVisibleInTree()) is { } confirmLeave)
                {
                    var p = confirmLeave.GetGlobalRect().GetCenter();
                    GetViewport().PushInput(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.Left, Pressed = true }, true);
                    await Frames(1);
                    GetViewport().PushInput(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.Left, Pressed = false }, true);
                    await Frames(4);
                }
            }
            if (IsInstanceValid(characterStudio))
            {
                RemoveChild(characterStudio);
                characterStudio.QueueFree();
                characterStudio = null;
                await Frames(3);
            }

            // 2. DuelView with authored skill lights on player skills + normal maps + occluders + post-processing
            string library = ProjectSettings.GlobalizePath("res://CharacterLibrary");
            var clonedPlayer = CharacterLibrary.Read(library, "paladino_duelo");
            foreach (var sk in clonedPlayer["skills"]!.AsArray().OfType<JsonObject>())
            {
                foreach (var coin in sk["coins"]!.AsArray().OfType<JsonObject>())
                {
                    foreach (string face in new[] { "heads", "tails", "victory" })
                    {
                        string animId = coin[face]?.ToString() ?? "";
                        var animObj = clonedPlayer["animations"]!.AsArray().OfType<JsonObject>().FirstOrDefault(a => a["id"]?.ToString() == animId);
                        if (animObj?["frames"] is not JsonArray fs || fs.Count == 0) continue;
                        foreach (var fr in fs.OfType<JsonObject>())
                        {
                            fr["lights"] ??= new JsonArray();
                            var pLight = SkillLightDefinition.Create("impact_flash", 280, 190, 140, 512, 512);
                            pLight["radius"] = 360.0;
                            pLight["energy"] = 3.8;
                            pLight["mask"] = "all";
                            fr["lights"]!.AsArray().Add(pLight);

                            var lineLight = SkillLightDefinition.Create("neon_slash", 290, 190, 140, 512, 512);
                            lineLight["radius"] = 280.0;
                            lineLight["energy"] = 3.2;
                            lineLight["mask"] = "all";
                            fr["lights"]!.AsArray().Add(lineLight);
                        }
                    }
                }
            }

            selectedDuelCharacter = "paladino_duelo";
            selectedDuelEnemy = "brawler_robot";

            duelView = new DuelView
            {
                Name = "DuelMode2LitAudit",
                PlayerCharacterId = selectedDuelCharacter,
                EnemyCharacterId = selectedDuelEnemy,
                PlayerDocumentOverride = clonedPlayer
            };
            AddChild(duelView);
            await Frames(42);

            var diagIdle = JsonNode.Parse(duelView.GetLitDiagnosticsJson())!.AsObject();
            Need(diagIdle["LitActive"]?.GetValue<bool>() == true, "DuelLitStage active in Duel Mode");
            Need(diagIdle["PostLayer"]?.GetValue<int>() == 10 && diagIdle["HudLayer"]?.GetValue<int>() == 30,
                $"LitPostProcess layer ({diagIdle["PostLayer"]}) isolated strictly below DuelHudLayer ({diagIdle["HudLayer"]})");
            Need((diagIdle["ActiveOccluders"]?.GetValue<int>() ?? 0) >= 1,
                $"Real fighter LightOccluder2Ds active ({diagIdle["ActiveOccluders"]})");

            await Screenshot("lit_02_duel_idle");

            // Click real card on DuelHudLayer (Layer 30) & start combat
            for (int c = 0; c < Math.Max(1, duelView.Session.ActionLimit); c++)
            {
                duelView.Select(c);
                await Frames(2);
            }
            await Click("DuelConfirm");

            int peakLights = 0;
            bool capturedFlash = false;
            for (int f = 0; f < 3600 && duelView.Busy; f++)
            {
                await Frames(1);
                int curLights = duelView.LitStageNode?.ActiveSkillLightCount ?? 0;
                if (curLights > peakLights) peakLights = curLights;
                if (!capturedFlash && curLights >= 2)
                {
                    await Frames(2);
                    await Screenshot("lit_03_duel_skill_flash");
                    capturedFlash = true;
                }
            }
            Need(peakLights >= 2 && capturedFlash, $"Active skill lights ignited dynamically in DuelView (peak={peakLights})");

            // Wait for combat round to return to idle/planning
            for (int f = 0; f < 3600 && duelView.Busy; f++)
                await Frames(1);
            await Frames(15);
            Need(!duelView.Busy, "Duel round finished before opening Atmosfera Lit panel");

            // Apply dramatic preset & open Atmosfera Lit panel via real HUD button click
            duelView.ApplyLitAtmospherePreset("noite_dramatica");
            await Click("DuelTools");
            await Frames(3);
            await Click("DuelLitAtmosphereBtn");
            await Frames(8);

            var diagPanel = JsonNode.Parse(duelView.GetLitDiagnosticsJson())!.AsObject();
            Need(diagPanel["PanelVisible"]?.GetValue<bool>() == true, "Atmosfera Lit panel opened via HUD drawer on DuelHudLayer");
            await Screenshot("lit_04_duel_atmosphere_panel");

            if (IsInstanceValid(duelView))
            {
                duelView.QueueFree();
                await Frames(2);
            }

            File.WriteAllText(Path.Combine(outputDir, "results.json"), JsonSerializer.Serialize(new
            {
                passed = true,
                checks,
                diagIdle,
                peakDuelSkillLights = peakLights,
                diagPanel
            }, DuelLitAtmosphere.Json));

            GD.Print("LIT_SKILLS_AUDIT_PASS " + outputDir);
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outputDir, "results.json"), JsonSerializer.Serialize(new
            {
                passed = false,
                error = ex.ToString(),
                checks
            }, DuelLitAtmosphere.Json));
            GD.PushError(ex.ToString());
            GetTree().Quit(9);
        }
    }
}
