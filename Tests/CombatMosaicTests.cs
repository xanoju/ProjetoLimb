using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public static class CombatMosaicTests
{
    public static void Run(Action<string, Action> test, Action<bool, string> check, Action<double, double> near, Action<Action> throws)
    {
        test("MOSAIC-presets-and-validation", () =>
        {
            check(CombatMosaicSettings.Presets.Count == 5, "Five mosaic presets registered");
            var cfg = new CombatMosaicSettings();
            cfg.Validate();
            check(cfg.Preset == "feixe_velocidade", "Default mosaic preset uses Speed Beams");
            check(cfg.DarkTintOpacity <= 0.10f && cfg.BlurStrength > 0f, "Defaults prioritize subtle blur over opaque black bars");
            check(cfg.DarkBaseOpacity is >= 0.80f and <= 1.0f && cfg.DarkBaseWidth is >= 0.50f and <= 1.0f, "Defaults include graded dark edge base fading into speed beams");

            foreach (var p in CombatMosaicSettings.Presets)
            {
                cfg.ApplyPreset(p.Id);
                cfg.Validate();
                check(CombatMosaicSettings.ResolveStyleIndex(p.Id) == p.StyleIndex, "Style index matches " + p.Id);
            }

            cfg.LineSpeed = 99f;
            throws(cfg.Validate);
            cfg.LineSpeed = 2.9f;
            cfg.DarkBaseOpacity = 2.0f;
            throws(cfg.Validate);
        });

        test("MOSAIC-mirrored-action-slopes", () =>
        {
            var cfg = new CombatMosaicSettings();
            var advP = cfg.ResolveTarget(CombatMosaicActionKind.Advance, actorIsPlayer: true);
            var advE = cfg.ResolveTarget(CombatMosaicActionKind.Advance, actorIsPlayer: false);
            near(advP.TopSlope, 0.0);
            near(advE.TopSlope, 0.0);
            check(advP.FlowDirection > 0 && advE.FlowDirection < 0, "Advance stays horizontal and flows toward target");

            var defP = cfg.ResolveTarget(CombatMosaicActionKind.Defense, actorIsPlayer: true);
            var defE = cfg.ResolveTarget(CombatMosaicActionKind.Defense, actorIsPlayer: false);
            check(defP.TopSlope < 0f && defP.BottomSlope < 0f, "Player defense tilts diagonally toward left defender");
            check(defE.TopSlope > 0f && defE.BottomSlope > 0f, "Enemy defense tilts diagonally toward right defender");

            var hitP = cfg.ResolveTarget(CombatMosaicActionKind.Impact, actorIsPlayer: true, heavy: true);
            var hitE = cfg.ResolveTarget(CombatMosaicActionKind.Impact, actorIsPlayer: false, heavy: true);
            check(hitP.TopSlope > Math.Abs(defE.TopSlope) - 0.5f && hitP.TopSlope > 0f, "Player impact tilts diagonally toward enemy target");
            check(hitE.TopSlope < 0f, "Enemy impact tilts diagonally toward player target");
            check(hitP.SpeedMultiplier > advP.SpeedMultiplier, "Impact accelerates line sweep");
        });

        test("MOSAIC-profile-json-roundtrip-backcompat", () =>
        {
            var legacyJson = """
            {
              "Version": 1,
              "Enabled": true,
              "Background": "res://Art/Direction/background.png"
            }
            """;
            var loaded = JsonSerializer.Deserialize<CombatCinemaProfile>(legacyJson, CombatCinemaProfile.Json)!;
            loaded.Validate();
            check(loaded.Mosaic.Enabled && loaded.Mosaic.HidePlanningInCombat && loaded.Mosaic.ExpandArenaInCombat, "Legacy profiles receive valid default mosaic settings");

            loaded.Mosaic.ApplyPreset("mosaico_vidro");
            loaded.Mosaic.CompactTopScale = 0.68f;
            loaded.Mosaic.LineSpeed = 3.1f;
            loaded.Mosaic.DarkTintOpacity = 0.0f;
            var copy = loaded.Copy();
            copy.Validate();
            check(copy.Mosaic.Preset == "mosaico_vidro" && Math.Abs(copy.Mosaic.CompactTopScale - 0.68f) < 0.001f, "Mosaic config round-trips cleanly");
        });

        test("FRAME-independent-xy-scale", () =>
        {
            var legacy = new JsonObject { ["scale"] = 1.25 };
            var (lx, ly) = CharacterAnimationProfile.FrameScale(legacy);
            near(1.25f, lx);
            near(1.25f, ly);

            CharacterAnimationProfile.SetFrameScale(legacy, 1.45f, 0.85f);
            var (sx, sy) = CharacterAnimationProfile.FrameScale(legacy);
            near(1.45f, sx);
            near(0.85f, sy);
            check(legacy["scale_x"] is not null && legacy["scale_y"] is not null, "Non-uniform X/Y scales are persisted separately");

            CharacterAnimationProfile.SetFrameScale(legacy, 1.15f, 1.15f);
            check(legacy["scale_x"] is null && legacy["scale_y"] is null, "Equal X/Y collapses cleanly back to uniform scale");
            near(1.15, CharacterAnimationProfile.Number(legacy, "scale", 1.0));
        });

        test("RECIPES-clamp-roll-contact-order", () =>
        {
            var doc = new JsonObject
            {
                ["id"] = "test_fighter",
                ["animations"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["id"] = "a1",
                        ["origin"] = new JsonArray(0.5, 0.85),
                        ["impact_frame"] = 0,
                        ["director"] = new JsonObject
                        {
                            ["version"] = 1,
                            ["exact_frames"] = true,
                            ["events"] = new JsonObject
                            {
                                ["roll"] = new JsonObject { ["frame"] = "f1", ["offset_ms"] = 25 },
                                ["impact"] = new JsonObject { ["frame"] = "f1", ["offset_ms"] = 0 }
                            }
                        },
                        ["frames"] = new JsonArray
                        {
                            new JsonObject { ["id"] = "f1", ["sprite"] = "res://fake.png", ["duration_ms"] = 100 },
                            new JsonObject { ["id"] = "f2", ["sprite"] = "res://fake.png", ["duration_ms"] = 100 }
                        }
                    }
                },
                ["skills"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["id"] = "s1",
                        ["coins"] = new JsonArray
                        {
                            new JsonObject { ["heads"] = "a1" }
                        }
                    }
                }
            };
            var recipes = CharacterAnimationProfile.Recipes(doc, "player").ToArray();
            check(recipes.Length == 1, "Recipes builds cleanly without throwing when impact precedes roll");
            check(recipes[0].Marker("roll").Time <= recipes[0].Contact, "Clamped roll never exceeds contact");
        });

        test("PREP-frame-and-contact-queries", () =>
        {
            var fr = new JsonObject { ["id"] = "f0", ["duration_ms"] = 100 };
            check(!CharacterAnimationProfile.IsPrepFrame(fr), "Prep disabled by default");
            near(0, CharacterAnimationProfile.PrepSlot(fr));

            CharacterAnimationProfile.SetPrepFrame(fr, true, -3);
            check(CharacterAnimationProfile.IsPrepFrame(fr), "SetPrepFrame enables prep_point");
            check(CharacterAnimationProfile.PrepSlot(fr) == -3, "PrepSlot preserves -3");

            CharacterAnimationProfile.SetPrepFrame(fr, true, -99);
            check(CharacterAnimationProfile.PrepSlot(fr) == -5, "PrepSlot clamps to [-5, 0]");

            CharacterAnimationProfile.SetPrepFrame(fr, true, 0);
            check(CharacterAnimationProfile.IsPrepFrame(fr) && CharacterAnimationProfile.PrepSlot(fr) == 0, "Slot 0 stays enabled");

            CharacterAnimationProfile.SetPrepFrame(fr, false);
            check(!CharacterAnimationProfile.IsPrepFrame(fr) && fr["prep_slot"] is null, "SetPrepFrame(false) removes keys");

            var multiHit = new JsonObject
            {
                ["frames"] = new JsonArray
                {
                    new JsonObject { ["duration_ms"] = 100, ["prep_point"] = true, ["prep_slot"] = -1 },
                    new JsonObject { ["duration_ms"] = 100, ["contacts"] = new JsonObject { ["offense"] = new JsonObject { ["x"] = 10, ["y"] = 10 } } },
                    new JsonObject { ["duration_ms"] = 200, ["contacts"] = new JsonObject { ["offense"] = new JsonObject { ["x"] = 20, ["y"] = 10 } } },
                    new JsonObject { ["duration_ms"] = 100, ["contacts"] = new JsonObject { ["receiver"] = new JsonObject { ["x"] = 30, ["y"] = 10 } } }
                }
            };
            check(CharacterAnimationProfile.FirstOffenseContactFrame(multiHit) == 1, "First offense contact frame is 1");
            check(CharacterAnimationProfile.LastOffenseContactFrame(multiHit) == 2, "Last offense contact frame is 2");
            check(CharacterAnimationProfile.FirstReceiverContactFrame(multiHit) == 3, "First receiver contact frame is 3");
            near(0.20, CharacterAnimationProfile.DashPrepEndFraction(multiHit));

            var allPrep = new JsonObject
            {
                ["frames"] = new JsonArray
                {
                    new JsonObject { ["duration_ms"] = 100, ["prep_point"] = true },
                    new JsonObject { ["duration_ms"] = 100, ["prep_point"] = true }
                }
            };
            near(0.55, CharacterAnimationProfile.DashPrepEndFraction(allPrep));
        });
    }
}
