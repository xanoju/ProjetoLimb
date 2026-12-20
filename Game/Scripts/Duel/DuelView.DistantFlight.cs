using Godot;

/// <summary>
/// Background life: two loose flocks crossing the far horizon. Drawn between the far skyline and the
/// mid hangar (ZIndex −29, after the parallax sky/skyline) so the buildings occlude them like real depth.
/// Low opacity, small, muted colour and a slow parallax drift — they add scale without competing with the fight.
/// Purely ambient: deterministic pattern, no Core/RNG involvement, disabled with reduced motion.
/// </summary>
public partial class DuelView
{
    private DuelDrawOverlay? distantFlightOverlay;
    private double distantFlightClock;

    private readonly record struct FlockBird(float Dx, float Dy, float Size, float Phase);
    private readonly record struct Flock(float Speed, float Height, float Phase, float Depth, FlockBird[] Birds);

    // Normalised stage space: Height is the fraction of the sky band (0 = top of stage, 1 = horizon).
    private static readonly Flock[] DistantFlocks =
    [
        // Crosses the open sky band just above the far roofline (right side stays visible in planning and combat).
        new(Speed: -22f, Height: .62f, Phase: .28f, Depth: 1f,
        [
            new(0, 0, 10.5f, 0f), new(-21, 7, 9.5f, 1.3f), new(-38, 15, 9f, 2.1f), new(-15, -8, 9f, .7f),
            new(-33, -15, 8.5f, 2.8f), new(-55, 22, 8f, 3.6f), new(-50, -22, 8f, 4.4f)
        ]),
        // Higher, smaller and slower: drifts past the moon above the gantry.
        new(Speed: 14f, Height: .07f, Phase: .25f, Depth: .85f,
        [
            new(0, 0, 8.5f, .4f), new(16, 6, 8f, 1.9f), new(30, -5, 7.5f, 3.1f), new(44, 8, 7f, 4.6f)
        ])
    ];

    private void CreateDistantFlightOverlay()
    {
        if (IsToolPreview || distantFlightOverlay is not null) return;
        distantFlightOverlay = new DuelDrawOverlay
        {
            Name = "DuelDistantFlightOverlay",
            ZIndex = -29, // re-synced every frame to sit right behind mid_hangar's first draw
            MouseFilter = MouseFilterEnum.Ignore,
            Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded },
            OnDraw = DrawDistantFlightOn
        };
        distantFlightOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(distantFlightOverlay);
    }

    private void TickDistantFlight(double delta)
    {
        if (distantFlightOverlay is null) return;
        distantFlightClock += delta;
        // Sit just behind the mid hangar: one Z below its first draw (ties resolve in tree order → above the skyline).
        if (duelLitStage?.BackgroundLayerZ("mid_hangar") is int midZ && distantFlightOverlay.ZIndex != midZ - 1)
            distantFlightOverlay.ZIndex = midZ - 1;
        distantFlightOverlay.QueueRedraw();
    }

    private void DrawDistantFlightOn(CanvasItem surface)
    {
        if (!LitActive || ReducedMotion || displayed is null) return;
        surface.DrawSetTransform(Vector2.Zero);
        Rect2 stage = ReferenceHudActive ? IAPunkHudSpace.Fit(Size).Bounds : arenaRect;
        if (stage.Size.X <= 1f || stage.Size.Y <= 1f) return;

        float horizonY;
        if (parallaxArena is not null) parallaxArena.ComputeFloorBandScreenY(CurrentParallaxCamera(), out horizonY, out _);
        else horizonY = stage.Position.Y + stage.Size.Y * .52f;
        float skyTop = stage.Position.Y + stage.Size.Y * .06f;
        float band = MathF.Max(40f, horizonY - skyTop);
        float unit = stage.Size.Y / 800f;

        // Far-layer parallax: the flocks barely react to the camera, which sells distance.
        float parallax = -(ArenaCenter - 720f) * ArenaPixelsPerUnit * .1f;
        float t = (float)distantFlightClock;
        float loop = stage.Size.X + 260f * unit;
        // Combat focus: keep them even quieter while the fighters are engaged.
        float focusQuiet = Mathf.Lerp(1f, .7f, ReferenceHudActive && cinemaHudView is not null ? cinemaHudView.ReferenceCombatBlend : 0f);

        foreach (var flock in DistantFlocks)
        {
            float travel = (flock.Phase * loop + t * flock.Speed * unit) % loop;
            if (travel < 0) travel += loop;
            float baseX = flock.Speed >= 0 ? stage.Position.X - 130f * unit + travel : stage.End.X + 130f * unit - travel;
            float baseY = skyTop + band * flock.Height + MathF.Sin(t * .35f + flock.Phase * 6f) * 5f * unit;
            float dirSign = MathF.Sign(flock.Speed);
            // Darker than the sky, muted against the fighters; a faint moonlit edge keeps them legible over dark structures.
            var ink = new Color(.05f, .06f, .1f, .62f * flock.Depth * focusQuiet);
            var rim = new Color(.55f, .63f, .8f, .2f * flock.Depth * focusQuiet);

            foreach (var bird in flock.Birds)
            {
                Vector2 p = new(baseX + parallax * flock.Depth + bird.Dx * dirSign * unit,
                    baseY + bird.Dy * unit + MathF.Sin(t * 1.3f + bird.Phase) * 1.6f * unit);
                if (p.X < stage.Position.X - 20f || p.X > stage.End.X + 20f || p.Y > horizonY) continue;
                float s = bird.Size * unit * flock.Depth;
                float flap = MathF.Sin(t * 6.2f + bird.Phase * 1.7f);          // −1 wings down … 1 wings up
                float wingY = -s * (.15f + .45f * flap);
                float elbowY = -s * (.05f + .2f * flap);
                Vector2[] wing =
                [
                    p + new Vector2(-s, wingY), p + new Vector2(-s * .45f, elbowY), p,
                    p + new Vector2(s * .45f, elbowY), p + new Vector2(s, wingY)
                ];
                surface.DrawPolyline(wing, rim, MathF.Max(2.2f, 3.2f * unit), true);
                surface.DrawPolyline(wing, ink, MathF.Max(1.4f, 2f * unit), true);
            }
        }
    }
}
