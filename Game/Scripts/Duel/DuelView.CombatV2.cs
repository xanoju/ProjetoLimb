using Godot;
using Threadbound.Core.Duel;
using System.Text.Json;

public partial class DuelView {
    private PanelContainer? v2PassivePanel;private VBoxContainer? v2PassiveList;private string v2PassiveSignature="";private string v2ClashSummary="";private readonly Dictionary<string,Texture2D?> v2PassiveIcons=new();
    private Texture2D? LoadV2PassiveIcon(string path){
        if(string.IsNullOrWhiteSpace(path))return null;
        if(v2PassiveIcons.TryGetValue(path,out var cached))return cached;
        string full=path.StartsWith("res://")?ProjectSettings.GlobalizePath(path):path;
        Texture2D? tex=null;
        if(File.Exists(full)){
            var img=Image.LoadFromFile(full);
            if(img is not null&&!img.IsEmpty()){
                int maxDim=Math.Max(img.GetWidth(),img.GetHeight());
                if(maxDim>40){double scale=40.0/maxDim;img.Resize(Math.Max(1,(int)Math.Round(img.GetWidth()*scale)),Math.Max(1,(int)Math.Round(img.GetHeight()*scale)),Image.Interpolation.Bilinear);}
                tex=ImageTexture.CreateFromImage(img);
            }
        }
        if(tex is null&&ResourceLoader.Exists(path))tex=GD.Load<Texture2D>(path);
        return v2PassiveIcons[path]=tex;
    }
    private CardInstanceView[] V2Hand()=>displayed?.V2?.Player.Cards.Where(c=>c.State is CardZone.HAND or CardZone.SELECTED or CardZone.RESOLVING).Take(6).ToArray()??[];
    private DuelSkill? CurrentV2Skill()=>activeStep?.Coin is{} c&&c.Actor=="player"?catalog.Skill(c.Skill):Selected>=0&&Selected<V2Hand().Length?catalog.Skill(V2Hand()[Selected].SkillId):null;
    private void BuildV2PassiveColumn(HBoxContainer row){
        v2PassivePanel=new PanelContainer{Name="V2PassiveColumn",CustomMinimumSize=new(190,0)};row.AddChild(v2PassivePanel);var scroll=new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};v2PassivePanel.AddChild(scroll);v2PassiveList=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};scroll.AddChild(v2PassiveList);
    }
    private void UpdateV2Controls(){
        specialButton.Hide();hudPageButton?.Hide();bool ended=!Busy&&Session.Phase!="Planning";confirm.Visible=!ended;retry.Visible=ended;retry.Text=IsDirectorTest?"VOLTAR AO DIRECTOR":IsCampaignEncounter?"VOLTAR À EXPEDIÇÃO":"NOVO DUELO";confirm.Disabled=Busy;
        confirm.Text=Busy?"RESOLVENDO CARTAS…":$"ESPAÇO · RESOLVER {Session.PlayerV2.Selected.Count}/{Session.ActionLimit}";
        var hand=V2Hand();for(int i=0;i<cardButtons.Count;i++){cardButtons[i].Visible=i<hand.Length;cardButtons[i].Disabled=Busy||ended||!Session.Player.CanAct(Session.Round);}
        journalButton.Disabled=Busy;ExistingButton("DirectorLab").Disabled=true;ExistingButton("DirectorLab").TooltipText="Fixtures antigas pertencem ao modo --legacy-duel. V2 usa o RNG controlado do Core.";
    }
    private void SelectV2(int index)
    {
        if (!PlanningInputReady || !Session.Player.CanAct(Session.Round) || GetViewport().GuiIsDragging()) return;
        var hand = V2Hand();
        if (index < 0 || index >= hand.Length) return;
        armedHand = -1;
        var card = hand[index];
        var ids = Session.PlayerV2.Selected.ToList();
        int prevSlot = Array.IndexOf(slotCards, card.Id);
        bool removed = ids.Remove(card.Id);
        if (!removed)
        {
            if (ids.Count >= Session.ActionLimit)
            {
                notice = $"Limite de {Session.ActionLimit} cartas nesta rodada.";
                return;
            }
            ids.Add(card.Id);
            armedHand = index;
        }
        Session.SelectCards("player", ids);
        Selected = removed ? -1 : index;
        displayed = Session.Snapshot();
        notice = "";
        UpdateControls();
        int animSlot = removed ? Math.Max(0, prevSlot) : ids.Count - 1;
        TriggerReferenceSlotSnap(animSlot, "card:" + card.Id, isRemoval: removed);
    }
    private void UpdateV2Hud(){
        var v=displayed.V2!;var hand=V2Hand();Put(hudRound,$"RODADA {displayed.Round:00} · {v.ActionLimit} AÇÕES");Put(hudPhase,Busy?$"CLASH {v.CurrentClash} · RESOLUÇÃO":$"{v.Player.Selected.Length}/{v.ActionLimit} CARTAS SELECIONADAS");
        string Summary(FighterV2View f)=>string.Join(" → ",f.Selected.Select((id,i)=>$"{i+1}. {catalog.Skill(f.Cards.Single(c=>c.Id==id).SkillId).Name}"));
        string playerSummary=Summary(v.Player),enemySummary=Summary(v.Enemy);
        Put(hudPlayerSkill,Busy?"V2 · MOEDAS CORRESPONDENTES":playerSummary.Length>0?playerSummary:"SELECIONE ATÉ "+v.ActionLimit+" CARTAS · TECLAS 1–6");if(hudPlayerSkill.TooltipText!=playerSummary)hudPlayerSkill.TooltipText=playerSummary;string nextIntent="INIMIGO · "+enemySummary;if(intentInfo.Text!=nextIntent)intentInfo.Text=nextIntent;if(hudEnemyIntentTooltipSource!=enemySummary){hudEnemyIntentTooltipSource=enemySummary;intentInfo.TooltipText=ReferenceHudActive?"":HudTooltip(enemySummary);}
        string ActivePassiveTitle(){if(activeStep?.Clip!="@passive")return "";var list=activeStep.Actor=="player"?v.Player.Passives:v.Enemy.Passives;return list.FirstOrDefault(p=>p.Id==activeStep.Skill)?.Name??activeStep.Skill;}
        Put(clashBadge,SharedExchange is{} block?$"CLASH {block.Begin.CardIndex} · MOEDA {block.Begin.Exchange} · "+(SharedRevealed?$"{block.Result.PlayerPower} × {block.Result.EnemyPower}":"MOEDAS GIRANDO"):Busy&&activeStep?.Clip=="@passive"?"PASSIVA · "+ActivePassiveTitle():Busy&&stage=="Attack"?v2ClashSummary+" · GOLPE "+activeStep?.Coin?.OriginalIndex:"");
        Put(hudLog,shownDamage is{} damage&&stage=="Attack"?$"IMPACTO −{damage.HpLost} HP · Poder {damage.AttackPower}":notice.Length>0?notice:Busy?headline:$"Mão {hand.Length}/5 (+1 passiva) · Compra {v.Player.Cards.Count(c=>c.State==CardZone.DRAW_PILE)} · Cemitério {v.Player.Cards.Count(c=>c.State==CardZone.DISCARD_PILE)}");if(hudLog.TooltipText!=detail)hudLog.TooltipText=detail;
        hudPageButton.Hide();
        for(int i=0;i<cardButtons.Count;i++){cardButtons[i].Visible=i<hand.Length;cardButtons[i].Disabled=Busy||Session.Phase!="Planning"||!Session.Player.CanAct(Session.Round);if(i>=hand.Length)continue;var card=hand[i];var s=catalog.Skill(card.SkillId);var view=hudCardViews[i];bool selected=v.Player.Selected.Contains(card.Id);int order=Array.IndexOf(v.Player.Selected,card.Id)+1;Put(view.Name,$"{i+1} {(selected?$"[{order}] ":"")}{s.Name}");Put(view.Power,$"BASE {s.BasePower} · {s.CoinCount} MOEDAS · H{(s.HeadsModifier??s.CoinPower):+0;-0;0} T{s.TailsModifier:+0;-0;0}");Put(view.Description,s.Description);Put(view.Tags,$"{s.Physical} · {s.Affinity}"+(s.Retain?" · RETÉM":""));view.Description.Visible=!Busy&&cinema.Profile.Hud.CardScale>.85;view.Tags.Visible=cinema.Profile.Hud.SecondaryVisible;var nextInk=selected?ThreadboundDuelTheme.Gold:ThreadboundDuelTheme.Dim;if(view.Icon.Kind!=s.Icon||view.Icon.Ink!=nextInk){view.Icon.Kind=s.Icon;view.Icon.Ink=nextInk;view.Icon.QueueRedraw();}cardButtons[i].Modulate=new Color(1,1,1,Busy?.6f:1);string style=$"v2/{selected}/{cinema.Profile.Hud.PanelOpacity}";if(!ReferenceHudActive&&hudCardStyles[i]!=style){hudCardStyles[i]=style;cardButtons[i].AddThemeStyleboxOverride("normal",IAPunkTheme.Frame(selected ? IAPunkTile.Selected : IAPunkTile.Card, 14, 12, new Color(1, 1, 1, cinema.Profile.Hud.PanelOpacity)));}if(ReferenceHudActive){if(cardButtons[i].TooltipText.Length>0)cardButtons[i].TooltipText="";}else{string rawTip=$"{s.Name}\nInstância {card.Id}\n{s.Description}\nPoder base {s.BasePower} · Cada moeda: base + CARA {(s.HeadsModifier??s.CoinPower):+0;-0;0} / COROA {s.TailsModifier:+0;-0;0}.\n{(s.Retain?"Retida no fim da rodada.":"Descartada no fim da rodada.")}";if(i>=hudCardTooltips.Length||hudCardTooltips[i]!=rawTip){if(i<hudCardTooltips.Length)hudCardTooltips[i]=rawTip;cardButtons[i].TooltipText=HudTooltip(rawTip);}}}
        if(v2PassivePanel is null||v2PassiveList is null)return;v2PassivePanel.CustomMinimumSize=new(190*hudUnit,0);
        var sigSb=new System.Text.StringBuilder(128).Append(Busy).Append('|').Append(hand.Length);foreach(var p in v.Player.Passives)sigSb.Append('|').Append(p.Id).Append(':').Append(p.Progress).Append('/').Append(p.State);foreach(var p in v.Enemy.Passives)sigSb.Append('|').Append(p.Id).Append(':').Append(p.Progress).Append('/').Append(p.State);foreach(var c in v.Player.Cards)if(c.State==CardZone.AVAILABLE)sigSb.Append('|').Append(c.Id);string signature=sigSb.ToString();if(signature==v2PassiveSignature)return;v2PassiveSignature=signature;
        foreach(var n in v2PassiveList.GetChildren()){v2PassiveList.RemoveChild(n);n.QueueFree();}
        v2PassiveList.AddChild(HudLabel("PASSIVAS · V2",14,true));
        foreach(var pair in new[]{("player",v.Player),("enemy",v.Enemy)}){
            v2PassiveList.AddChild(HudLabel(pair.Item1=="player"?displayed.Player.Name:displayed.Enemy.Name,12,true));
            foreach(var p in pair.Item2.Passives){string actor=pair.Item1,id=p.Id;var b=new Button{ThemeTypeVariation=ThreadboundDuelTheme.PassiveBadge,Text=$"◇ {p.Name}\n{p.Progress}/{p.Goal} · "+(p.State=="AVAILABLE"?"DISPONÍVEL":p.State=="ACTIVATED"?"ATIVADA":"BLOQUEADA"),CustomMinimumSize=new(0,62*hudUnit),ClipText=true,TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis,Disabled=Busy||actor!="player"||!p.Manual||p.State!="AVAILABLE",TooltipText=HudTooltip(p.Name+"\n"+p.Description+"\n"+(p.Manual?"Clique para ativar quando disponível.":"Ativação automática."))};if(LoadV2PassiveIcon(p.Icon) is{} iconTex)b.Icon=iconTex;b.Pressed+=()=>{try{Session.ActivatePassive(actor,id);displayed=Session.Snapshot();UpdateControls();}catch(Exception e){notice=e.Message;}};v2PassiveList.AddChild(b);}
        }
        foreach(var c in v.Player.Cards.Where(c=>c.State==CardZone.AVAILABLE)){string id=c.Id;var b=new Button{Text="+ MÃO · "+catalog.Skill(c.SkillId).Name,ClipText=true,Disabled=Busy||hand.Length>=6,TooltipText="Recompensa guardada. Pode ocupar o sexto espaço exclusivo de recompensa."};b.Pressed+=()=>{Session.TakeAvailableCard("player",id);displayed=Session.Snapshot();UpdateControls();};v2PassiveList.AddChild(b);}
    }
    private void OpenV2Journal(){journalText.Text="THREADBOUND COMBAT ENGINE V2\nCada moeda = base + modificador da face. Empates preservam ambas; não relançam.\nSoma final das sobreviventes. Vencedor golpeia com as mesmas faces, uma ação por sobrevivente.\nMão até 5; ações por rodada: 1,2,3,4,4…; seleções dos dois lados antes de resolver.\n\n"+string.Join("\n",presented.Select(e=>$"#{e.Sequence} R{e.State.Round} → carta {e.CardIndex} ({e.CardInstanceId}) → {e.Kind} → troca {e.Exchange} → {e.CoinId} {(e.Roll is{} r?$"{(r.Heads?"CARA":"COROA")}={r.PowerAfter}":"")} {(e.Damage is{} d?$"dano {d.HpLost}, HP {e.State.Player.Hp}/{e.State.Enemy.Hp}":"")} · {e.Text}"));journalPanel.Show();}
    private string V2ProgressPath(string actor){string id=(actor=="player"?PlayerCharacterId:EnemyCharacterId)??"default";return System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://CombatProgression"),actor+"-"+id+".json");}
    private bool V2AuditRun=>IsToolPreview||OS.GetCmdlineUserArgs().Any(a=>a.StartsWith("--")&&!a.Contains('=')&&a.EndsWith("-audit"));
    private Dictionary<string,PassiveSavedState>? ReadV2Progress(string actor){if(catalog.Policy!="threadbound-v2"||V2AuditRun)return null;try{var path=V2ProgressPath(actor);return File.Exists(path)?JsonSerializer.Deserialize<Dictionary<string,PassiveSavedState>>(File.ReadAllText(path),DuelCatalog.Json):null;}catch(Exception e){GD.PushWarning("Progresso V2: "+e.Message);return null;}}
    private void SaveV2Progress(){if(!Session.IsV2||V2AuditRun||IsCampaignEncounter||PracticeSelection is not null)return;foreach(string actor in new[]{"player","enemy"}){var state=Session.ExportPassiveProgress(actor);if(state.Count==0)continue;try{string path=V2ProgressPath(actor);Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);if(File.Exists(path))File.Copy(path,path+"."+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff")+".bak",false);string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(state,DuelCatalog.Json));File.Move(temp,path,true);}catch(Exception e){notice="Progresso V2 não salvo: "+e.Message;}}}

}
