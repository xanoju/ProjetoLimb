using System.Text.Json.Nodes;
using Threadbound.Presentation;

public static class SkillLightTests
{
    public static void Run(
        Action<string, Action> test,
        Action<bool, string> check,
        Action<double, double> near,
        Action<Action> throws,
        string outputRoot)
    {
        test("LIT-skill-light-presets-and-validation", () =>
        {
            foreach (var (presetId, _) in SkillLightDefinition.Presets)
            {
                var light = SkillLightDefinition.Create(presetId, 160, 120, 180, 512, 512);
                var errors = SkillLightDefinition.Validate(light);
                check(errors.Count == 0, $"Preset {presetId} validation failed: {string.Join("; ", errors)}");
                check(light["id"]!.ToString().StartsWith("light_", StringComparison.Ordinal), "Missing light_ id");
            }

            var slash = SkillLightDefinition.Create("neon_slash", 250, 200, 140, 512, 512);
            check(slash["type"]!.ToString() == "line", "neon_slash must be a line light");
            var aura = SkillLightDefinition.Create("shadow_aura", 250, 200, 140, 512, 512);
            check(aura["blend"]!.ToString() == "subtract", "shadow_aura must use subtract blend");
            var spot = SkillLightDefinition.Create("spotlight", 250, 200, 140, 512, 512);
            check(spot["type"]!.ToString() == "spot" && spot["mask"]!.ToString() == "fighters", "spotlight mask/type");

            var bad = SkillLightDefinition.Create("point", 100, 100, 120, 512, 512);
            bad["type"] = "lasers";
            bad["color"] = "not-hex";
            bad["energy"] = -1;
            check(SkillLightDefinition.Validate(bad).Count >= 3, "Invalid light should fail validation");
        });

        test("LIT-hybrid-frame-vs-range-sampling-and-curves", () =>
        {
            var anim = new JsonObject
            {
                ["id"] = "test_lit_clip",
                ["frames"] = new JsonArray
                {
                    new JsonObject { ["id"] = "f0", ["sprite"] = "res://a.png", ["duration_ms"] = 100 },
                    new JsonObject { ["id"] = "f1", ["sprite"] = "res://b.png", ["duration_ms"] = 120 },
                    new JsonObject { ["id"] = "f2", ["sprite"] = "res://c.png", ["duration_ms"] = 150 }
                }
            };
            var frameLight = SkillLightDefinition.Create("impact_flash", 200, 150, 120, 400, 400);
            frameLight["scope"] = "frame";
            frameLight["curve"] = "impact_pulse";
            var rangeLight = SkillLightDefinition.Create("fire_ember", 120, 180, 160, 400, 400);
            rangeLight["scope"] = "range";
            rangeLight["start_offset_ms"] = 20;
            rangeLight["duration_ms"] = 150;
            rangeLight["curve"] = "fade_out";

            anim["frames"]![1]!["lights"] = new JsonArray { frameLight, rangeLight };

            // At 50 ms (frame 0): neither active
            check(SkillLightDefinition.ActiveLights(anim, 0, 50).Count == 0, "Frame 0 must have 0 active lights");

            // At 105 ms (inside frame 1: start=100..220; range starts at 120..270): only frameLight active!
            var at105 = SkillLightDefinition.ActiveLights(anim, 1, 105);
            check(at105.Count == 1 && at105[0].Light["id"]!.ToString() == frameLight["id"]!.ToString(), "Only frame-scoped light active at 105ms");

            // At 160 ms (middle of frame 1): BOTH active, impact_pulse peaks near 1.35!
            var at160 = SkillLightDefinition.ActiveLights(anim, 1, 160);
            check(at160.Count == 2, "Both frame and range lights active at 160ms");
            check(at160.Single(x => x.Light["id"]!.ToString() == frameLight["id"]!.ToString()).IntensityFactor > 1.25f, "impact_pulse should surge near mid-duration");

            // At 250 ms (frame 2: 220..370): only rangeLight active (120+150=270)!
            var at250 = SkillLightDefinition.ActiveLights(anim, 2, 250);
            check(at250.Count == 1 && at250[0].Light["id"]!.ToString() == rangeLight["id"]!.ToString(), "Range light spans into frame 2 up to 270ms");

            // At 270 ms (exact exclusive end): neither active
            check(SkillLightDefinition.ActiveLights(anim, 2, 270).Count == 0, "Range light ends exclusively at start + duration");

            // Curve check
            var cConst = SkillLightDefinition.Create("point", 10, 10, 100, 100, 100);
            near(SkillLightDefinition.SampleEnergyFactor(cConst, 50, 100), 1.0);
            cConst["curve"] = "fade_in";
            check(SkillLightDefinition.SampleEnergyFactor(cConst, 10, 100) < SkillLightDefinition.SampleEnergyFactor(cConst, 90, 100), "fade_in grows");
            cConst["curve"] = "flash";
            check(SkillLightDefinition.SampleEnergyFactor(cConst, 15, 100) > SkillLightDefinition.SampleEnergyFactor(cConst, 90, 100), "flash spikes early then decays");
        });

        test("LIT-profile-duplicate-and-validate", () =>
        {
            var doc = new JsonObject
            {
                ["id"] = "lit_unit_char",
                ["animations"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["id"] = "atk1",
                        ["frames"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["id"] = "frame_0",
                                ["sprite"] = "res://Art/Direction/knight-sheet/slash.png",
                                ["duration_ms"] = 120,
                                ["lights"] = new JsonArray { SkillLightDefinition.Create("impact_flash", 120, 90, 120, 512, 512) }
                            }
                        }
                    }
                },
                ["skills"] = new JsonArray()
            };
            CharacterAnimationProfile.Configure(doc["animations"]![0]!.AsObject());
            string origLightId = doc["animations"]![0]!["frames"]![0]!["lights"]![0]!["id"]!.ToString();
            int dupIdx = CharacterAnimationProfile.Duplicate(doc["animations"]![0]!.AsObject(), 0);
            check(dupIdx == 1, "Duplicate inserted at index 1");
            string dupLightId = doc["animations"]![0]!["frames"]![1]!["lights"]![0]!["id"]!.ToString();
            check(origLightId != dupLightId, "Duplicate must assign distinct light id");
            check(CharacterAnimationProfile.Validate(doc).Count == 0, "Valid lights must pass CharacterAnimationProfile.Validate");

            doc["animations"]![0]!["frames"]![1]!["lights"]![0]!["mask"] = "invalid_mask";
            check(CharacterAnimationProfile.Validate(doc).Count > 0, "Invalid light mask must fail CharacterAnimationProfile.Validate");
        });

        test("LIT-sky-presets-keep-light-source", () =>
        {
            string path = Path.Combine(outputRoot, "lit-sky-test.json");
            foreach (var (id, source) in new[] { ("luar_prateado", "moon"), ("sol_da_manha", "sun") })
            {
                var preset = DuelLitAtmosphere.Preset(id).Clone();
                DuelLitAtmosphere.Save(path, preset);
                var saved = DuelLitAtmosphere.Load(path);
                check(saved.SkyLight == source && saved.DirectionalEnabled, $"Source preserved for {id}");
                near(saved.DirectionalAngleDeg, preset.DirectionalAngleDeg);
            }
            File.WriteAllText(path, "{}");
            check(DuelLitAtmosphere.Load(path).SkyLight == "", "Legacy settings keep their original lighting");
        });

        test("LIT-duel-atmosphere-presets-and-roundtrip", () =>
        {
            foreach (var (id, _) in DuelLitAtmosphere.Presets)
            {
                var p = DuelLitAtmosphere.Preset(id);
                p.Clamp();
                check(p.AmbientIntensity >= 0.05f && p.AmbientColor.StartsWith('#'), $"Preset {id} valid");
            }
            string file = Path.Combine(outputRoot, "lit-atmosphere-test.json");
            var custom = DuelLitAtmosphere.Preset("arcade_neon");
            custom.BloomIntensity = 0.91f;
            custom.NormalStrength = 1.65f;
            DuelLitAtmosphere.Save(file, custom);
            var reloaded = DuelLitAtmosphere.Load(file);
            near(Math.Round(reloaded.BloomIntensity, 4), 0.91);
            near(Math.Round(reloaded.NormalStrength, 4), 1.65);
            check(reloaded.AmbientColor == custom.AmbientColor && reloaded.HalationEnabled == custom.HalationEnabled, "Round-trip JSON preserves values");
        });
    }
}
