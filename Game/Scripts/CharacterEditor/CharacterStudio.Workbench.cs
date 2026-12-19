using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio
{
    private AuthoringWorkbench? sheetWorkbench;
    private readonly List<Control> sheetPages=[],sheetInspectors=[];
    private readonly List<Button> sheetTabs=[];
    private int sheetPage;
    private Control sheetLibrary=null!,sheetProperties=null!,sheetCards=null!;
    private Label sheetSummary=null!,sheetContext=null!;

    private void BuildContextualSheet()
    {
        Theme=StudioWorkbenchUi.Theme();Theme.DefaultFontSize=20;
        sheetWorkbench=new AuthoringWorkbench{Name="CharacterWorkbench"};AddChild(sheetWorkbench);
        IAPunkWorkshopTheme.Backdrop(sheetWorkbench);
        var insets=new MarginContainer{Name="CEInsets"};insets.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach(string edge in new[]{"left","right","top","bottom"})insets.AddThemeConstantOverride("margin_"+edge,10);
        sheetWorkbench.AddChild(insets);var root=StudioWorkbenchUi.Column(insets);root.AddThemeConstantOverride("separation",10);
        var headerPanel=StudioWorkbenchUi.Panel(root,"CEHeader",IAPunkTile.Player,22);headerPanel.SizeFlagsVertical=SizeFlags.Fill;
        var header=StudioWorkbenchUi.Row(headerPanel);
        header.AddChild(IAPunkWorkshopTheme.Decal(new Vector2(44,52)));
        var title=StudioWorkbenchUi.Column(header);title.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        StudioWorkbenchUi.Heading(title,"EDITOR DE PERSONAGEM",30);
        StudioWorkbenchUi.Text(title,"Ficha → sprites → skills → salvar → duelo",16);
        SheetButton(header,"Salvar ficha",Save,"CESaveCharacter",true);
        SheetButton(header,"Voltar",()=>ConfirmLeave(()=>ExitRequested?.Invoke()),"CEClose");
        var nav=StudioWorkbenchUi.Row(root);
        foreach(var (index,text) in new[]{(0,"01  FICHA"),(1,"02  IDLE E SPRITES"),(2,"03  SKILLS E MOEDAS")})
        {
            var n=index;var tab=SheetButton(nav,text,()=>SelectSheetPage(n),"CEPage"+n);
            tab.ToggleMode=true;tab.SizeFlagsHorizontal=SizeFlags.ExpandFill;tab.CustomMinimumSize=new(0,52);sheetTabs.Add(tab);
        }
        SheetButton(nav,"Biblioteca",()=>sheetLibrary.Visible=!sheetLibrary.Visible,"CEToggleLibrary");
        SheetButton(nav,"Propriedades",()=>sheetProperties.Visible=!sheetProperties.Visible,"CEToggleProperties");
        var split=new HSplitContainer{Name="CESheetSplit",SizeFlagsVertical=SizeFlags.ExpandFill};root.AddChild(split);
        sheetLibrary=StudioWorkbenchUi.Panel(split,"CELibraryPanel",IAPunkTile.Player,24);sheetLibrary.CustomMinimumSize=new(302,0);sheetLibrary.SizeFlagsHorizontal=SizeFlags.Fill;
        var library=StudioWorkbenchUi.Scroll(sheetLibrary,"CELibraryScroll");
        StudioWorkbenchUi.Banner(library,"PERSONAGENS",22);
        currentCharacterLabel=StudioWorkbenchUi.Text(library,"",16,true);currentCharacterLabel.Name="CECurrentCharacter";
        SheetButton(library,"Abrir ficha salva…",BrowseAndLoadCharacter,"CECharacters",true);
        var manage=StudioWorkbenchUi.Flow(library);SheetButton(manage,"+ Novo",NewCharacter,"CENew");SheetButton(manage,"Duplicar",DuplicateCharacter,"CEDuplicate");
        var portraitWell=new PanelContainer{CustomMinimumSize=new(0,246)};
        portraitWell.AddThemeStyleboxOverride("panel",IAPunkTheme.InkedWell(horizontal:8,vertical:8));
        library.AddChild(portraitWell);
        var portraitHost=new Control{SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill};portraitWell.AddChild(portraitHost);
        portrait=new TextureRect{ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,MouseFilter=MouseFilterEnum.Ignore};portraitHost.AddChild(portrait);portrait.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var change=new Button{Name="ChangePortrait",Text="✎",TooltipText="Trocar imagem de perfil (PNG)",CustomMinimumSize=new(44,44)};portraitHost.AddChild(change);change.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);change.Position=new(-48,4);change.Pressed+=ImportPortrait;
        SheetButton(library,"Deck e retenção",OpenV2Deck,"CEDeck");SheetButton(library,"Passivas",OpenPassives,"CEPassives");
        SheetButton(library,"Visual da carta",OpenCardVisualEditor,"CECardVisualShortcut");
        SheetButton(library,"Cor Base e Aura",OpenThemeColorEditor,"CEThemeColorShortcut");
        SheetButton(library,"Cut-in de Clash",OpenCutInEditor,"CECutInShortcut");
        var advanced=StudioWorkbenchUi.Fold(library,"Mais opções");
        SheetButton(advanced,"Corpo e câmera",OpenBodySettings,"CEBody");SheetButton(advanced,"Sombras",OpenShadowSettings,"CEShadows");
        SheetButton(advanced,"Biblioteca de animações",OpenAnimationLibrary,"CEAnimations");SheetButton(advanced,"Dados / Codex",OpenJson,"CEData");SheetButton(advanced,"Validar ficha",Validate,"CEValidate");SheetButton(advanced,"Excluir personagem",DeleteCharacter,"CEDelete");
        var content=new HSplitContainer{Name="CEContentSplit",SizeFlagsHorizontal=SizeFlags.ExpandFill};split.AddChild(content);
        var center=StudioWorkbenchUi.Column(content);center.SizeFlagsHorizontal=SizeFlags.ExpandFill;center.SizeFlagsVertical=SizeFlags.ExpandFill;center.CustomMinimumSize=new(490,0);
        var main=StudioWorkbenchUi.Panel(center,"CEEditingPanel",IAPunkTile.Tool,24);var mainColumn=StudioWorkbenchUi.Column(main);mainColumn.SizeFlagsVertical=SizeFlags.ExpandFill;
        sheetContext=StudioWorkbenchUi.Banner(mainColumn,"FICHA DO PERSONAGEM",22);
        var pageScroll=new ScrollContainer{Name="CEPageScroll",HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,SizeFlagsVertical=SizeFlags.ExpandFill};mainColumn.AddChild(pageScroll);
        var pages=StudioWorkbenchUi.Column(pageScroll);pages.SizeFlagsVertical=SizeFlags.ExpandFill;
        for(int i=0;i<3;i++){var p=StudioWorkbenchUi.Column(pages,"CEPageBody"+i);p.AddThemeConstantOverride("separation",12);sheetPages.Add(p);}
        var data=(VBoxContainer)sheetPages[0];
        SheetLabel(data,"Nome do personagem");characterName=new LineEdit{Name="CECharacterName",CustomMinimumSize=new(0,48)};data.AddChild(characterName);characterName.TextChanged+=v=>{if(!filling){doc["name"]=v;Changed();}};
        SheetLabel(data,"Lore do personagem");lore=new TextEdit{Name="CELore",WrapMode=TextEdit.LineWrappingMode.Boundary,CustomMinimumSize=new(0,210),SizeFlagsVertical=SizeFlags.ExpandFill};data.AddChild(lore);
        lore.TextChanged+=()=>{if(!filling){doc["lore"]=lore.Text;loreCount.Text=$"{lore.Text.Length} caracteres";Changed();}};
        loreCount=StudioWorkbenchUi.Text(data,"",16);loreCount.HorizontalAlignment=HorizontalAlignment.Right;
        StudioWorkbenchUi.Text(data,"As alterações desta oficina pertencem à mesma ficha. Salve antes de testar no duelo.",18,true);
        BuildSheetIdle((VBoxContainer)sheetPages[1]);BuildSheetSkill((VBoxContainer)sheetPages[2]);
        sheetProperties=StudioWorkbenchUi.Panel(content,"CEContextPanel",IAPunkTile.Rival,24);sheetProperties.CustomMinimumSize=new(354,0);sheetProperties.SizeFlagsHorizontal=SizeFlags.Fill;
        var properties=StudioWorkbenchUi.Scroll(sheetProperties,"CEPropertiesScroll");
        for(int i=0;i<3;i++){var p=StudioWorkbenchUi.Column(properties,"CEInspector"+i);p.AddThemeConstantOverride("separation",12);sheetInspectors.Add(p);}
        var info=(VBoxContainer)sheetInspectors[0];StudioWorkbenchUi.Banner(info,"REGRAS E ATRIBUTOS",21);
        sheetSummary=StudioWorkbenchUi.Text(info,"",19,true);SheetButton(info,"HP, SP e defesa",OpenV2Attributes,"CEAttributes");
        StudioWorkbenchUi.Text(info,"Deck e passivas ficam na biblioteca à esquerda. Cada skill pode ter animações independentes por moeda e variante.",18,true);
        var idleTools=(VBoxContainer)sheetInspectors[1];bodyInspectorHeading=StudioWorkbenchUi.Banner(idleTools,"ANIMAÇÃO · IDLE",21);
        SheetButton(idleTools,"Escolher animação pronta",()=>ChooseReadyAnimation(()=>EnsureBodyRoleAnimation(bodyRole)),"CEBindIdle",true);
        SheetButton(idleTools,"Frames e timing",()=>OpenAnimation(EnsureBodyRoleAnimation(bodyRole),BodyRoleTitle(bodyRole),bodyRole),"CEIdleTiming");
        SheetButton(idleTools,"Video to Sprite / Pose & Rig",()=>OpenVideoStudio(EnsureBodyRoleAnimation(bodyRole),$"{S(doc,"name")} / {BodyRoleTitle(bodyRole)}"),"CEIdleStudio");
        var otherRoles=StudioWorkbenchUi.Fold(idleTools,"Ações do personagem");
        SheetButton(otherRoles,"Idle (respiração)",()=>SelectBodyRole("idle"),"CEEditIdle");
        SheetButton(otherRoles,"Dash / aproximação",()=>SelectBodyRole("dash"),"CEEditDash");
        SheetButton(otherRoles,"Receber dano (ponto vermelho)",()=>SelectBodyRole("hit"),"CEEditHit");
        SheetButton(otherRoles,"Recuperação",()=>SelectBodyRole("recovery"),"CEEditRecovery");
        StudioWorkbenchUi.Text(idleTools,"Alterne entre Idle, Dash, Dano e Recuperação; clique em + ADICIONAR SPRITE para importar PNGs.",18,true);
        BuildSheetCoinInspector((VBoxContainer)sheetInspectors[2]);
        sheetCards=StudioWorkbenchUi.Panel(center,"CESkillCardsPanel",IAPunkTile.Player,12);sheetCards.SizeFlagsVertical=SizeFlags.Fill;
        var deck=StudioWorkbenchUi.Column(sheetCards);
        var deckHeader=StudioWorkbenchUi.Row(deck);
        var deckBanner=StudioWorkbenchUi.Banner(deckHeader,"CARDS · SKILLS E PASSIVAS (CLIQUE PARA EDITAR)",20);deckBanner.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        duplicateSkillButton=SheetButton(deckHeader,"Duplicar",()=>DuplicateSkillAt(selectedSkill),"CEDuplicateSkill");duplicateSkillButton.CustomMinimumSize=new(112,38);duplicateSkillButton.TooltipText="Duplicar a skill selecionada";
        deleteSkillButton=SheetButton(deckHeader,"Excluir card",()=>DeleteSkillAt(selectedSkill),"CEDeleteSkill");deleteSkillButton.CustomMinimumSize=new(138,38);deleteSkillButton.TooltipText="Excluir o card de skill selecionado";
        var cardsScroll=new ScrollContainer{Name="CESkillCardsScroll",HorizontalScrollMode=ScrollContainer.ScrollMode.Auto,VerticalScrollMode=ScrollContainer.ScrollMode.Disabled,CustomMinimumSize=new(0,172)};deck.AddChild(cardsScroll);
        cardRow=new HBoxContainer{Name="CESkillCards"};cardRow.AddThemeConstantOverride("separation",12);cardsScroll.AddChild(cardRow);
        var footer=StudioWorkbenchUi.Row(root);status=StudioWorkbenchUi.Text(footer,"",17,true);status.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        SheetButton(footer,"Efeitos de cena",()=>ConfirmLeave(()=>DirectorRequested?.Invoke()),"CEOpenDirector");
        IAPunkWorkshopTheme.Emphasize(SheetButton(footer,"Testar no duelo",()=>ConfirmLeave(()=>TestRequested?.Invoke()),"CETestDuel"),IAPunkTile.Player);
        // Existing advanced dialogs retain their canvas, helpers, validation and callbacks.
        MoveChild(canvas,GetChildCount()-1);canvas.MouseFilter=MouseFilterEnum.Ignore;
        SelectSheetPage(0);
        AuthoringUiStyle.Apply(sheetWorkbench);
    }
    private Button SheetButton(Node parent,string text,Action action,string id,bool primary=false)
    {
        var b=StudioWorkbenchUi.Action(parent,text,()=>{try{action();}catch(Exception e){Report(e.Message,true);GD.PushError(e.ToString());}},id);
        b.CustomMinimumSize=new(0,46);b.AddThemeFontSizeOverride("font_size",20);
        if(parent is HBoxContainer or HFlowContainer){b.SizeFlagsHorizontal=SizeFlags.Fill;b.SizeFlagsVertical=SizeFlags.ShrinkCenter;}
        if(primary)IAPunkWorkshopTheme.Emphasize(b);return b;
    }
    private void SheetLabel(Node p,string text)=>StudioWorkbenchUi.Text(p,text,18);
    private SpinBox SheetNumber(Node p,string id,double min,double max,Action<int> changed)
    {
        var n=new SpinBox{Name=id,MinValue=min,MaxValue=max,Step=1,UpdateOnTextChanged=false,CustomMinimumSize=new(110,46)};p.AddChild(n);
        n.GetLineEdit().AddThemeFontSizeOverride("font_size",21);n.ValueChanged+=v=>{if(!filling)changed((int)v);};return n;
    }
    private Control SheetStrip(Node parent,string id,int height)
    {
        var sc=new ScrollContainer{Name=id,HorizontalScrollMode=ScrollContainer.ScrollMode.Auto,VerticalScrollMode=ScrollContainer.ScrollMode.Disabled,CustomMinimumSize=new(0,height)};parent.AddChild(sc);
        var row=new HBoxContainer();row.AddThemeConstantOverride("separation",9);sc.AddChild(row);return row;
    }
    private void BuildSheetIdle(VBoxContainer page)
    {
        var roleTabs=StudioWorkbenchUi.Flow(page);roleTabs.Name="CERoleTabs";
        foreach(var (role,caption) in new[]{("idle","Idle (respiração)"),("dash","Dash / aproximação"),("hit","Receber dano"),("recovery","Recuperação")})
        {
            var b=SheetButton(roleTabs,caption,()=>SelectBodyRole(role),"CERole_"+role);
            b.CustomMinimumSize=new(0,40);
            bodyRoleButtons.Add((role,b));
        }
        bodyPageHint=StudioWorkbenchUi.Text(page,"Parado / respiração · mesma animação usada no duelo",18,true);
        var idleWell=new PanelContainer{CustomMinimumSize=new(0,272)};
        idleWell.AddThemeStyleboxOverride("panel",IAPunkTheme.InkedWell(horizontal:8,vertical:8));
        page.AddChild(idleWell);
        var idleHost=new Control{SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill};
        idleWell.AddChild(idleHost);
        idleMannequinBackdrop=new MannequinBackdropControl{Name="CEIdleMannequin",Role=bodyRole,Opacity=0.34f,BottomMargin=12f};
        idleHost.AddChild(idleMannequinBackdrop);idleMannequinBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        idlePreview=new TextureRect{Name="CEIdlePreview",ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill};
        idleHost.AddChild(idlePreview);idlePreview.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var count=StudioWorkbenchUi.Flow(page);SheetLabel(count,"Quantidade de sprites");idleCount=SheetNumber(count,"CEIdleCount",0,100,n=>ResizeFrames(EnsureBodyRoleAnimation(bodyRole),n,RefreshIdle));
        idleStrip=SheetStrip(page,"CEIdleFrames",126);
        StudioWorkbenchUi.Text(page,"Clique em um frame para trocar seu PNG. O último + adiciona sprites. Use Frames e timing para duração, ordem e prévia.",17,true);
    }
    private void BuildSheetSkill(VBoxContainer page)
    {
        var topRow=StudioWorkbenchUi.Flow(page);
        skillName=new LineEdit{Name="CESkillName",PlaceholderText="Nome da skill",CustomMinimumSize=new(220,44),SizeFlagsHorizontal=SizeFlags.ExpandFill};topRow.AddChild(skillName);skillName.TextChanged+=v=>{if(!filling&&Skill is{} sk){sk["name"]=v;Changed(true);}};
        SheetLabel(topRow,"Moedas");coinCount=SheetNumber(topRow,"CECoinCount",1,12,ResizeCoins);
        SheetLabel(topRow,"Poder base");basePower=SheetNumber(topRow,"CEBasePower",-999,999,n=>{if(Skill is{} s){s["base_power"]=n;Changed(true);}});
        cardDataButton=SheetButton(topRow,"Regras da carta",OpenV2CardData,"CECardData");
        cardVisualButton=SheetButton(topRow,"Visual da carta",OpenCardVisualEditor,"CECardVisual");
        var kinds=StudioWorkbenchUi.Flow(page);kinds.Name="CESkillModeTabs";
        var labels=new[]{"Ataque","Defesa","Passiva (Lateral)","Esquiva","Contra"};var values=new[]{"attack","defense","passive","evade","counter"};
        for(int i=0;i<labels.Length;i++){string value=values[i];typeButtons.Add(SheetButton(kinds,labels[i],()=>{if(Skill is{} sk){SwitchSkillMode(sk,value);ResetCoinEditorSelection();Changed(true);RefreshSkill();RefreshCards();RefreshSheetSummary();}},"CEType_"+value));}
        var details=StudioWorkbenchUi.Fold(page,"Descrição do efeito");
        description=new TextEdit{Name="CESkillDescription",WrapMode=TextEdit.LineWrappingMode.Boundary,CustomMinimumSize=new(0,72)};details.AddChild(description);description.TextChanged+=()=>{if(!filling&&Skill is{} s){s["description"]=description.Text;Changed(true);}};
        skillHeading=StudioWorkbenchUi.Heading(page,"MOEDAS DA SKILL",21);
        var faceTabs=StudioWorkbenchUi.Flow(page);faceTabs.Name="CECoinFaceTabs";
        foreach(var (faceId,faceCaption) in new[]{("heads","CARA"),("tails","COROA"),("victory","VITÓRIA")})
        {
            string targetFace=faceId;
            var tab=SheetButton(faceTabs,faceCaption,()=>{ResetCoinEditorSelection();side=targetFace;RefreshSkillFrames();},"CEFaceTab_"+targetFace);
            tab.CustomMinimumSize=new(0,40);
            coinFaceTabButtons[targetFace]=tab;
        }
        skillStrip=SheetStrip(page,"CECoinStrip",142);
        faceHint=StudioWorkbenchUi.Text(page,"",17,true);
    }
    private void BuildSheetCoinInspector(VBoxContainer p)
    {
        StudioWorkbenchUi.Banner(p,"ANIMAÇÃO DA MOEDA",21);SheetLabel(p,"Moeda selecionada");coinPicker=new OptionButton{Name="CECoinPicker",CustomMinimumSize=new(0,46)};p.AddChild(coinPicker);coinPicker.ItemSelected+=i=>{if(!filling){ResetCoinEditorSelection();selectedCoin=(int)i;RefreshSkillFrames();}};
        var faces=StudioWorkbenchUi.Flow(p);
        headsButton=SheetButton(faces,"CARA",()=>{ResetCoinEditorSelection();side="heads";RefreshSkillFrames();},"CEHeads");tailsButton=SheetButton(faces,"COROA",()=>{ResetCoinEditorSelection();side="tails";RefreshSkillFrames();},"CETails");
        victoryButton=SheetButton(faces,"VITÓRIA",()=>{ResetCoinEditorSelection();side="victory";RefreshSkillFrames();},"CEVictory");
        coinSummaryLabel=StudioWorkbenchUi.Text(p,"",17,true);coinSummaryLabel.Name="CECoinSummary";
        SheetButton(p,"Frames e timing",OpenCoinAnimationModal,"CEOpenCoinFrames",true);
        SheetButton(p,"Luzes Lit e brilho",()=>OpenCoinAnimationModal(true),"CEOpenCoinLit");
        SheetButton(p,"Escolher animação pronta",()=>{if(Skill is not null&&selectedCoin<Skill["coins"]!.AsArray().Count)ChooseReadyAnimation(EditableCoinAnimation);},"CEBindCoin");
        SheetButton(p,"Clips desta ficha…",BindExistingCoinClipDialog,"CEBindExisting");
        SheetButton(p,"Colar de outra moeda…",()=>OpenPasteFromOtherCoinModal(EditableCoinAnimation,RefreshSkillFrames,useCoinEdit:true),"CEPasteCoinSprites");
        SheetButton(p,"Timing avançado (escala / offset)",OpenCoinTiming,"CECoinTiming");
        SheetButton(p,"Video to Sprite / Pose & Rig",OpenSelectedVideoStudio,"CECoinStudio");
        var advanced=StudioWorkbenchUi.Fold(p,"Ajustes avançados");
        SheetButton(advanced,"Sequência pós-Clash (multi-clip)",OpenCoinSequenceDialog,"CECoinSequence");
        SheetLabel(advanced,"Quantidade de frames");skillFrameCount=SheetNumber(advanced,"CESkillFrameCount",0,100,n=>{if(Skill is not null&&selectedCoin<Skill["coins"]!.AsArray().Count)ResizeFrames(EditableCoinAnimation(),n,RefreshSkillFrames);});
        SheetButton(advanced,"Duplicar / excluir skill",SkillMenu,"CESkillMenu");SheetButton(advanced,"Prévia compartilhada no duelo",OpenSharedCombatPreview,"CESharedPreview");
    }
    private void SelectSheetPage(int page)
    {
        if(page!=2){coinPlaying=false;RefreshCoinPlaybackSummary();}
        sheetPage=page;for(int i=0;i<sheetPages.Count;i++){sheetPages[i].Visible=i==page;sheetInspectors[i].Visible=i==page;sheetTabs[i].SetPressedNoSignal(i==page);IAPunkWorkshopTheme.StyleTab(sheetTabs[i],i==page);}
        sheetCards.Visible=page==2;sheetContext.Text=new[]{"FICHA DO PERSONAGEM","IDLE · SPRITES DE RESPIRAÇÃO","CONSTRUTOR DE SKILLS E MOEDAS"}[page];
        coinLitPreview?.SetPreviewActive(page==2);
        if(page==2)RefreshCoinAnimationEditor();
        if(FindChild("CEPageScroll",true,false) is ScrollContainer sc)sc.ScrollVertical=0;
        if(FindChild("CEPropertiesScroll",true,false) is ScrollContainer ps)ps.ScrollVertical=0;
    }
    private void RefreshSheetSummary()
    {
        if(sheetSummary is null)return;
        int passiveCards=Skills.Count(s=>S(s!,"type")=="passive");
        int combatSkills=Skills.Count-passiveCards;
        var theme=Threadbound.Presentation.CharacterThemeColor.Read(doc,"player");
        string themeText=theme.IsExplicit?$"{theme.Hex}{(theme.AuraEnabled?" (Aura ON)":" (Aura OFF)")}":"Padrão do duelo";
        var cutIn=Threadbound.Presentation.CharacterCutInSettings.Read(doc,"player");
        string cutInText=!cutIn.Enabled?"Desligado":cutIn.IsExplicit?"Personalizado":"Automático";
        sheetSummary.Text=$"{combatSkills} skills · {passiveCards} passivas (cards)\n{Animations.Count} animações na ficha\n{doc["passives"]?.AsArray().Count??0} passivas extras\nCor base FX: {themeText}\nCut-in Clash: {cutInText}";
    }
}
