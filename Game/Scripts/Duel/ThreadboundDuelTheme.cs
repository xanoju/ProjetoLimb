using Godot;
using Threadbound.Presentation;

public static class ThreadboundDuelTheme {
    public static readonly Color Text = IAPunkTheme.Paper, Dim = IAPunkTheme.Muted,
        Gold = IAPunkTheme.Amber, Red = IAPunkTheme.Rival, Blue = IAPunkTheme.Cyan;
    public static readonly SystemFont Body = IAPunkTheme.Body;
    public static readonly SystemFont Title = IAPunkTheme.Title;
    public static StyleBoxFlat Panel(float opacity=.94f, string border="535d68", string fill="252b32", int pad=10) =>
        IAPunkTheme.Flat(new Color(new Color(fill), opacity), new Color(border), pad, pad / 2);
    public const string PassiveBadge = "DuelPassiveBadge";

    public static Theme Build(CombatHudSettings settings, float unit)
    {
        float fontScale = unit * settings.FontScale;
        var theme = IAPunkTheme.Build(Math.Max(11, (int)MathF.Round(14 * fontScale)), settings.PanelOpacity);
        theme.SetTypeVariation(PassiveBadge, "Button");
        theme.SetFontSize("font_size", PassiveBadge, Math.Max(11, (int)MathF.Round(12 * fontScale)));
        return theme;
    }
}

public partial class DuelSkillIcon:Control {
    public string Kind="slash";public Color Ink=ThreadboundDuelTheme.Gold;
    public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;}
    public override void _Draw(){var at=Size/2;float r=Math.Min(Size.X,Size.Y)*.4f;DrawArc(at,r,0,Mathf.Tau,32,new Color(Ink,.5f),1,true);if(Kind=="shield"){DrawPolyline([at+new Vector2(-r*.45f,-r*.5f),at+new Vector2(r*.45f,-r*.5f),at+new Vector2(r*.38f,r*.25f),at+new Vector2(0,r*.6f),at+new Vector2(-r*.38f,r*.25f),at+new Vector2(-r*.45f,-r*.5f)],Ink,2,true);}else{DrawLine(at+new Vector2(-r*.45f,r*.55f),at+new Vector2(r*.45f,-r*.55f),Ink,3,true);DrawLine(at+new Vector2(-r*.55f,0),at+new Vector2(0,r*.45f),Ink,2,true);if(Kind=="hammer")DrawLine(at+new Vector2(-r*.2f,-r*.55f),at+new Vector2(r*.65f,-r*.15f),Ink,6,true);}}
}

public partial class DuelStaggerMarks:Control {
    public int Maximum=120;public int[] Thresholds=[];
    public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;}
    public override void _Draw(){foreach(int threshold in Thresholds){float x=Size.X*threshold/Math.Max(1,Maximum);DrawLine(new(x,0),new(x,Size.Y),IAPunkTheme.Amber,1,true);}}
}
