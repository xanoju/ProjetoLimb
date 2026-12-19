using Godot;
using System.Text.Json.Nodes;

public partial class VideoSpriteStudioView {
    private SpinBox ghostSource=null!,ghostTarget=null!,ghostOpacity=null!,ghostX=null!,ghostY=null!,ghostWidth=null!,ghostHeight=null!,ghostScale=null!,ghostOrder=null!,trailCount=null!,trailInterval=null!,trailOpacity=null!,trailFade=null!,trailFrames=null!;
    private OptionButton ghostPicker=null!;
    private ColorPickerButton ghostTint=null!;
    private CheckBox editGhost=null!;
    private Label ghostNotice=null!;
    private JsonObject? ghostTemplate;
    private bool ghostLoading;
    private int ghostIndex;
    private readonly Stack<JsonArray> ghostUndo=new(),ghostRedo=new();
    private readonly Dictionary<string,Rect2> ghostSpriteBounds=new();
    private Rect2 GhostBounds(JsonObject g,Texture2D texture){string path=g["sprite"]!.GetValue<string>();if(ghostSpriteBounds.TryGetValue(path,out var b))return b;using var image=texture.GetImage();var used=image.GetUsedRect();b=new Rect2(used.Position,used.Size);ghostSpriteBounds[path]=b;return b;}
    private TabContainer ghostTabHost=null!;
    private void ResetGhostHistory(){if(editGhost is not null)editGhost.ButtonPressed=false;ghostUndo.Clear();ghostRedo.Clear();ghostTemplate=null;ghostIndex=0;transformDirty=false;undoTransforms.Clear();redoTransforms.Clear();output.GhostLayers.Clear();}
    private JsonArray Ghosts=>Selected[slot]?["ghosts"] as JsonArray??new JsonArray();
    private JsonObject? CurrentGhost=>session is not null&&Selected.Count>0&&ghostIndex>=0&&ghostIndex<Ghosts.Count?Ghosts[ghostIndex]!.AsObject():null;
    private void BuildGhostTab(TabContainer tabs){
        ghostTabHost=tabs;
        var tab=new Control{Name="AFTERIMAGE"};tabs.AddChild(tab);var sc=At(new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled},tab,0,0,567,605);var c=new Control{CustomMinimumSize=new(550,1115)};sc.AddChild(c);
        L(c,"AFTERIMAGE / MOTION GHOSTING",16,12,530,32,19).AddThemeColorOverride("font_color",Gold);
        L(c,"Origem · frame da sequência",16,55,310);ghostSource=N(c,385,53,145,1,10000,1,1);
        B(c,"Selecionar frame de origem",16,94,260,()=>SelectGhostFrame((int)ghostSource.Value-1));B(c,"CRIAR FANTASMA",286,94,244,CreateGhostTemplate);
        L(c,"Destino · frame da sequência",16,141,310);ghostTarget=N(c,385,139,145,1,10000,1,1);
        B(c,"Selecionar frame de destino",16,180,260,()=>SelectGhostFrame((int)ghostTarget.Value-1));B(c,"APLICAR FANTASMA",286,180,244,()=>ApplyGhost((int)ghostTarget.Value-1));
        ghostNotice=L(c,"Prepare sprites para criar poses transparentes.",16,222,514,42,13);ghostNotice.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        ghostPicker=At(new OptionButton(),c,16,274,514,34);ghostPicker.ItemSelected+=i=>{ghostIndex=(int)i;RefreshGhosts();};
        editGhost=C(c,"Arrastar / redimensionar fantasma no RESULTADO",16,314,520,v=>output.Tool=v?"ghost":"move");
        int tabIndex=tabs.GetTabCount()-1;tabs.TabChanged+=i=>output.Tool=(int)i==tabIndex&&editGhost.ButtonPressed?"ghost":"move";
        L(c,"Opacidade (%)",16,359,250);ghostOpacity=N(c,325,357,205,0,100,35,1,_=>GhostFields());
        L(c,"X / Y (px do canvas)",16,401,280);ghostX=N(c,290,399,115,-8192,8192,0,1,_=>GhostFields());ghostY=N(c,415,399,115,-8192,8192,0,1,_=>GhostFields());
        L(c,"Largura / Altura (px)",16,443,280);ghostWidth=N(c,290,441,115,1,20000,100,1,_=>GhostDimensions(true));ghostHeight=N(c,415,441,115,1,20000,100,1,_=>GhostDimensions(false));
        L(c,"Escala (%)",16,485,250);ghostScale=N(c,325,483,205,5,500,100,1,v=>{if(!ghostLoading)ChangeGhost(g=>{g["sx"]=v/100;g["sy"]=v/100;});});
        L(c,"Tintura (branco = original)",16,527,310);ghostTint=At(new ColorPickerButton{Color=Colors.White},c,385,525,145,32);ghostTint.ColorChanged+=color=>{if(!ghostLoading)ChangeGhost(g=>g["tint"]="#"+color.ToHtml(false));};
        L(c,"Ordem (≤0 atrás / >0 frente)",16,569,310);ghostOrder=N(c,385,567,145,-100,100,-1,1,_=>GhostFields());
        B(c,"Duplicar fantasma",16,611,250,()=>{if(CurrentGhost is{} g){SaveGhostUndo();var copy=g.DeepClone();copy!["id"]=Guid.NewGuid().ToString("N");Ghosts.Add(copy);ghostIndex=Ghosts.Count-1;GhostChanged();}});B(c,"Remover fantasma",280,611,250,()=>{if(CurrentGhost is null)return;SaveGhostUndo();Ghosts.RemoveAt(ghostIndex);ghostIndex=Math.Max(0,ghostIndex-1);GhostChanged();});
        B(c,"Aplicar ao próximo frame",16,654,250,()=>{if(CurrentGhost is{} g&&slot+1<Selected.Count)CopyGhostTo(g,[slot+1]);});B(c,"Aplicar aos marcados",280,654,250,()=>{if(CurrentGhost is{} g)CopyGhostTo(g,Enumerable.Range(0,Selected.Count).Where(i=>Selected[i]?["marked"]?.GetValue<bool>()==true));});
        B(c,"Desfazer",16,697,250,()=>GhostUndo(false));B(c,"Refazer",280,697,250,()=>GhostUndo(true));
        L(c,"RASTRO AUTOMÁTICO · frames anteriores",16,748,520,32,18).AddThemeColorOverride("font_color",Gold);
        L(c,"Quantidade / intervalo",16,792,260);trailCount=N(c,290,790,115,1,12,3,1);trailInterval=N(c,415,790,115,1,1000,1,1);
        L(c,"Opacidade inicial / redução (%)",16,834,270);trailOpacity=N(c,290,832,115,0,100,50,1);trailFade=N(c,415,832,115,0,100,15,1);
        L(c,"Frames de destino (a partir do atual)",16,876,350);trailFrames=N(c,385,874,145,1,10000,1,1);
        B(c,"GERAR RASTRO AUTOMÁTICO",16,920,514,GenerateTrail,42);
        var note=L(c,"O personagem principal fica intacto. Fantasmas são camadas independentes; não adicionam frames nem tempo. Onion Skin continua separado. Prepare novamente para incorporar o efeito aos PNGs/GIF.",16,978,514,115,14);note.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        output.GhostDragged+=delta=>ChangeGhost(g=>{g["x"]=T(g,"x",0)+delta.X;g["y"]=T(g,"y",0)+delta.Y;});
        output.GhostResized+=delta=>{if(CurrentGhost is{} g){var size=GhostBaseSize(g);ChangeGhost(a=>{a["sx"]=Math.Clamp(T(a,"sx",1)+delta.X/Math.Max(1,size.X),.05,5);a["sy"]=Math.Clamp(T(a,"sy",1)+delta.Y/Math.Max(1,size.Y),.05,5);});}};
    }
    private async Task PrepareThen(Action action){if(busy)return;await PrepareAsync();if(!busy&&!transformDirty&&result is not null)action();}
    private void SelectGhostFrame(int index){if(session is null||Selected.Count==0)return;SelectChosen(Math.Clamp(index,0,Selected.Count-1));}
    private JsonObject SnapshotGhost(int index){
        if(result is null||index<0||index>=Selected.Count||index>=result["frames"]!.AsArray().Count)throw new InvalidOperationException("Prepare sprites antes de criar o fantasma.");
        string file=result["frames"]![index]!["base_file"]?.GetValue<string>()??throw new InvalidOperationException("Render antigo: prepare novamente para obter uma pose sem efeitos.");
        string full=Path.GetFullPath(file),game=Path.GetFullPath(Path.Combine(ProjectRoot,"Game"));if(!full.StartsWith(game+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Pose fora do projeto.");
        return Threadbound.Presentation.AfterimageDefinition.Create("res://"+Path.GetRelativePath(game,full).Replace('\\','/'),index+1,(int)T(result["sprite_size"] is JsonArray size?new JsonObject{["w"]=size[0]!.DeepClone()}:null,"w",1),int.Parse(result["sprite_size"]![1]!.ToString()),double.Parse(result["origin"]![0]!.ToString(),System.Globalization.CultureInfo.InvariantCulture),double.Parse(result["origin"]![1]!.ToString(),System.Globalization.CultureInfo.InvariantCulture),Selected[index]!["transform"]);
    }
    private void CreateGhostTemplate(){if(session is null)return;try{ghostTemplate=SnapshotGhost((int)ghostSource.Value-1);ghostNotice.Text=$"Fantasma da pose {(int)ghostSource.Value} pronto · selecione o destino e aplique.";}catch(Exception ex){Say(ex.Message,true);}}
    private void ApplyGhost(int index){if(ghostTemplate is null){Say("Crie um fantasma de origem primeiro.",true);return;}if(session is null||index<0||index>=Selected.Count)return;SaveGhostUndo();var g=ghostTemplate.DeepClone();g!["id"]=Guid.NewGuid().ToString("N");Selected[index]!["ghosts"]??=new JsonArray();Selected[index]!["ghosts"]!.AsArray().Add(g);SelectChosen(index);ghostIndex=Ghosts.Count-1;GhostChanged();}
    private void CopyGhostTo(JsonObject source,IEnumerable<int> destinations){var indices=destinations.ToArray();if(indices.Length==0){Say("Marque frames na timeline de baixo.");return;}SaveGhostUndo();foreach(int i in indices){Selected[i]!["ghosts"]??=new JsonArray();var g=source.DeepClone();g!["id"]=Guid.NewGuid().ToString("N");Selected[i]!["ghosts"]!.AsArray().Add(g);}GhostChanged();}
    private void GenerateTrail(){if(session is null||result is null){Say("Prepare os sprites primeiro.",true);return;}SaveGhostUndo();int count=0;for(int dest=slot;dest<Math.Min(Selected.Count,slot+(int)trailFrames.Value);dest++)for(int n=1;n<=(int)trailCount.Value;n++){int source=dest-n*(int)trailInterval.Value;double alpha=trailOpacity.Value-(n-1)*trailFade.Value;if(source<0||alpha<=0)continue;var g=SnapshotGhost(source);g["opacity"]=alpha/100;g["order"]=-n;Selected[dest]!["ghosts"]??=new JsonArray();Selected[dest]!["ghosts"]!.AsArray().Add(g);count++;}GhostChanged();Say($"Rastro criado · {count} camadas; quantidade e duração de frames preservadas.");}
    private void SaveGhostUndo(){ghostUndo.Push(new JsonArray(Selected.Select(f=>f?["ghosts"]?.DeepClone()).ToArray()));ghostRedo.Clear();}
    private void GhostUndo(bool redo){if(session is null)return;var from=redo?ghostRedo:ghostUndo;var to=redo?ghostUndo:ghostRedo;if(from.Count==0)return;var snapshot=from.Pop();if(snapshot.Count!=Selected.Count){Say("A sequência mudou; histórico de camadas não pode ser aplicado.",true);return;}to.Push(new JsonArray(Selected.Select(f=>f?["ghosts"]?.DeepClone()).ToArray()));for(int i=0;i<Selected.Count;i++)Selected[i]!["ghosts"]=snapshot[i]?.DeepClone();GhostChanged();}
    private void ChangeGhost(Action<JsonObject> change){if(ghostLoading||busy||CurrentGhost is not{} g)return;SaveGhostUndo();change(g);GhostChanged();}
    private void GhostFields(){if(ghostLoading)return;ChangeGhost(g=>{g["x"]=ghostX.Value;g["y"]=ghostY.Value;g["opacity"]=ghostOpacity.Value/100;g["order"]=(int)ghostOrder.Value;});}
    private Vector2 GhostBaseSize(JsonObject g){var tex=GhostTexture(g);if(tex is null)return Vector2.One;var used=GhostBounds(g,tex);float w=result?["sprite_size"]?[0]?.GetValue<float>()??tex.GetWidth(),h=result?["sprite_size"]?[1]?.GetValue<float>()??tex.GetHeight();return new((float)(used.Size.X*w/tex.GetWidth()*T(g["source_transform"],"sx",1)),(float)(used.Size.Y*h/tex.GetHeight()*T(g["source_transform"],"sy",1)));}
    private void GhostDimensions(bool width){if(ghostLoading||CurrentGhost is not{} g)return;var size=GhostBaseSize(g);ChangeGhost(a=>a[width?"sx":"sy"]=Math.Clamp((width?ghostWidth.Value:ghostHeight.Value)/Math.Max(1,width?size.X:size.Y),.05,5));}
    private Texture2D? GhostTexture(JsonObject g){string path=g["sprite"]?.GetValue<string>()??"";return path.StartsWith("res://",StringComparison.Ordinal)?Tex(Path.Combine(ProjectRoot,"Game",path[6..])):null;}
    private void GhostChanged(){transformDirty=true;apply.Disabled=true;playOutput=false;RefreshGhosts();Say("Camadas alteradas · prepare sprites para atualizar a exportação.");}
    private void RefreshGhosts(){
        if(ghostPicker is null)return;if(playOutput&&Ghosts.Count==0&&output.GhostLayers.Count==0)return;output.GhostLayers.Clear();ghostLoading=true;ghostPicker.Clear();
        if(session is not null&&Selected.Count>0){ghostSource.MaxValue=ghostTarget.MaxValue=trailFrames.MaxValue=Selected.Count;ghostSource.Value=ghostTarget.Value=slot+1;ghostIndex=Math.Clamp(ghostIndex,0,Math.Max(0,Ghosts.Count-1));
            for(int i=0;i<Ghosts.Count;i++){var g=Ghosts[i]!.AsObject();ghostPicker.AddItem($"Fantasma {i+1} · origem {g["source_slot"]} · {T(g,"opacity",.35)*100:0}%");var tex=GhostTexture(g);if(tex is null)continue;var source=g["source_transform"];float gx=(float)T(g,"sx",1),gy=(float)T(g,"sy",1);float wx=(output.Frame?.GetWidth()??tex.GetWidth())/(float)Math.Max(1,g["source_size"]?[0]?.GetValue<int>()??tex.GetWidth()),wy=(output.Frame?.GetHeight()??tex.GetHeight())/(float)Math.Max(1,g["source_size"]?[1]?.GetValue<int>()??tex.GetHeight());var color=new Color(g["tint"]?.GetValue<string>()??"#ffffff");color.A=(float)T(g,"opacity",.35);var combined=new Vector2(gx*(float)T(source,"sx",1),gy*(float)T(source,"sy",1));var origin=output.Pivot??Vector2.Zero;var sourceOrigin=g["source_origin"] as JsonArray;var captured=sourceOrigin is null?origin:new Vector2((float)double.Parse(sourceOrigin[0]!.ToString(),System.Globalization.CultureInfo.InvariantCulture)*(output.Frame?.GetWidth()??tex.GetWidth()),(float)double.Parse(sourceOrigin[1]!.ToString(),System.Globalization.CultureInfo.InvariantCulture)*(output.Frame?.GetHeight()??tex.GetHeight()));var off=new Vector2((float)T(g,"x",0)+(float)T(source,"x",0)*gx*wx,(float)T(g,"y",0)+(float)T(source,"y",0)*gy*wy)+combined*(origin-captured);output.GhostLayers.Add(new(tex,GhostBounds(g,tex),off,combined,color,(int)T(g,"order",-1),i==ghostIndex));}
            if(Ghosts.Count>0){ghostPicker.Select(ghostIndex);var g=CurrentGhost!;ghostOpacity.Value=T(g,"opacity",.35)*100;ghostX.Value=T(g,"x",0);ghostY.Value=T(g,"y",0);ghostScale.Value=T(g,"sx",1)*100;ghostOrder.Value=T(g,"order",-1);ghostTint.Color=new Color(g["tint"]?.GetValue<string>()??"#ffffff");var size=GhostBaseSize(g);ghostWidth.Value=size.X*T(g,"sx",1);ghostHeight.Value=size.Y*T(g,"sy",1);}}
        ghostLoading=false;output.QueueRedraw();
    }
}
