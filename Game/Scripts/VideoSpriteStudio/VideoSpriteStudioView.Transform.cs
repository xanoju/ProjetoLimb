using Godot;
using System.Globalization;
using System.Text.Json.Nodes;

public partial class VideoSpriteStudioView {
    private async Task AuditResultTransform(){
        string dir=Path.Combine(ProjectRoot,"PrivateReview","TransformUI-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(dir);
        try{slot=1;ShowOutput();var anchor=output.Pivot;var previous=Selected[0]!.DeepClone();double oldX=tx.Value;ShiftTransform(-10,5);ScaleTransform(1.05);
            if(output.Pivot!=anchor||tx.Value!=oldX-10||Selected[0]!.ToJsonString()!=previous.ToJsonString()||!transformDirty||!apply.Disabled)throw new Exception("Result transform invariant failed");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,"transform.png"));
            UndoTransform(false);UndoTransform(false);if(Math.Abs(tx.Value-oldX)>.01)throw new Exception("Undo failed");
            scope.Select(2);relative.ButtonPressed=true;double before0=T(Selected[0]!["transform"],"x",0),before1=T(Selected[1]!["transform"],"x",0);ShiftTransform(7,0);
            if(T(Selected[0]!["transform"],"x",0)!=before0+7||T(Selected[1]!["transform"],"x",0)!=before1+7)throw new Exception("Batch offset failed");
            UndoTransform(false);if(T(Selected[0]!["transform"],"x",0)!=before0)throw new Exception("Batch undo failed");UndoTransform(true);if(T(Selected[0]!["transform"],"x",0)!=before0+7)throw new Exception("Batch redo failed");
            var savedResult=result;result=result!.DeepClone().AsObject();result["frames"]![0]!.AsObject().Remove("base_file");var unchanged=Selected.ToJsonString();ShiftTransform(3,0);if(unchanged!=Selected.ToJsonString())throw new Exception("Legacy render was edited without regeneration");result=savedResult;
            lockAspect.ButtonPressed=false;if(session!["editor"]?["lock_aspect"]?.GetValue<bool>()!=false)throw new Exception("Aspect-lock state not captured");lockAspect.ButtonPressed=true;if(session!["editor"]?["lock_aspect"]?.GetValue<bool>()!=true)throw new Exception("Aspect-lock reset not captured");
            File.WriteAllText(Path.Combine(dir,"results.json"),"{\"passed\":true,\"checks\":[\"cross fixed\",\"current frame only\",\"preview transform\",\"undo\",\"stale export disabled\"]}");GD.Print("RESULT_TRANSFORM_PASS "+dir);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(dir,"failure.txt"),e.ToString());GD.PushError(e.ToString());GetTree().Quit(9);}
    }
    private SpinBox tx=null!,ty=null!,sx=null!,sy=null!,step=null!,contentWidth=null!,contentHeight=null!;
    private CheckBox lockAspect=null!,relative=null!;private OptionButton scope=null!;private Label affected=null!;
    private bool transformDirty,transformLoading;
    private readonly Stack<JsonArray> undoTransforms=new(),redoTransforms=new();
    private static double T(JsonNode? n,string key,double fallback){return double.TryParse(n?[key]?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)?v:fallback;}
    private void BuildTransformTab(TabContainer tabs){
        var c=new Control{Name="Ajuste RESULTADO"};tabs.AddChild(c);
        L(c,"CORREÇÃO DO FRAME ATUAL",16,14,540,32,19).AddThemeColorOverride("font_color",Gold);
        L(c,"Deslocamento por clique (pixels do canvas)",16,56,400);step=N(c,430,54,120,1,100,2,1);
        string[] names={"↖","▲","↗","◀","●","▶","↙","▼","↘"};
        for(int i=0;i<9;i++){int x=i%3-1,y=i/3-1;B(c,names[i],16+(i%3)*82,98+(i/3)*42,75,()=>{if(x!=0||y!=0)ShiftTransform(x*step.Value,y*step.Value);},36);}
        L(c,"X",290,104,60);tx=N(c,350,102,150,-8192,8192,0,1,_=>ApplyFields());
        L(c,"Y",290,150,60);ty=N(c,350,148,150,-8192,8192,0,1,_=>ApplyFields());
        L(c,"Escala X (%)",16,248,170);sx=N(c,190,246,125,5,500,100,1,_=>ScaleFieldChanged(true));
        L(c,"Escala Y (%)",16,290,170);sy=N(c,190,288,125,5,500,100,1,_=>ScaleFieldChanged(false));
        B(c,"− Diminuir",330,246,145,()=>ScaleTransform(.95));B(c,"+ Aumentar",330,288,145,()=>ScaleTransform(1.05));
        B(c,"Restaurar frame",16,345,170,()=>SetTransform(0,0,1,1));B(c,"Desfazer",195,345,145,()=>UndoTransform(false));B(c,"Refazer",350,345,145,()=>UndoTransform(true));
        L(c,"Width / Height (px)",16,392,190);contentWidth=N(c,210,390,100,1,20000,100,1,_=>DimensionChanged(true));contentHeight=N(c,320,390,100,1,20000,100,1,_=>DimensionChanged(false));
        lockAspect=C(c,"Manter proporção",16,430,230,v=>{if(session is not null){session["editor"]??=new JsonObject();session["editor"]!["lock_aspect"]=v;}});lockAspect.ButtonPressed=true;
        scope=At(new OptionButton(),c,16,470,230,32);foreach(var name in new[]{"Frame atual","Frames marcados","Todos os frames"})scope.AddItem(name);scope.ItemSelected+=_=>UpdateAffected();
        relative=C(c,"Valores relativos",250,470,270,_=>{});affected=L(c,"",16,510,530,25,13);affected.AddThemeColorOverride("font_color",Gold);
        var opacity=At(new HSlider{MinValue=0,MaxValue=1,Step=.05,Value=.25},c,16,552,180,25);opacity.ValueChanged+=v=>{output.OnionAlpha=(float)v;output.QueueRedraw();};
        C(c,"Anterior",215,548,120,v=>{output.OnionPrevious=v;output.QueueRedraw();}).ButtonPressed=true;C(c,"Próximo",355,548,120,v=>{output.OnionNext=v;output.QueueRedraw();}).ButtonPressed=true;
    }
    private void RefreshTransform(){if(tx is null||session is null||Selected.Count==0)return;var n=Selected[slot]!["transform"];transformLoading=true;tx.Value=T(n,"x",0);ty.Value=T(n,"y",0);sx.Value=T(n,"sx",1)*100;sy.Value=T(n,"sy",1)*100;transformLoading=false;
        if(result is null){output.ContentOffset=new((float)T(n,"x",0),(float)T(n,"y",0));output.ContentScale=new((float)T(n,"sx",1),(float)T(n,"sy",1));UpdateAffected();output.QueueRedraw();return;}
        var baked=result["frames"]![slot]!["base_file"] is null?result["frames"]![slot]!["manual_transform"]:null;double rx=T(n,"sx",1)/T(baked,"sx",1),ry=T(n,"sy",1)/T(baked,"sy",1);
        output.ContentScale=new((float)rx,(float)ry);output.ContentOffset=new((float)(T(n,"x",0)-rx*T(baked,"x",0)),(float)(T(n,"y",0)-ry*T(baked,"y",0)));
        (Vector2 scale,Vector2 offset) Neighbor(int i){if(i<0||i>=Selected.Count)return(Vector2.One,Vector2.Zero);var target=Selected[i]!["transform"];var old=result["frames"]![i]!["base_file"] is null?result["frames"]![i]!["manual_transform"]:null;double ax=T(target,"sx",1)/T(old,"sx",1),ay=T(target,"sy",1)/T(old,"sy",1);return(new((float)ax,(float)ay),new((float)(T(target,"x",0)-ax*T(old,"x",0)),(float)(T(target,"y",0)-ay*T(old,"y",0))));}
        (output.PreviousScale,output.PreviousOffset)=Neighbor(slot-1);(output.NextScale,output.NextOffset)=Neighbor(slot+1);
        if(!playOutput&&output.SourceImage is{} image){var rect=image.GetUsedRect();transformLoading=true;contentWidth.Value=Math.Max(1,rect.Size.X*rx);contentHeight.Value=Math.Max(1,rect.Size.Y*ry);transformLoading=false;}if(!playOutput)UpdateAffected();output.QueueRedraw();
    }
    private void UpdateAffected(){if(affected is null||session is null)return;int count=scope.Selected switch{1=>Selected.Count(f=>f?["marked"]?.GetValue<bool>()==true),2=>Selected.Count,_=>1};affected.Text=$"Escopo: {scope.GetItemText(scope.Selected)} · {count} frame(s) afetado(s)";}
    private void DimensionChanged(bool widthChanged){if(transformLoading||result is null||output.SourceImage is null)return;var box=output.SourceImage.GetUsedRect();var baked=result["frames"]![slot]!["base_file"] is null?result["frames"]![slot]!["manual_transform"]:null;double bx=Math.Max(1,box.Size.X/T(baked,"sx",1)),by=Math.Max(1,box.Size.Y/T(baked,"sy",1));double x=widthChanged?contentWidth.Value/bx:sx.Value/100;double y=widthChanged?sy.Value/100:contentHeight.Value/by;if(lockAspect.ButtonPressed){if(widthChanged)y=x;else x=y;}SetTransform(tx.Value,ty.Value,x,y);}
    private void ScaleFieldChanged(bool horizontal){if(transformLoading||lockAspect is null)return;if(lockAspect.ButtonPressed){transformLoading=true;if(horizontal)sy.Value=sx.Value;else sx.Value=sy.Value;transformLoading=false;}ApplyFields();}
    private void ApplyFields(){if(transformLoading||busy||session is null||Selected.Count==0)return;SetTransform(tx.Value,ty.Value,sx.Value/100,sy.Value/100);}
    private void SetTransform(double x,double y,double xScale,double yScale){if(session is null||Selected.Count==0)return;
        if(result is not null&&result["frames"]!.AsArray().Any(f=>f?["base_file"] is null)){Say("Render antigo com correções já incorporadas: prepare novamente para recuperar a base; pixels cortados podem não ser recuperáveis.",true);return;}
        undoTransforms.Push(Selected.DeepClone().AsArray());redoTransforms.Clear();
        var current=Selected[slot]!["transform"];double dx=x-T(current,"x",0),dy=y-T(current,"y",0),rx=xScale/T(current,"sx",1),ry=yScale/T(current,"sy",1);
        for(int i=0;i<Selected.Count;i++){if(scope.Selected==0&&i!=slot||scope.Selected==1&&Selected[i]?["marked"]?.GetValue<bool>()!=true)continue;var old=Selected[i]!["transform"];bool rel=scope.Selected!=0&&relative.ButtonPressed;
            Selected[i]!["transform"]=new JsonObject{["x"]=rel?T(old,"x",0)+dx:x,["y"]=rel?T(old,"y",0)+dy:y,["sx"]=Math.Clamp(rel?T(old,"sx",1)*rx:xScale,.05,5),["sy"]=Math.Clamp(rel?T(old,"sy",1)*ry:yScale,.05,5)};}
        if(result is not null){transformDirty=true;apply.Disabled=true;}playOutput=false;RefreshTransform();Say("Correção manual alterada · prepare novamente antes de exportar ou aplicar.");}
    private void ShiftTransform(double x,double y){if(tx is not null)SetTransform(tx.Value+x,ty.Value+y,sx.Value/100,sy.Value/100);}
    private void ScaleTransform(double factor){if(sx is not null)SetTransform(tx.Value,ty.Value,sx.Value/100*factor,sy.Value/100*factor);}
    private void UndoTransform(bool redo){var from=redo?redoTransforms:undoTransforms;var to=redo?undoTransforms:redoTransforms;if(session is null||from.Count==0)return;to.Push(Selected.DeepClone().AsArray());session["selected"]=from.Pop();transformDirty=true;apply.Disabled=true;RefreshTransform();}
}
