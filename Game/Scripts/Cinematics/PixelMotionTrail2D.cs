using System;
using System.Collections.Generic;
using Godot;
using Threadbound.Presentation;

namespace Threadbound.Cinematics;

/// <summary>
/// Reusable pixel-art deterministic motion blur / ghost trail component for sprites, dashes, and projectiles.
/// </summary>
[GlobalClass]
public partial class PixelMotionTrail2D : Node2D {
    private static Shader? cachedGhostShader;

    private readonly DeterministicMotionTrail<Texture2D> trail = new();
    private readonly List<MotionTrailGhost<Texture2D>> frameGhosts = new(16);
    private double internalClockSec;
    private ShaderMaterial? ghostMaterial;

    [Export] public Sprite2D? TargetSprite { get; set; }
    [Export] public bool Enabled { get; set; } = true;
    [Export(PropertyHint.Range, "1,12,1")] public int GhostCount { get; set; } = 5;
    [Export(PropertyHint.Range, "4,250,1")] public float SampleIntervalMs { get; set; } = 28f;
    [Export(PropertyHint.Range, "0,4000,10")] public float MinSpeedPxPerSec { get; set; } = 220f;
    [Export(PropertyHint.Range, "0,1,0.02")] public float StartOpacity { get; set; } = 0.62f;
    [Export(PropertyHint.Range, "0,1,0.02")] public float EndOpacity { get; set; } = 0.12f;
    [Export] public Color GhostColor { get; set; } = new("f5ce79");
    [Export] public bool SilhouetteTint { get; set; } = true;
    [Export] public bool PixelSnap { get; set; } = true;
    [Export] public bool ForceEmit { get; set; }

    public int ActiveGhostCount => trail.Count;

    public static ShaderMaterial CreateGhostShaderMaterial(bool silhouetteTint) {
        cachedGhostShader ??= new Shader {
            Code = """
            shader_type canvas_item;
            render_mode blend_mix, unshaded;
            uniform float silhouette_mix : hint_range(0.0, 1.0) = 1.0;
            uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.08;
            varying vec4 v_modulate;
            void vertex() {
                v_modulate = COLOR;
            }
            void fragment() {
                vec4 tex = texture(TEXTURE, UV);
                if (tex.a <= alpha_cutoff) {
                    discard;
                }
                vec3 tinted = mix(tex.rgb * v_modulate.rgb, v_modulate.rgb, silhouette_mix);
                COLOR = vec4(tinted, tex.a * v_modulate.a);
            }
            """
        };
        var mat = new ShaderMaterial { Shader = cachedGhostShader };
        mat.SetShaderParameter("silhouette_mix", silhouetteTint ? 1.0f : 0.0f);
        return mat;
    }

    public static void SyncGhostMaterial(ShaderMaterial material, bool silhouetteTint) {
        material.SetShaderParameter("silhouette_mix", silhouetteTint ? 1.0f : 0.0f);
    }

    public override void _Ready() {
        TopLevel = true;
        TextureFilter = TextureFilterEnum.Nearest;
        ghostMaterial = CreateGhostShaderMaterial(SilhouetteTint);
        Material = ghostMaterial;
        TargetSprite ??= GetParentOrNull<Sprite2D>();
    }

    public override void _Process(double delta) {
        StepTrail(delta);
    }

    public void ClearTrail() {
        trail.Clear();
        frameGhosts.Clear();
        internalClockSec = 0d;
        QueueRedraw();
    }

    public void StepTrail(double delta) {
        Sprite2D? sprite = TargetSprite ?? GetParentOrNull<Sprite2D>();
        if (!Enabled || sprite is null || sprite.Texture is null || !sprite.IsVisibleInTree()) {
            if (trail.Count > 0) {
                ClearTrail();
            }
            return;
        }

        double dt = Math.Max(0d, delta);
        internalClockSec += dt;
        var settings = BuildSettings();
        Vector2 globalPos = sprite.GlobalPosition;
        Vector2 globalScale = sprite.GlobalScale;
        if (ghostMaterial is not null) {
            SyncGhostMaterial(ghostMaterial, settings.SilhouetteTint);
        }

        trail.Step(
            dt,
            internalClockSec,
            globalPos.X,
            globalPos.Y,
            sprite.GlobalRotation,
            globalScale.X,
            globalScale.Y,
            sprite.FlipH,
            sprite.Texture,
            settings,
            ForceEmit);
        QueueRedraw();
    }

    public override void _Draw() {
        var settings = BuildSettings();
        trail.EvaluateGhosts(settings, internalClockSec, frameGhosts);
        if (frameGhosts.Count == 0) {
            return;
        }

        Sprite2D? sprite = TargetSprite ?? GetParentOrNull<Sprite2D>();
        bool centered = sprite?.Centered ?? true;
        Vector2 offset = sprite?.Offset ?? Vector2.Zero;

        foreach (MotionTrailGhost<Texture2D> ghost in frameGhosts) {
            Texture2D tex = ghost.Sample.Visual;
            Vector2 texSize = tex.GetSize();
            if (texSize.X <= 0f || texSize.Y <= 0f) continue;

            float sx = ghost.Sample.FlipH ? -MathF.Abs(ghost.Sample.ScaleX) : MathF.Abs(ghost.Sample.ScaleX);
            float sy = MathF.Abs(ghost.Sample.ScaleY);
            DrawSetTransform(new Vector2(ghost.Sample.X, ghost.Sample.Y), ghost.Sample.Rotation, new Vector2(sx, sy));

            Vector2 topLeft = centered ? (-texSize * 0.5f + offset) : offset;
            Color tint = new Color(GhostColor.R, GhostColor.G, GhostColor.B, GhostColor.A * ghost.Alpha);
            DrawTextureRect(tex, new Rect2(topLeft, texSize), false, tint);
        }

        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private MotionTrailSettings BuildSettings() => new() {
        Enabled = Enabled,
        GhostCount = Math.Clamp(GhostCount, 1, 12),
        SampleIntervalMs = Math.Clamp(SampleIntervalMs, 4f, 250f),
        MinSpeedPxPerSec = Math.Clamp(MinSpeedPxPerSec, 0f, 4000f),
        StartOpacity = Math.Clamp(StartOpacity, 0f, 1f),
        EndOpacity = Math.Clamp(EndOpacity, 0f, 1f),
        SilhouetteTint = SilhouetteTint,
        PixelSnap = PixelSnap,
        ProjectileColor = "#" + GhostColor.ToHtml(false)
    };
}
