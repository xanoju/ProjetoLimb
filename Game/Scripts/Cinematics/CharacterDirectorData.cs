using System.Text.Json.Nodes;
using Threadbound.Presentation;

public static class CharacterDirectorData {
    public sealed record Ghost(JsonObject Frame,JsonObject Layer,double Start);
    public sealed record SkillLight(JsonObject Frame,int FrameIndex,JsonObject Layer,double Start);
    public static IEnumerable<Ghost> Ghosts(JsonObject animation){
        double start=0;foreach(var frame in animation["frames"]!.AsArray().OfType<JsonObject>()){
            foreach(var ghost in (frame["ghosts"] as JsonArray??new()).OfType<JsonObject>())yield return new(frame,ghost,Math.Max(0,start+CharacterAnimationProfile.Number(ghost,"start_offset_ms",0)));
            start+=CharacterAnimationProfile.Number(frame,"duration_ms",120);
        }
    }
    public static IEnumerable<SkillLight> Lights(JsonObject animation){
        double start=0;int index=0;foreach(var frame in animation["frames"]!.AsArray().OfType<JsonObject>()){
            foreach(var light in (frame["lights"] as JsonArray??new()).OfType<JsonObject>())yield return new(frame,index,light,Math.Max(0,start+CharacterAnimationProfile.Number(light,"start_offset_ms",0)));
            start+=CharacterAnimationProfile.Number(frame,"duration_ms",120);index++;
        }
    }
}
