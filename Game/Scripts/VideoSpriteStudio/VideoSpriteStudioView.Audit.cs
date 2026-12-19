using Godot;
using System.Text.Json.Nodes;

public partial class VideoSpriteStudioView {
    public async Task<JsonObject> AuditImport(string media,string directory) {
        GetTree().Root.EmitSignal(Window.SignalName.FilesDropped, new string[]{media});
        for(int i=0;i<300&&session is null;i++)await ToSignal(GetTree().CreateTimer(.1),SceneTreeTimer.SignalName.Timeout);
        if(session is null)throw new InvalidOperationException("Drop import: "+message.Text);
        want.Value=8;await AnalyzeAsync(false);if(Selected.Count!=8)throw new InvalidOperationException("Selection count: "+message.Text);
        segmentation.Select(0);segmentation.EmitSignal(OptionButton.SignalName.ItemSelected,0L);
        suppressKey.ButtonPressed=true;
        await PrepareAsync();if(result is null)throw new InvalidOperationException("Prepare: "+message.Text);
        slot=4;cursor=Selected[slot]!["source_index"]!.GetValue<int>();ShowSource();ShowOutput();
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        string aiPicture=Path.Combine(directory,"studio-ai-before-correction.png");if(File.Exists(aiPicture))throw new IOException("Evidence exists");GetViewport().GetTexture().GetImage().SavePng(aiPicture);
        string aiManifest=manifestPath;
        // This fixture has a known solid green background. Compare the neural boundaries
        // with explicitly chosen chroma key; neither implies general semantic accuracy.
        segmentation.Select(1);segmentation.EmitSignal(OptionButton.SignalName.ItemSelected,1L);
        await PrepareAsync();if(result is null)throw new InvalidOperationException("Chroma correction: "+message.Text);
        slot=3;cursor=Selected[slot]!["source_index"]!.GetValue<int>();ShowSource();ShowOutput();
        playOutput=true;await ToSignal(GetTree().CreateTimer(.35),SceneTreeTimer.SignalName.Timeout);playOutput=false;slot=3;ShowOutput();
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        string picture=Path.Combine(directory,"studio-before-apply.png");if(File.Exists(picture))throw new IOException("Evidence exists");GetViewport().GetTexture().GetImage().SavePng(picture);
        var report=new JsonObject{["session"]=sessionPath,["manifest"]=manifestPath,["selected"]=Selected.DeepClone(),["ai_before_correction"]=aiManifest,["ai_screenshot"]=aiPicture,["correction"]="Chroma key selected explicitly for the green-screen demo",["segmentation"]=Settings["segmentation"]!.DeepClone(),["screenshot"]=picture,["warnings"]=result["warnings"]!.DeepClone()};
        apply.EmitSignal(BaseButton.SignalName.Pressed);
        return report;
    }
}
