using Godot;
using Threadbound.Core;
using Threadbound.Core.Duel;
using Threadbound.Presentation;
using System.Text.Json.Nodes;

public partial class GameApp {
    private DuelExpeditionState? duelExpedition;
    private string? expeditionNode;
    private string? expeditionStoreOverride;
    private string DuelExpeditionPath=>expeditionStoreOverride??ProjectSettings.GlobalizePath("user://duel-expedition.json");
    private List<JsonObject> ExpeditionCharacters(){
        var items=new List<JsonObject>();
        foreach(var file in Directory.EnumerateFiles(ProjectSettings.GlobalizePath("res://CharacterLibrary"),"*.json").Order()){
            try{
                var doc=CharacterLibrary.Read(Path.GetDirectoryName(file)!,Path.GetFileNameWithoutExtension(file));
                if(CharacterLibrary.Validate(doc,ProjectSettings.GlobalizePath("res://")).Count==0)items.Add(doc);
            }catch(Exception e){GD.PushWarning("Catálogo da campanha: "+e.Message);}
        }
        return items;
    }
    private void ShowNewDuelExpedition(){
        Clear("Nova expedição · Combat Engine V2","Escolha fichas salvas no mesmo catálogo do Character Editor. Cada nó de batalha será um duelo 1×1.");
        var items=ExpeditionCharacters();
        if(items.Count==0){content.AddChild(Text("Crie e salve um personagem no editor primeiro."));Button(content,"Abrir editor",ShowCharacterEditor);return;}
        OptionButton Pick(string label,string preferred){
            content.AddChild(Text(label));var picker=new OptionButton{CustomMinimumSize=new(0,40),FitToLongestItem=false};
            content.AddChild(picker);
            foreach(var doc in items){
                picker.AddItem(doc["name"]!.GetValue<string>()+" · "+doc["id"]!.GetValue<string>());
                if(doc["id"]!.GetValue<string>()==preferred)picker.Select(picker.ItemCount-1);
            }
            return picker;
        }
        var hero=Pick("Personagem jogável",selectedDuelCharacter??"paladino_duelo");
        var enemy=Pick("Oponente inicial dos nós · pode mudar por nó no mapa","cavaleiro_negro_duelo");
        content.AddChild(Text("A expedição V2 tem save próprio e histórico .bak. Personagens, deck, passivas e animações vêm da ficha. Oficinas e relíquias abrem o gerenciamento da ficha.",16,Muted));
        Button(content,"CRIAR EXPEDIÇÃO V2",()=>CreateDuelExpedition(items[hero.Selected],items[enemy.Selected]),"StartV2Expedition");
        Button(content,"Voltar",ShowMain);
    }
    private void CreateDuelExpedition(JsonObject player,JsonObject enemy){
        duelExpedition=new(){
            Player=player["id"]!.GetValue<string>(),Hp=player["stats"]?["hp"]?.GetValue<int>()??120,
            Sanity=player["stats"]?["sanity"]?.GetValue<int>()??0,
            Opponents=db.Nodes.Where(n=>n.Kind=="Battle").ToDictionary(n=>n.Id,_=>enemy["id"]!.GetValue<string>())
        };
        SaveDuelExpedition();ShowDuelExpedition();
    }
    private void ContinueDuelExpedition(){
        try{
            if(!File.Exists(DuelExpeditionPath)){Notice("Nenhuma expedição V2 salva.");return;}
            var loaded=DuelExpeditionStore.Load(DuelExpeditionPath,db);
            if(loaded.Battle is null)CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),loaded.Player);
            duelExpedition=loaded;ShowDuelExpedition();
        }catch(Exception e){Notice("Não foi possível carregar a expedição V2: "+e.Message);}
    }
    private void SaveDuelExpedition(){if(duelExpedition is not null)DuelExpeditionStore.Save(DuelExpeditionPath,duelExpedition);}
    private void ShowDuelExpedition(){
        if(duelExpedition is not{} state){ShowMain();return;}
        var node=db.Nodes.Single(n=>n.Id==state.CurrentNode);
        Clear(state.Completed?"Expedição V2 concluída":node.Name,"Combat Engine V2 · "+state.Player+" · HP "+state.Hp+" · SP "+state.Sanity+" · vitórias "+state.BattlesWon);
        content.AddChild(new ExpeditionMap{Data=db,Campaign=new CampaignState{CurrentNode=state.CurrentNode,Visited=state.Visited}});
        if(state.Completed){content.AddChild(Text("FAROL REATIVADO",42,Accent));Button(content,"Nova expedição",ShowNewDuelExpedition);return;}
        var player=state.Battle?.Player??CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),state.Player);
        if(state.Defeated){
            content.AddChild(Text("O personagem foi derrotado. A tentativa permanece registrada."));
            Button(content,"Tentar o encontro novamente",()=>{
                state.Defeated=false;state.Hp=player["stats"]?["hp"]?.GetValue<int>()??120;state.Sanity=player["stats"]?["sanity"]?.GetValue<int>()??0;
                SaveDuelExpedition();ShowDuelExpedition();
            });return;
        }
        if(node.Kind=="Battle"){
            var enemies=ExpeditionCharacters();var picker=new OptionButton{CustomMinimumSize=new(0,40),Disabled=state.Battle is not null,FitToLongestItem=false};
            content.AddChild(Text("Oponente deste nó"));content.AddChild(picker);
            foreach(var character in enemies){
                picker.AddItem(character["name"]!.GetValue<string>()+" · "+character["id"]!.GetValue<string>());
                if(state.Opponents.GetValueOrDefault(node.Id)==character["id"]!.GetValue<string>())picker.Select(picker.ItemCount-1);
            }
            picker.ItemSelected+=i=>{state.Opponents[node.Id]=enemies[(int)i]["id"]!.GetValue<string>();SaveDuelExpedition();};
            Button(content,state.Battle is null?"ENTRAR NO ENCONTRO":"RETOMAR ENCONTRO SALVO",()=>LoadBattle(state.Player,state.Opponents.GetValueOrDefault(node.Id),LaunchDuelExpedition),"EnterV2Encounter");
            content.AddChild(Text("O checkpoint conserva a ficha e os comandos do encontro. Sair entre rodadas permite retomar a mesma mão, RNG, HP e passivas.",16,Muted));
        }else if(node.Kind=="Rest"){
            Button(content,"Descansar · recuperar HP e sanidade",()=>{
                state.Hp=player["stats"]?["hp"]?.GetValue<int>()??120;state.Sanity=0;AdvanceDuelExpedition();
            });
        }else if(node.Kind=="End"){
            Button(content,"Acender o farol e concluir",()=>AdvanceDuelExpedition());
        }else{
            content.AddChild(Text(node.Kind is "Shop" or "Relic"?"Revise o deck, os sprites e as passivas no Character Editor antes de seguir.":"Escolha a próxima rota."));
            foreach(string next in node.Next){string destination=next;Button(content,"Seguir → "+db.Nodes.Single(n=>n.Id==next).Name,()=>AdvanceDuelExpedition(destination));}
        }
        Button(content,"Editar personagem, deck e skills",()=>OpenCharacterEditor(false,state.Player),"EditV2CampaignCharacter",state.Battle is not null);
        Button(content,"Configurar encontro e cinematografia",ShowCombatManager,"ConfigureV2Encounter",state.Battle is not null||node.Kind!="Battle");
        Button(content,"Salvar e voltar ao menu",()=>{SaveDuelExpedition();ShowMain();});
    }
    private void AdvanceDuelExpedition(string? destination=null,bool redraw=true){
        var state=duelExpedition!;var node=db.Nodes.Single(n=>n.Id==state.CurrentNode);
        if(state.Visited.Contains(node.Id))throw new InvalidOperationException("Nó já concluído.");
        if(destination is not null&&!node.Next.Contains(destination))throw new InvalidOperationException("Rota inválida.");
        state.Visited.Add(node.Id);state.Battle=null;
        if(node.Next.Count==0)state.Completed=true;else state.CurrentNode=destination??node.Next[0];
        SaveDuelExpedition();if(redraw)ShowDuelExpedition();
    }
    private void LaunchDuelExpedition(){
        if(duelExpedition is not{} state||IsInstanceValid(duelView))return;
        try{
            var node=db.Nodes.Single(n=>n.Id==state.CurrentNode);
            if(node.Kind!="Battle"||state.Defeated||state.Completed)throw new InvalidOperationException("Este nó não inicia duelo.");
            string enemy=state.Opponents[node.Id];var saved=state.Battle;
            var profile=saved?.Profile.Copy()??state.Profiles.GetValueOrDefault(node.Id)?.Copy()??selectedCinema?.Copy()??(File.Exists(CombatCinemaStore.EncounterPath(ProjectSettings.GlobalizePath("res://")))?CombatCinemaStore.Load(CombatCinemaStore.EncounterPath(ProjectSettings.GlobalizePath("res://"))):CombatCinemaStore.Preset("Clash cinematográfico"));
            profile.Ally.Character=state.Player;profile.Enemy.Character=enemy;profile.Enabled=true;
            int maxHp=saved?.Core.Catalog.Player.MaxHp??CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),state.Player)["stats"]?["hp"]?.GetValue<int>()??120;
            duelView=new DuelView{Name="CampaignV2Duel",IsCampaignEncounter=true,PlayerCharacterId=state.Player,EnemyCharacterId=enemy,
                CinematicOverride=profile,CampaignSeed=state.Seed+(uint)state.BattlesWon*7919,CampaignCheckpoint=saved?.Core,
                CampaignContinuation=new(Math.Min(state.Hp,maxHp),state.Sanity),CampaignPassives=state.Passives,
                PlayerDocumentOverride=saved?.Player,EnemyDocumentOverride=saved?.Enemy};
            AddChild(duelView);expeditionNode=node.Id;
            var view=duelView;
            void Checkpoint(DuelSession session){
                if(expeditionNode!=node.Id)return;
                state.Hp=session.Player.Hp;state.Sanity=session.Player.Sp;state.Passives=session.ExportPassiveProgress("player");
                if(session.Phase=="Won"){
                    expeditionNode=null;state.BattlesWon++;state.Battle=null;AdvanceDuelExpedition(redraw:false);
                }else if(session.Phase is "Lost" or "Draw"){
                    expeditionNode=null;state.Defeated=true;state.Battle=null;SaveDuelExpedition();
                }else{
                    state.Battle=new(){Core=session.ExportCheckpoint(),Player=view.PlayerDocumentSnapshot,Enemy=view.EnemyDocumentSnapshot,Profile=view.CinematicState.Profile.Copy()};
                    SaveDuelExpedition();
                }
            }
            view.PlaybackCompleted+=Checkpoint;
            view.ExitRequested+=()=>{
                if(view.Busy)return;
                if(expeditionNode==node.Id)Checkpoint(view.Session);
                var closing=duelView;duelView=null;expeditionNode=null;
                if(IsInstanceValid(closing)){RemoveChild(closing!);closing!.QueueFree();}
                ShowDuelExpedition();
            };
            Checkpoint(view.Session);
        }catch(Exception e){
            if(IsInstanceValid(duelView)){var closing=duelView;duelView=null;RemoveChild(closing!);closing!.QueueFree();}
            Notice("Não foi possível iniciar o encontro V2: "+e.Message);
        }
    }
}
