using Godot;
using System.Text.Json.Nodes;

public partial class VideoSpriteStudioView
{
    private async Task<JsonArray> AuditWorkbenchMedia(string directory)
    {
        var checks=new JsonArray();
        void Check(bool ok,string name){if(!ok)throw new InvalidDataException(name);checks.Add(name);GD.Print("MEDIA_CHECK "+name);}
        async Task Settle(){for(int i=0;i<8;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        var original=session!.DeepClone().AsObject();var originalResult=result;string originalManifest=manifestPath;
        try
        {
            poseRig!.SetWorkspaceStage(0);await Settle();
            await poseRig.AuditWorkspaceControl(tool);
            tool.Select(1);tool.EmitSignal(OptionButton.SignalName.ItemSelected,1L);
            tool.GetPopup().Hide();
            Check(source.IsVisibleInTree()&&source.Tool=="roi","Ferramentas de região/máscara/origem ficam junto à prévia Original em Importar");
            var rect=source.FrameRect;var from=rect.Position+rect.Size*.25f;var to=rect.Position+rect.Size*.65f;
            using(var press=new InputEventMouseButton{Position=from,ButtonIndex=MouseButton.Left,Pressed=true})source._GuiInput(press);
            using(var move=new InputEventMouseMotion{Position=to,Relative=to-from,ButtonMask=MouseButtonMask.Left})source._GuiInput(move);
            using(var release=new InputEventMouseButton{Position=to,ButtonIndex=MouseButton.Left,Pressed=false})source._GuiInput(release);
            Check(Settings["roi"] is JsonArray roi&&roi[2]!.GetValue<int>()>0&&roi[3]!.GetValue<int>()>0,"Arrastar na prévia original grava uma região real sem editar o rig");
            session=original.DeepClone().AsObject();result=originalResult;manifestPath=originalManifest;LoadSettings();ShowSource();ShowOutput();
            poseRig!.SetWorkspaceStage(1);
            var background=StudioWorkbenchUi.Walk(poseRig).OfType<Button>().Single(b=>b.Name=="SeparateBackground");
            await poseRig.AuditWorkspaceControl(background);await Settle();
            Check(CropActive&&inlineEngine!.IsInsideTree()&&workspaceBackgroundInspector.IsVisibleInTree(),"Separar Fundo mostra o controlador existente e seu progresso");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory,"07-separar-fundo-real.png"));
            poseRig.SetWorkspaceStage(4);
            var targetPicker=StudioWorkbenchUi.Walk(poseRig).OfType<MenuButton>().Single(b=>b.Name=="WorkbenchObject");
            targetPicker.GetPopup().EmitSignal(PopupMenu.SignalName.IdPressed,1L);
            await Settle();
            Check(poseRig.WorkspaceSequence&&output.IsVisibleInTree()&&chosenSeek.IsVisibleInTree(),"Alvo Sequência usa o canvas e a faixa de frames corretos");
            slot=0;ShowOutput();
            await poseRig.AuditWorkspaceControl(tx.GetLineEdit());
            double oldX=tx.Value;
            tx.Value=oldX+7;
            Check(Math.Abs(T(Selected[0]!["transform"],"x",0)-oldX-7)<.001&&transformDirty&&apply.Disabled,"Campo de alinhamento altera a instância e protege exportação obsoleta");
            UndoTransform(false);
            Check(Math.Abs(T(Selected[0]!["transform"],"x",0)-oldX)<.001,"Undo da sequência permanece separado");
            var pad=StudioWorkbenchUi.Walk(poseRig).OfType<GridContainer>().Single(c=>c.Name=="SequenceDirectionPad");
            Check(pad.Columns==3&&pad.GetChildren().OfType<Button>().Select(b=>b.Text).SequenceEqual(new[]{"↖","▲","↗","◀","●","▶","↙","▼","↘"}),"Oito direções e centro preservados num pad de três colunas");
            int count=Selected.Count;
            var duplicate=StudioWorkbenchUi.Walk(this).OfType<Button>().Single(b=>b.Name=="DuplicateChosenFrame");
            await poseRig.AuditWorkspaceControl(duplicate);
            Check(Selected.Count==count+1&&SInstance(Selected[0])!=SInstance(Selected[1]),"Duplicar frame na faixa mantém identidade independente");
            RemoveCurrent();
            Check(Selected.Count==count,"Remover frame restaura a quantidade da sequência");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory,"08-animar-sequencia-real.png"));
            var ghost=StudioWorkbenchUi.Walk(poseRig.WorkspaceSequenceInspector).OfType<Button>().Single(b=>b.Text.Contains("Afterimage / fantasmas"));
            await poseRig.AuditWorkspaceControl(ghost);
            Check(ghostPicker.IsVisibleInTree(),"Afterimage editável em grupo próprio");
            var onionFold=StudioWorkbenchUi.Walk(poseRig.WorkspaceSequenceInspector).OfType<Button>().Single(b=>b.Text.Contains("Onion Skin")&&b.ToggleMode);
            await poseRig.AuditWorkspaceControl(onionFold);
            var onionControls=StudioWorkbenchUi.Walk(onionFold.GetParent()).OfType<Control>().ToArray();
            Check(onion.IsVisibleInTree()&&onionControls.OfType<CheckBox>().Count(c=>c.Text is "Anterior" or "Próximo")==2&&onionControls.OfType<HSlider>().Single().IsVisibleInTree(),"Onion Skin reúne anterior, posterior e opacidade sem duplicar controles");
            poseRig.SetWorkspaceStage(5);await Settle();
            Check(workspaceSequencePrecision.GetParent()==poseRig.WorkspaceSequenceExport&&workspaceSequencePrecision.IsVisibleInTree(),"Exportar sequência também oferece o mesmo grupo de canvas/origem/pixel art");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory,"09-exportar-sequencia-real.png"));
        }
        finally
        {
            session=original;result=originalResult;manifestPath=originalManifest;slot=cursor=0;
            ResetGhostHistory();LoadSettings();FillChosen();ShowSource();ShowOutput();
            poseRig!.SetWorkspaceSequence(false);poseRig.SetWorkspaceStage(3);
        }
        return checks;
    }
}
