using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView {
    private readonly CinematicHudDirector cinemaHud=new();
    private CinematicHudView? cinemaHudView;
    private HBoxContainer? planningSlots, cinematicActions;
    private readonly List<CinemaActionSlot> slotButtons=[];
    private readonly string?[] slotCards=new string?[4];
    private int slotRound=-1,armedHand=-1;
    private Rect2 planningArenaRect;
    private DuelSkill? hudPlayerCard,hudEnemyCard;private readonly Dictionary<string,int> hudCoinPowers=[],hudCoinModifiers=[];private readonly Dictionary<string,string> hudLastCoin=[];
    private bool CinemaHudEnabled=>Session?.IsV2==true&&cinema.Profile.CinematicHud.Enabled;
    public float CurrentTopScale => cinemaHudView?.ReferenceLayout.TopScale ?? 1f;
    public float CurrentTrayAlpha => cinemaHudView?.ReferenceLayout.TrayAlpha ?? 1f;
    public float CurrentPlanningAlpha => cinemaHudView?.ReferenceLayout.TrayAlpha ?? 1f;
    public float CurrentClashAlpha => cinemaHudView is null ? 0f : (cinemaHudView.Director.Mode == "Planning" ? 0f : cinemaHudView.ReferenceLayout.ClashAlpha);
    public Rect2 CurrentArenaRect => arenaRect;
    public Rect2 CurrentPlayerVitalsRect => cinemaHudView?.PlayerVitalsRect ?? default;
    public Rect2 CurrentPlayerPortraitRect => cinemaHudView?.PlayerPortraitRect ?? default;
    public Rect2 CurrentEnemyVitalsRect => cinemaHudView?.EnemyVitalsRect ?? default;
    public Rect2 CurrentEnemyPortraitRect => cinemaHudView?.EnemyPortraitRect ?? default;
    public Rect2 CurrentClashPanelRect => cinemaHudView?.ClashPanelRect ?? default;
    public Rect2 CurrentPlayerClashCardRect => cinemaHudView?.PlayerClashCardRect ?? default;
    public Rect2 CurrentEnemyClashCardRect => cinemaHudView?.EnemyClashCardRect ?? default;
    public bool IsPlanningTrayHiddenInCombat => !Busy ? false : (!cinema.Profile.Mosaic.Enabled || cinema.Profile.Mosaic.HidePlanningInCombat) && !(confirm?.IsVisibleInTree() ?? false) && !(cardButtons.Any(b => b.IsVisibleInTree()));
    private readonly Dictionary<string, string?> cachedPortraitPaths = new(StringComparer.Ordinal);
    private void BuildCinemaHud(){
        if(catalog.Policy!="threadbound-v2")return;
        planningSlots=new HBoxContainer{Name="OrderedActionSlots",Alignment=BoxContainer.AlignmentMode.Center};hudFooter.AddChild(planningSlots);hudFooter.MoveChild(planningSlots,1);
        for(int i=0;i<4;i++){int index=i;var b=new CinemaActionSlot{Name="ActionSlot"+(i+1),CustomMinimumSize=new(210,43),SizeFlagsHorizontal=SizeFlags.ExpandFill};planningSlots.AddChild(b);slotButtons.Add(b);b.Payload=()=>slotCards[index] is null?"":"slot:"+index;b.Accept=value=>AssignSlot(index,value);b.Pressed+=()=>PressSlot(index);}
        for(int i=0;i<cardButtons.Count;i++){int index=i;if(cardButtons[i] is CinemaActionSlot card){card.Payload=()=>!Busy&&index<V2Hand().Length?"card:"+V2Hand()[index].Id:"";}}
        cinemaHudView=new CinematicHudView{Name="CinematicCombatHUD"};cinemaHudView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);controls.AddChild(cinemaHudView);hpPulseOverlay=new DuelDrawOverlay{Name="DuelHpPulseOverlay",MouseFilter=MouseFilterEnum.Ignore,OnDraw=DrawHpPulse};hpPulseOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);controls.AddChild(hpPulseOverlay);
        foreach(var overlay in new Control[]{toolsDrawer,journalPanel,faceLab,speedPanel})controls.MoveChild(overlay,controls.GetChildCount()-1);
        var actions=new HBoxContainer{Name="CinematicPlaybackControls",Position=new(12,100)};cinematicActions=actions;cinemaHudView.AddChild(actions);
        foreach(var item in new[]{("Pausa",(Action)PauseAnimation),("Pular",(Action)SkipAnimation),("Velocidade",(Action)(()=>speedPanel.Visible=!speedPanel.Visible)),(IsDirectorTest?"Voltar ao Director":"Novo duelo",(Action)(()=>{if(IsDirectorTest)ExitRequested?.Invoke();else if(!Busy){if(IsCampaignEncounter)ExitRequested?.Invoke();else StartNew(unchecked((uint)Time.GetTicksUsec()));}})),("Ferramentas",(Action)(()=>{if(!Busy)toolsDrawer.Visible=!toolsDrawer.Visible;}))}){var b=new Button{Text=item.Item1};if(IsDirectorTest&&item.Item1=="Voltar ao Director")b.Name="DuelDirectorReturn";actions.AddChild(b);b.Pressed+=item.Item2;
            if(item.Item1=="Velocidade"){cinematicSpeedButton=b;b.TooltipText=speed.TooltipText;RefreshSpeedMenu();}}
        BuildReferenceHud();
    }

    private bool CanEditSlot(int index) => PlanningInputReady && Session.Player.CanAct(Session.Round)
        && index >= 0 && index < Session.ActionLimit;

    private void PressSlot(int index)
    {
        if (!CanEditSlot(index)) return;
        SyncSlots();
        var hand = V2Hand();
        string? pending = armedHand >= 0 && armedHand < hand.Length ? hand[armedHand].Id : null;
        armedHand = -1;
        if (pending != null && slotCards[index] != pending && Session.PlayerV2.Selected.Contains(pending))
        {
            AssignSlot(index, "card:" + pending);
            return;
        }
        if (slotCards[index] == null) return;
        slotCards[index] = null;
        CommitSlots();
        TriggerReferenceSlotSnap(index, "slot:" + index, isRemoval: true);
    }

    private void AssignSlot(int index,string payload){
        if(!CanEditSlot(index))return;SyncSlots();
        if(payload.StartsWith("slot:")&&int.TryParse(payload[5..],out int source)&&source>=0&&source<Session.ActionLimit){(slotCards[index],slotCards[source])=(slotCards[source],slotCards[index]);}
        else if(payload.StartsWith("card:")){string id=payload[5..];if(!V2Hand().Any(c=>c.Id==id))return;int old=Array.IndexOf(slotCards,id);if(old>=0)(slotCards[index],slotCards[old])=(slotCards[old],slotCards[index]);else slotCards[index]=id;}
        CommitSlots();TriggerReferenceSlotSnap(index,payload,isRemoval:false);slotButtons[index].Modulate=new Color(1,.8f,.45f);var tween=CreateTween();tween.TweenProperty(slotButtons[index],"modulate",Colors.White,.18);
    }
    private void CommitSlots(){armedHand=-1;notice="";Session.SelectCards("player",slotCards.Take(Session.ActionLimit).Where(s=>s!=null).Select(s=>s!));displayed=Session.Snapshot();UpdateControls();}
    private void SyncSlots(){if(Session is null||Busy||Session.Phase!="Planning")return;var selected=Session.PlayerV2.Selected;if(slotRound!=Session.Round)armedHand=-1;if(slotRound!=Session.Round||!slotCards.Where(s=>s!=null).SequenceEqual(selected)){Array.Clear(slotCards);for(int i=0;i<selected.Count&&i<4;i++)slotCards[i]=selected[i];slotRound=Session.Round;}}
    private void TickCinemaHud(float dt){
        if(cinemaHudView is null)return;cinemaHudView.Visible=CinemaHudEnabled;if(!CinemaHudEnabled){cinemaEffects.SuppressFrame=false;hudFooter.Modulate=hudTop.Modulate=Colors.White;return;}
        cinemaEffects.SuppressFrame=CinemaHudEnabled;var settings=cinema.Profile.CinematicHud;var mosaic=cinema.Profile.Mosaic;cinemaHud.Tick(paused?0:dt*(Busy?PlaybackSpeed:1),settings,cinema.Phase=="Normal",mosaic.Enabled?mosaic.TransitionSeconds:null);cinemaHudView.Modulate=new Color(1,1,1,V6HudOpacity());cinemaHudView.Settings=settings;cinemaHudView.Mosaic=mosaic;cinemaHudView.Director=cinemaHud;
        TickReferenceCardMotion(dt);
    }
    private void UpdateCinemaHud(){
        if(cinemaHudView is null||!CinemaHudEnabled)return;
        var settings=cinema.Profile.CinematicHud;var mosaic=cinema.Profile.Mosaic;
        SyncSlots();for(int i=0;i<4;i++){var b=slotButtons[i];b.Visible=i<Session.ActionLimit;b.Disabled=Busy||Session.Phase!="Planning"||cinemaHud.Mode!="Planning";var c=displayed.V2?.Player.Cards.FirstOrDefault(c=>c.Id==slotCards[i]);b.Text=$"{i+1:00}  "+(c is null?"SLOT VAZIO":catalog.Skill(c.SkillId).Name)+ (c is null?"":"  ×");b.TooltipText=ReferenceHudActive?"":c is null?"Arraste uma carta aqui. Clique na carta e depois no slot para mover.":catalog.Skill(c.SkillId).Description+"\nClique para retirar. Arraste entre slots para trocar a ordem.";}
        if(!Busy&&Session.Phase=="Planning")confirm.Text=$"COMEÇAR CLASH · {Session.PlayerV2.Selected.Count}/{Session.ActionLimit}";
        confirm.Disabled=Busy||Session.Phase!="Planning"||cinemaHud.Mode!="Planning";if(cinemaHud.Mode!="Planning"){foreach(var button in cardButtons)button.Disabled=true;}
        if (ReferenceHudActive) { UpdateReferenceHud(settings); return; }
        float opacity=(1-cinemaHud.Blend)*settings.Planning.Opacity;hudFooter.Modulate=new Color(1,1,1,settings.Planning.Visible?opacity:0);hudTop.Modulate=new Color(1,1,1,opacity);
        hudFooter.PivotOffset=hudFooter.Size/2;float sx=Math.Min(settings.Planning.Width*settings.Planning.Scale,Math.Max(.1f,(Size.X-28*hudUnit)/Math.Max(1,hudFooter.Size.X))),sy=Math.Min(settings.Planning.Height*settings.Planning.Scale,Math.Max(.1f,Size.Y*.43f/Math.Max(1,hudFooter.Size.Y)));hudFooter.Scale=new(sx,sy);var visible=hudFooter.Size*hudFooter.Scale;float cx=Math.Clamp(Size.X/2+settings.Planning.X*Size.X,visible.X/2+14*hudUnit,Math.Max(visible.X/2+14*hudUnit,Size.X-visible.X/2-14*hudUnit)),cy=Math.Clamp(Size.Y-14*hudUnit-visible.Y/2+settings.Planning.Y*Size.Y,visible.Y/2+14*hudUnit,Math.Max(visible.Y/2+14*hudUnit,Size.Y-visible.Y/2-14*hudUnit));hudFooter.Position=new(cx-hudStack.GlobalPosition.X-hudFooter.Size.X/2,cy-hudStack.GlobalPosition.Y-hudFooter.Size.Y/2+cinemaHud.Blend*Size.Y*settings.SlideDistance);hudFooter.MouseFilter=Busy?MouseFilterEnum.Ignore:MouseFilterEnum.Pass;
        if(v2PassivePanel!=null)v2PassivePanel.Modulate=new Color(1,1,1,settings.ShowPassivesPlanning?opacity:0);clashBadge.Modulate=new Color(1,1,1,1-cinemaHud.Blend);
        if(cinematicActions is {} actions){actions.Visible=cinemaHud.Blend>.98f;actions.Position=new(12,Math.Max(cinemaHudView.TopPixels+5,cinemaHudView.Size.Y-cinemaHudView.BottomPixels-actions.Size.Y-8));}
        UpdateCinemaHudData();cinemaHudView.QueueRedraw();
    }
    private bool damagePanelHidden;
    private void CinemaHudEvent(DuelEvent ev){if(!CinemaHudEnabled)return;switch(ev.Kind){
        case "CoinRolled":case "CoinAction":if(ev.Roll!=null){hudCoinPowers[ev.Actor]=ev.Roll.PowerAfter;hudCoinModifiers[ev.Actor]=ev.Roll.Contribution;hudLastCoin[ev.Actor]=ev.CoinId;}break;
        case "SkillsPrepared":damagePanelHidden = false;hudCoinPowers.Clear();hudCoinModifiers.Clear();hudLastCoin.Clear();
            string? Skill(string actor){var state=actor=="player"?ev.State.V2!.Player:ev.State.V2!.Enemy;string id=actor=="player"?ev.CardInstanceId:ev.OpponentCardId;return state.Cards.FirstOrDefault(c=>c.Id==id)?.SkillId;}
            hudPlayerCard=Skill("player") is{} a?catalog.Skill(a):null;hudEnemyCard=Skill("enemy") is{} b?catalog.Skill(b):null;cinemaHud.BeginClash(ev.CardIndex,cinema.Profile.CinematicHud);break;
        case "ExchangeStarted":cinemaHud.Compare();break;
        case "ExchangeResolved":cinemaHud.RevealExchange();break;
        case "CoinDestroyed":
            cinemaHud.BreakCoin(ev.CoinId);
            if (StageCoins && Busy && (activeStep?.Clash != null || activeStep?.IsClashReaction == true))
                breakRemaining = BreakSeconds;
            break;
        case "Unopposed":
            damagePanelHidden = StageCoins;
            break;
        case "ClashWon":case "ClashDraw":
            damagePanelHidden = StageCoins && ev.Kind == "ClashWon";
            cinemaHud.FinishClash(ev.PlayerPower, ev.EnemyPower, ev.Actor);
            break;
        case "AttackStarted":cinemaHud.Winner(ev.Actor);break;
        case "Hit":if(ev.Damage is{} d)cinemaHud.Damage(ev.Target,d.HpLost);break;
        case "BattleEnded":cinemaHud.Exit(true);break;
    }}
    private Texture2D? ResolveFighterPortrait(bool player)
    {
        var doc = player ? editorCharacter : enemyCharacter;
        string fallbackId = player
            ? (PlayerCharacterId is { Length: > 0 } ? PlayerCharacterId : (cinema.Profile.Ally.Character is { Length: > 0 } ? cinema.Profile.Ally.Character : "paladino_duelo"))
            : (EnemyCharacterId is { Length: > 0 } ? EnemyCharacterId : (cinema.Profile.Enemy.Character is { Length: > 0 } ? cinema.Profile.Enemy.Character : "cavaleiro_negro_duelo"));

        string key = doc?["id"]?.GetValue<string>() ?? fallbackId;
        if (!cachedPortraitPaths.TryGetValue(key, out string? spritePath))
        {
            try
            {
                var resolved = doc ?? CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"), key);
                string? portraitPath = resolved["portrait"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(portraitPath))
                {
                    spritePath = portraitPath;
                }
                else
                {
                    string idleId = resolved["idle_animation"]?.GetValue<string>() ?? "idle";
                    var anims = resolved["animations"]?.AsArray();
                    var idle = anims?.FirstOrDefault(a => a?["id"]?.GetValue<string>() == idleId) ?? anims?.FirstOrDefault();
                    spritePath = idle?["frames"]?[0]?["sprite"]?.GetValue<string>();
                }
            }
            catch { spritePath = null; }
            cachedPortraitPaths[key] = spritePath;
        }

        if (!string.IsNullOrWhiteSpace(spritePath) && IAPunkBattleArt.LoadPortrait(spritePath) is { } tex)
            return tex;
        string actor = player ? "player" : "enemy";
        return videoClips.GetValueOrDefault(actor + "_idle")?.FirstOrDefault();
    }

    private void UpdateCinemaHudData(){if(cinemaHudView is null||displayed is null)return;
        // Render and animation callbacks can deliver the contact after the input HUD tick.
        // Read the caption and the faces together from this same presentation snapshot.
        // RigFinished clears the shared presenter one frame before the queue advances.
        bool lastFrame = animationDone && activeStep?.Clash != null;
        if (ReferenceHudActive && !lastFrame)
        {
            cinemaHudView.ReferenceExchange = AwaitingDash ? 0 : SharedExchange?.Begin.Exchange ?? 0;
            cinemaHudView.ReferenceResult = !AwaitingDash && SharedExchange is { } exchange
                ? !SharedRevealed ? "ROLANDO" : exchange.Result.Actor switch
                {
                    "player" => "VENCEU",
                    "enemy" => "RIVAL",
                    _ => exchange.Rolls.Length == 2 ? "EMPATE" : "SEM PAR"
                }
                : stage == "Attack" ? "ATAQUE" : "CLASH";
        }
        CinemaCoinData[] Coins(DuelCoinView[] coins)=>coins.Select(c=>new CinemaCoinData(c.Id,c.Index,c.Heads,c.Value??c.Power,c.Destroyed,false)).ToArray();
        CinemaCoinData? Current(string actor,DuelCoinView[] coins){
            if (AwaitingDash) return null;
            if (lastFrame && ReferenceHudActive)
                return actor == "player" ? cinemaHudView.Data?.PlayerCoin : cinemaHudView.Data?.EnemyCoin;
            var roll=SharedExchange?.Rolls.FirstOrDefault(r=>r.Actor==actor);
            // No drum on the missing side of an unpaired exchange.
            if (ReferenceHudActive && SharedExchange is not null && roll is null) return null;
            var c=roll is null?coins.FirstOrDefault(c=>c.Id==hudLastCoin.GetValueOrDefault(actor))??coins.LastOrDefault(c=>c.Heads!=null):coins.FirstOrDefault(c=>c.Id==roll.CoinId);if(SharedExchange!=null&&roll!=null)return new(roll.CoinId,c?.Index??SharedExchange.Begin.Exchange,SharedRevealed?roll.Roll?.Heads:null,SharedRevealed?roll.Roll?.PowerAfter:null,c?.Destroyed??false,!SharedRevealed,SharedRevealed?roll.Roll?.Contribution??0:0);return c is null?null:new(c.Id,c.Index,c.Heads,c.Value??c.Power,c.Destroyed,false,hudCoinModifiers.GetValueOrDefault(actor));}
        CinemaCardData? Card(DuelSkill? skill, DuelCoinView[] coins, string actor)
        {
            if (skill is null) return null;
            return new(skill.Name, skill.Affinity, skill.BasePower, skill.CoinCount,
                hudCoinPowers.GetValueOrDefault(actor, skill.BasePower), Coins(coins), ResolveSkillThumbnailArt(actor, skill.Id))
            {
                SlotIndex = Math.Max(1, cinemaHud.Clash),
                Visual = ResolveCardVisualStyle(actor, skill.Id)
            };
        }
        DuelSkill? FallbackV2Skill(bool player)
        {
            if (!Busy || cinemaHud.Clash > 0 || displayed?.V2 is not { } v2) return null;
            var side = player ? v2.Player : v2.Enemy;
            string? selectedId = side.Selected.FirstOrDefault();
            var inst = selectedId is null ? null : side.Cards.FirstOrDefault(c => c.Id == selectedId);
            return inst is null ? null : catalog.Skill(inst.SkillId);
        }
        var pSkill = hudPlayerCard ?? FallbackV2Skill(true);
        var eSkill = hudEnemyCard ?? FallbackV2Skill(false);
        Vector2 Head(bool player){var b=(player?arenaPlacement.Player:arenaPlacement.Enemy).Bounds;return ArenaPoint(new((b.Left+b.Right)/2,b.Top));}
        cinemaHudView.Data = new(displayed.Player.Name, displayed.Enemy.Name,
            displayed.Player.Hp, displayed.Player.MaxHp, displayed.Enemy.Hp, displayed.Enemy.MaxHp,
            fighterStates[0].Text, fighterStates[1].Text, displayed.Round, Busy ? headline : Session.Phase,
            Card(pSkill, leftCoins, "player"),
            Card(eSkill, rightCoins, "enemy"),
            Head(true), Head(false),
            pSkill is null || cinemaHud.Clash == 0 ? null : Current("player", leftCoins),
            eSkill is null || cinemaHud.Clash == 0 ? null : Current("enemy", rightCoins))
        {
            CoinGold = SharedRevealed && double.IsFinite(coinPauseAt) ? 0 : resultAge / ResultSeconds,
            PanelRetreat = !damagePanelHidden ? 0 : victoryCueRemaining <= 0 ? 1 :
                Mathf.SmoothStep(.035f, VictoryHoldAge, cutInAge),
            CoinFeed = 1 - feedRemaining / FeedSeconds,
            CoinBreak = 1 - breakRemaining / BreakSeconds,
            PlayerSp = displayed.Player.Sp,
            EnemySp = displayed.Enemy.Sp,
            PlayerPortrait = ResolveFighterPortrait(true),
            EnemyPortrait = ResolveFighterPortrait(false)
        };
    }
}

public partial class CinemaActionSlot:Button {
    public static readonly List<string> DragLog=[];public Func<string>? Payload;public Action<string>? Accept;
    public bool SuppressDefaultDragPreview;
    public Action<string,Vector2>? DragStarted;
    public Action? DragEnded;
    private static void LogDrag(string entry){DragLog.Add(entry);if(DragLog.Count>64)DragLog.RemoveAt(0);}
    public override Variant _GetDragData(Vector2 at){LogDrag("get:"+Name);if(Disabled)return default;string data=Payload?.Invoke()??"";if(data.Length==0)return default;if(SuppressDefaultDragPreview)SetDragPreview(new Control{CustomMinimumSize=Vector2.One,MouseFilter=MouseFilterEnum.Ignore});else SetDragPreview(new Label{Text=Text.Length==0?"Carta":Text,Modulate=new Color("f5ce79")});DragStarted?.Invoke(data,GetGlobalRect().GetCenter());return data;}
    public override bool _CanDropData(Vector2 at,Variant data)=>!Disabled&&Accept!=null&&data.VariantType==Variant.Type.String&&(data.AsString().StartsWith("card:")||data.AsString().StartsWith("slot:"));
    public override void _DropData(Vector2 at,Variant data){LogDrag("drop:"+Name+":"+data.AsString());if(_CanDropData(at,data))Accept?.Invoke(data.AsString());DragEnded?.Invoke();}
    public override void _Notification(int what){if(what==NotificationDragEnd)DragEnded?.Invoke();}
}
