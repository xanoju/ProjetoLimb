using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    private readonly Dictionary<string,Label> animationLabels=[];
    private void Clear(Node parent){foreach(var child in parent.GetChildren()){parent.RemoveChild(child);child.QueueFree();}}
    private void Number(Node parent,string name,Func<double> read,Action<double> write,double min,double max,double step=1,string id=""){
        var row=new HBoxContainer();parent.AddChild(row);var caption=Label(row,name,14);caption.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        var spin=new SpinBox{Name=id.Length>0?id:"V6_"+System.Text.RegularExpressions.Regex.Replace(name,"[^a-zA-Z0-9]","_"),MinValue=min,MaxValue=max,Step=step,Value=read(),CustomMinimumSize=new(104,36)};row.AddChild(spin);
        var line=spin.GetLineEdit();line.Name=spin.Name+"Input";bool changed=false;
        spin.TooltipText=name+". Enter confirma a edição; os ajustes alteram somente a apresentação.";
        spin.ValueChanged+=v=>{changed=true;Edit(()=>write(v),id=="V6Coin");};
        void Commit(){if(!rebuilding&&changed){changed=false;if(id=="V6Coin")Callable.From(RefreshSelection).CallDeferred();}}
        line.TextSubmitted+=_=>Commit();line.FocusExited+=Commit;line.TreeExiting+=()=>changed=false;
    }
    private void Fold(Node parent,string title,Action<VBoxContainer> build,bool open=true,string key=""){
        key=key.Length>0?key:title;bool expanded=expandedSections.GetValueOrDefault(key,open);
        var b=new Button{Name="V6Section_"+System.Text.RegularExpressions.Regex.Replace(key,"[^a-zA-Z0-9]","_"),Text=(expanded?"▾ ":"▸ ")+title,ToggleMode=true,ButtonPressed=expanded,Alignment=HorizontalAlignment.Left,CustomMinimumSize=new(0,38)};
        IAPunkWorkshopTheme.StyleAccordion(b);
        parent.AddChild(b);
        var body=new VBoxContainer{Visible=expanded};parent.AddChild(body);build(body);
        b.Toggled+=v=>{body.Visible=v;expandedSections[key]=v;b.Text=(v?"▾ ":"▸ ")+title;};
    }
    private void RefreshSelection(){
        if(left is null||duel is null)return;rebuilding=true;
        int scrollY=(left.GetParent() as ScrollContainer)?.ScrollVertical??0;
        try{Clear(left);animationLabels.Clear();IAPunkWorkshopTheme.Caption(Label(left,"PERSONAGENS",16,IAPunkTheme.InkText));
            foreach(string actor in new[]{"player","enemy"}){
                var doc=Doc(actor);var spawn=actor=="player"?Profile.Ally:Profile.Enemy;var box=Panel(left,"V6Card_"+actor,actor=="player"?IAPunkTile.Player:IAPunkTile.Rival);var header=new HBoxContainer();box.AddChild(header);
                var texture=new TextureRect{CustomMinimumSize=new(65,92),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered};
                var idleAnim=doc["animations"]!.AsArray().FirstOrDefault(a=>S(a,"id")==S(doc,"idle_animation"));
                string idleSprite=idleAnim?["frames"] is JsonArray pf&&pf.Count>0?S(pf[0],"sprite"):"";
                string path=S(doc,"portrait",idleSprite);
                texture.Texture=PortraitTexture(path);header.AddChild(texture);
                var details=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};header.AddChild(details);var selected=Button(box,(actor==selectedActor?"● ":"○ ")+S(doc,"name"),()=>{selectedActor=actor;selectedBlock=selectedMarker="";RefreshSelection();},"V6Select_"+actor);selected.ClipText=true;selected.TooltipText=S(doc,"name");IAPunkWorkshopTheme.StyleChoice(selected,actor==selectedActor,actor=="player"?IAPunkTile.Player:IAPunkTile.Rival);box.MoveChild(selected,0);
                Label(details,(actor=="player"?"Aliado":"Inimigo")+$" · ({spawn.X:0}, {spawn.Y:0})",12);Label(details,"HP "+(doc["stats"]?["hp"]?.ToString()??"120"),13,new("70d6ab"));
                animationLabels[actor]=Label(box,"Idle · parado",11,new("91a8ba"));
                var picker=new OptionButton{Name="V6Skill_"+actor,FitToLongestItem=false,ClipText=true,CustomMinimumSize=new(0,32)};var skills=doc["skills"]!.AsArray();if(skills.Count>0){foreach(var sk in skills)picker.AddItem(S(sk,"name"));picker.Select(Math.Clamp(skillIndices[actor],0,skills.Count-1));}else{picker.AddItem("Sem skills na ficha");picker.SetItemDisabled(0,true);picker.Select(0);}box.AddChild(picker);
                picker.ItemSelected+=i=>{skillIndices[actor]=(int)i;coinIndex=0;selectedActor=actor;selectedBlock=selectedMarker="";RecreateDuel(false);RefreshSelection();};
                if(LockedRoster is null)Fold(box,"Trocar ficha",body=>{var chars=new OptionButton{Name="V6CharacterPicker_"+actor,FitToLongestItem=false,ClipText=true,CustomMinimumSize=new(0,36)};var ids=new List<string>();foreach(var f in RosterFiles()){var c=RosterEntry(f);ids.Add(c.Id);chars.AddItem(c.Name);chars.SetItemMetadata(ids.Count-1,ids[^1]);if(ids[^1]==S(doc,"id"))chars.Select(ids.Count-1);}body.AddChild(chars);chars.ItemSelected+=i=>Edit(()=>{if(actor=="player")Profile.Ally.Character=ids[(int)i];else Profile.Enemy.Character=ids[(int)i];skillIndices[actor]=0;drafts.Clear();});},false,"roster_"+actor);
                Button(box,"Editar ficha / skills",()=>EditCharacterRequested?.Invoke(S(doc,"id")));
            }
            IAPunkWorkshopTheme.Caption(Label(left,"▣ CENA",16,IAPunkTheme.InkText));
            Fold(left,"Posicionamento",body=>{
                var spawn=selectedActor=="player"?Profile.Ally:Profile.Enemy;
                float avgSpriteW=duel.ToolAverageSpriteWidth();
                Number(body,"Inicial X · px",()=>spawn.X,v=>spawn.X=(float)v,Profile.ArenaLeft+50,Profile.ArenaRight-50,1,"V6SpawnX");Number(body,"Inicial Y · px",()=>spawn.Y,v=>spawn.Y=(float)v,300,590,1,"V6SpawnY");
                Number(body,"Escala visual · ×",()=>spawn.Scale,v=>spawn.Scale=(float)v,.25,3,.05);Check(body,"Direção direita",spawn.FaceRight,v=>Edit(()=>spawn.FaceRight=v));
                Number(body,"Encontro X · px",()=>Profile.MeetingX,v=>Profile.MeetingX=(float)v,Profile.ArenaLeft+150,Profile.ArenaRight-150);Number(body,"Encontro Y · px",()=>Profile.MeetingY,v=>Profile.MeetingY=(float)v,300,590);Number(body,"Separação · px",()=>Profile.Separation,v=>Profile.Separation=(float)v,100,800);
                Label(body,$"Marcos do encontro (-5 a +5 · passo {avgSpriteW:0} px)",12,new("91b6c8"));
                var slots=new HFlowContainer{Name="V6EncounterSlots"};body.AddChild(slots);
                int currentSlot=(int)MathF.Round((spawn.X-Profile.MeetingX)/Math.Max(1f,avgSpriteW));
                bool nearSlot=MathF.Abs(spawn.X-(Profile.MeetingX+currentSlot*avgSpriteW))<=12f;
                for(int k=-5;k<=5;k++){
                    int mark=k;
                    string tag=mark>0?$"+{mark}":mark==0?"+0":$"{mark}";
                    var slotBtn=Button(slots,tag,()=>Edit(()=>spawn.X=Math.Clamp(Profile.MeetingX+mark*duel.ToolAverageSpriteWidth(),Profile.ArenaLeft+50,Profile.ArenaRight-50)),"V6Slot_"+(mark>=0?"p"+mark:"m"+(-mark)));
                    slotBtn.CustomMinimumSize=new(40,32);
                    slotBtn.TooltipText=$"Posicionar {(selectedActor=="player"?"Aliado":"Inimigo")} exatamente no marco {tag} (X={Profile.MeetingX+mark*avgSpriteW:0})";
                    IAPunkWorkshopTheme.StyleChoice(slotBtn,nearSlot&&currentSlot==mark,selectedActor=="player"?IAPunkTile.Player:IAPunkTile.Rival);
                }
                Check(body,"Snap espacial",Profile.Snap,v=>Edit(()=>Profile.Snap=v));Number(body,"Grade · px",()=>Profile.Grid,v=>Profile.Grid=(int)v,8,96,4);
            });
            Fold(left, "Cenário e encontro", body =>
            {
                Label(body, Profile.Map + " / " + Profile.Encounter, 12);
                var maps = IAPunkArt.ArenaPicker(Profile.Background, path => Edit(() => Profile.Background = path), ArenaBackgroundPaths());
                maps.Name = "V6Arena";
                body.AddChild(maps);
            }, false);
            Fold(left,"Ferramentas existentes",body=>{var priority=new CheckBox{Name="V6EncounterOverrides",Text="Priorizar ajustes deste encontro",ButtonPressed=Profile.Choreography.PreferEncounterOverrides};body.AddChild(priority);priority.Toggled+=v=>Edit(()=>Profile.Choreography.PreferEncounterOverrides=v);Button(body,"Parâmetros avançados / HUD",()=>LegacyRequested?.Invoke(Profile.Copy()),"V6Legacy");Label(body,"Sem esta opção, os tempos da ficha têm prioridade sobre os presets antigos.",12);},false);
            faceScript=new LineEdit{Name="V6Faces",Text=faceScript?.Text??"",PlaceholderText="Laboratório: H/T opcional",TooltipText="Vazio = RNG determinístico da seed 771. Script opcional fornece amostras ao próprio Core; a apresentação não sorteia resultados."};left.AddChild(faceScript);faceScript.TextSubmitted+=_=>Restart();
            Button(left,"Usar amostra H H H T T",()=>{faceScript.Text="HHHTT";Restart();},"V6Example").TooltipText="Usa a amostra no RNG controlado do Core. O total depende das cartas selecionadas; a apresentação não cria resultados.";
            context.Text=$"Duelo 1×1 / {S(SkillOrNull(selectedActor),"name","Sem skill")} / moeda {coinIndex+1}";
            dirtyLabel.Text=Serialize()==saved?"SALVO":"ALTERADO";
            RefreshInspector();RefreshTimeline();overlay.Selected=selectedActor;overlay.Profile=Profile;SyncPhaseScrubberUi();
            Callable.From(()=>{if(IsInstanceValid(left)&&left.GetParent() is ScrollContainer sc)sc.ScrollVertical=scrollY;}).CallDeferred();
        }finally{rebuilding=false;PolishDirectorUi();}
    }
    private void RefreshTimeline(){timeline.Player=Recipe("player");timeline.Enemy=Recipe("enemy");timeline.Selected=Recipe(selectedActor);timeline.SelectedBlock=selectedBlock;timeline.SelectedMarker=selectedMarker;timeline.QueueRedraw();}
    private void RefreshInspector(){
        if(inspector is null)return;bool was=rebuilding;rebuilding=true;
        var previous=inspector.GetNodeOrNull<TabContainer>("V6InspectorTabs");if(previous is not null){inspectorPage=previous.CurrentTab;foreach(var page in previous.GetChildren().OfType<ScrollContainer>())inspectorScrolls[page.Name]=page.ScrollVertical;}
        Clear(inspector);durationLabels.Clear();IAPunkWorkshopTheme.Caption(Label(inspector,"PROPRIEDADES",16,IAPunkTheme.InkText));
        var category=new OptionButton{Name="V6PropertyCategory",FitToLongestItem=false,ClipText=true};inspector.AddChild(category);
        foreach(string text in new[]{"Efeitos e impacto","Câmera","Clash e movimentação","HUD do combate","Trechos da cena","Transição & Mosaico"})category.AddItem(text);
        var tabs=new TabContainer{Name="V6InspectorTabs",SizeFlagsVertical=SizeFlags.ExpandFill,TabsVisible=false};inspector.AddChild(tabs);
        VBoxContainer Tab(string name){var scroll=new ScrollContainer{Name=name,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};tabs.AddChild(scroll);var box=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};box.AddThemeConstantOverride("separation",7);scroll.AddChild(box);return box;}
        tabs.AddThemeFontSizeOverride("font_size",12);BuildEffectInspector(Tab("FX"));BuildCameraInspector(Tab("CÂMERA"));BuildClashInspector(Tab("CLASH"));BuildHudInspector(Tab("HUD"));BuildAnimationInspector(Tab("ANIM"));BuildMosaicInspector(Tab("MOSAICO"));
        tabs.CurrentTab=Math.Clamp(inspectorPage,0,tabs.GetTabCount()-1);category.Select(tabs.CurrentTab);
        tabs.TabChanged+=i=>{inspectorPage=(int)i;category.Select((int)i);};category.ItemSelected+=i=>tabs.CurrentTab=(int)i;
        string[] help=["Efeitos visuais e impactos","Enquadramento e movimento da câmera","Dash, cadência e resultado do Core","Interface do combate","Animação, moeda e variante na cena","Transição da escolha de cartas para o combate, desfoque topo/base e linhas diagonais dinâmicas"];
        for(int i=0;i<help.Length;i++)tabs.GetTabBar().SetTabTooltip(i,help[i]);
        Callable.From(()=>{if(IsInstanceValid(tabs))foreach(var page in tabs.GetChildren().OfType<ScrollContainer>())page.ScrollVertical=inspectorScrolls.GetValueOrDefault(page.Name);}).CallDeferred();rebuilding=was;PolishDirectorUi();
    }
    private void BuildAnimationInspector(VBoxContainer body){
        var recipe=Recipe(selectedActor);Label(body,"MOEDA / VARIANTE A EDITAR",13,new("5bc9d5"));
        Number(body,"Moeda · índice",()=>coinIndex+1,v=>{coinIndex=(int)v-1;selectedBlock=selectedMarker="";},1,Math.Max(1,SkillOrNull(selectedActor)?["coins"]?.AsArray().Count??1),1,"V6Coin");
        var variants=new OptionButton{Name="V6Variant",CustomMinimumSize=new(0,34)};string[] ids=["victory","destroyed","heads","tails"];foreach(string text in new[]{"VITÓRIA · ataque do Clash","DERROTA · defesa / destruída","CARA · golpe após Clash","COROA · golpe após Clash"})variants.AddItem(text);variants.Select(Array.IndexOf(ids,variant));body.AddChild(variants);variants.ItemSelected+=i=>{variant=ids[(int)i];selectedBlock=selectedMarker="";RefreshSelection();};
        Label(body,"Cada moeda tem animações independentes. Herdar restaura os vínculos e tempos da ficha.",12);Button(body,"Herdar configuração da ficha",()=>{Edit(()=>{var r=Recipe(selectedActor);Profile.Choreography.Recipes.RemoveAll(x=>x.Id==r.Id);drafts.Clear();selectedBlock=selectedMarker="";});RestoreHistoryPreview();});
        if(selectedMarker.Length>0){var marker=recipe.Marker(selectedMarker);Label(body,"◆ "+marker.Name,17,new("e4c284"));Label(body,marker.Kind+" · "+(marker.Applicable?"ativo":"N/A nesta ação"),12);var row=new VBoxContainer();body.AddChild(row);Number(row,"Tempo · ms",()=>marker.Time*1000,v=>EnsureRecipe().SetMarker(marker.Id,v/1000),0,120000,1,"V6MarkerTime");foreach(var field in row.FindChildren("*","SpinBox",true,false).OfType<SpinBox>())field.Editable=marker.Applicable;Label(body,$"Quadro {Math.Round(marker.Time*60)} a 60 FPS\n"+ChoreographySemantics.All.FirstOrDefault(s=>s.Id==marker.Id)?.Meaning,12);Button(body,"Vincular ao clip selecionado",LinkMarker);}
        else{
            var block=recipe.Blocks.FirstOrDefault(b=>b.Id==selectedBlock)??recipe.Blocks[0];selectedBlock=block.Id;
            Label(body,"▰ "+(ChoreographySemantics.All.FirstOrDefault(s=>s.Id==block.Stage)?.Name??block.Stage),17,new("64cbd5"));
            var track=new OptionButton{CustomMinimumSize=new(0,32)};string[] tracks=["player","enemy","camera","fx","hud"];foreach(string label in new[]{"Aliado","Inimigo","Câmera","Efeitos","HUD"})track.AddItem(label);track.Select(Array.IndexOf(tracks,block.Track));body.AddChild(track);track.ItemSelected+=i=>Edit(()=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).Track=tracks[(int)i]);
            var anim=new OptionButton{Name="V6Animation",FitToLongestItem=false,CustomMinimumSize=new(0,32)};var animations=Doc(block.Track is "player" or "enemy"?block.Track:selectedActor)["animations"]!.AsArray();foreach(var a in animations){anim.AddItem(S(a,"name",S(a,"id")));if(S(a,"id")==block.Animation)anim.Select(anim.ItemCount-1);}body.AddChild(anim);anim.Disabled=block.Track is not("player" or "enemy");anim.ItemSelected+=i=>Edit(()=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).Animation=S(animations[(int)i],"id"));
            anim.TooltipText="Animação vinculada: "+block.Animation;Button(body,"Escolher pacote Animations/Ready",()=>ImportReady(block.Id)).Disabled=block.Track is not("player" or "enemy");
            if(block.Track is "fx" or "hud")Number(body,"Intensidade / opacidade",()=>block.Intensity,v=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).Intensity=v,0,block.Track=="hud"?1:3,.05);
            if(block.Track=="fx"){var effect=new OptionButton();foreach(string name in new[]{"Flash","Trail","Sparks"}){effect.AddItem(name);if(name==block.Effect)effect.Select(effect.ItemCount-1);}body.AddChild(effect);effect.ItemSelected+=i=>Edit(()=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).Effect=effect.GetItemText((int)i));}
            void Set(double? start=null,double? duration=null,double? speed=null){var r=EnsureRecipe();var b=r.Blocks.Single(b=>b.Id==block.Id);r.MoveBlock(b.Id,start??b.Start,duration??b.Duration,speed??b.Speed);}
            Number(body,"Início · ms",()=>block.Start*1000,v=>Set(start:v/1000),0,120000,1,"V6BlockStart");Number(body,"Duração fonte · ms",()=>block.Duration*1000,v=>Set(duration:v/1000),10,120000,1,"V6BlockDuration");Number(body,"Velocidade trecho · ×",()=>block.Speed,v=>Set(speed:v),.05,10,.05,"V6BlockSpeed");
            durationLabels.Add(Label(body,$"Duração: {(block.End-block.Start)*1000:0} ms · {Math.Round((block.End-block.Start)*60)} quadros",12,new("80d5b5")));
            var animation=animations.FirstOrDefault(a=>S(a,"id")==block.Animation);if(animation is not null&&animation["frames"] is JsonArray animFrames&&animFrames.Count>0){double totalSec=animFrames.Sum(f=>Math.Max(1,f?["duration_ms"]?.GetValue<int>()??120)/1000.0);if(totalSec>0){double fps=animFrames.Count/totalSec;Number(body,"FPS reprodução",()=>fps*block.Speed,v=>Set(speed:v/fps),1,240,1);}}
            Number(body,"Escala · ×",()=>block.Scale,v=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).Scale=v,.05,5,.05);Number(body,"Offset X · px",()=>block.OffsetX,v=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).OffsetX=v,-500,500);Number(body,"Offset Y · px",()=>block.OffsetY,v=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).OffsetY=v,-500,500);
            Fold(body,"Pivô e reprodução",box=>{Number(box,"Pivô X · 0–1",()=>block.PivotX,v=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).PivotX=v,0,1,.01);Number(box,"Pivô Y · 0–1",()=>block.PivotY,v=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).PivotY=v,0,1,.01);Check(box,"Loop do trecho",block.Loop,v=>Edit(()=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).Loop=v));Check(box,"Espelhar",block.Flip,v=>Edit(()=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).Flip=v));var stage=new OptionButton();foreach(var s in ChoreographySemantics.All){stage.AddItem(s.Name);if(s.Id==block.Stage)stage.Select(stage.ItemCount-1);}box.AddChild(stage);stage.ItemSelected+=i=>Edit(()=>EnsureRecipe().Blocks.Single(b=>b.Id==block.Id).Stage=ChoreographySemantics.All[(int)i].Id);},false);
        }
        Fold(body,"Eventos da ação · "+recipe.Markers.Count,box=>{foreach(var m in recipe.Markers){var marker=m;Button(box,$"◆ {marker.Name} · {marker.Time*1000:0} ms"+(marker.Applicable?"":" · N/A"),()=>{selectedMarker=marker.Id;selectedBlock="";RefreshInspector();RefreshTimeline();});}},false);
    }
    private void BuildClashInspector(VBoxContainer body){
        Label(body,"Resultado real do Core",17,new("e3c184"));Label(body,"Selecionar uma variante edita sua animação. Faces, poder e destruição abaixo vêm do journal, sem sorteio visual.",12);
        if(duel.Session is{} session){var result=session.Journal.LastOrDefault(e=>e.Kind is "ClashWon" or "ClashDraw");Label(body,result is null?"Inicie a prévia para calcular a troca.":$"{result.PlayerPower} × {result.EnemyPower} · "+(result.Actor.Length==0?"empate":result.Actor=="player"?"aliado vence":"inimigo vence"),16);
            foreach(var hit in session.Journal.Where(e=>e.Kind=="Hit"))Label(body,$"Golpe · {hit.CoinId}\nDano {hit.Damage!.HpLost}",12);
            foreach(var roll in session.Journal.Where(e=>e.Kind=="CoinRolled"&&e.Actor==selectedActor))Label(body,$"{roll.CoinId.Split(':').Last()} · {(roll.Roll!.Heads?"CARA":"COROA")} · {roll.Roll.PowerAfter}",12);
        }
        Fold(body,"Dash / aproximação",box=>{Number(box,"Velocidade · px/s",()=>Profile.DashSpeed,v=>Profile.DashSpeed=(float)v,100,20000,50,"V6DashSpeed");Number(box,"Dash mínimo · ms",()=>Profile.MinimumDashSeconds*1000,v=>Profile.MinimumDashSeconds=(float)(v/1000),0,3000,10,"V6DashMinimum");Number(box,"Alcance máximo · px",()=>Profile.ApproachDistance,v=>Profile.ApproachDistance=(float)v,0,12000,10);Number(box,"Aceleração · curva",()=>Profile.Acceleration,v=>Profile.Acceleration=(float)v,.2,8,.05);Number(box,"Desaceleração · curva",()=>Profile.Deceleration,v=>Profile.Deceleration=(float)v,.2,8,.05);
            var animations=Doc(selectedActor)["animations"]!.AsArray();var dash=new OptionButton{FitToLongestItem=false};dash.AddItem("Herdar dash da ficha");foreach(var animation in animations){dash.AddItem(S(animation,"name",S(animation,"id")));if(Profile.Choreography.DashAnimations.GetValueOrDefault(selectedActor)==S(animation,"id"))dash.Select(dash.ItemCount-1);}box.AddChild(dash);dash.ItemSelected+=i=>Edit(()=>{if(i==0)Profile.Choreography.DashAnimations.Remove(selectedActor);else Profile.Choreography.DashAnimations[selectedActor]=S(animations[(int)i-1],"id");});
        });
        Fold(body,"Cadência independente",box=>{Number(box,"Golpe mínimo · ms",()=>Profile.MinimumAttackSeconds*1000,v=>Profile.MinimumAttackSeconds=(float)(v/1000),0,3000,10);Number(box,"Intervalo golpes · ms",()=>Profile.AttackGapSeconds*1000,v=>Profile.AttackGapSeconds=(float)(v/1000),0,3000,10);Number(box,"Preparação global · ×",()=>Profile.WindupSpeed,v=>Profile.WindupSpeed=(float)v,.25,4,.05);Number(box,"Ataque global · ×",()=>Profile.StrikeSpeed,v=>Profile.StrikeSpeed=(float)v,.25,4,.05);Number(box,"Reação global · ×",()=>Profile.ReactionSpeed,v=>Profile.ReactionSpeed=(float)v,.25,4,.05);Number(box,"Recuperação global · ×",()=>Profile.RecoverySpeed,v=>Profile.RecoverySpeed=(float)v,.25,4,.05);Number(box,"Retorno · ms",()=>Profile.ReturnSeconds*1000,v=>Profile.ReturnSeconds=(float)(v/1000),30,5000,10);},false);
    }
    private void BuildCameraInspector(VBoxContainer body){
        Label(body,"Câmera contínua · dois alvos",17);Check(body,"Acompanhar dois personagens",Profile.DynamicCamera.Enabled,v=>Edit(()=>Profile.DynamicCamera.Enabled=v));
        Number(body,"Zoom mínimo · ×",()=>Profile.DynamicCamera.MinZoom,v=>Profile.DynamicCamera.MinZoom=(float)v,.1,3,.05);Number(body,"Zoom máximo · ×",()=>Profile.DynamicCamera.MaxZoom,v=>Profile.DynamicCamera.MaxZoom=(float)v,.1,4,.05);Number(body,"Offset X · px",()=>Profile.OffsetX,v=>Profile.OffsetX=(float)v,-500,500);Number(body,"Offset Y · px",()=>Profile.OffsetY,v=>Profile.OffsetY=(float)v,-300,300);Number(body,"Aproximação",()=>Profile.DynamicCamera.ApproachSpeed,v=>Profile.DynamicCamera.ApproachSpeed=(float)v,.1,60,.1);Number(body,"Afastamento",()=>Profile.DynamicCamera.RetreatSpeed,v=>Profile.DynamicCamera.RetreatSpeed=(float)v,.1,100,.1);Number(body,"Transição · ms",()=>Profile.TransitionSeconds*1000,v=>Profile.TransitionSeconds=(float)(v/1000),10,3000,10);Number(body,"Resposta · ms",()=>Profile.DynamicCamera.ResponseSeconds*1000,v=>Profile.DynamicCamera.ResponseSeconds=(float)(v/1000),10,3000,10);Number(body,"Margem horizontal · px",()=>Profile.DynamicCamera.MarginX,v=>Profile.DynamicCamera.MarginX=(float)v,0,300);Number(body,"Margem vertical · px",()=>Profile.DynamicCamera.MarginY,v=>Profile.DynamicCamera.MarginY=(float)v,0,150);
        Fold(body,"Suavização avançada",box=>{Number(box,"Suavização posição",()=>Profile.DynamicCamera.PositionSmoothing,v=>Profile.DynamicCamera.PositionSmoothing=(float)v,.1,60,.1);Number(box,"Suavização zoom",()=>Profile.DynamicCamera.ZoomSmoothing,v=>Profile.DynamicCamera.ZoomSmoothing=(float)v,.1,60,.1);Number(box,"Tolerância zoom",()=>Profile.DynamicCamera.ZoomTolerance,v=>Profile.DynamicCamera.ZoomTolerance=(float)v,0,.15,.001);Number(box,"Tremor · px",()=>Profile.Shake,v=>Profile.Shake=(float)v,0,30,.5);Number(box,"Tremor · ms",()=>Profile.ShakeSeconds*1000,v=>Profile.ShakeSeconds=(float)(v/1000),10,2000,10);},false);
        Label(body,"Roda do mouse: zoom de edição. Botão central: mover visualização. Desative câmera de edição para conferir a câmera cinematográfica real.",12);
    }
    private void BuildEffectInspector(VBoxContainer body){
        Label(body,"Efeitos e impactos",17);Number(body,"Flash · intensidade",()=>Profile.Flash,v=>Profile.Flash=(float)v,0,1,.05);Number(body,"Rastros · intensidade",()=>Profile.SpeedLines,v=>Profile.SpeedLines=(float)v,0,1,.05);Number(body,"Vinheta · intensidade",()=>Profile.Vignette,v=>Profile.Vignette=(float)v,0,1,.05);Number(body,"Hit stop · ms",()=>Profile.HitstopSeconds*1000,v=>Profile.HitstopSeconds=(float)(v/1000),0,300,5);Number(body,"Entrada · ms",()=>Profile.FadeIn*1000,v=>Profile.FadeIn=(float)(v/1000),0,3000,10);Number(body,"Saída · ms",()=>Profile.FadeOut*1000,v=>Profile.FadeOut=(float)(v/1000),10,3000,10);Check(body,"Sombras",Profile.Shadows.Enabled,v=>Edit(()=>Profile.Shadows.Enabled=v));Number(body,"Opacidade sombras",()=>Profile.Shadows.Opacity,v=>Profile.Shadows.Opacity=(float)v,0,1,.05);Number(body,"Escala sombras",()=>Profile.Shadows.Scale,v=>Profile.Shadows.Scale=(float)v,.1,4,.05);
        Fold(body,"Motion Blur · Rastro Fantasma",box=>{
            var trail=Profile.MotionTrail;
            Check(box,"Ativar rastro fantasma",trail.Enabled,v=>Edit(()=>trail.Enabled=v));
            Number(box,"Fantasmas · histórico",()=>trail.GhostCount,v=>trail.GhostCount=Math.Clamp((int)Math.Round(v),1,12),1,12,1,"V6TrailCount");
            Number(box,"Intervalo · ms",()=>trail.SampleIntervalMs,v=>trail.SampleIntervalMs=(float)v,4,250,2,"V6TrailInterval");
            Number(box,"Vel. mínima · px/s",()=>trail.MinSpeedPxPerSec,v=>trail.MinSpeedPxPerSec=(float)v,0,2000,20);
            Number(box,"Opacidade inicial",()=>trail.StartOpacity,v=>trail.StartOpacity=(float)v,0,1,.05);
            Number(box,"Opacidade final",()=>trail.EndOpacity,v=>trail.EndOpacity=(float)v,0,1,.05);
            Check(box,"Silhueta colorida pixel-art",trail.SilhouetteTint,v=>Edit(()=>trail.SilhouetteTint=v));
            Check(box,"Pixel snap",trail.PixelSnap,v=>Edit(()=>trail.PixelSnap=v));
            Check(box,"Ativo no Dash",trail.ActiveOnDash,v=>Edit(()=>trail.ActiveOnDash=v));
            Check(box,"Ativo em ataques rápidos",trail.ActiveOnFastAttacks,v=>Edit(()=>trail.ActiveOnFastAttacks=v));
            void TrailColor(string title,string hex,Action<string> set,string ctrlName){
                var row=new HBoxContainer();box.AddChild(row);
                var cap=Label(row,title,14);cap.SizeFlagsHorizontal=SizeFlags.ExpandFill;
                var picker=new ColorPickerButton{Name=ctrlName,Color=new(hex),CustomMinimumSize=new(104,34)};
                row.AddChild(picker);
                picker.ColorChanged+=c=>Edit(()=>set("#"+c.ToHtml(false)),false);
            }
            TrailColor("Cor rastro · Aliado",trail.PlayerColor,h=>trail.PlayerColor=h,"V6TrailPlayerColor");
            TrailColor("Cor rastro · Inimigo",trail.EnemyColor,h=>trail.EnemyColor=h,"V6TrailEnemyColor");
            TrailColor("Cor rastro · Projétil",trail.ProjectileColor,h=>trail.ProjectileColor=h,"V6TrailProjectileColor");
        },false,"motion_trail");
        Button(body,"Adicionar bloco de efeito",()=>AddTrackBlock("fx"));Label(body,"A faísca de dano permanece ligada ao impacto existente; um clip visual não cria Hit.",12);
    }
    private void BuildHudInspector(VBoxContainer body){
        var h=Profile.CinematicHud;Label(body,"HUD exibida no combate",17);Check(body,"Barras cinematográficas",h.Enabled,v=>Edit(()=>h.Enabled=v));Number(body,"Entrada · ms",()=>h.EnterSeconds*1000,v=>h.EnterSeconds=(float)(v/1000),10,3000,10);Number(body,"Saída · ms",()=>h.ExitSeconds*1000,v=>h.ExitSeconds=(float)(v/1000),10,3000,10);Number(body,"Escala HUD · ×",()=>Profile.Hud.Scale,v=>Profile.Hud.Scale=(float)v,.7,1.4,.05);Number(body,"Escala cards · ×",()=>Profile.Hud.CardScale,v=>Profile.Hud.CardScale=(float)v,.75,1.35,.05);Number(body,"Opacidade painéis",()=>Profile.Hud.PanelOpacity,v=>Profile.Hud.PanelOpacity=(float)v,.4,1,.05);Number(body,"Tamanho moedas · px",()=>h.CoinDiameter,v=>h.CoinDiameter=(float)v,40,150,1);Number(body,"Velocidade bordas",()=>h.FrameDisplacement,v=>h.FrameDisplacement=(float)v,0,120,1);Check(body,"Passivas no planejamento",h.ShowPassivesPlanning,v=>Edit(()=>h.ShowPassivesPlanning=v));
        Label(body,"HP, moedas, sentido das bordas e TOTAL consomem os snapshots reais. As duas aplicações 14 e 10 continuam separadas.",12);Button(body,"Adicionar bloco HUD",()=>AddTrackBlock("hud"));Button(body,"Editor completo de HUD existente",()=>LegacyRequested?.Invoke(Profile.Copy()));
    }
}
