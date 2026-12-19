using Godot;

/// <summary>Presentation-only density for native container layouts, including high DPI/4K windows.</summary>
internal sealed partial class AuthoringWorkbench : Control
{
    private Control owner=null!;
    public float UiScale {get;private set;}=1;
    public override void _Ready()
    {
        owner=GetParent<Control>();MouseFilter=MouseFilterEnum.Ignore;
        owner.Resized+=Fit;Fit();
    }
    public void Fit()
    {
        if(!IsInstanceValid(owner))return;
        UiScale=Math.Max(.88f,Math.Min(owner.Size.X/1920f,owner.Size.Y/1080f));
        Scale=Vector2.One*UiScale;Size=owner.Size/UiScale;Position=Vector2.Zero;
    }
    public override void _ExitTree(){if(IsInstanceValid(owner))owner.Resized-=Fit;}
}
