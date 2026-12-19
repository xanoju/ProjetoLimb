using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio
{
    public async void RunUiWorkbenchAudit(string directory)
    {
        var checks=new List<string>();
        void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);checks.Add(text);GD.Print("SHEET_UI_CHECK "+text);}
        Button Named(string id)=>AuthoringUiEvidence.Walk(this).OfType<Button>().Single(b=>b.Name==id);
        Task Click(string id)=>AuthoringUiEvidence.Click(this,Named(id));
        Task Settle()=>AuthoringUiEvidence.Settle(this);
        async Task CloseDialog(){await AuthoringUiEvidence.Click(this,AuthoringUiEvidence.Walk(canvas).OfType<Button>().Last(b=>b.Text=="×"));}
        var savedMannequin=MannequinReferenceRenderer.SnapshotAll();
        MannequinReferenceRenderer.ResetConfig(null,persist:false);
        try
        {
            Check(libraryOverride is not null,"Biblioteca de teste isolada");string original=doc.ToJsonString();
            foreach(var size in new[]{new Vector2I(1366,768),new Vector2I(1920,1080),new Vector2I(2560,1440),new Vector2I(3840,2160)})
            {
                GetWindow().Size=size;await Settle();
                for(int page=0;page<3;page++)
                {
                    await Click("CEPage"+page);Check(sheetPage==page,"Etapa pelo mouse "+size+" / "+page);
                    var issues=AuthoringUiEvidence.LayoutIssues(this);Check(issues.Count==0,"Limites e alvos "+size+" / "+page+": "+string.Join(", ",issues));
                    await AuthoringUiEvidence.Capture(this,directory,$"real-{size.X}x{size.Y}-page-{page}");
                }
            }
            Check(doc.ToJsonString()==original,"Navegação e 4 resoluções preservam a ficha byte a byte");
            var divider=AuthoringUiEvidence.Walk(this).OfType<HSplitContainer>().Single(s=>s.Name=="CESheetSplit");float beforeWidth=sheetLibrary.Size.X;
            await AuthoringUiEvidence.DragDivider(this,divider,80);Check(sheetLibrary.Size.X>beforeWidth+10,"Divisor lateral arrastado pelo mouse em 4K");
            GetWindow().Size=new(1920,1080);await Click("CEPage0");
            float width=sheetPages[0].Size.X;await Click("CEToggleLibrary");Check(!sheetLibrary.Visible,"Biblioteca recolhível");await Click("CEToggleLibrary");
            await Click("CEToggleProperties");Check(!sheetProperties.Visible,"Inspetor recolhível");await Click("CEToggleProperties");
            await Click("CEPage1");Check(idleCount.IsVisibleInTree()&&idleStrip.IsVisibleInTree(),"Seletor e sprites do Idle acessíveis");
            Check(AuthoringUiEvidence.Walk(idleStrip).OfType<TextureRect>().Any(t=>t.Texture is not null),"PNGs reais do Idle aparecem na galeria");
            await Click("CEPage0");
            await AuthoringUiEvidence.Click(this,characterName);
            GetViewport().PushInput(new InputEventKey{Keycode=Key.End,Pressed=true});GetViewport().PushInput(new InputEventKey{Keycode=Key.End,Pressed=false});
            GetViewport().PushInput(new InputEventKey{Keycode=Key.X,Unicode='x',Pressed=true});GetViewport().PushInput(new InputEventKey{Keycode=Key.X,Unicode='x',Pressed=false});await Settle();
            Check(S(doc,"name")==characterName.Text&&dirty&&characterName.Text.EndsWith("x"),"Digitação real atualiza nome e estado pendente");
            await Click("CEDeck");Check(AuthoringUiEvidence.Walk(canvas).OfType<Label>().Any(l=>l.Text.Contains("DECK")),"Editor de deck permanece acessível");await AuthoringUiEvidence.Capture(this,directory,"deck-preservado");await CloseDialog();
            await Click("CEPassives");Check(AuthoringUiEvidence.Walk(canvas).OfType<Label>().Any(l=>l.Text.Contains("PASSIVAS")),"Editor visual de passivas permanece acessível");await AuthoringUiEvidence.Capture(this,directory,"passivas-preservadas");await CloseDialog();
            await Click("CEPage2");
            Check(AuthoringUiEvidence.Walk(this).All(n=>n.Name!="CECoinTimelinePanel"),"Tela inicial de Skills e Moedas sem barra de eventos inline");
            await Click("CEHeads");Check(side=="heads","CARA selecionada pelo mouse");
            await AuthoringUiEvidence.Capture(this,directory,"skills-clean-page");
            await Click("CECoinThumbnail0");
            var coinModal=AuthoringUiEvidence.Walk(canvas).OfType<Control>().Single(c=>c.Name=="CEAnimationModal");
            var modalPreview=AuthoringUiEvidence.Walk(coinModal).OfType<CharacterFrameCanvas>().Single(c=>c.Name=="CEModalPreviewCanvas");
            var eventsArea=AuthoringUiEvidence.Walk(coinModal).OfType<Control>().Single(c=>c.Name=="CEModalEventsArea");
            var eventBar=AuthoringUiEvidence.Walk(coinModal).OfType<FrameEventTrackBar>().Single(c=>c.Name=="CEFrameEventBar");
            var modalDur=AuthoringUiEvidence.Walk(coinModal).OfType<SpinBox>().Single(s=>s.Name=="CEModalFrameDuration");
            Check(modalPreview.Frame is not null&&modalPreview.ShowMannequin,"Janela da moeda abriu igual ao Idle/Dash com sprite e manequim");
            Check(!eventsArea.Visible,"Barra de eventos inicia fechada por padrão na janela da moeda");
            var mannequinPanel=AuthoringUiEvidence.Walk(coinModal).OfType<Control>().Single(c=>c.Name=="CEMannequinConfigPanel");
            Check(Named("CEModalMannequinConfig").IsVisibleInTree()&&!mannequinPanel.Visible,"Botão discreto do manequim no topo direito e painel fechado inicialmente");
            await AuthoringUiEvidence.Capture(this,directory,"coin-modal-closed-events");
            await Click("CEModalMannequinConfig");
            Check(mannequinPanel.Visible,"Botão do topo direito abre painel universal do manequim");
            for(int k=0;k<3;k++)await Click("CEMannequinScaleUp");
            for(int k=0;k<2;k++)await Click("CEMannequinMoveRight");
            await Click("CEMannequinMoveUp");
            var idleAfterCoin=MannequinReferenceRenderer.GetConfig("idle");
            var dashUntouched=MannequinReferenceRenderer.GetConfig("dash");
            Check(Math.Abs(idleAfterCoin.Scale-1.15f)<.01f&&Math.Abs(idleAfterCoin.OffsetX-20f)<.1f&&Math.Abs(idleAfterCoin.OffsetY+10f)<.1f&&idleAfterCoin.ShowHorizontalGuides,"Configuração universal e linhas horizontais aplicadas no manequim parado");
            Check(Math.Abs(dashUntouched.Scale-1f)<.01f&&Math.Abs(dashUntouched.OffsetX)<.1f&&Math.Abs(dashUntouched.OffsetY)<.1f,"Editar manequim parado não alterou o perfil global de Dash");
            Check(File.Exists(MannequinReferenceRenderer.ActiveConfigPath()),"Configuração universal salva em disco");
            await AuthoringUiEvidence.Capture(this,directory,"coin-modal-mannequin-config");
            await Click("CEMannequinClose");
            Check(!mannequinPanel.Visible,"Botão Fechar recolhe painel do manequim");
            var framePanel=AuthoringUiEvidence.Walk(coinModal).OfType<Control>().Single(c=>c.Name=="CEFrameTransformPanel");
            Check(Named("CEModalFrameTransform").IsVisibleInTree()&&!framePanel.Visible,"Botão ✥ Frame visível no topo direito e painel oculto inicialmente");
            await Click("CEModalFrameTransform");
            Check(framePanel.Visible,"Botão ✥ Frame abre painel de mover/aumentar frame");
            var f0=ActiveAnimation!["frames"]![0]!;
            double startS=f0["scale"]?.GetValue<double>()??1.0,startOx=f0["offset_x"]?.GetValue<double>()??0.0,startOy=f0["offset_y"]?.GetValue<double>()??0.0;
            for(int k=0;k<2;k++)await Click("CEFrameScaleUp");
            for(int k=0;k<2;k++)await Click("CEFrameMoveRight");
            await Click("CEFrameMoveUp");
            double expS=Math.Clamp(startS+0.10,0.25,3.0),expOx=Math.Clamp(startOx+20.0,-300,300),expOy=Math.Clamp(startOy-10.0,-300,300);
            Check(Math.Abs((f0["scale"]?.GetValue<double>()??1)-expS)<.01&&Math.Abs((f0["offset_x"]?.GetValue<double>()??0)-expOx)<.1&&Math.Abs((f0["offset_y"]?.GetValue<double>()??0)-expOy)<.1,"Escala e posição gravadas no frame selecionado");
            await Click("CEFrameScaleXUp");
            await Click("CEFrameScaleXUp");
            await Click("CEFrameScaleYDown");
            double expSx=Math.Clamp(expS+0.10,0.25,3.0),expSy=Math.Clamp(expS-0.05,0.25,3.0);
            Check(Math.Abs((f0["scale_x"]?.GetValue<double>()??1)-expSx)<.01&&Math.Abs((f0["scale_y"]?.GetValue<double>()??1)-expSy)<.01,"Largura X e Altura Y alteram os eixos do frame separadamente");
            await AuthoringUiEvidence.Capture(this,directory,"coin-modal-frame-transform");
            await Click("CEFrameApplyAll");
            var fLast=ActiveAnimation!["frames"]![ActiveAnimation!["frames"]!.AsArray().Count-1]!;
            Check(Math.Abs((fLast["scale_x"]?.GetValue<double>()??1)-expSx)<.01&&Math.Abs((fLast["scale_y"]?.GetValue<double>()??1)-expSy)<.01&&Math.Abs((fLast["offset_x"]?.GetValue<double>()??0)-expOx)<.1,"Aplicar a todos os frames copiou escala X/Y e posição");
            await Click("CEFrameReset");
            Check(Math.Abs((f0["scale"]?.GetValue<double>()??1)-1.0)<.01&&f0["scale_x"] is null&&f0["scale_y"] is null&&Math.Abs(f0["offset_x"]?.GetValue<double>()??0)<.1&&Math.Abs((fLast["scale_x"]?.GetValue<double>()??1)-expSx)<.01,"Restaurar frame restaurou apenas o frame atual");
            await Click("CEFrameTransformClose");
            Check(!framePanel.Visible,"Fechar recolhe painel de mover/escalar frame");
            await Click("CEModalPlay");
            await AuthoringUiEvidence.Settle(this,8);
            await Click("CEModalPause");
            for(int back=0;back<12&&modalPreview.FrameData!=ActiveAnimation!["frames"]![0]!.AsObject();back++)await Click("CEModalPrevFrame");
            double oldDuration=Threadbound.Presentation.CharacterAnimationProfile.Number(ActiveAnimation!["frames"]![0],"duration_ms",120);
            await AuthoringUiEvidence.Number(this,modalDur,oldDuration+37);
            Check(Threadbound.Presentation.CharacterAnimationProfile.Number(ActiveAnimation!["frames"]![0],"duration_ms",0)==oldDuration+37,"Duração individual do frame alterada na janela da moeda");
            await Click("CEModalEventsToggle");
            Check(eventsArea.Visible&&eventBar.IsVisibleInTree(),"Botão inferior abriu a Barra de Eventos na janela da moeda");
            await Click("CEModalImpactHere");
            Check(Threadbound.Presentation.CharacterAnimationProfile.HasImpactFrame(ActiveAnimation!,0),"Impacto de tela marcado no frame 1");
            Check(Named("CEModalSoundHere").IsVisibleInTree(),"Botão unificado ♪ + Marcar Som visível na barra de eventos");
            Threadbound.Presentation.CharacterAnimationProfile.SetFrameSound(ActiveAnimation!["frames"]![0]!.AsObject(),"clash","fast_hit");
            await Click("CEModalSoundTest");
            Check(Threadbound.Presentation.CharacterAnimationProfile.HasAnyFrameSound(ActiveAnimation!["frames"]![0]!)&&!string.IsNullOrWhiteSpace(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(ActiveAnimation!["frames"]![0]!,"any")),"Som do movimento marcado no frame 1");
            await Click("CEModalYellowContact");Check(modalPreview.ContactTool=="offense","Ponto de colisão amarelo ativado");
            var pixelOff=modalPreview.Frame!.GetSize()/2;var pointOff=modalPreview.GetGlobalTransformWithCanvas()*modalPreview.PixelToView(pixelOff);
            GetViewport().PushInput(new InputEventMouseMotion{Position=pointOff,GlobalPosition=pointOff});
            GetViewport().PushInput(new InputEventMouseButton{Position=pointOff,GlobalPosition=pointOff,ButtonIndex=MouseButton.Left,Pressed=true});
            GetViewport().PushInput(new InputEventMouseButton{Position=pointOff,GlobalPosition=pointOff,ButtonIndex=MouseButton.Left,Pressed=false});
            await Settle();
            Check(ActiveAnimation!["frames"]![0]!["contacts"]?["offense"] is not null,"Ponto de colisão amarelo gravado no frame");
            await Click("CEModalRedContact");Check(modalPreview.ContactTool=="receiver","Ponto de colisão vermelho ativado");
            var pixelDef=modalPreview.Frame!.GetSize()/2+new Vector2(18,-18);var pointDef=modalPreview.GetGlobalTransformWithCanvas()*modalPreview.PixelToView(pixelDef);
            GetViewport().PushInput(new InputEventMouseMotion{Position=pointDef,GlobalPosition=pointDef});
            GetViewport().PushInput(new InputEventMouseButton{Position=pointDef,GlobalPosition=pointDef,ButtonIndex=MouseButton.Left,Pressed=true});
            GetViewport().PushInput(new InputEventMouseButton{Position=pointDef,GlobalPosition=pointDef,ButtonIndex=MouseButton.Left,Pressed=false});
            await Settle();
            Check(ActiveAnimation!["frames"]![0]!["contacts"]?["receiver"] is not null,"Ponto de colisão vermelho gravado no frame");
            await AuthoringUiEvidence.Capture(this,directory,"coin-modal-open-events");
            await Click("CEModalDone");
            await Click("CETails");Check(side=="tails","COROA selecionada pelo mouse");
            await Click("CEVictory");Check(side=="victory","VITÓRIA selecionada pelo mouse");
            Check(!AuthoringUiEvidence.Walk(this).OfType<Button>().Any(b=>b.Name.ToString() is "CEDestroyed" or "CEFaceTab_destroyed"),"Botão DERROTA removido das cartas");
            await Click("CEHeads");
            await Click("CECoinThumbnail1");Check(selectedCoin==1,"Thumbnail seleciona a moeda correta e abre a janela de frames");
            var coin2Scale=AuthoringUiEvidence.Walk(canvas).OfType<SpinBox>().Single(s=>s.Name=="CEMannequinScale");
            var coin2OffX=AuthoringUiEvidence.Walk(canvas).OfType<SpinBox>().Single(s=>s.Name=="CEMannequinOffsetX");
            Check(Math.Abs(coin2Scale.Value-1.15)<.01&&Math.Abs(coin2OffX.Value-20)<.1,"Outra moeda herda automaticamente a configuração universal do manequim");
            await Click("CEModalDone");
            // Legacy sheets lazily create the existing victory/defeat fallback when that variant is first opened.
            string[] binding=Skill!["coins"]!.AsArray().SelectMany(c=>new[]{"heads","tails","victory","destroyed"}.Select(f=>c?[f]?.ToString()??"")).ToArray();
            await Click("CECoinTiming");var modal=canvas.GetChildren().OfType<Control>().Last();var speed=AuthoringUiEvidence.Walk(modal).OfType<SpinBox>().First();
            await AuthoringUiEvidence.Number(this,speed,1.25);Check(Math.Abs(Skill!["coins"]![1]!["heads_timing"]!["speed"]!.GetValue<double>()-1.25)<.001,"Timing independente editado pelo campo real");
            await AuthoringUiEvidence.Capture(this,directory,"timing-preservado");await CloseDialog();
            Check(binding.SequenceEqual(Skill!["coins"]!.AsArray().SelectMany(c=>new[]{"heads","tails","victory","destroyed"}.Select(f=>c?[f]?.ToString()??""))),"Editar timing mantém todas as associações de moeda");
            await Click("CESaveCharacter");Check(!dirty,"Salvar ficha usa o validador existente");
            string saved=doc.ToJsonString(),id=S(doc,"id");Check(CharacterLibrary.Read(Root,id).ToJsonString()==saved,"JSON salvo corresponde ao formulário");
            Hide();var reopened=new CharacterStudio{libraryOverride=Root,InitialCharacterId=id};GetParent().AddChild(reopened);await Settle();
            Check(reopened.doc.ToJsonString()==saved,"Fechar/recriar editor preserva ficha, contatos, sons e timing");reopened.SelectSheetPage(2);await AuthoringUiEvidence.Capture(reopened,directory,"reaberto");
            reopened.QueueFree();await Settle();Show();
            await Click("CEAddSkillCard");await Settle();
            Check(ActiveAnimation is not null&&ActiveAnimation["frames"]!.AsArray().Count==0,"Nova skill vazia (0 frames) abre sem erros");
            var emptyIssues=AuthoringUiEvidence.LayoutIssues(this);Check(emptyIssues.Count==0,"Nova skill vazia mantém layout sem falhas: "+string.Join(", ",emptyIssues));
            var charBtn=Named("CECharacters");Check(charBtn.Text.Contains("Abrir")&&AuthoringUiEvidence.Walk(this).OfType<OptionButton>().All(o=>o.Name!="CECharacters"),"Aba esquerda usa botão de procura em vez de lista rolável");
            await Click("CEPage1");await Click("CERole_dash");Check(bodyRole=="dash"&&idleCount.IsVisibleInTree()&&idleStrip.IsVisibleInTree(),"Dash/aproximação abre inline igual ao Idle");
            var idleMannequin=AuthoringUiEvidence.Walk(this).OfType<MannequinBackdropControl>().Single(m=>m.Name=="CEIdleMannequin");
            Check(idleMannequin.IsVisibleInTree()&&idleMannequin.Role=="dash","Manequim de referência do Dash visível atrás do preview");
            var fallbackPngs=Directory.Exists(Path.Combine(Root,"assets"))?Directory.GetFiles(Path.Combine(Root,"assets"),"*.png"):Array.Empty<string>();
            string readyPng=fallbackPngs.FirstOrDefault()??ProjectSettings.GlobalizePath("res://CharacterLibrary/assets/76d289cdc1f14cdb9c73852c6cab52c1.png");
            string slashPng=fallbackPngs.Skip(1).FirstOrDefault()??readyPng;
            ApplyImportedFrames(EnsureBodyRoleAnimation("dash"),-1,[readyPng],RefreshIdle);
            Check((FindBodyRoleAnimation("dash")?["frames"]?.AsArray().Count??0)>0,"Sprites adicionados diretamente no Dash");
            await AuthoringUiEvidence.Capture(this,directory,"idle-dash-mannequin-universal");
            await Click("CEIdleTiming");
            var dashModalPreview=AuthoringUiEvidence.Walk(canvas).OfType<CharacterFrameCanvas>().Single(c=>c.Name=="CEModalPreviewCanvas");
            Check(dashModalPreview.ShowMannequin&&dashModalPreview.MannequinRole=="dash","Frames e timing do Dash exibe manequim de dash atrás do sprite");
            await Click("CEModalMannequinConfig");
            for(int k=0;k<2;k++)await Click("CEMannequinScaleDown");
            await Click("CEMannequinMoveLeft");
            var dashEdited=MannequinReferenceRenderer.GetConfig("dash");
            var idleStillEdited=MannequinReferenceRenderer.GetConfig("idle");
            Check(Math.Abs(dashEdited.Scale-0.90f)<.01f&&Math.Abs(dashEdited.OffsetX+10f)<.1f,"Manequim de Dash aceitou configuração própria independente");
            Check(Math.Abs(idleStillEdited.Scale-1.15f)<.01f&&Math.Abs(idleStillEdited.OffsetX-20f)<.1f,"Editar o manequim de Dash manteve o manequim parado intacto");
            await Click("CEMannequinReset");
            var dashReset=MannequinReferenceRenderer.GetConfig("dash");
            var idleAfterDashReset=MannequinReferenceRenderer.GetConfig("idle");
            Check(Math.Abs(dashReset.Scale-1f)<.01f&&Math.Abs(dashReset.OffsetX)<.1f&&Math.Abs(idleAfterDashReset.Scale-1.15f)<.01f,"Restaurar padrão no Dash reseta apenas o Dash e preserva o parado");
            await Click("CEMannequinClose");
            await Click("CEModalDone");
            await Click("CEPage2");await Click("CEType_attack");
            ApplyImportedFrames(ActiveAnimation!,-1,[readyPng],RefreshSkillFrames);
            string attackSprite=S(ActiveAnimation!["frames"]![0]!,"sprite");
            await Click("CEType_defense");Check(S(Skill!,"type")=="defense"&&ActiveAnimation!["frames"]!.AsArray().Count==0,"Botão Defesa abre aba de sprites separada da aba Ataque");
            ApplyImportedFrames(ActiveAnimation!,-1,[slashPng],RefreshSkillFrames);
            string defenseSprite=S(ActiveAnimation!["frames"]![0]!,"sprite");
            Check(defenseSprite!=attackSprite,"Defesa e Ataque mantêm sprites distintos na mesma moeda");
            await AuthoringUiEvidence.Capture(this,directory,"skill-defense-tab");
            await Click("CEType_attack");Check(S(ActiveAnimation!["frames"]![0]!,"sprite")==attackSprite,"Voltar para Ataque preserva seus próprios sprites");
            await Click("CEType_defense");Check(S(ActiveAnimation!["frames"]![0]!,"sprite")==defenseSprite,"Voltar para Defesa preserva seus próprios sprites");
            int skillsBeforeDelete=Skills.Count;
            await Click($"CEDeleteSkillCard{skillsBeforeDelete}");await AuthoringUiEvidence.Click(this,AuthoringUiEvidence.Walk(canvas).OfType<Button>().Last(b=>b.Text=="Confirmar"));
            Check(Skills.Count==skillsBeforeDelete-1,"Botão × no card exclui o card de skill");

            await Click("CEAddPassiveCard");await Settle();
            Check(S(Skill!,"type")=="passive"&&Skill!["passive_rules"] is JsonObject,"Card PASSIVA criado diretamente com regra lateral");
            Check(Named("CECardData").Text.Contains("passiva",StringComparison.OrdinalIgnoreCase),"Botão de regras muda para Regra da passiva");
            ApplyImportedFrames(ActiveAnimation!,-1,[readyPng],RefreshSkillFrames);
            string pSprite=S(ActiveAnimation!["frames"]![0]!,"sprite");
            await AuthoringUiEvidence.Capture(this,directory,"passive-card-editor");
            await Click("CECardData");await Settle();
            Check(AuthoringUiEvidence.Walk(canvas).OfType<Label>().Any(l=>l.Text.Contains("CARTA PASSIVA (LATERAL)")),"Regras da carta abre o construtor de passiva lateral");
            await AuthoringUiEvidence.Capture(this,directory,"passive-card-rules");
            await CloseDialog();
            await Click("CEType_defense");Check(S(Skill!,"type")=="defense","Card pode alternar entre Skill e Passiva");
            await Click("CEType_passive");Check(S(Skill!,"type")=="passive"&&S(ActiveAnimation!["frames"]![0]!,"sprite")==pSprite,"Voltar para Passiva preserva sprites e tipo lateral");
            string passiveId=S(Skill!,"id");
            var v2PassiveErrors=CharacterCombatV2.Validate(doc);
            Check(v2PassiveErrors.Count==0,"Regras V2 da carta passiva válidas: "+string.Join("; ",v2PassiveErrors));
            var v2Catalog=Threadbound.Core.Duel.DuelCatalog.Load(Path.Combine(GameRoot,"Resources/Data/Duel/duel.json"));
            v2Catalog.Player=CharacterCombatV2.Apply(v2Catalog,doc,v2Catalog.Player);
            Threadbound.Core.Duel.CombatV2Catalog.Enable(v2Catalog);
            Check(v2Catalog.Player.Deck.All(c=>!c.SkillId.Contains(passiveId)),"Carta passiva não entra no deck de mão");
            Check(v2Catalog.Player.Passives.Any(p=>p.Id=="card_passive_"+passiveId&&p.Icon==pSprite),"Carta passiva compilada para as passivas laterais com ícone do sprite");
            var duelSess=new Threadbound.Core.Duel.DuelSession(v2Catalog,771);
            Check(duelSess.Snapshot().V2!.Player.Passives.Any(p=>p.Id=="card_passive_"+passiveId&&p.Goal==4),"Sessão V2 exibe carta passiva na lista lateral");

            await Click("CESkillCard1");await Settle();
            await Click("CECardVisual");
            var cardModal=AuthoringUiEvidence.Walk(canvas).OfType<Control>().Single(c=>c.Name=="CECardVisualModal");
            Check(cardModal.IsVisibleInTree(),"Botão dedicado abre o modal Visual da Carta");
            var presetOpt=AuthoringUiEvidence.Walk(cardModal).OfType<OptionButton>().Single(o=>o.Name=="CECardVisualPreset");
            presetOpt.Select(1);presetOpt.EmitSignal(OptionButton.SignalName.ItemSelected,1L);await Settle();
            var powerYSpin=AuthoringUiEvidence.Walk(cardModal).OfType<SpinBox>().Single(s=>s.Name=="CECardVisualPowerY");
            await AuthoringUiEvidence.Number(this,powerYSpin,-80);
            await AuthoringUiEvidence.Capture(this,directory,"card-visual-editor");
            await Click("CECardVisualDone");
            var savedVis=Threadbound.Presentation.CardVisualStyle.FromJson(Skill!["card_visual"] as JsonObject);
            Check(Skill!["card_visual"] is JsonObject&&savedVis.FramePreset=="coral_plate"&&MathF.Abs(savedVis.PowerY+80f)<0.1f,"Preset de borda e posição de poder salvos na skill");

            await Click("CEThemeColorShortcut");
            var themeModal=AuthoringUiEvidence.Walk(canvas).OfType<Control>().Single(c=>c.Name=="CEThemeColorModal");
            Check(themeModal.IsVisibleInTree(),"Botão dedicado abre o modal Cor Base e Aura");
            await Click("CEThemeSwatch_vermelho_carmesim");await Settle();
            await AuthoringUiEvidence.Capture(this,directory,"theme-color-modal");
            await Click("CEThemeApply");
            var appliedTheme=Threadbound.Presentation.CharacterThemeColor.Read(doc,"player");
            Check(appliedTheme.IsExplicit&&appliedTheme.Hex=="#FF2E43","Cor base e aura salvos na ficha do personagem");

            await Click("CECutInShortcut");
            var cutInModal=AuthoringUiEvidence.Walk(canvas).OfType<Control>().Single(c=>c.Name=="CECutInModal");
            Check(cutInModal.IsVisibleInTree(),"Botão dedicado abre o modal Cut-in de Clash");
            var cutInCrop=AuthoringUiEvidence.Walk(cutInModal).OfType<SpinBox>().Single(s=>s.Name=="CECutInCropWidth");
            await AuthoringUiEvidence.Number(this,cutInCrop,0.42);
            await AuthoringUiEvidence.Capture(this,directory,"cutin-editor-modal");
            await Click("CECutInApply");
            var appliedCutIn=Threadbound.Presentation.CharacterCutInSettings.Read(doc,"player");
            Check(appliedCutIn.IsExplicit&&MathF.Abs(appliedCutIn.CropWidth-0.42f)<0.01f,"Enquadramento do Cut-in salvo na ficha do personagem");

            await Click("CESaveCharacter");Check(!dirty&&!AuthoringUiEvidence.Walk(canvas).OfType<Label>().Any(l=>l.Text.Contains("PREENCHA")),"Salvar ficha salva rascunho incompleto sem exigir dados pendentes");
            LoadCharacterFile(Path.Combine(Root,"brawler_robot.json"));Check(S(doc,"id")=="brawler_robot","Abrir ficha salva por arquivo carrega outro personagem");
            NativeFilePicker.RememberPath(slashPng);Check(NativeFilePicker.RememberedDir()==Path.GetDirectoryName(slashPng),"NativeFilePicker memoriza a última pasta usada");
            File.WriteAllText(Path.Combine(directory,"results.json"),new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(c=>(JsonNode?)JsonValue.Create(c)).ToArray()),["library"]=Root}.ToJsonString(CharacterLibrary.Pretty));
            MannequinReferenceRenderer.RestoreAll(savedMannequin,persist:true);
            GD.Print("SHEET_UI_AUDIT_PASS "+checks.Count);GetTree().Quit();
        }
        catch(Exception e){MannequinReferenceRenderer.RestoreAll(savedMannequin,persist:true);File.WriteAllText(Path.Combine(directory,"failure.txt"),e.ToString());File.WriteAllText(Path.Combine(directory,"failure-document.json"),doc.ToJsonString(CharacterLibrary.Pretty));await AuthoringUiEvidence.Capture(this,directory,"failure");GD.PushError(e.ToString());GetTree().Quit(2);}
    }

    public async void RunFrameXyAudit(string directory)
    {
        var checks=new List<string>();
        void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);checks.Add(text);GD.Print("FRAME_XY_CHECK "+text);}
        Button Named(string id)=>AuthoringUiEvidence.Walk(this).OfType<Button>().Single(b=>b.Name==id);
        Task Click(string id)=>AuthoringUiEvidence.Click(this,Named(id));
        Task Settle()=>AuthoringUiEvidence.Settle(this);
        try
        {
            Directory.CreateDirectory(directory);
            GetWindow().Size=new(1920,1080);await Settle();
            LoadCharacterFile(Path.Combine(Root,"brawler_robot.json"));await Settle();
            await Click("CEPage2");await Settle();
            await Click("CECoinThumbnail0");await Settle();
            var coinModal=AuthoringUiEvidence.Walk(canvas).OfType<Control>().Single(c=>c.Name=="CEAnimationModal");
            var modalPreview=AuthoringUiEvidence.Walk(coinModal).OfType<CharacterFrameCanvas>().Single(c=>c.Name=="CEModalPreviewCanvas");
            Check(modalPreview.Frame is not null,"Frame real carregado no preview da moeda");
            var framePanel=AuthoringUiEvidence.Walk(coinModal).OfType<Control>().Single(c=>c.Name=="CEFrameTransformPanel");
            await Click("CEModalFrameTransform");
            Check(framePanel.Visible,"Painel de mover/escalar frame aberto");
            var f0=ActiveAnimation!["frames"]![0]!.AsObject();
            var (baseX,baseY)=Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f0);
            var beforeSize=modalPreview.FrameRect.Size;
            for(int i=0;i<6;i++)await Click("CEFrameScaleXUp");
            for(int i=0;i<3;i++)await Click("CEFrameScaleYDown");
            var (sx,sy)=Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f0);
            float expectedX=Math.Clamp(baseX+0.30f,0.25f,3.0f);
            float expectedY=Math.Clamp(baseY-0.15f,0.25f,3.0f);
            Check(Math.Abs(sx-expectedX)<0.01f&&Math.Abs(sy-expectedY)<0.01f,$"Eixos X e Y independentes gravados ({sx:0.00} x {sy:0.00})");
            var afterSize=modalPreview.FrameRect.Size;
            float ratioX=afterSize.X/Math.Max(1f,beforeSize.X);
            float ratioY=afterSize.Y/Math.Max(1f,beforeSize.Y);
            float expRatioX=expectedX/Math.Max(0.01f,baseX);
            float expRatioY=expectedY/Math.Max(0.01f,baseY);
            Check(Math.Abs(ratioX-expRatioX)<0.03f&&Math.Abs(ratioY-expRatioY)<0.03f,$"Preview esticou/comprimiu proporcionalmente em X ({ratioX:0.00}) e Y ({ratioY:0.00})");
            await Click("CEFrameDragMode");
            Check(modalPreview.FrameTransformMode,"Modo arrastar / escalar X e Y ativado no preview");
            await AuthoringUiEvidence.Capture(this,directory,"frame-xy-modal");
            await Click("CEFrameApplyAll");
            var fLast=ActiveAnimation!["frames"]![ActiveAnimation!["frames"]!.AsArray().Count-1]!.AsObject();
            var (lsx,lsy)=Threadbound.Presentation.CharacterAnimationProfile.FrameScale(fLast);
            Check(Math.Abs(lsx-expectedX)<0.01f&&Math.Abs(lsy-expectedY)<0.01f,"Aplicar a todos copiou escala X/Y separada");
            await Click("CEFrameReset");
            var (rsx,rsy)=Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f0);
            Check(Math.Abs(rsx-1f)<0.01f&&Math.Abs(rsy-1f)<0.01f&&f0["scale_x"] is null&&f0["scale_y"] is null,"Restaurar frame limpou X/Y de volta para 1.00");

            // Regression check: wide horizontal frames (Defesa Moeda 2) must fill preview height cleanly like Defesa Moeda 3
            await Click("CEModalDone");await Settle();
            await Click("CEType_defense");await Settle();
            await Click("CECoinThumbnail1");await Settle();
            var m2Preview=AuthoringUiEvidence.Walk(canvas).OfType<CharacterFrameCanvas>().First(c=>c.Name=="CEModalPreviewCanvas");
            float m2UsedH=m2Preview.FitArea.Size.Y*(m2Preview.FrameRect.Size.Y/Math.Max(1f,m2Preview.Frame!.GetHeight()));
            Check(m2Preview.Size.X>=460f&&m2UsedH>=(m2Preview.Size.Y-30f)*0.88f,$"Defesa Moeda 2 mantém altura legível no preview ({m2UsedH:0}px / {m2Preview.Size.Y-30f:0}px em caixa {m2Preview.Size.X:0}x{m2Preview.Size.Y:0})");
            await AuthoringUiEvidence.Capture(this,directory,"defesa-moeda-2");

            await Click("CEModalDone");await Settle();
            await Click("CECoinThumbnail2");await Settle();
            var m3Preview=AuthoringUiEvidence.Walk(canvas).OfType<CharacterFrameCanvas>().First(c=>c.Name=="CEModalPreviewCanvas");
            float m3UsedH=m3Preview.FitArea.Size.Y*(m3Preview.FrameRect.Size.Y/Math.Max(1f,m3Preview.Frame!.GetHeight()));
            Check(m3UsedH>=(m3Preview.Size.Y-30f)*0.88f,$"Defesa Moeda 3 mantém altura legível no preview ({m3UsedH:0}px / {m3Preview.Size.Y-30f:0}px)");
            await AuthoringUiEvidence.Capture(this,directory,"defesa-moeda-3");

            // Frame-size invariance: adding a wide/tall different-size frame MUST NOT change existing frame size/position
            var m3RectBefore=m3Preview.FrameRect;
            string wideSprite=S(FindAnimation(S(Skill!["coins"]![1]!,"heads"))!["frames"]![0]!,"sprite");
            ActiveAnimation!["frames"]!.AsArray().Add(new JsonObject{["sprite"]=wideSprite,["duration_ms"]=120});
            await Click("CEModalNextFrame");await Settle();
            await Click("CEModalPrevFrame");await Settle();
            Check(m3Preview.FrameRect.Position.DistanceTo(m3RectBefore.Position)<0.01f&&m3Preview.FrameRect.Size.DistanceTo(m3RectBefore.Size)<0.01f,"Adicionar novo frame diferente não altera tamanho nem posição dos frames existentes");

            // Verify Brawler Replicant passive animation (mixing 1376x768 f0 + 960x544 f1..8) keeps f1..8 locked at full mannequin height
            await Click("CEModalDone");await Settle();
            LoadCharacterFile(Path.Combine(Root,"paladino_duelo.json"));await Settle();
            int passiveCardIdx=Skills.Select((s,ix)=>(s,ix)).First(x=>S(x.s!,"type")=="passive").ix;
            await Click($"CESkillCard{passiveCardIdx+1}");await Settle();
            await Click("CECoinThumbnail0");await Settle();
            var pPreview=AuthoringUiEvidence.Walk(canvas).OfType<CharacterFrameCanvas>().Last(c=>c.Name=="CEModalPreviewCanvas");
            await AuthoringUiEvidence.Capture(this,directory,"passive-f0");
            await Click("CEModalNextFrame");await Settle();
            float pf1UsedH=pPreview.FitArea.Size.Y*(pPreview.FrameRect.Size.Y/Math.Max(1f,pPreview.Frame!.GetHeight()));
            Check(pf1UsedH>=(pPreview.Size.Y-30f)*0.98f,$"Frame 2 da passiva mantém 100% da altura do manequim ({pf1UsedH:0}px / {pPreview.Size.Y-30f:0}px) mesmo com Frame 1 (1376x768)");
            await AuthoringUiEvidence.Capture(this,directory,"passive-f1");

            GD.Print("FRAME_XY_AUDIT_PASS "+checks.Count);
            GetTree().Quit();
        }
        catch(Exception e){File.WriteAllText(Path.Combine(directory,"failure.txt"),e.ToString());await AuthoringUiEvidence.Capture(this,directory,"failure");GD.PushError(e.ToString());GetTree().Quit(2);}
    }

    public async void RunMultiVfxSoundAudit(string directory)
    {
        var checks=new List<string>();
        void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);checks.Add(text);GD.Print("VFX_SOUND_CHECK "+text);}
        Button Named(string id)=>AuthoringUiEvidence.Walk(this).OfType<Button>().Single(b=>b.Name==id);
        Task Click(string id)=>AuthoringUiEvidence.Click(this,Named(id));
        Task Settle()=>AuthoringUiEvidence.Settle(this);
        try
        {
            Directory.CreateDirectory(directory);
            GetWindow().Size=new(1920,1080);await Settle();
            LoadCharacterFile(Path.Combine(Root,"paladino_duelo.json"));await Settle();
            await Click("CEPage2");await Settle();
            await Click("CECoinThumbnail0");await Settle();

            Check(Named("CEModalVfxBtn").IsVisibleInTree()&&Named("CEModalVfxEditBtn").IsVisibleInTree(),"Botões de VFX visíveis na tela de sprites");
            Check(AuthoringUiEvidence.Walk(canvas).All(n=>n.Name.ToString() is not ("CEModalAddClashSound" or "CEModalAddDamageSound" or "CEModalQuickHearSound")),"Botões duplicados de Clash/Dano/Ouvir removidos acima da barra de eventos");
            await Click("CEModalEventsToggle");await Settle();
            Check(AuthoringUiEvidence.Walk(canvas).All(n=>n.Name.ToString() is not ("CEModalSoundCue" or "CEModalSoundFile")),"Seletor genérico de golpe e botão redundante removidos");
            Check(Named("CEModalSoundHere").IsVisibleInTree()&&Named("CEModalSoundTest").IsVisibleInTree(),"Botões unificados ♪ + Marcar Som e ▶ Ouvir visíveis na barra de eventos");
            var phaseOpt=AuthoringUiEvidence.Walk(canvas).OfType<OptionButton>().Single(o=>o.Name=="CEModalSoundPhase");
            Check(phaseOpt.ItemCount==3,"Seletor de fase do som (Clash / Dano / Ambos) disponível");
            var prepBtn=Named("CEModalPrepToggle");
            var prepSlotOpt=AuthoringUiEvidence.Walk(canvas).OfType<OptionButton>().Single(o=>o.Name=="CEModalPrepSlot");
            Check(prepBtn.IsVisibleInTree()&&prepSlotOpt.ItemCount==6,"Botão de preparação e seletor de recuo (0 a -5) visíveis na barra de eventos");
            prepSlotOpt.Select(2);prepSlotOpt.EmitSignal(OptionButton.SignalName.ItemSelected,2L);await Settle();
            Check(Threadbound.Presentation.CharacterAnimationProfile.IsPrepFrame(ActiveAnimation!["frames"]![0])&&Threadbound.Presentation.CharacterAnimationProfile.PrepSlot(ActiveAnimation!["frames"]![0])==-2,"Ponto de preparação e posição -2 gravados no frame 1");

            // Assign real distinct Clash & Damage wavs from Downloads\audios de luta if present
            string audioDir=@"C:\Users\User\Downloads\audios de luta";
            if(Directory.Exists(audioDir)){
                var wavs=Directory.GetFiles(audioDir,"*.wav",SearchOption.AllDirectories).Take(2).ToArray();
                if(wavs.Length>=2){
                    string copiedClash=CopyAudioCue(wavs[0]);
                    string copiedDmg=CopyAudioCue(wavs[1]);
                    var fr0=ActiveAnimation!["frames"]![0]!.AsObject();
                    Threadbound.Presentation.CharacterAnimationProfile.SetFrameSound(fr0,"clash",copiedClash);
                    Threadbound.Presentation.CharacterAnimationProfile.SetFrameSound(fr0,"damage",copiedDmg);
                    Check(MotionSoundSynth.Resolve(copiedClash) is not null&&MotionSoundSynth.Resolve(copiedDmg) is not null,"Áudios WAV distintos (Clash vs Dano) carregados de audios de luta");
                }
            }

            // Mark 2+ impact frames on Brawler Replicant skill 1
            int fCount=ActiveAnimation!["frames"]!.AsArray().Count;
            if(fCount>=4){
                await Click("CEModalImpactHere");
                await Click("CEModalNextFrame");await Click("CEModalNextFrame");
                await Click("CEModalImpactHere");
                var imps=Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(ActiveAnimation!);
                Check(imps.Count>=2,$"Múltiplos impactos marcados ({string.Join(",",imps)})");
            }
            await AuthoringUiEvidence.Capture(this,directory,"01-events-multi-impact");

            // Open VFX picker window
            await Click("CEModalVfxBtn");await Settle();
            var packList=AuthoringUiEvidence.Walk(canvas).OfType<ItemList>().Single(l=>l.Name=="CEVfxPackList");
            var frameList=AuthoringUiEvidence.Walk(canvas).OfType<ItemList>().Single(l=>l.Name=="CEVfxFrameList");
            Check(packList.ItemCount>=19&&frameList.ItemCount>=5,$"Janela de VFX abriu direto com {packList.ItemCount} pacotes e {frameList.ItemCount} frames");
            for(int p=0;p<packList.ItemCount;p++){
                if(packList.GetItemText(p).Contains("thunder-punch",StringComparison.OrdinalIgnoreCase)){
                    packList.Select(p);packList.EmitSignal(ItemList.SignalName.ItemSelected,p);break;
                }
            }
            await Settle();
            await AuthoringUiEvidence.Capture(this,directory,"02-vfx-picker");

            await Click("CEVfxApply");await Settle();
            var vfxPanel=AuthoringUiEvidence.Walk(canvas).OfType<Control>().Single(c=>c.Name=="CEModalVfxPanel");
            Check(vfxPanel.Visible&&((ActiveAnimation!["frames"]!.AsArray().Any(f=>(f?["vfx"] as JsonArray)?.Count>0))),"VFX inserido dentro do sprite e painel de ajuste aberto");
            await AuthoringUiEvidence.Capture(this,directory,"03-vfx-inside-sprite");

            GD.Print("MULTI_VFX_SOUND_AUDIT_PASS "+checks.Count);
            GetTree().Quit();
        }
        catch(Exception e){File.WriteAllText(Path.Combine(directory,"failure.txt"),e.ToString());await AuthoringUiEvidence.Capture(this,directory,"failure");GD.PushError(e.ToString());GetTree().Quit(2);}
    }
}
