using Godot;
using Threadbound.Presentation;
using System.Text.Json.Nodes;

// Shared layer placement and clipping for Studio, Director and real combat.
public static class AfterimageDrawing {
    public static VideoSpriteCanvas.GhostLayer Layer(JsonNode data,Texture2D texture,Rect2 bounds,Vector2 size,Vector2 anchor,bool selected=false){
        var p=AfterimageDefinition.Resolve(data,size.X,size.Y,anchor.X,anchor.Y);var color=new Color(data["tint"]?.ToString()??"#ffffff");color.A=(float)AnimationUsagePlan.Number(data,"opacity",.35);
        return new(texture,bounds,new((float)p.X,(float)p.Y),new((float)p.ScaleX,(float)p.ScaleY),color,(int)AnimationUsagePlan.Number(data,"order",-1),selected);
    }
    public static Rect2 Draw(CanvasItem target,VideoSpriteCanvas.GhostLayer ghost,Rect2 canvas,Vector2 anchor,float fit){
        var rect=new Rect2(canvas.Position+(anchor*(Vector2.One-ghost.Scale)+ghost.Offset)*fit,canvas.Size*ghost.Scale);var clipped=rect.Intersection(canvas);
        if(clipped.HasArea())target.DrawTextureRectRegion(ghost.Texture,clipped,new Rect2((clipped.Position-rect.Position)/rect.Size*ghost.Texture.GetSize(),clipped.Size/rect.Size*ghost.Texture.GetSize()),ghost.Tint);
        return new(rect.Position+ghost.Bounds.Position*(canvas.Size/ghost.Texture.GetSize())*ghost.Scale,ghost.Bounds.Size*(canvas.Size/ghost.Texture.GetSize())*ghost.Scale);
    }
}
