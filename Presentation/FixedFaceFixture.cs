using Threadbound.Core.Duel;

namespace Threadbound.Presentation;

// Explicit test input for the existing Core injection point, never instantiated by normal gameplay.
// Known fixture: quick_cut HHH vs iron_rain TTT, then TT, then T; then the selected attack faces.
public sealed class FixedFaceFixture : IDuelRandom {
    private readonly string samples;
    private int position;
    public int Consumed => position;
    public FixedFaceFixture(string attackFaces) {
        if (attackFaces == "SINCRONO") { samples = "HHHHHH" + "TTTTTT" + "HHHTTT" + "HHHTT" + "TTTH" + "HHT" + "HT"; return; }
        if (attackFaces == "RESPOSTA") { samples = "TTTHHH" + "HHTTT" + "HHTT" + "HHT" + "HT"; return; }
        if (attackFaces == "SENTINELA") { samples = "TTTHHH" + "TTHHH" + "THHH" + "HTH"; return; }
        if (attackFaces == "VIRADA") { samples = "HHHTTT" + "HHHTT" + "TTTH" + "HHT" + "HT"; return; }
        if (attackFaces.Length != 3 || attackFaces.Any(c => c is not ('H' or 'T'))) throw new ArgumentException("Fixture Attack 1: informe três H/T.");
        samples = "HHHTTT" + "HHHTT" + "HHHT" + attackFaces;
    }
    public double Next() {
        if (position >= samples.Length) throw new InvalidOperationException("Fixture encerrada. Reinicie o cenário de laboratório; não reutilize em partida normal.");
        return samples[position++] == 'H' ? 0 : .999999;
    }
}
