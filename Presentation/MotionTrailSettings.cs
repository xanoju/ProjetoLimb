using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Threadbound.Presentation;

/// <summary>
/// Deterministic configuration for pixel-art motion blur / ghost trails on fast fighters and projectiles.
/// </summary>
public sealed class MotionTrailSettings {
    private static readonly Regex HexColorPattern = new("^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$", RegexOptions.Compiled);

    public bool Enabled { get; set; } = true;
    public int GhostCount { get; set; } = 5;
    public float SampleIntervalMs { get; set; } = 28f;
    public float MinSpeedPxPerSec { get; set; } = 220f;
    public float StartOpacity { get; set; } = 0.62f;
    public float EndOpacity { get; set; } = 0.12f;
    public bool SilhouetteTint { get; set; } = true;
    public bool PixelSnap { get; set; } = true;
    public bool ActiveOnDash { get; set; } = true;
    public bool ActiveOnFastAttacks { get; set; } = true;
    public string PlayerColor { get; set; } = "#4fd1ff";
    public string EnemyColor { get; set; } = "#ff5a7a";
    public string ProjectileColor { get; set; } = "#f5ce79";

    public void Validate() {
        static void Need(bool cond, string message) {
            if (!cond) throw new InvalidDataException(message);
        }

        Need(GhostCount is >= 1 and <= 12, "MotionTrail GhostCount must be in 1..12");
        Need(SampleIntervalMs is >= 4f and <= 250f, "MotionTrail SampleIntervalMs must be in 4..250");
        Need(MinSpeedPxPerSec is >= 0f and <= 4000f, "MotionTrail MinSpeedPxPerSec must be in 0..4000");
        Need(StartOpacity is >= 0f and <= 1f, "MotionTrail StartOpacity must be in 0..1");
        Need(EndOpacity is >= 0f and <= 1f, "MotionTrail EndOpacity must be in 0..1");
        Need(HexColorPattern.IsMatch(PlayerColor ?? ""), "MotionTrail PlayerColor must be #RRGGBB or #RRGGBBAA");
        Need(HexColorPattern.IsMatch(EnemyColor ?? ""), "MotionTrail EnemyColor must be #RRGGBB or #RRGGBBAA");
        Need(HexColorPattern.IsMatch(ProjectileColor ?? ""), "MotionTrail ProjectileColor must be #RRGGBB or #RRGGBBAA");
    }
}

public readonly record struct MotionTrailSample<TVisual>(
    TVisual Visual,
    float X,
    float Y,
    float Rotation,
    float ScaleX,
    float ScaleY,
    bool FlipH,
    double TimestampSec);

public readonly record struct MotionTrailGhost<TVisual>(
    MotionTrailSample<TVisual> Sample,
    float Alpha);

/// <summary>
/// Fixed-interval deterministic ring buffer of ghost snapshots for crisp pixel-art motion blur.
/// </summary>
public sealed class DeterministicMotionTrail<TVisual> where TVisual : class {
    private readonly List<MotionTrailSample<TVisual>> samples = new(16);
    private double accumulatorSec;
    private double lastClockSec = double.NaN;
    private bool hasLastPosition;
    private float lastX;
    private float lastY;

    public int Count => samples.Count;

    public void Clear() {
        samples.Clear();
        accumulatorSec = 0d;
        lastClockSec = double.NaN;
        hasLastPosition = false;
        lastX = 0f;
        lastY = 0f;
    }

    public void Step(
        double dtSec,
        double clockSec,
        float x,
        float y,
        float rotation,
        float scaleX,
        float scaleY,
        bool flipH,
        TVisual? visual,
        MotionTrailSettings settings,
        bool forceEmit = false) {
        if (!settings.Enabled || settings.GhostCount <= 0) {
            Clear();
            return;
        }

        if (!double.IsNaN(lastClockSec) && clockSec + 1e-4 < lastClockSec) {
            Clear();
        }
        lastClockSec = clockSec;

        float speed = 0f;
        if (hasLastPosition && dtSec > 1e-6) {
            float dx = x - lastX;
            float dy = y - lastY;
            speed = MathF.Sqrt(dx * dx + dy * dy) / (float)dtSec;
        }
        lastX = x;
        lastY = y;
        hasLastPosition = true;

        double intervalSec = Math.Max(0.004, settings.SampleIntervalMs / 1000.0);
        double lifetimeSec = intervalSec * Math.Max(1, settings.GhostCount);

        for (int i = samples.Count - 1; i >= 0; i--) {
            if (clockSec - samples[i].TimestampSec >= lifetimeSec) {
                samples.RemoveAt(i);
            }
        }

        bool active = visual is not null && (forceEmit || speed >= settings.MinSpeedPxPerSec);
        if (!active) {
            accumulatorSec = Math.Min(accumulatorSec, intervalSec);
            return;
        }

        if (dtSec > 0) {
            accumulatorSec += dtSec;
        }

        float recX = settings.PixelSnap ? MathF.Round(x) : x;
        float recY = settings.PixelSnap ? MathF.Round(y) : y;

        // Seed the first ghost immediately on activation, then sample strictly at fixed interval ticks.
        if (samples.Count == 0 && accumulatorSec <= 1e-9) {
            accumulatorSec = intervalSec;
        }

        while (accumulatorSec + 1e-9 >= intervalSec) {
            accumulatorSec -= intervalSec;
            double sampleTime = Math.Max(0d, clockSec - accumulatorSec);
            samples.Insert(0, new MotionTrailSample<TVisual>(visual!, recX, recY, rotation, scaleX, scaleY, flipH, sampleTime));
            while (samples.Count > settings.GhostCount) {
                samples.RemoveAt(samples.Count - 1);
            }
        }
    }

    /// <summary>
    /// Fills <paramref name="output"/> ordered oldest-to-newest so drawing back-to-front layers cleanly.
    /// </summary>
    public void EvaluateGhosts(MotionTrailSettings settings, double clockSec, List<MotionTrailGhost<TVisual>> output) {
        output.Clear();
        if (!settings.Enabled || samples.Count == 0 || settings.GhostCount <= 0) {
            return;
        }

        int cap = Math.Min(samples.Count, settings.GhostCount);
        double intervalSec = Math.Max(0.004, settings.SampleIntervalMs / 1000.0);
        double lifetimeSec = intervalSec * Math.Max(1, settings.GhostCount);

        for (int i = cap - 1; i >= 0; i--) {
            MotionTrailSample<TVisual> sample = samples[i];
            double age = Math.Max(0d, clockSec - sample.TimestampSec);
            if (age >= lifetimeSec) continue;

            float indexRatio = cap <= 1 ? 0f : i / (float)(cap - 1);
            float indexAlpha = settings.StartOpacity + (settings.EndOpacity - settings.StartOpacity) * indexRatio;
            float lifeRatio = Math.Clamp(1f - (float)(age / lifetimeSec), 0f, 1f);
            float alpha = Math.Clamp(indexAlpha * lifeRatio, 0f, 1f);
            if (alpha <= 0.01f) continue;
            output.Add(new MotionTrailGhost<TVisual>(sample, alpha));
        }
    }
}
