using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    private SpinBox CharacterNumber(Node parent,string label,double value,double min,double max,double step,Action<double> write,string name){
        var row=new HBoxContainer();parent.AddChild(row);SingleLine(row,label,14);var spin=new SpinBox{Name=name,MinValue=min,MaxValue=max,Step=step,Value=value,CustomMinimumSize=new(116,36)};row.AddChild(spin);
        spin.ValueChanged+=v=>{if(!characterFilling)CharacterEdit(()=>write(v),false);};spin.GetLineEdit().TextSubmitted+=_=>Callable.From(RefreshCharacterInspector).CallDeferred();return spin;
    }
    private void RefreshCharacterInspector(){
        if(characterInspector is null)return;bool was=characterFilling;characterFilling=true;int scroll=(characterInspector.GetParent() as ScrollContainer)?.ScrollVertical??0;
        try{characterFrameDurationControl=null;characterClipLengthLabel=null;Clear(characterInspector);SingleLine(characterInspector,"PROPRIEDADES DA AÇÃO",14,new("e6c58b"));
            var animation=CharacterAnimation;var frame=CharacterCurrentFrame;
            if(action=="combo"){BuildCharacterSequenceInspector();SingleLine(characterInspector,"FRAMES DO CLIP SELECIONADO",13,new("79d5dc"));}
            if(selectedGhost.Length>0){BuildCharacterGhostInspector();return;}
            if(selectedFrameEvent.Length>0){SingleLine(characterInspector,ChoreographySemantics.All.Single(e=>e.Id==selectedFrameEvent).Name,16,new("78d5df"));Label(characterInspector,ChoreographySemantics.All.Single(e=>e.Id==selectedFrameEvent).Meaning,13);CharacterNumber(characterInspector,"Tempo · ms",CharacterAnimationProfile.EventTime(animation,selectedFrameEvent),0,CharacterAnimationProfile.Milliseconds(animation)-1,1,v=>CharacterAnimationProfile.SetEvent(EditableAnimation(),selectedFrameEvent,v),"CDEventTime");CharacterColumnButton(characterInspector,"Voltar aos frames","Propriedades do frame selecionado.",()=>{selectedFrameEvent="";RefreshCharacterInspector();},"CDBackToFrame");return;}
            SingleLine(characterInspector,$"FRAME {characterFrame+1}",16,new("79d5dc"));
            var path=new LineEdit{Text=S(frame,"sprite"),Editable=false,CustomMinimumSize=new(0,36),TooltipText=S(frame,"sprite")};characterInspector.AddChild(path);
            characterFrameDurationControl=CharacterNumber(characterInspector,"Duração · ms",CharacterAnimationProfile.Number(frame,"duration_ms",120),1,120000,1,v=>CharacterAnimationProfile.Duration(EditableAnimation(),characterFrame,(int)v),"CDFrameDuration");
            characterClipLengthLabel=Label(characterInspector,$"Clip: {CharacterAnimationProfile.Milliseconds(animation):0} ms. Alterar este frame preserva a duração dos demais.",13,new("9db8c7"));
            CharacterColumnButton(characterInspector,"Vincular impacto a este frame","Contato/impacto/resultado passam a apontar para o início deste frame.",()=>CharacterEdit(()=>CharacterAnimationProfile.SetEvent(EditableAnimation(),"contact",CharacterAnimationProfile.FrameStart(CharacterAnimation,characterFrame))),"CDImpactHere");
            SingleLine(characterInspector,"CONTATOS EM PIXELS DO PNG",13,new("e6c58b"));
            foreach(var (kind,title,color) in new[]{("offense","AMARELO · ofensivo","ffdc39"),("receiver","VERMELHO · receptor","ff455b")}){
                var type=kind;var button=CharacterColumnButton(characterInspector,title,"Clique no sprite e arraste o marcador. Não altera acerto ou dano do Core.",()=>{characterCanvas.ContactTool=type;status.Text="Clique/arraste no sprite para posicionar o marcador "+title;},"CDContact_"+type);button.AddThemeColorOverride("font_color",new Color(color));
                var contact=frame["contacts"]?[type];
                void Set(string key,double value){var f=EditableAnimation()["frames"]![characterFrame]!;f["contacts"]??=new JsonObject();f["contacts"]![type]??=new JsonObject{["x"]=characterCanvas.Frame!.GetWidth()/2,["y"]=characterCanvas.Frame.GetHeight()/2,["radius"]=8};f["contacts"]![type]![key]=value;}
                CharacterNumber(characterInspector,"X · px",CharacterAnimationProfile.Number(contact,"x",characterCanvas.Frame!.GetWidth()/2),0,characterCanvas.Frame.GetWidth(),1,v=>Set("x",v),"CDContactX_"+type);
                CharacterNumber(characterInspector,"Y · px",CharacterAnimationProfile.Number(contact,"y",characterCanvas.Frame.GetHeight()/2),0,characterCanvas.Frame.GetHeight(),1,v=>Set("y",v),"CDContactY_"+type);
                CharacterNumber(characterInspector,"Raio · px",CharacterAnimationProfile.Number(contact,"radius",8),0,2048,1,v=>Set("radius",v),"CDContactRadius_"+type);
                if(contact is not null)CharacterColumnButton(characterInspector,"Remover marcador "+(type=="offense"?"amarelo":"vermelho"),"Remove só o marcador deste frame.",()=>CharacterEdit(()=>EditableAnimation()["frames"]![characterFrame]!["contacts"]!.AsObject().Remove(type)),"CDRemoveContact_"+type);
            }
            var show=new CheckBox{Name="CDShowContacts",Text="Mostrar marcadores",ButtonPressed=characterCanvas.ShowContacts};characterInspector.AddChild(show);show.Toggled+=v=>{characterCanvas.ShowContacts=v;characterCanvas.QueueRedraw();};
            CharacterColumnButton(characterInspector,"Selecionar / sair do contato","Evita criar marcadores ao clicar no sprite.",()=>characterCanvas.ContactTool="","CDContactSelect");
            var loop=new CheckBox{Name="CDLoop",Text="Loop da animação",ButtonPressed=S(animation["director"],"loop",action=="idle"?"true":"false")=="true"};characterInspector.AddChild(loop);loop.Toggled+=v=>{if(!characterFilling)CharacterEdit(()=>CharacterAnimationProfile.Configure(EditableAnimation())["loop"]=v);};
            CharacterNumber(characterInspector,"Zoom da prévia",characterCanvas.Zoom,.25,4,.05,v=>characterCanvas.Zoom=(float)v,"CDCanvasZoom");
            Label(characterInspector,"Os onze eventos estão na timeline. O contato visual não cria Hit nem altera moedas. O combate usa a mesma ficha salva.",13,new("91aeba"));
        }finally{OrganizeCharacterInspector();characterFilling=was;PolishDirectorUi();Callable.From(()=>{if(IsInstanceValid(characterInspector)&&characterInspector.GetParent() is ScrollContainer sc)sc.ScrollVertical=scroll;}).CallDeferred();}
    }
    private void BuildCharacterGhostInspector(){
        var item=SelectedCharacterGhost();var g=item.Layer;
        SingleLine(characterInspector,"FANTASMA / AFTERIMAGE",16,new("c9a0e7"));
        void Set(string key,double v){EditableAnimation();SelectedCharacterGhost().Layer[key]=v;}
        CharacterColumnButton(characterInspector,"Trocar sprite de origem…","Escolher outro sprite da biblioteca.",()=>OpenCharacterSprites(false,true),"CDGhostSource");
        foreach(var f in new[]{("x","X · px",-8192d,8192d,1d,0d),("y","Y · px",-8192d,8192d,1d,0d),("sx","Escala X",.05,5d,.05,1d),("sy","Escala Y",.05,5d,.05,1d),("opacity","Opacidade",0d,1d,.05,.35),("order","Ordem da camada",-100d,100d,1d,-1d)}){
            var field=f;CharacterNumber(characterInspector,field.Item2,CharacterAnimationProfile.Number(g,field.Item1,field.Item6),field.Item3,field.Item4,field.Item5,v=>Set(field.Item1,v),"CDGhost_"+field.Item1);
        }
        CharacterNumber(characterInspector,"Início · ms",item.Start,0,120000,1,v=>{var current=SelectedCharacterGhost();Set("start_offset_ms",v-current.Start+CharacterAnimationProfile.Number(current.Layer,"start_offset_ms",0));},"CDGhostStart");
        CharacterNumber(characterInspector,"Duração · ms",CharacterAnimationProfile.Number(g,"duration_ms",120),1,120000,1,v=>Set("duration_ms",v),"CDGhostDuration");
        var tint=new ColorPickerButton{Name="CDGhostTint",Color=new(S(g,"tint","#ffffff")),CustomMinimumSize=new(0,36)};characterInspector.AddChild(tint);tint.ColorChanged+=color=>{if(!characterFilling)CharacterEdit(()=>{EditableAnimation();SelectedCharacterGhost().Layer["tint"]="#"+color.ToHtml(false);},false);};
        CharacterColumnButton(characterInspector,"Duplicar fantasma","Outra camada, com novo ID e os mesmos parâmetros.",()=>CharacterEdit(()=>{EditableAnimation();var src=SelectedCharacterGhost();var copy=src.Layer.DeepClone();copy!["id"]=Guid.NewGuid().ToString("N");src.Frame["ghosts"]!.AsArray().Add(copy);selectedGhost=S(copy,"id");}),"CDDuplicateGhost");
        CharacterColumnButton(characterInspector,"Remover fantasma","Remove só esta camada; PNG de origem permanece intacto.",()=>CharacterEdit(()=>{EditableAnimation();var src=SelectedCharacterGhost();src.Frame["ghosts"]!.AsArray().Remove(src.Layer);selectedGhost="";}),"CDRemoveGhost");
        CharacterColumnButton(characterInspector,"Voltar ao frame","Propriedades do frame selecionado.",()=>{selectedGhost="";RefreshCharacterInspector();},"CDGhostBack");
        Label(characterInspector,"Mesma camada do Video to Sprite Studio. Fantasmas não acrescentam frames nem prolongam o clip; a duração da animação continua sendo a soma dos frames.",13);
    }
    private JsonArray CharacterSequence {
        get {var coin=CharacterSkill["coins"]![coinIndex]!;coin[variant+"_sequence"]??=new JsonArray(new JsonObject{["id"]=CharacterAnimationProfile.NewId("segment"),["animation"]=S(coin,variant),["impact"]=true,["gap_ms"]=0,["transition_ms"]=0});return coin[variant+"_sequence"]!.AsArray();}
    }
    private void BuildCharacterSequenceInspector(){
        SingleLine(characterInspector,"DANO PÓS-CLASH · REFERÊNCIAS",14,new("e6c58b"));CharacterColumnButton(characterInspector,"▶ Prévia da sequência completa","Mesmos clips, intervalos, transições e impacto que serão usados no duelo.",OpenCharacterSequencePreview,"CDPreviewSequence");Label(characterInspector,"A ordem das moedas é a do Core. Organize clips dentro do golpe desta moeda/face; somente um clip entrega o impacto.",13);
        var current=CharacterSkill["coins"]![coinIndex]?[variant+"_sequence"] as JsonArray;
        if(current is null){CharacterColumnButton(characterInspector,"Configurar sequência desta moeda","Começa com a animação já associada, sem duplicar sprites.",()=>CharacterEdit(()=>{_ = CharacterSequence;}),"CDCreateSequence");return;}
        sequenceIndex=Math.Clamp(sequenceIndex,0,current.Count-1);
        var list=new ItemList{Name="CDSequenceClips",CustomMinimumSize=new(0,110)};characterInspector.AddChild(list);foreach(var entry in current)list.AddItem((S(entry,"impact")=="true"?"◆ ":"▰ ")+S(CharacterAnimationProfile.Animation(characterDocument,S(entry,"animation")),"name",S(entry,"animation")));list.Select(sequenceIndex);list.ItemSelected+=i=>{sequenceIndex=(int)i;characterFrame=0;characterTime=0;RefreshCharacterControls();};
        var sources=CharacterOption(characterInspector,"CDSequenceSource",characterDocument["animations"]!.AsArray().Select(a=>(S(a,"id"),S(a,"name",S(a,"id")))),S(current[sequenceIndex],"animation"),id=>CharacterEdit(()=>{CharacterSequence[sequenceIndex]!["animation"]=id;characterFrame=0;characterTime=0;}));
        var selected=current[sequenceIndex]!;CharacterNumber(characterInspector,"Intervalo antes · ms",CharacterAnimationProfile.Number(selected,"gap_ms",0),0,3000,1,v=>CharacterSequence[sequenceIndex]!["gap_ms"]=v,"CDSequenceGap");
        CharacterNumber(characterInspector,"Transição · ms",CharacterAnimationProfile.Number(selected,"transition_ms",0),0,1000,1,v=>CharacterSequence[sequenceIndex]!["transition_ms"]=v,"CDSequenceTransition");
        CharacterColumnButton(characterInspector,"Este clip entrega o impacto","Mantém exatamente um impacto correspondente ao Hit do Core.",()=>CharacterEdit(()=>{foreach(var e in CharacterSequence)e!["impact"]=false;CharacterSequence[sequenceIndex]!["impact"]=true;}),"CDSequenceImpact");
        CharacterColumnButton(characterInspector,"+ Clip de transição / recuperação","Adiciona referência ao clip selecionado, sem criar PNGs.",()=>CharacterEdit(()=>{CharacterSequence.Add(new JsonObject{["id"]=CharacterAnimationProfile.NewId("segment"),["animation"]=S(current[sequenceIndex],"animation"),["impact"]=false,["gap_ms"]=0,["transition_ms"]=0});sequenceIndex=CharacterSequence.Count-1;}),"CDSequenceAdd");
        var order=new HBoxContainer();characterInspector.AddChild(order);ToolButton(order,"↑","Mover referência para trás.",()=>MoveSequence(-1),"CDSequenceUp");ToolButton(order,"↓","Mover referência para frente.",()=>MoveSequence(1),"CDSequenceDown");
        ToolButton(order,"Remover","Mantenha um clip de impacto.",()=>CharacterEdit(()=>{if(CharacterSequence.Count<=1)throw new InvalidDataException("Mantenha um clip.");CharacterSequence.RemoveAt(sequenceIndex);if(CharacterSequence.All(e=>S(e,"impact")!="true"))CharacterSequence[0]!["impact"]=true;sequenceIndex=Math.Min(sequenceIndex,CharacterSequence.Count-1);}),"CDSequenceRemove");
    }
    private void MoveSequence(int direction)=>CharacterEdit(()=>{var sequence=CharacterSequence;int next=Math.Clamp(sequenceIndex+direction,0,sequence.Count-1);var entry=sequence[sequenceIndex];sequence.RemoveAt(sequenceIndex);sequence.Insert(next,entry);sequenceIndex=next;});
}
