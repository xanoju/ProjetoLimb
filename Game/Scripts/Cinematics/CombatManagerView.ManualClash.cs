using Godot;
using Threadbound.Presentation;

public partial class CombatManagerView {
    private GridContainer manualGrid=null!;
    private float manualRate = 1;
    private string manualStage="Initial";private bool manualPaused;private float manualAge;private int manualExchange;
    private string queuedManualAction="";private Label? manualStatus;
    private readonly Dictionary<string,(SpinBox Input,Func<float> Read)> spatialFields=[];
    private void BuildManualClash(VBoxContainer parent){
        spatialFields.Clear();Label(parent,"CLASH POR ETAPAS · execute somente quando quiser",15);
        var grid=manualGrid=new GridContainer{Columns=4};parent.AddChild(grid);
        void Field(string label,Func<float> get,Action<float> set,float min,float max,float step=1){grid.AddChild(new Label{Text=label,SizeFlagsHorizontal=SizeFlags.ExpandFill});var spin=new SpinBox{Name="Spatial"+spatialFields.Count,MinValue=min,MaxValue=max,Step=step,Value=get(),CustomMinimumSize=new(108,28),SizeFlagsHorizontal=SizeFlags.ExpandFill};grid.AddChild(spin);spatialFields[label]=(spin,get);spin.ValueChanged+=value=>{if(loading)return;set((float)value);Changed();};}
        Field("Aliado inicial X",()=>Profile.Ally.X,v=>Profile.Ally.X=v,Profile.ArenaLeft+50,Profile.ArenaRight-50);Field("Aliado inicial Y",()=>Profile.Ally.Y,v=>Profile.Ally.Y=v,300,590);
        Field("Inimigo inicial X",()=>Profile.Enemy.X,v=>Profile.Enemy.X=v,Profile.ArenaLeft+50,Profile.ArenaRight-50);Field("Inimigo inicial Y",()=>Profile.Enemy.Y,v=>Profile.Enemy.Y=v,300,590);
        Field("Encontro X",()=>Profile.MeetingX,v=>Profile.MeetingX=v,Profile.ArenaLeft+150,Profile.ArenaRight-150);Field("Encontro Y",()=>Profile.MeetingY,v=>Profile.MeetingY=v,300,590);
        Field("Dash (px/s)",()=>Profile.DashSpeed,v=>Profile.DashSpeed=v,100,20000,50);Field("Separação no encontro",()=>Profile.Separation,v=>Profile.Separation=v,100,800);
        Field("Alcance máximo do dash",()=>Profile.ApproachDistance,v=>Profile.ApproachDistance=v,0,12000,10);
        Field("Dash mínimo (s)",()=>Profile.MinimumDashSeconds,v=>Profile.MinimumDashSeconds=v,0,3,.01f);
        Field("Golpe mínimo (s)",()=>Profile.MinimumAttackSeconds,v=>Profile.MinimumAttackSeconds=v,0,3,.01f);
        Field("Intervalo entre golpes (s)",()=>Profile.AttackGapSeconds,v=>Profile.AttackGapSeconds=v,0,3,.01f);
        Field("Preparação ×",()=>Profile.WindupSpeed,v=>Profile.WindupSpeed=v,.25f,4,.05f);
        Field("Ataque ×",()=>Profile.StrikeSpeed,v=>Profile.StrikeSpeed=v,.25f,4,.05f);
        Field("Contato / hit stop (s)",()=>Profile.HitstopSeconds,v=>Profile.HitstopSeconds=v,0,.3f,.01f);
        Field("Reação ×",()=>Profile.ReactionSpeed,v=>Profile.ReactionSpeed=v,.25f,4,.05f);
        Field("Recuperação ×",()=>Profile.RecoverySpeed,v=>Profile.RecoverySpeed=v,.25f,4,.05f);
        var pacing = new HFlowContainer(); parent.AddChild(pacing);
        void Pace(float dash,float attack,float gap){
            Profile.MinimumDashSeconds=dash; Profile.MinimumAttackSeconds=attack; Profile.AttackGapSeconds=gap;Profile.WindupSpeed=Profile.StrikeSpeed=Profile.ReactionSpeed=Profile.RecoverySpeed=1;Profile.HitstopSeconds=dash>0?.08f:0;
            SyncSpatialFields(); Changed();
        }
        Button(pacing,"Cinemático",()=>Pace(.35f,.55f,.22f));
        Button(pacing,"Rápido",()=>Pace(0,0,0));
        Label(parent,"Personalizado · edite os três tempos acima. A velocidade abaixo afeta somente a prévia.",13);
        var tools = new HFlowContainer();parent.AddChild(tools);
        var rate = new OptionButton();foreach(var speed in new[]{.25f,.5f,1f,2f})rate.AddItem(speed+"×");rate.Select(2);
        rate.ItemSelected+=i=>manualRate=new[]{.25f,.5f,1f,2f}[(int)i];tools.AddChild(rate);
        Button(tools,"Avançar 1/60 s",()=>{manualPaused=false;TickManualClash(1f/(60*manualRate));manualPaused=true;map.FreezePreview=true;SetManualCaption();});
        void ChooseCoin(bool ally){
            var spawn=ally?Profile.Ally:Profile.Enemy;
            var doc=CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),spawn.Character);
            var menu=new PopupMenu();AddChild(menu);
            var choices=new List<(int Skill,int Coin)>();var skills=doc["skills"]!.AsArray();
            for(int s=0;s<skills.Count;s++){var skill=skills[s]!;var coins=skill["coins"]!.AsArray();
                for(int c=0;c<coins.Count;c++){choices.Add((s,c));menu.AddItem($"{skill["name"]} · moeda {c+1} · {coins[c]!["victory"]??coins[c]!["heads"]} / {coins[c]!["destroyed"]??doc["idle_animation"]}");}}
            menu.IdPressed+=id=>{map.CoinChoices[spawn.Id]=choices[(int)id];InvalidateSharedPreview();SetManualCaption();};
            menu.PopupHide+=menu.QueueFree;menu.PopupCentered();
        }
        Button(tools,"Skill / moeda do aliado",()=>ChooseCoin(true));
        Button(tools,"Skill / moeda do inimigo",()=>ChooseCoin(false));
        var edit=new OptionButton{SizeFlagsHorizontal=SizeFlags.ExpandFill};edit.AddItem("Arrastar personagens");edit.AddItem("Arrastar encontro (cruz azul)");grid.AddChild(new Label{Text="Editar no mapa"});grid.AddChild(edit);edit.ItemSelected+=i=>{ResetManualPreview();managerTabs.CurrentTab=0;map.EditingMeeting=i==1;};
        var row=new HFlowContainer();parent.AddChild(row);Button(row,"1 · Posições iniciais",()=>{ResetManualPreview();managerTabs.CurrentTab=0;map.EditingMeeting=false;});Button(row,"2 · Testar dash",()=>OpenSharedCombatPreview(true));Button(row,"3 · Próxima troca",()=>OpenSharedCombatPreview());
        var more=new HFlowContainer();parent.AddChild(more);Button(more,"Pausar / continuar",()=>{manualPaused=!manualPaused;map.FreezePreview=manualPaused;});Button(more,"Retornar",()=>{hudPlaying=false;demoTime=-1;manualStage="Return";manualAge=0;manualPaused=false;hudDemo.Exit(false);});Button(more,"Parar / reiniciar",ResetManualPreview);Label(more,"Escolha as faces e acompanhe os resultados na prévia do duelo.",13);
        manualStatus=new Label{Text="Parado · ajuste posições e dash. Cada comando executa só uma etapa.",AutowrapMode=TextServer.AutowrapMode.WordSmart};parent.AddChild(manualStatus);
    }
    private void ResetManualPreview(){
        hudPlaying=false;hudTimelineMode=false;demoTime=-1;manualStage="Initial";manualPaused=false;manualAge=0;manualExchange=0;queuedManualAction="";hudDemo.Reset();preview.Reset();
        if(map!=null){map.Playing=false;map.PlayAttacks=false;map.FreezePreview=false;map.LoopActions=false;map.PreviewSeconds=0;map.HudWinner="";map.HudOutcome="tie";map.ResetTracking();map.QueueRedraw();}
        SetManualCaption();
    }
    private void SyncSpatialFields(){bool wasLoading=loading;loading=true;foreach(var (_,field) in spatialFields)if(Math.Abs(field.Input.Value-field.Read())>.001)field.Input.Value=field.Read();loading=wasLoading;}
    private void StartManualDash(string after=""){
        if(!Profile.Enabled)throw new InvalidOperationException("Ative a cinematografia na aba Mapa para testar o dash.");Profile.Validate();CombatActorVisuals.ValidateEncounter(Profile);managerTabs.CurrentTab=4;ResetManualPreview();preview.Configure(Profile);map.HudEditing=true;map.Playing=true;map.PlayAttacks=false;hudDemo.Enter(1);hudDemo.BeginClash(1,H);manualStage="Dash";queuedManualAction=after;SetManualCaption();
    }
    private void RunHudSampleAction(string outcome){
        if(manualStage is "Initial" or "Return"){StartManualDash(outcome);return;}
        if(manualStage=="Dash"){queuedManualAction=outcome;return;}
        hudPlaying=false;hudTimelineMode=false;demoTime=-1;manualPaused=false;map.FreezePreview=false;manualStage="Action";manualAge=0;manualExchange++;map.PreviewSeconds=0;map.Playing=true;map.PlayAttacks=true;map.LoopActions=false;hudPreviewOutcome=outcome;map.HudOutcome=outcome;map.HudWinner=outcome is "player" or "enemy"?outcome:"";hudDemo.Impact();if(map.HudWinner.Length>0){hudDemo.Winner(map.HudWinner);hudDemo.Damage(outcome=="player"?"enemy":"player",14);}else hudDemo.Compare();SetManualCaption();UpdateHudPacket();
    }
    private void TickManualClash(float dt){
        if(manualPaused)return;
        if(manualStage=="Initial")return;
        dt*=manualRate;manualAge+=dt;hudDemo.Tick(dt,H);
        if(manualStage=="Dash"){
            preview.Tick(dt,true,true);map.PreviewSeconds+=dt;
            if(preview.Phase=="Combat"){manualStage="Ready";map.PlayAttacks=false;if(queuedManualAction.Length>0){string next=queuedManualAction;queuedManualAction="";RunHudSampleAction(next);}}
        }else if(manualStage=="Action"){
            preview.Tick(dt,true,true);map.PreviewSeconds+=dt;
            if(manualAge>=map.ActionSeconds){manualStage="Ready";map.PlayAttacks=false;}
        }else if(manualStage=="Ready"){map.PreviewSeconds+=dt;
        }else if(manualStage=="Return"){
            preview.Tick(dt,false,false);map.PreviewSeconds+=dt;map.PlayAttacks=false;
            if(preview.Phase=="Normal"&&hudDemo.Mode=="Planning")ResetManualPreview();
        }
        SetManualCaption();
    }
    private void SetManualCaption(){if(manualStatus==null)return;manualStatus.Text=manualStage switch{"Initial"=>"PARADO · posições iniciais. Arraste no mapa ou edite os números.","Dash"=>$"DASH · {Profile.DashSpeed:0} px/s · {preview.DashProgress:P0} · sem ataques", "Action"=>$"TROCA {manualExchange:00} · uma ação, sem repetição", "Return"=>"RETORNO · voltando às posições configuradas",_=>manualExchange==0?"DASH CONCLUÍDO · aguardando sua primeira troca.":$"AGUARDANDO · troca {manualExchange:00} concluída. Clique em Próxima troca."};if(manualPaused)manualStatus.Text="PAUSADO · "+manualStatus.Text;}
}
