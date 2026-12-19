public partial class CombatDirectorV6
{
    private string? uiEvidenceLibrary;
    public void PrepareUiEvidence(string directory)
    {
        if(IsInsideTree())throw new InvalidOperationException("Prepare before entering the tree.");
        uiEvidenceLibrary=AuthoringUiEvidence.CopyLibrary(directory);
        auditRoot=directory;
    }
    public async void CaptureUiEvidence(string directory)
    {
        try{await AuthoringUiEvidence.Matrix(this,directory);}
        catch(Exception e){Godot.GD.PushError(e.ToString());GetTree().Quit(1);}
    }
}
