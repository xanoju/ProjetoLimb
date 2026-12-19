using Godot;

public partial class VideoSpriteCanvas {
    public sealed record GhostLayer(Texture2D Texture,Rect2 Bounds,Vector2 Offset,Vector2 Scale,Color Tint,int Order,bool Selected);
    public readonly List<GhostLayer> GhostLayers=[];
    public event Action<Vector2>? GhostDragged,GhostResized;
    private Rect2 selectedGhostBounds;
    private bool ghostDragging,ghostResizing;
    private Vector2 ghostLast;
    internal void AuditGhostPointer(bool resize,Vector2 outputPixels){
        var point=resize?selectedGhostBounds.End:selectedGhostBounds.GetCenter();var delta=outputPixels*(ImageRect.Size.X/Frame!.GetWidth());
        _GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=point});
        _GuiInput(new InputEventMouseMotion{Position=point+delta,Relative=delta});
        _GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=false,Position=point+delta});
    }
    private void DrawGhosts(bool front,Rect2 canvas,Vector2 anchor,float fit){
        foreach(var ghost in GhostLayers.OrderBy(g=>g.Order)){
            if((ghost.Order>0)!=front)continue;
            var bounds=AfterimageDrawing.Draw(this,ghost,canvas,anchor,fit);if(ghost.Selected)selectedGhostBounds=bounds;
        }
    }
    private void DrawGhostHandle(){if(Tool!="ghost"||!GhostLayers.Any(g=>g.Selected))return;DrawRect(selectedGhostBounds,new Color("c18dff"),false,1);DrawRect(new Rect2(selectedGhostBounds.End-new Vector2(5,5),new Vector2(10,10)),new Color("c18dff"));}
    private void HandleGhostInput(InputEvent e){
        if(Frame is null)return;
        if(e is InputEventMouseButton b&&b.ButtonIndex==MouseButton.Left){
            if(b.Pressed){ghostResizing=GhostLayers.Any(g=>g.Selected)&&b.Position.DistanceTo(selectedGhostBounds.End)<14;ghostDragging=!ghostResizing&&selectedGhostBounds.HasPoint(b.Position);ghostLast=b.Position;}
            else ghostDragging=ghostResizing=false;AcceptEvent();
        }
        if(e is InputEventMouseMotion m&&(ghostDragging||ghostResizing)){
            var delta=(m.Position-ghostLast)/(ImageRect.Size.X/Frame.GetWidth());ghostLast=m.Position;
            if(ghostResizing)GhostResized?.Invoke(delta);else GhostDragged?.Invoke(delta);AcceptEvent();
        }
    }
}
