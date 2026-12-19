using Godot;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Threadbound.PoseRig;

/// <summary>Rendered GUI/data regression; all saves/exports create new folders. No inference is required.</summary>
internal sealed partial class PoseRigEditor
{
    internal async Task<JsonObject> AuditWorkbench(string directory, string demoRig, string proof)
    {
        var checks=new List<string>();
        void Check(bool ok,string name){CheckAudit(ok,name);checks.Add(name);GD.Print("WORKBENCH_CHECK "+name);}
        Button Named(string name)=>Descendants(this).OfType<Button>().Single(b=>b.Name==name);
        async Task Settle(){for(int i=0;i<5;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
        async Task Stage(int value){await AuditClick(workspaceSteps[value]);Check(WorkspaceStage==value,"Etapa real "+value);}
        async Task Number(SpinBox input,double value)
        {
            await AuditClick(input.GetLineEdit());
            string text=value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            input.GetLineEdit().Text=text;
            input.GetLineEdit().EmitSignal(LineEdit.SignalName.TextSubmitted,text);
            await Settle();
            Check(Math.Abs(input.Value-value)<.001,"Campo real "+input.Name);
        }
        string Serialize(RigDocument d)=>JsonSerializer.Serialize(d,RigStore.Json);
        var window=GetWindow();
        var originalHash=RigStore.Hash(demoRig);
        var initial=Require();
        var initialJson=Serialize(initial);
        var initialPixels=RigStore.Hash(RigPixels.Render(initial,layers!));
        var layout=new JsonArray();
        var resolutions=new List<Vector2I>{new(1366,768),new(1920,1080),new(2560,1440)};
        if(OS.GetCmdlineUserArgs().Contains("--workbench-4k"))resolutions.Add(new(3840,2160));
        foreach(var size in resolutions)
        {
            window.Size=size;await Settle();
            foreach(int stage in Enumerable.Range(0,6))
            {
                await Stage(stage);await Settle();
                var screen=GetViewport().GetVisibleRect();var issues=new List<string>();
                foreach(var button in Descendants(this).OfType<Button>().Where(b=>b.IsVisibleInTree()&&b is not OptionButton))
                {
                    var rect=button.GetGlobalRect();
                    if(!rect.HasArea())continue;
                    bool clipped=false;
                    for(Node? a=button.GetParent();a is not null;a=a.GetParent())
                        if(a is ScrollContainer sc&&!sc.GetGlobalRect().Encloses(rect))clipped=true;
                    if(clipped)continue;
                    if(!screen.Grow(2).Encloses(rect))issues.Add(button.Name+":outside viewport");
                    if(rect.Size.Y<31)issues.Add(button.Name+":small target");
                }
                if(issues.Count>0)await AuditCapture(Path.Combine(directory,$"falha-layout-{size.X}x{size.Y}-{stage}.png"));
                Check(issues.Count==0,$"Limites/alvos {size.X}x{size.Y} etapa {stage}: "+string.Join(", ",issues));
                Check(workspaceRigTimeline.Visible==(stage==4&&!WorkspaceSequence),"Timeline contextual "+stage);
                string file=Path.Combine(directory,$"real-{size.X}x{size.Y}-etapa-{stage}.png");
                await AuditCapture(file);
                layout.Add(new JsonObject{["width"]=size.X,["height"]=size.Y,["stage"]=stage,["canvas"]=new JsonArray(canvas.Size.X,canvas.Size.Y),["file"]=file});
            }
        }
        Check(Serialize(Require())==initialJson,"Navegar e redimensionar não modifica o rig");
        Check(RigStore.Hash(RigPixels.Render(Require(),layers!))==initialPixels,"Navegação mantém composição RGBA");
        window.Size=new Vector2I(1920,1080);await Stage(3);await Settle();
        float available=canvas.Size.X;
        await AuditClick(Named("ToggleLayers"));await Settle();
        Check(!workspaceLayers.Visible&&canvas.Size.X>available,"Recolher camadas amplia a bancada");
        await AuditClick(Named("ToggleLayers"));await Settle();
        await AuditClick(Named("ToggleProperties"));await Settle();
        Check(!workspaceProperties.Visible,"Recolher propriedades");
        await AuditClick(Named("ToggleProperties"));await Settle();
        int oldSplit=workspaceSplit.SplitOffsets[0];
        Vector2 dragAt=new(workspaceLayers.GetGlobalRect().End.X+workspaceSplit.GetThemeConstant("separation")/2f,workspaceSplit.GetGlobalRect().GetCenter().Y);
        await PushDrag(dragAt,dragAt+new Vector2(60,0));
        Check(workspaceSplit.SplitOffsets[0]!=oldSplit,"Divisor lateral redimensionado com o mouse");
        workspaceSplit.SplitOffsets=[oldSplit];await Settle();

        var arm=Require().Parts.Single(p=>p.Name=="Braço direito");
        await AuditClick(Named("Layer_"+arm.Id));
        Check(Selected?.Id==arm.Id,"Camada do Paladino selecionada pela lista");
        await Number(x,12);
        await Number(rotation,32);
        Check(Selected!.Transform.Offset.X==12&&Selected.Transform.Rotation==32,"Campos movem e giram a articulação real");
        await AuditCapture(Path.Combine(directory,"01-articulacao-alterada.png"));
        var numeric=Require();
        AuditDrag(RigTool.Move,arm.Transform.Pivot.Vector+new Vector2(12,4),arm.Transform.Pivot.Vector+new Vector2(27,9));
        Check(!ReferenceEquals(numeric,Require()),"Mover no canvas gera edição");
        var moved=Require();
        AuditDrag(RigTool.Rotate,arm.Transform.Pivot.Vector+new Vector2(40,0),arm.Transform.Pivot.Vector+new Vector2(0,-40));
        Check(!ReferenceEquals(moved,Require()),"Rotacionar no canvas gera edição");
        await AuditCapture(Path.Combine(directory,"02-arraste-e-rotacao.png"));
        await AuditClick(undo);Check(ReferenceEquals(moved,Require()),"Undo volta somente a última rotação");
        await AuditClick(redo);Check(!ReferenceEquals(moved,Require()),"Redo recupera rotação");
        // Save before reload: original rig remains untouched.
        await AuditClick(workspaceSave);
        string saved=lastRigPath!;
        var savedDocument=Serialize(Require());
        Check(saved!=demoRig&&File.Exists(saved),"Salvar rig cria uma cópia nova");
        await Stage(0);
        await AuditClick(reopen);
        Check(Serialize(Require())==savedDocument,"Última cópia reabre IDs, camadas e transformações");
        await Stage(3);
        var armAgain=Require().Parts.Single(p=>p.Name=="Braço direito");Select(armAgain.Id);
        await Number(rotation,12);
        await Stage(4);
        Stop();
        await AuditClick(Named("CaptureRigKey"));
        seek.Value=350;
        await Stage(3);await Number(rotation,55);await Stage(4);
        await AuditClick(Named("CaptureRigKey"));
        Check(Require().Keys.Any(k=>k.Milliseconds==350),"Keyframe real no cursor de 350 ms");
        await AuditClick(play);
        await Task.Delay(650);await Settle();
        Check(preview&&time>350,"Reprodução avança no tempo real");
        string videoFrames=Path.Combine(directory,"video-frames");Directory.CreateDirectory(videoFrames);
        var frames=new JsonArray();var watch=Stopwatch.StartNew();
        for(int i=0;i<24;i++)
        {
            string f=Path.Combine(videoFrames,$"{i:04}.png");await AuditCapture(f);
            frames.Add(new JsonObject{["file"]=f,["seconds"]=watch.Elapsed.TotalSeconds});
            await Task.Delay(80);
        }
        await AuditClick(play);
        await AuditCapture(Path.Combine(directory,"03-keyframes-reproduzidos.png"));
        await AuditClick(workspaceSave);saved=lastRigPath!;savedDocument=Serialize(Require());
        await Stage(0);await AuditClick(reopen);
        Check(Serialize(Require())==savedDocument,"Reabrir preserva poses e keyframes criados");
        await Stage(5);
        await AuditClick(Named("ExportRigAnimation"));
        await AwaitRigJob();
        Check(status.Text.StartsWith("PNG, sheet, GIF e APNG"),"Exportação real finalizada · "+status.Text);
        string exportDir=status.Text[(status.Text.LastIndexOf('·')+1)..].Trim();
        Check(Directory.Exists(exportDir)&&File.Exists(Path.Combine(exportDir,"preview.apng")),"Pacote de animação contém APNG");
        Check(Directory.EnumerateFiles(exportDir,"*.gif").Any()&&Directory.EnumerateFiles(exportDir,"*.png",SearchOption.AllDirectories).Any(),"GIF e PNGs exportados");
        await AuditCapture(Path.Combine(directory,"04-exportacao-real.png"));

        // Local result fixture produced by the already integrated FLUX; no model, prompt or backend is changed.
        string inputFile=Path.Combine(proof,"rig-preparado","rig.json");
        string proofHash=RigStore.Hash(inputFile);
        OpenRig(inputFile);
        var beforeCompleting=Require();
        var restPixels=RigPixels.Render(beforeCompleting,layers!);
        await Stage(2);
        await AuditClick(completeJoints);await AwaitRigJob();await Settle();
        var listDialog=GetNode<RigJointDialog>("RigJointDialog");
        Check(listDialog.UiRoot!=listDialog,"Completar usa a bancada, sem janela modal extra");
        var list=Descendants(listDialog).OfType<ItemList>().Single();
        int armIndex=Array.FindIndex(Require().Parts,p=>p.Name=="Braço direito");
        list.Select(armIndex);list.EmitSignal(ItemList.SignalName.ItemSelected,(long)armIndex);
        await AuditClick(GuideButton(listDialog,"Revisar parte"));await Settle();
        var review=GetNode<RigInpaintDialog>("RigJointReview");
        Check(WorkspaceReviewCanvas.IsVisibleInTree()&&WorkspaceReviewInspector.IsVisibleInTree(),"Revisão lado a lado e propriedades contextuais");
        var bundle=RigStore.Load(demoRig);
        var completedArm=bundle.Document.Parts.Single(p=>p.Name=="Braço direito");
        var entry=JsonNode.Parse(File.ReadAllText(Path.Combine(proof,"plan.json")))!["Braço direito"]!.AsObject();
        await review.AuditWorkbenchFixture(entry,bundle.Assets[completedArm.CompletionAssetId!],directory,Check);
        Check(ReferenceEquals(beforeCompleting,Require()),"Prévia não aprova implicitamente");
        await AuditCapture(Path.Combine(directory,"05-revisao-complemento-dado-local.png"));
        await AuditClick(GuideButton(review,"Aprovar parte"));await Settle();
        Check(Require().Parts.Count(p=>p.CompletionAssetId is not null)==1,"Aprovação individual cria um complemento reutilizável");
        Check(RigPixels.Render(Require(),layers!).Rgba.SequenceEqual(restPixels.Rgba),"Completar mantém a pose neutra idêntica em RGBA");
        await AuditClick(GuideButton(listDialog,"Fechar"));await Settle();
        await AuditClick(undo);
        Check(ReferenceEquals(beforeCompleting,Require()),"Undo desfaz aprovação");
        await AuditClick(redo);
        Check(Require().Parts.Count(p=>p.CompletionAssetId is not null)==1,"Redo recupera aprovação");
        await AuditClick(workspaceSave);
        string completedSaved=lastRigPath!;
        OpenRig(completedSaved);
        Check(Require().Parts.Count(p=>p.CompletionAssetId is not null)==1,"Complemento persiste após salvar/reabrir");
        Check(RigStore.Hash(inputFile)==proofHash&&RigStore.Hash(demoRig)==originalHash,"Os dois rigs originais permanecem idênticos");

        var cancelDocument=Require();
        var waiting=RunJob(t=>Task.Delay(Timeout.Infinite,t),"Teste de cancelamento · tarefa local controlada");
        await Settle();Check(cancelJob.IsVisibleInTree(),"Cancelar permanece acessível durante uma tarefa");
        await Stage(0);await Stage(4);
        Check(job is not null&&!waiting.IsCompleted&&cancelJob.IsVisibleInTree(),"Trocar de etapa mantém a tarefa e seu cancelamento ativos");
        await AuditClick(cancelJob);await waiting;
        Check(job is null&&ReferenceEquals(cancelDocument,Require()),"Cancelamento seguro não altera o documento");
        await Stage(3);await AuditCapture(Path.Combine(directory,"06-final-rig-reaberto.png"));
        return new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(c=>(JsonNode?)JsonValue.Create(c)).ToArray()),
            ["layouts"]=layout,["saved_rig"]=saved,["completed_rig"]=completedSaved,["export_directory"]=exportDir,
            ["video_frames"]=frames,["inference_performed"]=false,["fixture_source"]="Existing local FLUX completion; explicit replay for GUI validation",
            ["original_rig_sha256"]=originalHash};

        async Task PushDrag(Vector2 from,Vector2 to)
        {
            using var move0=new InputEventMouseMotion{Position=from,GlobalPosition=from};GetViewport().PushInput(move0,true);
            using var down=new InputEventMouseButton{Position=from,GlobalPosition=from,ButtonIndex=MouseButton.Left,Pressed=true};GetViewport().PushInput(down,true);
            await Settle();
            using var motion=new InputEventMouseMotion{Position=to,GlobalPosition=to,Relative=to-from,ButtonMask=MouseButtonMask.Left};GetViewport().PushInput(motion,true);
            await Settle();
            using var up=new InputEventMouseButton{Position=to,GlobalPosition=to,ButtonIndex=MouseButton.Left};GetViewport().PushInput(up,true);
            await Settle();
        }
    }
}

internal sealed partial class RigInpaintDialog
{
    internal async Task AuditWorkbenchFixture(JsonObject entry,RigRaster existingLayer,string directory,Action<bool,string> check)
    {
        LoadMask(Path.Combine(entry["dir"]!.GetValue<string>(),"mascara.png"));
        prompt.Text=entry["prompt"]!.GetValue<string>();
        check(pixels==entry["pixels"]!.GetValue<int>(),"Máscara de teste carregada pelo importador existente");
        check(input.SourceRegion.Size.X<before.Width,"Enquadramento amplia a parte, mantendo o canvas original");
        check(input.SourceRegion==output.SourceRegion,"Previews usam a mesma região de origem");
        byte[] originalMask=(byte[])mask.Clone();
        int at=Array.FindIndex(mask,v=>v>0);check(at>=0,"Máscara de teste não vazia");
        int px=at%before.Width,py=at/before.Width;
        var local=input.ImageRect.Position+(new Vector2(px+.5f,py+.5f)-input.SourceRegion.Position)*input.ImageRect.Size/input.SourceRegion.Size;
        radius.Value=1;
        using(var down=new InputEventMouseButton{Position=local,ButtonIndex=MouseButton.Right,Pressed=true})input._GuiInput(down);
        using(var up=new InputEventMouseButton{Position=local,ButtonIndex=MouseButton.Right})input._GuiInput(up);
        check(mask[at]==0,"Pincel no preview ampliado atinge a coordenada correta");
        SetMask(originalMask,"Máscara de teste restaurada.");
        for(int i=0;i<mask.Length;i++)
        {
            int p=i*4;
            if(existingLayer.Rgba[p+3]==0)continue;
            if(mask[i]==0||before.Rgba[p+3]!=0)throw new InvalidDataException("Fixture incompatível com a região oculta.");
        }
        patch=existingLayer;
        output.SetSprite(RigPixels.Overlay(before,patch));
        showMask.ButtonPressed=false;
        progress.SetValueNoSignal(100);
        readout="Fixture local existente · sem inferência nesta validação";
        SetStatus("DADO DE TESTE LOCAL · confira antes de aprovar","83dc9b");
        RefreshControls();
        check(!accept.Disabled,"Aprovar habilitado apenas após resultado válido");
        before.Save(Path.Combine(directory,"parte-visivel.png"));
        RigPixels.Overlay(before,patch).Save(Path.Combine(directory,"parte-completada.png"));
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
    }
}
