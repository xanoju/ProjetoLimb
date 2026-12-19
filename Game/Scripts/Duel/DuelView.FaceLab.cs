using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView {
    private PanelContainer faceLab = null!;
    private string? fixedFaces;
    public string? FixedFaces => fixedFaces;
    private bool FaceLabVisible => faceLab?.Visible == true;
    private Button pauseButton = null!, skipButton = null!;
    private void BuildAnimationControls() {
        pauseButton = AddButton("DirectorPause", "P · Pausa", new(545, 20, 84, 38), PauseAnimation);
        skipButton = AddButton("DirectorSkip", "S · Skip", new(638, 20, 80, 38), SkipAnimation);
        AddButton("DirectorLab", "L · Testes", new(727, 20, 94, 38), () => { if (!Busy) ToggleFaceLab(); });
        faceLab = new PanelContainer { Name = "CoinFaceLab", Position = new Vector2(260, 175), Size = new Vector2(920, 520), Visible = false };
        faceLab.AddThemeStyleboxOverride("panel", GameApp.Box("#101a28", "#b6a2d7")); controls.AddChild(faceLab);
        var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 16); faceLab.AddChild(box);
        box.AddChild(GameApp.Text("LABORATÓRIO · FACES FIXAS", 27, new Color("c7b3ef")));
        box.AddChild(GameApp.Text("Fixture separada para Attack 1. Clash: Mara HHH; inimigo TTT → TT → T. Escolha abaixo os NOVOS resultados das moedas de ataque. O Core recebe as amostras e resolve todos os eventos. Não representa as probabilidades de uma partida normal.", 18));
        var row = new HBoxContainer(); box.AddChild(row);
        foreach (string faces in new[] { "HHH", "TTT", "HTH", "THT" }) {
            string f = faces; var button = new Button { Name = "Lab_" + f, Text = f.Replace("H", "Cara ").Replace("T", "Coroa "), CustomMinimumSize = new Vector2(210, 50), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            button.Pressed += () => StartFaceFixture(f); row.AddChild(button);
        }
        var reversal = new Button { Name = "Lab_REVERSAL", Text = "VIRADA · Mara avança duas vezes → Sentinela reage → Mara retoma", CustomMinimumSize = new Vector2(0, 45) };
        reversal.Pressed += () => StartFaceFixture("VIRADA"); box.AddChild(reversal);
        var simultaneousRow = new HBoxContainer(); box.AddChild(simultaneousRow);
        foreach (string name in new[] { "SINCRONO", "RESPOSTA", "SENTINELA" }) {
            string fixture = name;
            var button = new Button { Name = "Lab_" + name, Text = name == "SINCRONO" ? "SÍNCRONO · empates e virada" : name == "RESPOSTA" ? "RESPOSTA · 2 vs 3" : "SENTINELA · inimigo vence", CustomMinimumSize = new Vector2(280, 50), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            button.Pressed += () => StartFaceFixture(fixture); simultaneousRow.AddChild(button);
        }
        var normal = new Button { Name = "LabNormal", Text = "VOLTAR AO COMBATE NORMAL · RNG POR SEED", CustomMinimumSize = new Vector2(0, 45) };
        normal.Pressed += () => { fixedFaces = null; faceLab.Hide(); RestartDirectedBattle(unchecked((uint)Time.GetTicksUsec())); }; box.AddChild(normal);
        var close = new Button { Text = "Fechar", CustomMinimumSize = new Vector2(0, 40) }; close.Pressed += () => faceLab.Hide(); box.AddChild(close);
        BuildSpeedMenu();
    }
    private void ToggleFaceLab() { faceLab.Visible = !faceLab.Visible; }
    public void StartFaceFixture(string faces) {
        fixedFaces = faces; faceLab.Hide(); RestartDirectedBattle(2048); Select(0);
        headline = "LABORATÓRIO · FACES FIXAS " + faces;
        detail = "Attack 1: fixture controlada. Confirme para executar o Clash e o combo. Não é uma partida normal.";
    }
    private DuelSession CreateDuelSession(uint newSeed) => CampaignCheckpoint is not null?DuelSession.Restore(CampaignCheckpoint):
        new(catalog,newSeed,fixedFaces is null?null:new FixedFaceFixture(fixedFaces),
            IsCampaignEncounter?CampaignPassives:ReadV2Progress("player"),IsCampaignEncounter?null:ReadV2Progress("enemy"),CampaignContinuation);
}
