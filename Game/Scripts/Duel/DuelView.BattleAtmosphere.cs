using Godot;
using Threadbound.Cinematics;
using Threadbound.Core.Duel;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class DuelView
{
    private CutInBandCue? battleCutIn;
    private const float CutInSeconds = CutInBandRenderer.DurationSeconds;
    private float cutInAge;
    private Color contactTint = Gold;
    private GradientTexture2D? battleGlow;
    private readonly Dictionary<string, Texture2D?> cutInTextureCache = new(StringComparer.OrdinalIgnoreCase);

    private string? BattlePortraitId(bool player) =>
        (player ? editorCharacter : enemyCharacter)?["id"]?.GetValue<string>()
        ?? (player ? PlayerCharacterId : EnemyCharacterId);

    private Color BattleAccent(bool player) =>
        CutInBandRenderer.AccentFor(BattlePortraitId(player), ActorThemeProfile(player));

    private void PrepareCutInFocus(bool player)
    {
        string actor = player ? "player" : "enemy";
        var profile = cinematicActors[actor];
        if (IsToolPreview || !profile.CutIn.AutoFocus) return;
        var framed = CutInBandRenderer.FramePortrait(profile.CutIn, ResolveFighterPortrait(player));
        cinematicActors[actor] = profile with { CutIn = framed };
    }

    private BattleAtmosphereParticles ActiveBattleParticles() => litAtmosphere.EnsureParticles();

    private Texture2D? ResolveCutInPortrait(bool player, CharacterCutInSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.ImagePath))
        {
            if (cutInTextureCache.TryGetValue(settings.ImagePath, out var cached))
                return cached ?? ResolveFighterPortrait(player);
            Texture2D? loaded = null;
            try
            {
                string disk = settings.ImagePath.StartsWith("res://", StringComparison.Ordinal)
                    ? ProjectSettings.GlobalizePath(settings.ImagePath)
                    : settings.ImagePath;
                if (File.Exists(disk))
                {
                    using var img = Image.LoadFromFile(disk);
                    if (img is not null && !img.IsEmpty())
                        loaded = ImageTexture.CreateFromImage(img);
                }
                if (loaded is null && ResourceLoader.Exists(settings.ImagePath))
                    loaded = ResourceLoader.Load<Texture2D>(settings.ImagePath);
            }
            catch { loaded = null; }
            cutInTextureCache[settings.ImagePath] = loaded;
            if (loaded is not null) return loaded;
        }
        return ResolveFighterPortrait(player);
    }

    private void BeginBattleCutIn(DuelEvent won)
    {
        if (!ReferenceHudActive || IsToolPreview || displayed is null || won.Actor is not ("player" or "enemy")) return;
        bool player = won.Actor == "player";
        var settings = cinematicActors.TryGetValue(won.Actor, out var prof)
            ? prof.CutIn
            : CharacterCutInSettings.Read(player ? editorCharacter : enemyCharacter, won.Actor);
        if (!settings.Enabled) return;
        if (ResolveCutInPortrait(player, settings) is not { } portrait) return;

        string name = player ? displayed.Player.Name : displayed.Enemy.Name;
        string move = catalog.Skills.FirstOrDefault(s => s.Id == won.Skill)?.Name ?? "";
        battleCutIn = new CutInBandCue(
            player,
            name.ToUpperInvariant(),
            move.ToUpperInvariant(),
            BattleAccent(player),
            portrait,
            new Vector2(settings.FocusX, settings.FocusY),
            settings.CropWidth,
            settings.LooksLeft);
        cutInAge = 0;
    }

    // One soft falloff for airborne particles, floor reflections and the brief contact flash.
    private void DrawBattleGlow(CanvasItem surface, Vector2 center, Vector2 extent, Color color)
    {
        battleGlow ??= new GradientTexture2D
        {
            Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new(.5f, .5f), FillTo = new(1, .5f),
            Gradient = new Gradient
            {
                Offsets = [0, .2f, .5f, 1],
                Colors = [Colors.White, new(1, 1, 1, .65f), new(1, 1, 1, .18f), new(1, 1, 1, 0)]
            }
        };
        surface.DrawTextureRect(battleGlow, new Rect2(center - extent, extent * 2f), false, color);
    }

    private void DrawBattleAir(CanvasItem surface, bool front)
    {
        if (IsToolPreview || cinemaHud.Mode == "Ended") return;
        var space = IAPunkHudSpace.Fit(Size);
        if (space.Scale <= 0) return;
        IAPunkBattleArt.At(surface, space);
        float t = (float)clock;
        float pulse = ContactPulse;

        var particles = ActiveBattleParticles();
        if (particles.Enabled && particles.Density > 0.01f)
        {
            Color colPrimary = LitNodeFactory.ParseHex(particles.PrimaryColorHex, new Color("ff5824"));
            Color colSecondary = LitNodeFactory.ParseHex(particles.SecondaryColorHex, new Color("ffb14c"));
            Color colDust = LitNodeFactory.ParseHex(particles.DustColorHex, Pale);
            float speedMul = particles.Speed;

            // Staggered paths wrap beyond the screen. No combat random numbers or particle nodes.
            int baseCount = front ? 14 : 57;
            int count = Math.Clamp((int)MathF.Round(baseCount * particles.Density), 0, front ? 30 : 120);
            for (int i = 0; i < count; i++)
            {
                float speed = (front ? 86 + i % 5 * 12 : 16 + i % 8 * 7) * speedMul;
                float x = ((front ? 184.7f : 481.6f) * i + speed * t) % 1840f - 84f;
                float y = (front ? 279f + i * 256.3f % 409f : 177f + i * 149.3f % 518f)
                    + MathF.Sin(i * 7 + t * (front ? 2.2f : 1.7f) * speedMul) * (front ? 43f : 21f);
                float shimmer = 0.5f + 0.5f * MathF.Sin(i + t * 2.4f);
                Vector2 p = new(x, y);
                if (!front)
                {
                    float r = 0.8f * (1 + i % 4);
                    surface.DrawLine(p, p + new Vector2(r * 1.7f, -1f), new Color(colDust, 0.13f + 0.51f * shimmer), r, true);
                    continue;
                }
                Vector2 tip = new(7f + 4f * MathF.Sin(i), 5f * MathF.Cos(t * 2f + i));
                Color ember = i % 3 == 0 ? colPrimary : colSecondary;
                Color coreSpark = colSecondary.Lerp(Colors.White, 0.55f);
                float light = 0.49f + 0.30f * shimmer + 0.18f * pulse;
                DrawBattleGlow(surface, p, new(19f, 15f), new Color(ember, light * 0.53f));
                surface.DrawLine(p - tip, p, new Color(ember, light), 2.8f, true);
                surface.DrawLine(p - tip * 0.45f, p, new Color(coreSpark, light), 1.6f, true);
            }
        }

        surface.DrawSetTransform(Vector2.Zero);
        if (pulse > .005f)
        {
            Vector2 at = ArenaPoint(contactWorld);
            float intensity = pulse * pulse;
            // Keep the large pool behind the actors so highlights retain facial detail.
            if (front)
            {
                DrawBattleGlow(surface, at, new Vector2(245, 124) * space.Scale, new Color(contactTint, .22f * intensity));
                DrawBattleGlow(surface, at, new Vector2(530, 18) * space.Scale, new Color(Pale, .32f * intensity));
            }
            else
            {
                DrawBattleGlow(surface, at, new Vector2(525, 376) * space.Scale, new Color(contactTint, .86f * intensity));
                float ground = ArenaPoint(new(contactWorld.X, MathF.Max(arenaPlacement.Player.Y, arenaPlacement.Enemy.Y))).Y;
                DrawBattleGlow(surface, new(at.X, ground), new Vector2(435, 81) * space.Scale, new Color(contactTint, .68f * pulse));
            }
        }
        if (!front && battleCutIn is { } cue)
        {
            var foot = ResolveFighterFootAnchor(cue.Player);
            float fade = 1f - Mathf.SmoothStep(.22f, CutInSeconds, cutInAge);
            DrawBattleGlow(surface, ArenaPoint(new(foot.CenterX, foot.SoleY)),
                new Vector2(330, 64) * space.Scale, new Color(cue.Accent, fade * .78f));
        }
    }

    private void DrawBattleCutIn(CanvasItem surface, CutInBandCue cue) =>
        CutInBandRenderer.Draw(surface, Size, cue, cutInAge, ReducedMotion);
}
