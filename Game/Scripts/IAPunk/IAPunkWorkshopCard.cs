using Godot;
using Threadbound.Presentation;

/// <summary>The duel card artwork behind a regular editor button.</summary>
public partial class IAPunkWorkshopCard : Control
{
    public int Number { get; init; }
    public string Caption { get; init; } = "";
    public int Coins { get; init; }
    public int? Power { get; init; }
    public bool Selected { get; init; }
    public bool NewSkill { get; init; }
    public bool Passive { get; init; }
    public bool NewPassive { get; init; }
    public CardVisualStyle? Visual { get; init; }
    public Texture2D? SkillArt { get; init; }
    private Button button = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        button = GetParent<Button>();
        Resized += QueueRedraw;
        button.MouseEntered += QueueRedraw;
        button.MouseExited += QueueRedraw;
        button.FocusEntered += QueueRedraw;
        button.FocusExited += QueueRedraw;
    }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size).Grow(-4);
        if (!rect.HasArea()) return;
        if (!IAPunkBattleArt.Available)
        {
            IAPunkTheme.DrawFrame(this, Selected ? IAPunkTile.Selected : IAPunkTile.Card, rect, 1);
            IAPunkBattleArt.Text(this, Caption, rect.Grow(-12), 24, IAPunkTheme.Paper);
            return;
        }

        var space = new IAPunkHudSpace(Vector2.Zero, 1);
        IAPunkBattleArt.Card(this, space, rect, Number, Caption, Coins, Selected,
            button.IsHovered() || button.HasFocus(), Power, passiveAccent: Passive || NewPassive,
            style: Visual, skillArt: SkillArt);
        if (NewSkill || NewPassive)
        {
            var well = new Rect2(rect.Position + rect.Size * new Vector2(.10f, .34f), rect.Size * new Vector2(.80f, .31f));
            IAPunkBattleArt.Text(this, "+", well, 42, NewPassive ? new Color("8fe0d4") : IAPunkTheme.Paper);
        }
    }
}

