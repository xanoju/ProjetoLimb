using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    private AcceptDialog? sequencePreviewWindow;
    private CharacterFrameCanvas? sequenceCanvas;
    private JsonObject? sequencePreviewAnimation;
    private HSlider? sequenceCursor;
    private Label? sequenceClock;
    private double sequenceTime;
    private bool sequencePlaying,sequenceScrubbing;
    private void OpenCharacterSequencePreview(){
        if(sequencePreviewWindow is not null&&IsInstanceValid(sequencePreviewWindow)){sequencePreviewWindow.PopupCentered();return;}
        sequencePreviewAnimation=CharacterAnimationProfile.CoinVisual(characterDocument,CharacterSkill,coinIndex,variant);sequenceTime=0;sequencePlaying=false;
        sequencePreviewWindow=new AcceptDialog{Name="CDSequencePreview",Title="Prévia da sequência pós-Clash · mesma definição do duelo",OkButtonText="Fechar"};AddChild(sequencePreviewWindow);
        var box=new VBoxContainer{CustomMinimumSize=new(720,450)};sequencePreviewWindow.AddChild(box);
        SingleLine(box,"Prévia desta moeda/face. A ordem das moedas e os golpes são definidos pelo Core.",13);
        sequenceCanvas=new CharacterFrameCanvas{Name="CDSequenceCanvas",CustomMinimumSize=new(720,330),SizeFlagsVertical=SizeFlags.ExpandFill,Tool="view",ShowContacts=false};box.AddChild(sequenceCanvas);
        sequenceCursor=new HSlider{Name="CDSequenceCursor",MaxValue=CharacterAnimationProfile.Milliseconds(sequencePreviewAnimation),Step=1,CustomMinimumSize=new(600,28)};box.AddChild(sequenceCursor);sequenceCursor.ValueChanged+=v=>{if(!sequenceScrubbing){sequenceTime=v;sequencePlaying=false;DrawCharacterSequencePreview();}};
        var row=new HBoxContainer();box.AddChild(row);ToolButton(row,"▶ / Ⅱ","Prévia dos clips referenciados, intervalos e recuperação.",()=>{if(sequenceTime>=CharacterAnimationProfile.Milliseconds(sequencePreviewAnimation))sequenceTime=0;sequencePlaying=!sequencePlaying;},"CDSequencePlay");ToolButton(row,"|◀","Reiniciar a prévia.",()=>{sequenceTime=0;sequencePlaying=false;DrawCharacterSequencePreview();},"CDSequenceRestart");sequenceClock=SingleLine(row,"",13);
        sequencePreviewWindow.Confirmed+=()=>{sequencePreviewWindow.QueueFree();sequencePreviewWindow=null;sequencePlaying=false;};sequencePreviewWindow.Canceled+=()=>{sequencePreviewWindow.QueueFree();sequencePreviewWindow=null;sequencePlaying=false;};sequencePreviewWindow.PopupCentered(new(780,520));DrawCharacterSequencePreview();
    }
    private void TickCharacterSequencePreview(double delta){if(sequencePreviewWindow is null||!IsInstanceValid(sequencePreviewWindow)||!sequencePlaying)return;sequenceTime=Math.Min(sequenceTime+delta*1000*characterRate,CharacterAnimationProfile.Milliseconds(sequencePreviewAnimation!));if(sequenceTime>=CharacterAnimationProfile.Milliseconds(sequencePreviewAnimation!))sequencePlaying=false;DrawCharacterSequencePreview();}
    private void DrawCharacterSequencePreview(){
        if(sequenceCanvas is null||sequencePreviewAnimation is null)return;var animation=sequencePreviewAnimation;int i=CharacterAnimationProfile.FrameAt(animation,sequenceTime);var frame=animation["frames"]![i]!.AsObject();sequenceCanvas.FitArea=CharacterFrameCanvas.SingleFrameFitArea(S(frame,"sprite"));sequenceCanvas.Frame=FullSprite(S(frame,"sprite"));sequenceCanvas.FrameData=frame;var size=sequenceCanvas.Frame!.GetSize();var anchor=size*new Vector2((float)CharacterAnimationProfile.Origin(animation,frame).X,(float)CharacterAnimationProfile.Origin(animation,frame).Y);sequenceCanvas.Pivot=anchor;sequenceCanvas.GhostLayers.Clear();
        foreach(var item in CharacterDirectorData.Ghosts(animation)){if(sequenceTime<item.Start||sequenceTime>=item.Start+CharacterAnimationProfile.Number(item.Layer,"duration_ms",CharacterAnimationProfile.Number(item.Frame,"duration_ms",120)))continue;var info=SpriteSourceMetadata.Read(S(item.Layer,"sprite"));sequenceCanvas.GhostLayers.Add(AfterimageDrawing.Layer(item.Layer,FullSprite(S(item.Layer,"sprite"))!,new(info.Used.Position,info.Used.Size),size,anchor));}
        double transition=CharacterAnimationProfile.Number(frame,"transition_ms",0);if(transition>0&&frame["transition_from"] is not null){float alpha=(float)Math.Clamp((sequenceTime-CharacterAnimationProfile.Number(frame,"segment_start_ms",0))/transition,0,1);sequenceCanvas.FrameTint=new(1,1,1,alpha);var ghost=AfterimageDefinition.Create(S(frame,"transition_from"),1,(int)size.X,(int)size.Y,anchor.X/size.X,anchor.Y/size.Y);ghost["opacity"]=1-alpha;var info=SpriteSourceMetadata.Read(S(ghost,"sprite"));sequenceCanvas.GhostLayers.Add(AfterimageDrawing.Layer(ghost,FullSprite(S(ghost,"sprite"))!,new(info.Used.Position,info.Used.Size),size,anchor));}else sequenceCanvas.FrameTint=Colors.White;
        sequenceScrubbing=true;sequenceCursor!.Value=sequenceTime;sequenceScrubbing=false;sequenceClock!.Text=$"{sequenceTime:0} / {CharacterAnimationProfile.Milliseconds(animation):0} ms · impacto {CharacterAnimationProfile.EventTime(animation,"impact"):0} ms · frame {i+1}";sequenceCanvas.QueueRedraw();
    }
}
