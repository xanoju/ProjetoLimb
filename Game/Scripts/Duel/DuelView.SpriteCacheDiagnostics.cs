using Godot;
using System.Text.Json;

public partial class DuelView {
    // Explicit read-only validation against the PNG pixels, including mirrored
    // frames. Never run this expensive check as part of normal UI editing.
    public string VerifyPreparedSprites(){
        int checkedFrames=0;
        foreach(var entry in preparedSpriteFrames){
            bool flip=entry.Key.StartsWith("flip:",StringComparison.Ordinal);
            string resource=entry.Key[(flip?5:7)..];
            using var source=Image.LoadFromFile(ProjectSettings.GlobalizePath(resource));
            var metadata=SpriteSourceMetadata.Read(resource);
            if(metadata.Width!=source.GetWidth()||metadata.Height!=source.GetHeight()||metadata.Used!=source.GetUsedRect())throw new InvalidDataException("Metadados divergentes: "+resource);
            var rect=metadata.Used.HasArea()?metadata.Used:new Rect2I(0,0,metadata.Width,metadata.Height);
            using var expected=source.GetRegion(rect);if(flip)expected.FlipX();
            using var actual=entry.Value.Texture.GetImage();
            if(actual.GetWidth()!=expected.GetWidth()||actual.GetHeight()!=expected.GetHeight()||!actual.GetData().AsSpan().SequenceEqual(expected.GetData()))throw new InvalidDataException("Pixels do cache divergentes: "+resource);
            checkedFrames++;
        }
        return JsonSerializer.Serialize(new{passed=true,checkedFrames,metadataDecodes=SpriteSourceMetadata.Decodes,metadataHits=SpriteSourceMetadata.Hits});
    }
}
