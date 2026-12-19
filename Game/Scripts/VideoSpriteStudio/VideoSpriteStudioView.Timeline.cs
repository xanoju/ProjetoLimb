using Godot;
using System.Text.Json.Nodes;

public partial class VideoSpriteStudioView {
    private void DuplicateCurrent(){
        if(SequenceLocked)return;if(session is null||Selected.Count==0){Say("Selecione um frame na sequência de baixo para duplicar.");return;}
        int original=Math.Clamp(slot,0,Selected.Count-1),impact=Settings["impact_index"]!.GetValue<int>();
        PushSequenceUndo("Duplicar frame");
        EnsureSequenceInstances();string oldId=SInstance(Selected[original]);var copy=Selected[original]!.DeepClone();string newId=Guid.NewGuid().ToString("N");copy!["instance_id"]=newId;Selected.Insert(original+1,copy);inlineEngine?.CloneInstance(oldId,newId);
        if(impact>original)Settings["impact_index"]=impact+1;
        slot=original+1;undoTransforms.Clear();redoTransforms.Clear();Invalidate();FillChosen();SelectChosen(slot);
        Say($"Frame {original+1} duplicado na posição {slot+1} · duração e correções copiadas.");
    }
    private static string DuplicateContent(JsonNode frame){var clone=frame.DeepClone().AsObject();clone.Remove("instance_id");return clone.ToJsonString();}
    private async Task AuditDuplicate(){
        string dir=Path.Combine(ProjectRoot,"PrivateReview","DuplicateFrame-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(dir);
        try{
            int count=Selected.Count;if(count<2)throw new Exception("Fixture needs two frames");slot=0;Settings["impact_index"]=1;
            Selected[0]!["transform"]=new JsonObject{["x"]=7,["y"]=-3,["sx"]=1.1,["sy"]=.9};var original=Selected[0]!;string before=original.ToJsonString();string sources=Frames.ToJsonString();
            var button=StudioWorkbenchUi.Walk(this).OfType<Button>().Single(b=>b.Name=="DuplicateChosenFrame");button.EmitSignal(BaseButton.SignalName.Pressed);
            if(Selected.Count!=count+1||slot!=1||DuplicateContent(Selected[1]!)!=DuplicateContent(original)||ReferenceEquals(original,Selected[1])||Settings["impact_index"]!.GetValue<int>()!=2||Frames.ToJsonString()!=sources)throw new Exception("Duplicate did not preserve frame data/impact/originals");
            Selected[1]!["transform"]!["x"]=99;if(original.ToJsonString()!=before)throw new Exception("Duplicate corrections share mutable state");Selected[1]!["transform"]!["x"]=7;
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,"duplicate-button.png"));
            File.WriteAllText(Path.Combine(dir,"results.json"),"{\"passed\":true,\"checks\":[\"actual button signal\",\"insert after selection\",\"duration and corrections copied independently\",\"impact follows original\",\"source frames unchanged\"]}");GD.Print("DUPLICATE_FRAME_PASS "+dir);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(dir,"failure.txt"),e.ToString());GD.PushError(e.ToString());GetTree().Quit(9);}
    }
    private void MatchPreviousX(){
        if(session is null||slot<1||result?["metrics"] is not JsonArray metrics){Say("Prepare os sprites e selecione um frame após o primeiro.",true);return;}
        int index=Selected[slot]!["source_index"]!.GetValue<int>();
        var previous=metrics[slot-1]!["source_anchor"]!;var current=metrics[slot]!["source_anchor"]!;
        Settings["anchors"]![index.ToString()]=new JsonArray(previous[0]!.GetValue<double>(),current[1]!.GetValue<double>());
        Invalidate();ShowSource();Say("Origem X copiada do anterior. Prepare novamente para comparar; original preservado.");
    }
    private async Task AuditTimeline(){
        string directory=Path.Combine(ProjectRoot,"PrivateReview","Timeline-20261102","audit-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(directory);
        var saved=session!.DeepClone().AsObject();var savedResult=result;string savedManifest=manifestPath;
        var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
        try{
            int count=Selected.Count;var original=Frames.ToJsonString();Settings["impact_index"]=2;
            var impact=Selected[2];var duration=Selected[2]!["duration_ms"]!.GetValue<int>();
            var target=(SpriteTimelineButton)chosenButtons[0];var move=TimelineData(true,2);
            Check(target._CanDropData(Vector2.Zero,move),"Lower thumbnail accepts selected-frame drag");target._DropData(Vector2.Zero,move);
            Check(ReferenceEquals(Selected[0],impact)&&Settings["impact_index"]!.GetValue<int>()==0&&Selected[0]!["duration_ms"]!.GetValue<int>()==duration,"Reorder preserves frame duration and impact identity");
            target=(SpriteTimelineButton)chosenButtons[1];target._DropData(Vector2.Zero,TimelineData(false,37));
            Check(Selected.Count==count+1&&Selected[1]!["source_index"]!.GetValue<int>()==37,"Original frame copied at insertion point");
            var end=(SpriteTimelineButton)chosenStrip.GetChild(chosenStrip.GetChildCount()-1);end._DropData(Vector2.Zero,TimelineData(false,37));
            Check(Selected.Count==count+2&&Selected[^1]!["source_index"]!.GetValue<int>()==37,"Duplicates can be appended");
            chosenSeek.Value=Selected.Count-1;Check(slot==Selected.Count-1&&cursor==37,"Lower slider selects sequence independently");
            Check(Frames.ToJsonString()==original,"Original timeline unchanged");
            playOutput=true;_Process(.2);playOutput=false;Check(result is null&&output is not null,"Unprocessed sequence supports playback");
            Selected.Clear();FillChosen();var emptyEnd=(SpriteTimelineButton)chosenStrip.GetChild(0);emptyEnd._DropData(Vector2.Zero,TimelineData(false,0));
            Check(Selected.Count==1,"Empty sequence accepts original-frame drop");
            Check(!AcceptTimeline("external payload"),"Unrelated drop payload rejected");
            session=saved.DeepClone().AsObject();result=savedResult;slot=15;
            int currentSource=Selected[15]!["source_index"]!.GetValue<int>();
            double expectedX=result!["metrics"]![14]!["source_anchor"]![0]!.GetValue<double>();MatchPreviousX();
            Check(Settings["anchors"]![currentSource.ToString()]![0]!.GetValue<double>()==expectedX&&result is null,"Explicit origin correction uses previous X and invalidates old render");
            session=saved;result=savedResult;manifestPath=savedManifest;slot=15;FillChosen();SelectChosen(slot);
            apply.Disabled=false;Say("Timeline validada · arraste frames de cima ou reordene abaixo.");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory,"selected-timeline.png"));
            File.WriteAllText(Path.Combine(directory,"results.json"),new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(c=>(JsonNode?)JsonValue.Create(c)).ToArray())}.ToJsonString(CharacterLibrary.Pretty));
            GD.Print("SPRITE_TIMELINE_PASS "+directory);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(directory,"failure.txt"),e.ToString());GD.PushError(e.ToString());GetTree().Quit(9);}
    }
    private void SetupChosenTimeline(){
        chosenSeek=At(new HSlider{Step=1,MinValue=0,MaxValue=0,TooltipText="Percorrer sua sequência de sprites"},this,30,816,1015,22);
        chosenSeek.ValueChanged+=v=>{if(!loading&&!busy&&session is not null&&Selected.Count>0)SelectChosen((int)v);};
    }
    private void SelectChosen(int index){
        playSource=playOutput=false;slot=Math.Clamp(index,0,Selected.Count-1);
        cursor=Selected[slot]!["source_index"]!.GetValue<int>();ShowSource();ShowOutput();poseRig?.SyncSelectedInstance();
        Callable.From(()=>{if(!disposed&&slot<chosenButtons.Count)((ScrollContainer)chosenStrip.GetParent()).EnsureControlVisible(chosenButtons[slot]);}).CallDeferred();
    }
    private void SyncChosenSeek(){
        bool old=loading;loading=true;chosenSeek.MaxValue=Math.Max(0,(session is null?0:Selected.Count)-1);chosenSeek.Value=slot;loading=old;
    }
    private void ScrollDragging(double delta){
        if(!GetViewport().GuiIsDragging()||chosenStrip is null)return;
        var scroll=(ScrollContainer)chosenStrip.GetParent();var rect=scroll.GetGlobalRect();var point=GetGlobalMousePosition();
        if(!rect.HasPoint(point))return;
        int step=Math.Max(1,(int)(550*delta));
        if(point.X<rect.Position.X+55)scroll.ScrollHorizontal-=step;
        else if(point.X>rect.End.X-55)scroll.ScrollHorizontal+=step;
    }
    private Variant TimelineData(bool selected,int index)=>new Godot.Collections.Dictionary{
        ["studio"]=GetInstanceId(),["session"]=sessionPath,["selected"]=selected,["index"]=index};
    private bool AcceptTimeline(Variant data){
        if(busy||SequenceLocked||session is null||data.VariantType!=Variant.Type.Dictionary)return false;
        var d=data.AsGodotDictionary();
        return d.ContainsKey("studio")&&d.ContainsKey("session")&&d.ContainsKey("selected")&&d.ContainsKey("index")
            &&d["studio"].AsUInt64()==GetInstanceId()&&d["session"].AsString()==sessionPath
            &&d["index"].AsInt32()>=0&&d["index"].AsInt32()<(d["selected"].AsBool()?Selected.Count:Frames.Count);
    }
    private void ConfigureDrag(SpriteTimelineButton button,bool selected,int index){
        button.Drag=()=>busy||SequenceLocked?default:TimelineData(selected,index);
        button.TooltipText+=" · arraste para montar/reordenar sua sequência";
        if(selected){button.Accept=AcceptTimeline;button.Drop=(p,d)=>DropTimeline(d,index+(p.X>button.Size.X/2?1:0));}
    }
    private void AddTimelineEnd(){
        var end=new SpriteTimelineButton{Name="TimelineInsertEnd",Text="+ Solte aqui",CustomMinimumSize=new Vector2(135,69),TooltipText="Adicionar no final da sequência"};
        end.Accept=AcceptTimeline;end.Drop=(_,d)=>DropTimeline(d,Selected.Count);chosenStrip.AddChild(end);
    }
    private void DropTimeline(Variant data,int insertion){
        if(!AcceptTimeline(data))return;
        var d=data.AsGodotDictionary();int index=d["index"].AsInt32();bool moving=d["selected"].AsBool();
        int impact=Settings["impact_index"]!.GetValue<int>();JsonNode? impactFrame=impact>=0&&impact<Selected.Count?Selected[impact]:null;
        insertion=Math.Clamp(insertion,0,Selected.Count);
        JsonNode frame;
        if(moving){frame=Selected[index]!;Selected.RemoveAt(index);if(index<insertion)insertion--;}
        else frame=new JsonObject{["source_index"]=index,["duration_ms"]=(int)Math.Max(1,Math.Round(Frames[index]!["duration_ms"]!.GetValue<double>()))};
        Selected.Insert(insertion,frame);slot=insertion;
        Settings["impact_index"]=impactFrame is null?-1:Selected.IndexOf(impactFrame);
        Invalidate();FillChosen();SelectChosen(slot);
        Say(moving?"Frame reposicionado · duração e impacto preservados.":"Frame copiado do vídeo · você pode usar o mesmo frame mais de uma vez.");
    }
}
