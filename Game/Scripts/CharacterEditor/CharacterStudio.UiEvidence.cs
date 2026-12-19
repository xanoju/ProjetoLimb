public partial class CharacterStudio
{
    public void PrepareUiEvidence(string directory)
    {
        if(IsInsideTree())throw new InvalidOperationException("Prepare before entering the tree.");
        libraryOverride=AuthoringUiEvidence.CopyLibrary(directory);
        string srcMannequin=Godot.ProjectSettings.GlobalizePath("res://Resources/Data/mannequin-config.json");
        string dstMannequin=System.IO.Path.Combine(directory,"mannequin-config.json");
        if(System.IO.File.Exists(srcMannequin))System.IO.File.Copy(srcMannequin,dstMannequin,true);
        MannequinReferenceRenderer.SetConfigPathOverride(dstMannequin);
    }
    public async void CaptureUiEvidence(string directory)
    {
        try{
            foreach(var size in new[]{new Godot.Vector2I(1366,768),new Godot.Vector2I(1920,1080),new Godot.Vector2I(2560,1440),new Godot.Vector2I(3840,2160)}){
                GetWindow().Size=size;
                for(int page=0;page<3;page++){
                    SelectSheetPage(page);await AuthoringUiEvidence.Capture(this,directory,$"real-{size.X}x{size.Y}-page-{page}");
                }
            }
            Godot.GD.Print("AUTHORING_CAPTURE_OK "+directory);GetTree().Quit();
        }
        catch(Exception e){Godot.GD.PushError(e.ToString());GetTree().Quit(1);}
    }
}
