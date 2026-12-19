using Godot;
public partial class TimingTimeline:Control {
    public float Cursor,Impact;
    public event Action<float>? ImpactPicked;
    public override void _Draw(){DrawLine(new(0,18),new(Size.X,18),new Color("887857"),5);DrawLine(new(Impact*Size.X,3),new(Impact*Size.X,33),new Color("ff6b57"),3);DrawCircle(new(Cursor*Size.X,18),6,new Color("e5c783"));}
    public override void _GuiInput(InputEvent e){if(e is InputEventMouseButton b&&b.Pressed&&b.ButtonIndex==MouseButton.Left){ImpactPicked?.Invoke(Math.Clamp(b.Position.X/Size.X,0,1));AcceptEvent();}}
}
