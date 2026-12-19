using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CharacterStudio {
    private void OpenCoinTiming(){
        if(Skill is not{} skill||ActiveAnimation is not{} animation)return;
        var fs=animation["frames"]!.AsArray();if(fs.Count==0){Report("Escolha uma animação com frames primeiro.");return;}
        var coin=skill["coins"]![selectedCoin]!.AsObject();string key=side+"_timing";
        var modal=Modal($"ANIMATION TIMING · MOEDA {selectedCoin+1} · {FaceLabel}",1000,700,out var body);
        Place(new MannequinBackdropControl{Role="idle",Opacity=0.30f,BottomMargin=12f},body,25,100,370,300);
        var preview=Place(new TextureRect{ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered},body,25,100,370,300);
        var speed=Place(new SpinBox{MinValue=.05,MaxValue=10,Step=.05},body,660,145,200,35);
        var duration=Place(new SpinBox{MinValue=0,MaxValue=120,Step=.01},body,660,200,200,35);
        var start=Place(new SpinBox{MinValue=1,MaxValue=fs.Count,Step=1},body,660,255,200,35);
        var end=Place(new SpinBox{MinValue=1,MaxValue=fs.Count,Step=1},body,660,310,200,35);
        var impact=Place(new SpinBox{MinValue=0,MaxValue=fs.Count,Step=1},body,660,365,200,35);
        Label(body,"Velocidade ×",425,145,220);Label(body,"Duração em s (0 = auto)",425,200,230);
        Label(body,"Frame inicial",425,255,220);Label(body,"Frame final",425,310,220);Label(body,"Impacto (0 = automático)",425,365,230);
        var info=Label(body,"",425,420,500,70,14,Dim);info.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        Label(body,"Pausa após impacto (s)",25,420,220,26,14,Dim);
        var pause=Place(new SpinBox{MinValue=0,MaxValue=3,Step=.01},body,260,420,130,30);
        Label(body,"Offset X / Y",25,465,160,26,14,Dim);var ox=Place(new SpinBox{MinValue=-500,MaxValue=500,Step=1},body,190,465,95,30);var oy=Place(new SpinBox{MinValue=-500,MaxValue=500,Step=1},body,295,465,95,30);
        Label(body,"Escala ×",25,510,160,26,14,Dim);var scale=Place(new SpinBox{MinValue=.05,MaxValue=5,Step=.05,Value=1},body,260,510,130,30);
        var timeline=Place(new TimingTimeline(),body,425,470,500,38);
        var timer=new Godot.Timer{OneShot=true};body.AddChild(timer);int cursor=0,shown=0;bool setting=true,playing=false;
        double Number(JsonNode? n,double fallback){if(n is null)return fallback;return double.TryParse(n.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var d)?d:fallback;}
        var original=coin[key] as JsonObject;
        double? inheritedContact=null;
        double defaultDuration=0;
        string sourceSkill=skill["core_skill_id"]?.GetValue<string>()??"";
        if(original is null&&sourceSkill.Length>0){
            var definitions=System.Text.Json.JsonSerializer.Deserialize<AnimationDefinitions>(
                File.ReadAllText(Path.Combine(GameRoot,"Resources/Data/Animation/duel-animations.json")),AnimationDefinitions.Json)!;
            var mapping=definitions.Skills.FirstOrDefault(s=>s.SkillId==sourceSkill)?.Coins.FirstOrDefault(c=>c.OriginalIndex==selectedCoin+1);
            string? clipId=side=="heads"?mapping?.Heads:side=="tails"?mapping?.Tails:side=="victory"?mapping?.Victory??mapping?.Heads:mapping?.Destroyed;
            if(clipId is not null&&definitions.Clips.FirstOrDefault(c=>c.Id==clipId)?.Sections.GetValueOrDefault("Attack") is {} section){
                defaultDuration=section.End-section.Start;
                inheritedContact=(section.Markers["impact"]-section.Start)/defaultDuration;
            }
        }
        if(original?["impact_seconds"] is not null && Number(original["duration_seconds"],0)>0)
            inheritedContact=Number(original["impact_seconds"],0)/Number(original["duration_seconds"],1);
        pause.Value=Number(original?["pause_seconds"],0);ox.Value=Number(original?["offset_x"],0);oy.Value=Number(original?["offset_y"],0);scale.Value=Number(original?["scale"],1);speed.Value=Number(original?["speed"],1);duration.Value=Number(original?["duration_seconds"],defaultDuration);
        start.Value=Math.Clamp(Number(original?["start_frame"],0)+1,1,fs.Count);end.Value=Math.Clamp(Number(original?["end_frame"],fs.Count-1)+1,start.Value,fs.Count);impact.Value=Math.Clamp(Number(original?["impact_frame"],-1)+1,0,fs.Count);cursor=(int)start.Value-1;setting=false;
        void Tick(){int a=(int)start.Value-1,b=(int)end.Value-1;cursor=Math.Clamp(cursor,a,b);shown=cursor;preview.Texture=Texture(S(fs[cursor]!,"sprite"));
            var plan=new AnimationUsagePlan(animation,new JsonObject{
                ["start_frame"]=a,["end_frame"]=b,["impact_frame"]=(int)impact.Value-1,["speed"]=speed.Value,
                ["duration_seconds"]=duration.Value,["impact_seconds"]=inheritedContact.HasValue?duration.Value*inheritedContact.Value:null,["pause_seconds"]=pause.Value,["offset_x"]=ox.Value,["offset_y"]=oy.Value,["scale"]=scale.Value});
            timeline.Cursor=(float)(plan.FrameStartSeconds(cursor)/plan.Length);
            timeline.Impact=(float)(plan.Contact/plan.Length);
            timeline.QueueRedraw();preview.Scale=Vector2.One*(float)plan.Scale;preview.Position=new Vector2(25+(float)plan.OffsetX,100+(float)plan.OffsetY);
            info.Text=$"Fonte: {plan.SourceSeconds:0.000} s · ação: {plan.Length:0.000} s\nContato: {plan.Contact:0.000} s · frame {plan.ImpactFrame+1}";
            double frameSeconds=plan.FrameSeconds(cursor);cursor=cursor>=b?a:cursor+1;
            if(playing)timer.Start(Math.Max(.001,frameSeconds));}
        void Update(double _){if(setting)return;setting=true;if(start.Value>end.Value)end.Value=start.Value;if(impact.Value>0)impact.Value=Math.Clamp(impact.Value,start.Value,end.Value);setting=false;
            coin[key]=new JsonObject{["impact_seconds"]=inheritedContact.HasValue?duration.Value*inheritedContact.Value:null,["pause_seconds"]=pause.Value,["offset_x"]=ox.Value,["offset_y"]=oy.Value,["scale"]=scale.Value,["speed"]=speed.Value,["duration_seconds"]=duration.Value,["start_frame"]=(int)start.Value-1,["end_frame"]=(int)end.Value-1,["impact_frame"]=(int)impact.Value-1};Changed();cursor=(int)start.Value-1;timer.Stop();Tick();}
        timeline.ImpactPicked+=fraction=>{
            int first=(int)start.Value-1,last=(int)end.Value-1;
            int total=0;for(int i=first;i<=last;i++)total+=fs[i]!["duration_ms"]!.GetValue<int>();
            double target=fraction*total;
            for(int i=first;i<=last;i++){target-=fs[i]!["duration_ms"]!.GetValue<int>();if(target<0||i==last){impact.Value=i+1;break;}}
        };pause.ValueChanged+=Update;ox.ValueChanged+=Update;oy.ValueChanged+=Update;scale.ValueChanged+=Update;speed.ValueChanged+=Update;duration.ValueChanged+=Update;start.ValueChanged+=v=>{if(!setting)inheritedContact=null;Update(v);};
        end.ValueChanged+=v=>{if(!setting)inheritedContact=null;Update(v);};
        impact.ValueChanged+=v=>{if(!setting)inheritedContact=null;Update(v);};timer.Timeout+=Tick;
        void Step(int direction){playing=false;timer.Stop();cursor=Math.Clamp(shown+direction,(int)start.Value-1,(int)end.Value-1);Tick();}
        Btn(body,"◀ Frame",25,560,105,36,()=>Step(-1));
        Btn(body,"Play / Pausa",135,560,140,36,()=>{playing=!playing;timer.Stop();if(playing)Tick();});
        Btn(body,"Frame ▶",280,560,110,36,()=>Step(1));
        Btn(body,"Ver no combate",25,610,365,38,OpenSharedCombatPreview,true);
        Btn(body,"Restaurar intervalo",425,510,230,38,()=>{start.Value=1;end.Value=fs.Count;});Btn(body,"Concluir",700,600,230,38,()=>CloseModal(modal),true);Tick();
    }
}
