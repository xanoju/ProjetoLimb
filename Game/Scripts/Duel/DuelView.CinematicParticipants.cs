using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class DuelView {
    private sealed record CinemaExtra(Texture2D Texture,Vector2 Origin,float Scale,Rect2 Used);
    private readonly Dictionary<string,CinemaExtra> cinemaExtras=[];
    private CinemaExtra? Extra(CombatSpawn spawn){
        if(cinemaExtras.TryGetValue(spawn.Character,out var ready))return ready;
        try{var doc=CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),spawn.Character);var animation=doc["animations"]!.AsArray().Single(a=>a!["id"]!.GetValue<string>()==doc["idle_animation"]!.GetValue<string>())!;
            using var image=Image.LoadFromFile(ProjectSettings.GlobalizePath(animation["frames"]![0]!["sprite"]!.GetValue<string>()));var used=image.GetUsedRect();ready=new(ImageTexture.CreateFromImage(image),new(animation["origin"]?[0]?.GetValue<float>()??.5f,animation["origin"]?[1]?.GetValue<float>()??.85f),300f/Math.Max(1,used.Size.Y),new(used.Position,used.Size));cinemaExtras[spawn.Character]=ready;return ready;
        }catch(Exception ex){GD.PushWarning("Participante visual: "+ex.Message);return null;}
    }
    private IEnumerable<CombatSpawn> ExtraSpawns=>cinema.Profile.Actors.Where(a=>a!=cinema.Profile.Ally&&a!=cinema.Profile.Enemy);
    private void DrawCinematicParticipants(){if(!CinemaEnabled)return;foreach(var spawn in ExtraSpawns){if(Extra(spawn) is not{} s)continue;float scale=s.Scale*spawn.Scale;ArenaTransform(new(spawn.X,spawn.Y),0,new Vector2(spawn.FaceRight?1:-1,1));DrawTextureRect(s.Texture,new Rect2(-s.Texture.GetSize()*s.Origin*scale,s.Texture.GetSize()*scale),false,new Color(1,1,1,1-cinema.Blend*.88f));}LocalTransform(Vector2.Zero,0,Vector2.One);}
    private VisualBounds IncludeExtras(VisualBounds bounds){if(cinema.Blend>.01f)return bounds;foreach(var spawn in ExtraSpawns){if(Extra(spawn) is not{} s)continue;float scale=s.Scale*spawn.Scale;float x=spawn.X+(spawn.FaceRight?s.Used.Position.X-s.Texture.GetWidth()*s.Origin.X:s.Texture.GetWidth()*s.Origin.X-s.Used.End.X)*scale;float y=spawn.Y+(s.Used.Position.Y-s.Texture.GetHeight()*s.Origin.Y)*scale;bounds=new(Math.Min(bounds.Left,x),Math.Min(bounds.Top,y),Math.Max(bounds.Right,x+s.Used.Size.X*scale),Math.Max(bounds.Bottom,y+s.Used.Size.Y*scale));}return bounds;}
}
