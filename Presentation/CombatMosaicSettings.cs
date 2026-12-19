using System.Text.Json.Serialization;

namespace Threadbound.Presentation;

public enum CombatMosaicActionKind
{
    Idle = 0,
    Advance = 1,
    Defense = 2,
    Impact = 3
}

public readonly record struct CombatMosaicPresetInfo(
    string Id,
    string Label,
    int StyleIndex,
    string Description
);

public readonly record struct CombatMosaicTarget(
    float TopSlope,
    float BottomSlope,
    float FlowDirection,
    float SpeedMultiplier,
    float BlurMultiplier,
    float ZoneScale,
    float GlowIntensity,
    string LineColorHex
);

public sealed class CombatMosaicSettings
{
    public bool Enabled { get; set; } = true;
    public string Preset { get; set; } = "feixe_velocidade";

    // Transição Planejamento -> Combate
    public bool HidePlanningInCombat { get; set; } = true;
    public bool ExpandArenaInCombat { get; set; } = true;
    public float CompactTopScale { get; set; } = 0.72f;
    public float TransitionSeconds { get; set; } = 0.28f;
    public float CompactControlsOpacity { get; set; } = 0.85f;

    // Zonas de desfoque e linhas/cortes do mosaico
    public float ZoneHeightRatio { get; set; } = 0.17f;
    public float EdgeSoftness { get; set; } = 0.11f;
    public float BlurStrength { get; set; } = 2.0f;
    public float DarkTintOpacity { get; set; } = 0.04f;
    public float DarkBaseOpacity { get; set; } = 0.94f;
    public float DarkBaseWidth { get; set; } = 0.78f;

    // Dinâmica das linhas que passam na tela
    public float LineSpeed { get; set; } = 2.9f;
    public float LineOpacity { get; set; } = 0.82f;
    public float MosaicDensity { get; set; } = 0.72f;
    public float SweepStrength { get; set; } = 1.10f;
    public string LineColor { get; set; } = "#e8d7ae";
    public string DefenseColor { get; set; } = "#78c8ee";
    public string ImpactColor { get; set; } = "#ffb84d";

    // Direções e inclinações por ação
    public bool MirrorByActorSide { get; set; } = true;
    public float AdvanceAngleDeg { get; set; } = 0f;
    public float DefenseAngleDeg { get; set; } = 15f;
    public float ImpactAngleDeg { get; set; } = 22f;

    [JsonIgnore]
    public static IReadOnlyList<CombatMosaicPresetInfo> Presets { get; } =
    [
        new("limbus_dinamico", "Limbus Diagonal Dinâmico", 0, "Leve desfoque topo/base + linhas diagonais dinâmicas estilo Limbus"),
        new("mosaico_vidro", "Mosaico Vidro / Prisma", 1, "Facetas e fragmentos prismáticos translúcidos girando nas ações"),
        new("feixe_velocidade", "Feixes de Velocidade", 2, "Rastros lineares rápidos cortando topo e base durante golpes e dash"),
        new("impacto_cinematico", "Impacto Cinematográfico", 3, "Desfoque acentuado com borda luminosa dramática nos choques"),
        new("desfoque_puro", "Desfoque Sutil Limpo", 4, "Prioriza o desfoque suave com linhas discretas e minimalistas")
    ];

    public static int ResolveStyleIndex(string? presetId)
    {
        for (int i = 0; i < Presets.Count; i++)
        {
            if (string.Equals(Presets[i].Id, presetId, StringComparison.OrdinalIgnoreCase))
                return Presets[i].StyleIndex;
        }
        return 0;
    }

    public void ApplyPreset(string presetId)
    {
        Preset = Presets.Any(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase))
            ? presetId
            : "limbus_dinamico";

        switch (Preset)
        {
            case "mosaico_vidro":
                ZoneHeightRatio = 0.19f;
                EdgeSoftness = 0.13f;
                BlurStrength = 3.2f;
                DarkTintOpacity = 0.05f;
                LineSpeed = 1.4f;
                LineOpacity = 0.78f;
                MosaicDensity = 0.85f;
                SweepStrength = 0.90f;
                AdvanceAngleDeg = 0f;
                DefenseAngleDeg = 16f;
                ImpactAngleDeg = 23f;
                break;
            case "feixe_velocidade":
                ZoneHeightRatio = 0.17f;
                EdgeSoftness = 0.11f;
                BlurStrength = 2.0f;
                DarkTintOpacity = 0.04f;
                LineSpeed = 2.9f;
                LineOpacity = 0.82f;
                MosaicDensity = 0.72f;
                SweepStrength = 1.10f;
                AdvanceAngleDeg = 0f;
                DefenseAngleDeg = 15f;
                ImpactAngleDeg = 22f;
                break;
            case "impacto_cinematico":
                ZoneHeightRatio = 0.21f;
                EdgeSoftness = 0.10f;
                BlurStrength = 3.5f;
                DarkTintOpacity = 0.14f;
                LineSpeed = 2.2f;
                LineOpacity = 0.85f;
                MosaicDensity = 0.68f;
                SweepStrength = 1.15f;
                AdvanceAngleDeg = 0f;
                DefenseAngleDeg = 17f;
                ImpactAngleDeg = 25f;
                break;
            case "desfoque_puro":
                ZoneHeightRatio = 0.15f;
                EdgeSoftness = 0.16f;
                BlurStrength = 2.8f;
                DarkTintOpacity = 0.02f;
                LineSpeed = 0.9f;
                LineOpacity = 0.30f;
                MosaicDensity = 0.20f;
                SweepStrength = 0.45f;
                AdvanceAngleDeg = 0f;
                DefenseAngleDeg = 10f;
                ImpactAngleDeg = 14f;
                break;
            default:
                Preset = "limbus_dinamico";
                ZoneHeightRatio = 0.16f;
                EdgeSoftness = 0.12f;
                BlurStrength = 2.6f;
                DarkTintOpacity = 0.06f;
                LineSpeed = 1.8f;
                LineOpacity = 0.72f;
                MosaicDensity = 0.55f;
                SweepStrength = 0.85f;
                AdvanceAngleDeg = 0f;
                DefenseAngleDeg = 14f;
                ImpactAngleDeg = 20f;
                break;
        }
    }

    /// <summary>
    /// Computes target slope angles and flow direction for the current combat action.
    /// Advance stays horizontal; Defense tilts toward the defending fighter;
    /// Impact tilts toward the struck target with fast line sweep.
    /// </summary>
    public CombatMosaicTarget ResolveTarget(CombatMosaicActionKind action, bool actorIsPlayer, bool heavy = false)
    {
        float sideSign = actorIsPlayer ? 1f : -1f;
        static float SlopeFromDeg(float deg) => MathF.Tan(Math.Clamp(deg, -40f, 40f) * MathF.PI / 180f);

        return action switch
        {
            CombatMosaicActionKind.Advance => new CombatMosaicTarget(
                TopSlope: SlopeFromDeg(MirrorByActorSide ? AdvanceAngleDeg * sideSign : AdvanceAngleDeg),
                BottomSlope: SlopeFromDeg(MirrorByActorSide ? AdvanceAngleDeg * sideSign : AdvanceAngleDeg),
                FlowDirection: MirrorByActorSide ? sideSign : 1f,
                SpeedMultiplier: 1.35f,
                BlurMultiplier: 0.92f,
                ZoneScale: 0.92f,
                GlowIntensity: 0.35f,
                LineColorHex: LineColor),

            CombatMosaicActionKind.Defense => new CombatMosaicTarget(
                // Diagonal tilted toward the defending fighter (player = left = -, enemy = right = +)
                TopSlope: SlopeFromDeg(MirrorByActorSide ? DefenseAngleDeg * (actorIsPlayer ? -1f : 1f) : -DefenseAngleDeg),
                BottomSlope: SlopeFromDeg(MirrorByActorSide ? DefenseAngleDeg * (actorIsPlayer ? -1f : 1f) : -DefenseAngleDeg),
                FlowDirection: MirrorByActorSide ? (actorIsPlayer ? -1f : 1f) : -1f,
                SpeedMultiplier: 1.15f,
                BlurMultiplier: 1.05f,
                ZoneScale: 1.06f,
                GlowIntensity: 0.58f,
                LineColorHex: DefenseColor),

            CombatMosaicActionKind.Impact => new CombatMosaicTarget(
                // Diagonal sweeping toward the target opponent (attacker player -> tilts right +, enemy -> tilts left -)
                TopSlope: SlopeFromDeg(MirrorByActorSide ? ImpactAngleDeg * sideSign * (heavy ? 1.15f : 1f) : ImpactAngleDeg),
                BottomSlope: SlopeFromDeg(MirrorByActorSide ? ImpactAngleDeg * sideSign * (heavy ? 1.15f : 1f) : ImpactAngleDeg),
                FlowDirection: MirrorByActorSide ? sideSign : 1f,
                SpeedMultiplier: heavy ? 2.4f : 1.95f,
                BlurMultiplier: heavy ? 1.25f : 1.10f,
                ZoneScale: heavy ? 1.18f : 1.08f,
                GlowIntensity: heavy ? 1.0f : 0.78f,
                LineColorHex: ImpactColor),

            _ => new CombatMosaicTarget(0f, 0f, 0f, 0.3f, 0f, 0f, 0f, LineColor)
        };
    }

    public void Validate()
    {
        static void Need(bool ok, string msg)
        {
            if (!ok) throw new InvalidDataException(msg);
        }

        Need(Presets.Any(p => string.Equals(p.Id, Preset, StringComparison.OrdinalIgnoreCase)), "Preset de Split-Screen / Mosaico desconhecido.");
        Need(CompactTopScale is >= 0.45f and <= 1.0f, "Escala compacta da HUD superior fora de 0,45–1,00.");
        Need(TransitionSeconds is >= 0.02f and <= 3.0f, "Duração da transição fora de 0,02–3,00 s.");
        Need(CompactControlsOpacity is >= 0.10f and <= 1.0f, "Opacidade dos controles de combate fora de 0,10–1,00.");
        Need(ZoneHeightRatio is >= 0f and <= 0.35f, "Altura das zonas de desfoque fora de 0–0,35.");
        Need(EdgeSoftness is >= 0.005f and <= 0.35f, "Suavidade da borda fora de 0,005–0,35.");
        Need(BlurStrength is >= 0f and <= 10.0f, "Intensidade do desfoque fora de 0–10.");
        Need(DarkTintOpacity is >= 0f and <= 0.85f, "Opacidade escura opcional fora de 0–0,85.");
        Need(DarkBaseOpacity is >= 0f and <= 1.0f, "Intensidade da base preta fora de 0–1,00.");
        Need(DarkBaseWidth is >= 0.10f and <= 1.0f, "Alcance da base preta fora de 0,10–1,00.");
        Need(LineSpeed is >= 0f and <= 10.0f, "Velocidade das linhas fora de 0–10.");
        Need(LineOpacity is >= 0f and <= 1.0f, "Transparência das linhas fora de 0–1.");
        Need(MosaicDensity is >= 0f and <= 1.0f, "Densidade do mosaico fora de 0–1.");
        Need(SweepStrength is >= 0f and <= 2.0f, "Força de varredura fora de 0–2.");
        Need(AdvanceAngleDeg is >= -35f and <= 35f, "Ângulo de avanço fora de -35° a 35°.");
        Need(DefenseAngleDeg is >= 0f and <= 40f, "Ângulo de defesa fora de 0° a 40°.");
        Need(ImpactAngleDeg is >= 0f and <= 40f, "Ângulo de impacto fora de 0° a 40°.");
    }
}
