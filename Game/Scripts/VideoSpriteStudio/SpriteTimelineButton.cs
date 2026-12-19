using Godot;

public partial class SpriteTimelineButton : Button {
    private string processingState="none";
    private bool showState;
    public string ProcessingState{get=>processingState;set{processingState=value;showState=true;QueueRedraw();}}
    public override void _Draw(){if(showState)DrawCircle(new Vector2(10,10),4,new Color(processingState switch{"processing"=>"6cc7ee","ready"=>"80c998","error"=>"ef8b82",_=>"777b85"}));}
    public Func<Variant>? Drag;
    public Func<Variant,bool>? Accept;
    public Action<Vector2,Variant>? Drop;
    public override Variant _GetDragData(Vector2 position) {
        if(Drag is null)return default;
        var data=Drag();
        if(data.VariantType!=Variant.Type.Nil){var preview=new Label{Text=TooltipText};SetDragPreview(preview);}
        return data;
    }
    public override bool _CanDropData(Vector2 position,Variant data)=>Accept?.Invoke(data)??false;
    public override void _DropData(Vector2 position,Variant data)=>Drop?.Invoke(position,data);
}
