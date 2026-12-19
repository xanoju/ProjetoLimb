using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView {
    private Control hudRoot=null!,hudArena=null!,coinBand=null!,playerCoinZone=null!,enemyCoinZone=null!;
    private MarginContainer hudMargin=null!;
    private HBoxContainer hudTop=null!,hudCards=null!,hudCommands=null!;
    private VBoxContainer hudFooter=null!,hudStack=null!,hudRoundBox=null!;
    private PanelContainer toolsDrawer=null!;
    private Button toolsButton=null!,hudPageButton=null!;
    private double hudUpdateMilliseconds;
    private Label hudRound=null!,hudPhase=null!,hudPlayerSkill=null!,hudLog=null!,clashBadge=null!;
    private readonly Label[] fighterNames=new Label[2],fighterVitals=new Label[2],fighterStates=new Label[2];
    private readonly ProgressBar[] fighterBars=new ProgressBar[2];
    private readonly DuelSpMeter[] fighterSpirit=new DuelSpMeter[2];
    private readonly List<(Label Name,Label Power,Label Description,Label Tags,DuelSkillIcon Icon)> hudCardViews=[];
    private const int CardInset = 19, CardBottomInset = 24;
    private float hudUnit=1,coinUiScale=.6f;
    private readonly string[] hudCardStyles=["","","","","",""];
    private Vector2 hudLastSize;
    private string hudLastSettings="";
    private Rect2 arenaRect=new(0,137,1440,468);
    private float ArenaPixelsPerUnit=>Math.Max(.01f,arenaRect.Size.X/1440);
    private float ArenaLogicalHeight=>Math.Max(1,arenaRect.Size.Y/ArenaPixelsPerUnit);
    private static void Put(Label label,string text){if(label.Text!=text)label.Text=text;}
    private static string HudTooltip(string text){var lines=new List<string>();foreach(string paragraph in text.Split('\n')){string line="";foreach(string word in paragraph.Split(' ',StringSplitOptions.RemoveEmptyEntries)){if(line.Length>0&&line.Length+word.Length+1>68){lines.Add(line);line="";}line+=(line.Length>0?" ":"")+word;}lines.Add(line);}return string.Join("\n",lines);}
    private Label HudLabel(string text,int size=14,bool title=false){var l=new Label{Text=text,MouseFilter=MouseFilterEnum.Ignore,ClipText=true,VerticalAlignment=VerticalAlignment.Center};if(title)l.AddThemeFontOverride("font",ThreadboundDuelTheme.Title);l.SetMeta("base_size",size);return l;}
    private void NativeButton(Button button,Container parent){button.GetParent().RemoveChild(button);parent.AddChild(button);button.Position=Vector2.Zero;button.Size=Vector2.Zero;button.CustomMinimumSize=Vector2.Zero;button.SizeFlagsHorizontal=SizeFlags.ExpandFill;button.ClipText=true;button.RemoveThemeFontSizeOverride("font_size");button.RemoveThemeColorOverride("font_color");foreach(string state in new[]{"normal","hover","pressed","focus","disabled"})button.RemoveThemeStyleboxOverride(state);}
    private Button ExistingButton(string name)=>controls.FindChildren("*","Button",true,false).OfType<Button>().Single(b=>b.Name==name);
    private void BuildResponsiveHud(){
        controls.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);controls.Scale=Vector2.One;controls.Position=Vector2.Zero;
        hudRoot=new Control{Name="ThreadboundHUD",MouseFilter=MouseFilterEnum.Ignore};hudRoot.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);controls.AddChild(hudRoot);
        hudMargin=new MarginContainer{MouseFilter=MouseFilterEnum.Ignore};hudMargin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);hudRoot.AddChild(hudMargin);
        hudStack=new VBoxContainer{MouseFilter=MouseFilterEnum.Ignore};hudMargin.AddChild(hudStack);
        var topCenter=new CenterContainer{MouseFilter=MouseFilterEnum.Ignore};hudStack.AddChild(topCenter);hudTop=new HBoxContainer{MouseFilter=MouseFilterEnum.Ignore};topCenter.AddChild(hudTop);
        void FighterHeader(bool player){int i=player?0:1;var panel=new PanelContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,MouseFilter=MouseFilterEnum.Ignore};hudTop.AddChild(panel);panel.AddThemeStyleboxOverride("panel", IAPunkTheme.Frame(player ? IAPunkTile.Player : IAPunkTile.Rival, 14, 8));var box=new VBoxContainer();panel.AddChild(box);
            fighterNames[i]=HudLabel("",18,true);fighterNames[i].AddThemeColorOverride("font_color",player?IAPunkTheme.Player:IAPunkTheme.Rival);box.AddChild(fighterNames[i]);
            fighterBars[i]=new ProgressBar{ShowPercentage=false,MouseFilter=MouseFilterEnum.Ignore,CustomMinimumSize=new(0,7)};box.AddChild(fighterBars[i]);var marks=new DuelStaggerMarks{Maximum=(player?catalog.Player:catalog.Enemy).MaxHp,Thresholds=(player?catalog.Player:catalog.Enemy).StaggerThresholds.ToArray()};marks.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);fighterBars[i].AddChild(marks);
            fighterSpirit[i] = new DuelSpMeter { CustomMinimumSize = new(0, 6), MouseFilter = MouseFilterEnum.Ignore };
            box.AddChild(fighterSpirit[i]);
            var row=new HBoxContainer();box.AddChild(row);fighterVitals[i]=HudLabel("",14);fighterVitals[i].SizeFlagsHorizontal=SizeFlags.ExpandFill;row.AddChild(fighterVitals[i]);fighterStates[i]=HudLabel("",12);fighterStates[i].AddThemeColorOverride("font_color",ThreadboundDuelTheme.Dim);row.AddChild(fighterStates[i]);}
        FighterHeader(true);hudRoundBox=new VBoxContainer{CustomMinimumSize=new(190,0),Alignment=BoxContainer.AlignmentMode.Center,MouseFilter=MouseFilterEnum.Ignore};hudTop.AddChild(hudRoundBox);
        var brand=HudLabel("THREADBOUND",22,true);brand.HorizontalAlignment=HorizontalAlignment.Center;brand.AddThemeColorOverride("font_color",ThreadboundDuelTheme.Gold);hudRoundBox.AddChild(brand);
        hudRound=HudLabel("RODADA 01",14);hudRound.HorizontalAlignment=HorizontalAlignment.Center;hudRoundBox.AddChild(hudRound);hudPhase=HudLabel("DUEL 1 × 1",11);hudPhase.HorizontalAlignment=HorizontalAlignment.Center;hudPhase.AddThemeColorOverride("font_color",ThreadboundDuelTheme.Dim);hudRoundBox.AddChild(hudPhase);FighterHeader(false);
        hudArena=new Control{Name="CombatViewport",SizeFlagsVertical=SizeFlags.ExpandFill,MouseFilter=MouseFilterEnum.Ignore};if(catalog.Policy=="threadbound-v2"){var arenaRow=new HBoxContainer{SizeFlagsVertical=SizeFlags.ExpandFill};hudStack.AddChild(arenaRow);hudArena.SizeFlagsHorizontal=SizeFlags.ExpandFill;arenaRow.AddChild(hudArena);BuildV2PassiveColumn(arenaRow);}else hudStack.AddChild(hudArena);
        clashBadge=HudLabel("",15,true);clashBadge.HorizontalAlignment=HorizontalAlignment.Center;hudArena.AddChild(clashBadge);
        hudFooter=new VBoxContainer{Name="CombatCommands"};hudStack.AddChild(hudFooter);
        coinBand=new Control{Name="CoinIndicators",MouseFilter=MouseFilterEnum.Ignore};hudFooter.AddChild(coinBand);var names=new HBoxContainer();names.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);coinBand.AddChild(names);
        var playerGroup=new HBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};names.AddChild(playerGroup);hudPlayerSkill=HudLabel("ESCOLHA UMA HABILIDADE",13);hudPlayerSkill.SizeFlagsHorizontal=SizeFlags.ExpandFill;playerGroup.AddChild(hudPlayerSkill);playerCoinZone=new Control{MouseFilter=MouseFilterEnum.Ignore};playerGroup.AddChild(playerCoinZone);
        var enemyGroup=new HBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};names.AddChild(enemyGroup);NativeButton(intentInfo,enemyGroup);enemyCoinZone=new Control{MouseFilter=MouseFilterEnum.Ignore};enemyGroup.AddChild(enemyCoinZone);
        var cardCenter=new CenterContainer();hudFooter.AddChild(cardCenter);hudCards=new HBoxContainer{Name="SkillCards"};cardCenter.AddChild(hudCards);
        foreach(var button in cardButtons){NativeButton(button,hudCards);var inset=new MarginContainer{MouseFilter=MouseFilterEnum.Ignore,ClipContents=true};button.AddChild(inset);inset.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);foreach(string edge in new[]{"left","right","top","bottom"})inset.AddThemeConstantOverride("margin_"+edge,edge=="bottom"?CardBottomInset:CardInset);var box=new VBoxContainer{MouseFilter=MouseFilterEnum.Ignore};box.AddThemeConstantOverride("separation",2);inset.AddChild(box);var title=new HBoxContainer{MouseFilter=MouseFilterEnum.Ignore};box.AddChild(title);var icon=new DuelSkillIcon{CustomMinimumSize=new(30,30)};title.AddChild(icon);var name=HudLabel("",16,true);name.SizeFlagsHorizontal=SizeFlags.ExpandFill;title.AddChild(name);var power=HudLabel("",13);power.AddThemeColorOverride("font_color",ThreadboundDuelTheme.Gold);box.AddChild(power);var description=HudLabel("",13);description.AutowrapMode=TextServer.AutowrapMode.Off;description.TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;description.SizeFlagsVertical=SizeFlags.ExpandFill;description.AddThemeColorOverride("font_color",ThreadboundDuelTheme.Dim);box.AddChild(description);var tags=HudLabel("",11);tags.AddThemeColorOverride("font_color",ThreadboundDuelTheme.Dim);box.AddChild(tags);hudCardViews.Add((name,power,description,tags,icon));}
        hudCommands=new HBoxContainer();hudFooter.AddChild(hudCommands);hudLog=HudLabel("",12);hudLog.SizeFlagsHorizontal=SizeFlags.ExpandFill;hudLog.AddThemeColorOverride("font_color",ThreadboundDuelTheme.Gold);hudCommands.AddChild(hudLog);hudPageButton=ExistingButton("DuelCardPage");NativeButton(hudPageButton,hudCommands);
        foreach(var button in new[]{pauseButton,skipButton,speed,specialButton,confirm,retry})NativeButton(button,hudCommands);
        toolsButton=new Button{Name="DuelTools",Text="Ferramentas",TooltipText="Editores, personagens, câmera, diário e configurações"};hudCommands.AddChild(toolsButton);
        if(IsDirectorTest){var back=new Button{Name="DuelDirectorPlanningReturn",Text="Voltar ao Director",TooltipText="Encerra somente o teste e retoma sua ficha, seleção e histórico."};hudCommands.AddChild(back);back.Pressed+=()=>ExitRequested?.Invoke();}
        toolsDrawer=new PanelContainer{Name="DuelToolsDrawer",Visible=false,MouseFilter=MouseFilterEnum.Stop};controls.AddChild(toolsDrawer);var scroll=new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};toolsDrawer.AddChild(scroll);var tools=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};scroll.AddChild(tools);
        tools.AddChild(HudLabel("FERRAMENTAS E EDITORES",14,true));var picker=controls.GetChildren().OfType<OptionButton>().Single();picker.GetParent().RemoveChild(picker);tools.AddChild(picker);picker.CustomMinimumSize=new(0,36);picker.ClipText=true;picker.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        foreach(string name in new[]{"CombatManager","DuelLitAtmosphereBtn","DuelEditor","DuelVideoStudio","DuelJournal","DuelExport","DirectorLab","DuelMotion","DuelSound","DuelExit"})NativeButton(ExistingButton(name),tools);
        if(!ShowDebugDuelTools){ExistingButton("DirectorLab").Visible=false;ExistingButton("DuelExport").Visible=false;}
        toolsButton.Pressed+=()=>toolsDrawer.Visible=!toolsDrawer.Visible;var closeTools=new Button{Text="Fechar ferramentas"};tools.AddChild(closeTools);closeTools.Pressed+=()=>toolsDrawer.Hide();
        foreach(var overlay in new Control?[]{toolsDrawer,journalPanel,faceLab,speedPanel,litAtmospherePanel})if(overlay is not null)controls.MoveChild(overlay,controls.GetChildCount()-1);
        RefreshHudGeometry(true);
    }
    private IEnumerable<Label> HudLabels(Node parent){foreach(var n in parent.GetChildren()){if(n is Label l)yield return l;foreach(var child in HudLabels(n))yield return child;}}
    private void RefreshHudGeometry(bool force=false){
        if(hudRoot is null)return;var settings=cinema.Profile.Hud;string signature=$"{settings.Scale}/{settings.CardScale}/{settings.CardSpacing}/{settings.FontScale}/{settings.PanelOpacity}/{settings.SecondaryVisible}";
        if(force||hudLastSize!=Size||signature!=hudLastSettings){
            hudLastSize=Size;hudLastSettings=signature;float automatic=Math.Clamp(Math.Min(Size.X/1366,Size.Y/768),1,1.5f);hudUnit=Math.Min(automatic*settings.Scale,Math.Max(.7f,Size.Y/768*1.18f));
            hudRoot.Theme=ThreadboundDuelTheme.Build(settings,hudUnit);foreach(var overlay in new Control?[]{toolsDrawer,journalPanel,faceLab,speedPanel,litAtmospherePanel}){if(overlay is null)continue;overlay.Theme=hudRoot.Theme;if(overlay is PanelContainer panel&&overlay!=litAtmospherePanel)panel.AddThemeStyleboxOverride("panel",ThreadboundDuelTheme.Panel(settings.PanelOpacity));}
            foreach(var label in HudLabels(hudRoot))if(label.HasMeta("base_size"))label.AddThemeFontSizeOverride("font_size",Math.Max(10,(int)MathF.Round((int)label.GetMeta("base_size")*hudUnit*settings.FontScale)));
            foreach(string edge in new[]{"left","right","top","bottom"})hudMargin.AddThemeConstantOverride("margin_"+edge,(int)(14*hudUnit));hudStack.AddThemeConstantOverride("separation",(int)(8*hudUnit));hudTop.AddThemeConstantOverride("separation",(int)(18*hudUnit));hudFooter.AddThemeConstantOverride("separation",(int)(5*hudUnit));hudCommands.AddThemeConstantOverride("separation",(int)(7*hudUnit));hudCards.AddThemeConstantOverride("separation",(int)(settings.CardSpacing*hudUnit));
            float cardContent = Math.Max(28, 20 * settings.FontScale) + (settings.SecondaryVisible ? 50 : 36) * settings.FontScale + 6;
            float cardHeight = Math.Max(112 * hudUnit * settings.CardScale, cardContent * hudUnit + CardInset + CardBottomInset);
            hudRoundBox.CustomMinimumSize=new(190*hudUnit*settings.FontScale,0);hudTop.CustomMinimumSize=new(Math.Min(Size.X-28*hudUnit,1260*hudUnit),80*hudUnit);hudArena.CustomMinimumSize=new(0,220);coinBand.CustomMinimumSize=new(0,48*hudUnit);hudCards.CustomMinimumSize=new(Math.Min(Size.X-28*hudUnit,1260*hudUnit),cardHeight);coinUiScale=.50f*hudUnit;playerCoinZone.CustomMinimumSize=enemyCoinZone.CustomMinimumSize=new(160*hudUnit,0);
            if (!ReferenceHudActive) foreach(var button in cardButtons)button.CustomMinimumSize=new(0,cardHeight);
            foreach(var icon in hudCardViews.Select(v=>v.Icon))icon.CustomMinimumSize=new(28*hudUnit,28*hudUnit);
            foreach(var button in hudCommands.GetChildren().OfType<Button>()){button.CustomMinimumSize=new(80*hudUnit,33*hudUnit);button.SizeFlagsHorizontal=SizeFlags.Fill;}pauseButton.CustomMinimumSize=new(86*hudUnit,33*hudUnit);skipButton.CustomMinimumSize=new(74*hudUnit,33*hudUnit);toolsButton.CustomMinimumSize=new(96*hudUnit,33*hudUnit);
            foreach(var label in fighterStates)label.CustomMinimumSize=new(125*hudUnit,0);
            if (!ReferenceHudActive) IAPunkTheme.ApplyPrimary(confirm);
            hudPageButton.CustomMinimumSize=new(125*hudUnit,33*hudUnit);speed.CustomMinimumSize=new(105*hudUnit,33*hudUnit);specialButton.CustomMinimumSize=new(190*hudUnit,33*hudUnit);confirm.CustomMinimumSize=new(235*hudUnit,33*hudUnit);retry.CustomMinimumSize=new(180*hudUnit,33*hudUnit);
            journalPanel.Size=new(Math.Min(1210,Size.X-40),Math.Min(675,Size.Y-60));journalPanel.Position=(Size-journalPanel.Size)/2;faceLab.Size=new(Math.Min(920,Size.X-32),Math.Min(520,Size.Y-50));faceLab.Position=(Size-faceLab.Size)/2;
            toolsDrawer.Size=new(Math.Min(390*hudUnit,Size.X-32),Math.Min(610*hudUnit,Size.Y-60));
            LayoutLitAtmospherePanel();
        }
        else LayoutLitAtmospherePanel();
        if (ReferenceHudActive) RefreshReferenceGeometry();
        else if(hudArena.Size.X>1&&hudArena.Size.Y>1){var rect=new Rect2(hudArena.GlobalPosition-GlobalPosition,hudArena.Size);if(rect.Size!=planningArenaRect.Size)ResetTrackingCamera();planningArenaRect=rect;arenaRect=rect;if(CinemaHudEnabled&&cinemaHudView!=null){var c=cinemaHudView.CombatRect;float t=cinemaHud.Blend;arenaRect=new(rect.Position.Lerp(c.Position,t),rect.Size.Lerp(c.Size,t));}}
        if(IsToolPreview&&ToolArenaOnly)arenaRect=new Rect2(Vector2.Zero,Size);
        int pc=leftCoins.Length>0?leftCoins.Length:Session?.IsV2==true?CurrentV2Skill()?.CoinCount??3:Selected>=0?catalog.Skill(SelectedSkillId(Selected)).CoinCount:3,ec=rightCoins.Length>0?rightCoins.Length:shownIntent?.CoinCount??3;playerCoinZone.CustomMinimumSize=new(Math.Min(coinBand.Size.X*.29f,Math.Max(160,pc*40)*hudUnit),0);enemyCoinZone.CustomMinimumSize=new(Math.Min(coinBand.Size.X*.29f,Math.Max(160,ec*40)*hudUnit),0);
        float toolsY = (ReferenceHudActive ? toolsButton : (Control)hudCommands).GlobalPosition.Y;
        toolsDrawer.Position=new(Size.X-toolsDrawer.Size.X-14*hudUnit,Math.Clamp(toolsY-GlobalPosition.Y-toolsDrawer.Size.Y-8,10,Math.Max(10,Size.Y-toolsDrawer.Size.Y-10)));
        cinemaEffects.Position=arenaRect.Position;cinemaEffects.Size=arenaRect.Size;
        clashBadge.Position=new(0,8*hudUnit);clashBadge.Size=new(hudArena.Size.X,28*hudUnit);
        speedPanel.Size = new Vector2(510, speedPanel.GetCombinedMinimumSize().Y);
        if (ReferenceHudActive)
        {
            Rect2 speedRect = speed.GetGlobalRect();
            speedPanel.Position = new(
                Math.Clamp(speedRect.End.X - GlobalPosition.X - speedPanel.Size.X, 8, Math.Max(8, Size.X - speedPanel.Size.X - 8)),
                Math.Max(8, speedRect.Position.Y - GlobalPosition.Y - speedPanel.Size.Y - 6));
        }
        else if(CinemaHudEnabled&&cinemaHud.Blend>.5f)speedPanel.Position=new(20,Math.Min(Size.Y-speedPanel.Size.Y-8,cinemaHudView!.TopPixels+42));else speedPanel.Position=new(Math.Clamp(speed.GlobalPosition.X-GlobalPosition.X,8,Math.Max(8,Size.X-speedPanel.Size.X-8)),Math.Max(8,speed.GlobalPosition.Y-GlobalPosition.Y-speedPanel.Size.Y-6));
    }
    private readonly string[] hudCardTooltips = new string[8];
    private string hudEnemyIntentTooltipSource = "";
    private void UpdateResponsiveHud(){
        if(displayed is null||hudRoot is null)return;RefreshHudGeometry();var settings=cinema.Profile.Hud;
        for(int i=0;i<2;i++){var f=i==0?displayed.Player:displayed.Enemy;Put(fighterNames[i],f.Name.ToUpperInvariant());if(fighterBars[i].MaxValue!=f.MaxHp)fighterBars[i].MaxValue=f.MaxHp;if(fighterBars[i].Value!=f.Hp)fighterBars[i].Value=f.Hp;fighterSpirit[i].SetSpirit(f.Sp);Put(fighterVitals[i],$"{f.Hp} / {f.MaxHp} HP   ·   SP {f.Sp:+0;-0;0}");string statesText=f.Hp==0?"DERROTADO":f.Stagger>0?"STAGGER":f.Shield>0&&f.Burn>0?$"ESCUDO {f.Shield} · BURN {f.Burn}":f.Shield>0?$"ESCUDO {f.Shield}":f.Burn>0?$"BURN {f.Burn}":i==1&&catalog.Enemy.SpecialSkill is not null?$"ESPECIAL {f.SpecialCharges}/7":$"CARA {f.Heads:P0}";if(i==1&&catalog.Enemy.SpecialSkill is not null&&(f.Shield>0||f.Burn>0)&&f.Hp>0&&f.Stagger==0)statesText+=(f.Shield>0||f.Burn>0?$" · ESPECIAL {f.SpecialCharges}/7":"");Put(fighterStates[i],statesText);string tipText=$"{statesText} · Cara {f.Heads:P0}";if(fighterStates[i].TooltipText!=tipText)fighterStates[i].TooltipText=tipText;}
        if(Session.IsV2){UpdateV2Hud();return;}
        Put(hudRound,$"RODADA {displayed.Round:00}");Put(hudPhase,Busy?"CONFRONTO":Session.Phase=="Planning"?"DUEL 1 × 1":Session.Phase=="Won"?"VITÓRIA":Session.Phase=="Lost"?"DERROTA":"EMPATE");
        var skill=Selected>=0?catalog.Skill(SelectedSkillId(Selected)):null;Put(hudPlayerSkill,skill is null?"SUA AÇÃO · SELECIONE UM CARD":$"SUA AÇÃO · {skill.Name.ToUpperInvariant()}");
        string nextIntent=$"INIMIGO · {shownIntent.Name.ToUpperInvariant()}   {shownIntent.BasePower} {(shownIntent.CoinPower<0?"−":"+")}{Math.Abs(shownIntent.CoinPower)} × {shownIntent.CoinCount}";if(intentInfo.Text!=nextIntent)intentInfo.Text=nextIntent;
        Put(clashBadge,SharedExchange is not null?$"CLASH  ·  TROCA {SharedExchange.Begin.Exchange:00}  ·  {(SharedRevealed?$"{playerPower} × {enemyPower}":"MOEDAS EM DISPUTA")}":Busy&&stage=="Attack"?"ATAQUE  ·  "+(activeStep?.Coin is{} c?$"MOEDA {c.OriginalIndex} · {(c.Heads?"CARA":"COROA")}":""):"");
        Put(hudLog,shownDamage is{} damage&&stage=="Attack"?$"−{damage.HpLost} HP   ·   Poder {damage.AttackPower}":notice.Length>0?notice:paused?"PAUSADO":Busy?headline:forecast is{} prediction&&prediction.IsClash?$"Vitória no Clash: {prediction.ClashWin:P0}":"Escolha 1, 2 ou 3 · confirme para combater");if(hudLog.TooltipText!=detail)hudLog.TooltipText=detail;
        toolsButton.Disabled=Busy;if(Busy&&toolsDrawer.Visible)toolsDrawer.Hide();hudPageButton.Visible=catalog.Player.Skills.Count>3;
        for(int i=0;i<cardButtons.Count;i++){int index=cardPage*3+i;if(index>=catalog.Player.Skills.Count)continue;var s=catalog.Skill(catalog.Player.Skills[index]);var v=hudCardViews[i];string rawTip=$"{s.Name}\n{s.Description}\n{s.Physical} / {s.Affinity} · Offense {s.OffenseLevel} · Clash {s.ClashModifier:+0;-0;0}\nDano estático {s.StaticDamageModifier:P0} · dinâmico {s.DynamicDamageModifier:P0}";if(i>=hudCardTooltips.Length||hudCardTooltips[i]!=rawTip){if(i<hudCardTooltips.Length)hudCardTooltips[i]=rawTip;cardButtons[i].TooltipText=HudTooltip(rawTip);}Put(v.Name,$"{i+1}  {s.Name}");Put(v.Power,$"BASE {s.BasePower}   {(s.CoinPower<0?"−":"+")}{Math.Abs(s.CoinPower)} × {s.CoinCount} MOEDAS   [{s.Minimum}–{s.Maximum}]");Put(v.Description,s.Description);Put(v.Tags,$"{s.Physical.ToUpperInvariant()} · {s.Affinity.ToUpperInvariant()} · O{s.OffenseLevel}"+(s.ClashModifier!=0?$" · CLASH {s.ClashModifier:+0;-0;0}":""));v.Tags.Visible=settings.SecondaryVisible;v.Description.Visible=!Busy&&settings.CardScale>.85f&&!(settings.FontScale>1.25f&&settings.CardScale<=1);v.Description.Modulate=new Color(1,1,1,Busy?.5f:1);var nextInk=Selected==i?ThreadboundDuelTheme.Gold:ThreadboundDuelTheme.Dim;if(v.Icon.Kind!=s.Icon||v.Icon.Ink!=nextInk){v.Icon.Kind=s.Icon;v.Icon.Ink=nextInk;v.Icon.QueueRedraw();}cardButtons[i].Modulate=new Color(1,1,1,Busy?.56f:1);string style=$"{Selected==i}/{settings.PanelOpacity}";if(hudCardStyles[i]!=style){hudCardStyles[i]=style;cardButtons[i].AddThemeStyleboxOverride("normal",IAPunkTheme.Frame(Selected == i ? IAPunkTile.Selected : IAPunkTile.Card, 14, 12, new Color(1, 1, 1, settings.PanelOpacity)));}}
    }
}
