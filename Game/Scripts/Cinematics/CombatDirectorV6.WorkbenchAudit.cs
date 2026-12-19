using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CombatDirectorV6
{
    public async void RunUiWorkbenchAudit(string directory)
    {
        var checks=new List<string>();
        void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);checks.Add(text);GD.Print("DIRECTOR_UI_CHECK "+text);}
        Button Named(string id)=>AuthoringUiEvidence.Walk(this).OfType<Button>().Single(b=>b.Name==id);
        Task Click(string id)=>AuthoringUiEvidence.Click(this,Named(id));Task Settle()=>AuthoringUiEvidence.Settle(this);
        try
        {
            Check(auditRoot==directory&&uiEvidenceLibrary is not null,"Ficha e preferências de teste isoladas");
            Check(!characterMode&&!playing&&!duel.Busy,"Director abre diretamente no modo Efeitos de Cena / Encontro parado");
            Check(IsInstanceValid(combatStatusStrip)&&combatStatusStrip.IsVisibleInTree()&&combatStatusStrip.Snapshot is not null,"Faixa ao vivo de ações e moedas visível no Director");
            Check(AuthoringUiEvidence.Walk(this).OfType<Button>().All(b=>b.Name!="CDModeCharacter"),"Aba de animações da ficha removida do Director");
            foreach(var size in new[]{new Vector2I(1366,768),new Vector2I(1920,1080),new Vector2I(2560,1440),new Vector2I(3840,2160)})
            {
                GetWindow().Size=size;await Settle();var issues=AuthoringUiEvidence.LayoutIssues(this);Check(issues.Count==0,"Efeitos de cena dentro da janela "+size+": "+string.Join(", ",issues));
                await AuthoringUiEvidence.Capture(this,directory,$"efeitos-{size.X}x{size.Y}");
            }
            GetWindow().Size=new(1920,1080);await Settle();
            var divider=AuthoringUiEvidence.Walk(this).OfType<HSplitContainer>().Single(s=>s.Name=="V6MainSplit");float beforeWidth=directorLibraryPanel!.Size.X;
            await AuthoringUiEvidence.DragDivider(this,divider,80);Check(directorLibraryPanel.Size.X>beforeWidth+10,"Divisor lateral arrastado pelo mouse em 4K");
            await Click("CDToggleLibrary");Check(!directorLibraryPanel!.Visible,"Recolher biblioteca");await Click("CDToggleLibrary");
            await Click("CDToggleProperties");Check(!directorInspectorPanel!.Visible,"Recolher inspetor");await Click("CDToggleProperties");
            await Click("CDToggleTimeline");Check(!directorTimelinePanel!.Visible,"Recolher timeline");await Click("CDToggleTimeline");
            var selector=GetNode<OptionButton>(inspector.GetPath()+"/V6PropertyCategory");
            Check(selector.Selected==0&&selector.GetItemText(0)=="Efeitos e impacto","Inspetor abre diretamente em Efeitos e impacto");
            foreach(int page in Enumerable.Range(0,5)){selector.Select(page);selector.EmitSignal(OptionButton.SignalName.ItemSelected,(long)page);await Settle();Check(inspectorPage==page,"Categoria de propriedades "+page);}
            selector.Select(0);selector.EmitSignal(OptionButton.SignalName.ItemSelected,0L);await Settle();
            var flashSpin=AuthoringUiEvidence.Walk(inspector).OfType<SpinBox>().First();
            double beforeFlash=Profile.Flash;int undoBefore=undo.Count;
            await AuthoringUiEvidence.Number(this,flashSpin,0.65);
            Check(Math.Abs(Profile.Flash-0.65)<.01&&undo.Count==undoBefore+1,"Efeito de cena (Flash) editado e registrado no Undo");
            await Click("V6Undo");Check(Math.Abs(Profile.Flash-beforeFlash)<.01,"Undo restaurou efeito de cena");
            await Click("V6Redo");Check(Math.Abs(Profile.Flash-0.65)<.01,"Redo reaplicou efeito de cena");
            await Click("V6Save");Check(Serialize()==saved,"Preset salvo com efeitos de cena");

            float avgW=duel.ToolAverageSpriteWidth();
            Check(avgW>=60f&&avgW<=450f,$"Largura média dos sprites calculada ({avgW:0.0} px)");
            var markButtons=AuthoringUiEvidence.Walk(left).OfType<Button>().Where(b=>b.Name.ToString().StartsWith("V6Slot_")).ToArray();
            Check(markButtons.Length==11,"Exatamente 11 marcos (-5 a +5) exibidos no posicionamento");
            float origAllyX=Profile.Ally.X;
            await Click("V6Slot_m2");
            float expectedSlotX=Math.Clamp(Profile.MeetingX-2f*avgW,Profile.ArenaLeft+50,Profile.ArenaRight-50);
            Check(MathF.Abs(Profile.Ally.X-expectedSlotX)<1.5f,"Marco -2 posicionou o aliado a 2x largura média do centro +0");
            Edit(()=>Profile.Ally.X=origAllyX);await Settle();

            EnsurePhaseSchedule();
            Check(cachedPhases.Count>=3&&phasePicker.ItemCount==cachedPhases.Count,$"Combate dividido em fases ({cachedPhases.Count} fases carregadas)");
            phasePicker.Select(1);phasePicker.EmitSignal(OptionButton.SignalName.ItemSelected,1L);await Settle();
            Check(duel.PreviewTime>0.01,"Selecionar fase avançou o combate pausado para a fase");

            var clash1Phase=cachedPhases.First(p=>p.Id=="clash_1");
            double clash1CheckT=Math.Min(cachedPreviewDuration,clash1Phase.Time+0.68);
            eventScrubber.Value=clash1CheckT;await Settle();await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);await Settle();
            var snap1=combatStatusStrip.Snapshot??throw new InvalidOperationException("Snapshot de moedas nulo no Clash 1");
            Check(snap1.OutcomeCode=="PLAYER_WIN"&&snap1.Player.Coins.Length==2&&snap1.Enemy.Coins.Length==3,$"Interface de moedas no Clash 1 exibe vencedor ({snap1.OutcomeBadge}) e contagens 2x3");
            await AuthoringUiEvidence.Capture(this,directory,"clash1-coins-hud");

            var clash3Phase=cachedPhases.First(p=>p.Id=="clash_3");
            bool foundClash3Defense=false;
            DuelView.ToolLiveCombatSnapshot? snap3Found=null;
            double clash3FoundTime=0;
            for(double ct=clash3Phase.Time;ct<=Math.Min(cachedPreviewDuration,clash3Phase.Time+1.10);ct+=1.0/60.0)
            {
                JumpToScrubTime(ct);
                var s3=duel.GetToolLiveCombatSnapshot();
                if(s3.OutcomeCode=="UNPAIRED_ENEMY"&&s3.Enemy.ActionTag=="ATAQUE · COLISÃO"&&s3.Player.ActionTag=="DEFESA"&&s3.Player.ClipKey.Contains("defense",StringComparison.OrdinalIgnoreCase))
                {
                    foundClash3Defense=true;
                    snap3Found=s3;
                    clash3FoundTime=duel.PreviewTime;
                    break;
                }
            }
            Check(foundClash3Defense,$"Clash 3 (sem par) acionou DEFESA no Replicant durante a colisão da Inimiga (quadro ~{Math.Round(clash3FoundTime*60)}, clip={snap3Found?.Player.ClipKey})");
            Check(snap3Found is not null&&snap3Found.Player.RulerSlot is >= -1.6f and <= -0.3f&&MathF.Abs(snap3Found.Enemy.RulerSlot)<=0.6f,$"Marcos no Clash 3 corretos: Aliado={snap3Found?.Player.RulerSlot:0.0} (em -1), Inimigo={snap3Found?.Enemy.RulerSlot:0.0} (em +0)");
            await Settle();await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);await Settle();
            await AuthoringUiEvidence.Capture(this,directory,"clash3-unpaired-defense-hud");

            double scrubTarget=Math.Clamp(cachedPreviewDuration*0.55,0.1,cachedPreviewDuration);
            eventScrubber.Value=scrubTarget;await Settle();await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);await Settle();
            Check(Math.Abs(duel.PreviewTime-scrubTarget)<0.05,"Scrubber rolou o combate até o instante selecionado");
            Check((duel.ClashChoreographyDirector?.VfxSpawnCount??0)==0,"Nenhum VFX procedural automático de colisão instanciado (apenas VFX manuais por frame)");
            var activeSprite=duel.ResolveEditableSpriteAtTime("player");
            Check(activeSprite is not null&&activeSprite.AnimationId.Length>0,"Sprite ativo resolvido no instante pausado");
            await AuthoringUiEvidence.Capture(this,directory,"arena-marks-and-phases");

            var actorRect=duel.ToolActorBounds(true);
            selectedActor="player";overlay.Selected="player";overlay.QueueRedraw();await Settle();
            var clickPoint=overlay.GetGlobalTransformWithCanvas()*new Vector2((actorRect.Position.X+actorRect.Size.X*0.5f)*overlay.Size.X/Math.Max(1f,duel.Size.X),(actorRect.Position.Y+actorRect.Size.Y*0.5f)*overlay.Size.Y/Math.Max(1f,duel.Size.Y));
            GetViewport().PushInput(new InputEventMouseMotion{Position=clickPoint,GlobalPosition=clickPoint},true);
            GetViewport().PushInput(new InputEventMouseButton{Position=clickPoint,GlobalPosition=clickPoint,ButtonIndex=MouseButton.Left,Pressed=true},true);
            await Settle();
            GetViewport().PushInput(new InputEventMouseButton{Position=clickPoint,GlobalPosition=clickPoint,ButtonIndex=MouseButton.Left,Pressed=false},true);
            await Settle();
            Check(IsInstanceValid(inlineSpriteStudio)&&inlineSpriteStudio!.InitialCharacterId==activeSprite!.CharacterId,"Clicar no personagem na arena abriu o modal de edição do sprite ativo");
            var cancelBtn=AuthoringUiEvidence.Walk(inlineSpriteStudio!).OfType<Button>().Single(b=>b.Name=="CEModalCancel");
            var doneBtn=AuthoringUiEvidence.Walk(inlineSpriteStudio!).OfType<Button>().Single(b=>b.Name=="CEModalDone");
            Check(cancelBtn.IsVisibleInTree()&&doneBtn.IsVisibleInTree(),"Modal exibe botões Cancelar e Concluir");
            await AuthoringUiEvidence.Capture(this,directory,"inline-sprite-modal-open");

            string diskPath=CharacterLibrary.PathFor(Root,activeSprite!.CharacterId);
            string beforeDiskJson=File.ReadAllText(diskPath);
            var durSpin=AuthoringUiEvidence.Walk(inlineSpriteStudio!).OfType<SpinBox>().Single(s=>s.Name=="CEModalFrameDuration");
            int origDur=(int)durSpin.Value;
            await AuthoringUiEvidence.Number(this,durSpin,origDur+25);
            await AuthoringUiEvidence.Click(this,cancelBtn);await Settle();
            Check(!IsInstanceValid(inlineSpriteStudio),"Botão Cancelar fechou o modal");
            Check(File.ReadAllText(diskPath)==beforeDiskJson,"Cancelar preservou a ficha original sem salvar");

            GetViewport().PushInput(new InputEventMouseButton{Position=clickPoint,GlobalPosition=clickPoint,ButtonIndex=MouseButton.Left,Pressed=true},true);
            await Settle();
            GetViewport().PushInput(new InputEventMouseButton{Position=clickPoint,GlobalPosition=clickPoint,ButtonIndex=MouseButton.Left,Pressed=false},true);
            await Settle();
            Check(IsInstanceValid(inlineSpriteStudio),"Reabriu modal de sprite ao clicar novamente no personagem");
            var durSpin2=AuthoringUiEvidence.Walk(inlineSpriteStudio!).OfType<SpinBox>().Single(s=>s.Name=="CEModalFrameDuration");
            var doneBtn2=AuthoringUiEvidence.Walk(inlineSpriteStudio!).OfType<Button>().Single(b=>b.Name=="CEModalDone");
            await AuthoringUiEvidence.Number(this,durSpin2,origDur+30);
            await AuthoringUiEvidence.Click(this,doneBtn2);await Settle();
            Check(!IsInstanceValid(inlineSpriteStudio),"Botão Concluir fechou o modal");
            Check(File.ReadAllText(diskPath)!=beforeDiskJson,"Concluir salvou a alteração do sprite na ficha em disco");

            File.WriteAllText(Path.Combine(directory,"results.json"),new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(c=>(JsonNode?)JsonValue.Create(c)).ToArray()),["library"]=Root}.ToJsonString(CharacterLibrary.Pretty));GD.Print("DIRECTOR_UI_AUDIT_PASS "+checks.Count);GetTree().Quit();
        }
        catch(Exception e){File.WriteAllText(Path.Combine(directory,"failure.txt"),e.ToString());await AuthoringUiEvidence.Capture(this,directory,"failure");GD.PushError(e.ToString());GetTree().Quit(2);}
    }
}
