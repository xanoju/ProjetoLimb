using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Core.Duel;

public partial class GameApp {
    private async Task AuditDuelExpedition(){
        string root=File.ReadAllText(ProjectSettings.GlobalizePath("res://../PrivateReview/current-shared-combat.txt")).Trim();
        string folder=Path.Combine(root,"campaign-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(folder);
        var checks=new List<string>();
        void Need(bool ok,string text){if(!ok)throw new Exception(text);checks.Add(text);}
        async Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        async Task Shot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder,name+".png"));}
        IEnumerable<Node> Walk(Node n){yield return n;foreach(var c in n.GetChildren())foreach(var a in Walk(c))yield return a;}
        void Press(string name)=>Walk(this).OfType<Button>().Single(b=>b.Name==name&&b.IsVisibleInTree()).EmitSignal(BaseButton.SignalName.Pressed);
        async Task Finish(bool render){
            if(!render){duelView!.SkipAnimation();await Frames();return;}
            int count=0;while(duelView!.Busy){await Frames(1);if(++count>10000)throw new Exception("Campaign presentation stalled.");}
            await Frames();
        }
        void ExitDuel()=>Walk(duelView!).OfType<Button>().Single(b=>b.Name=="DuelExit").EmitSignal(BaseButton.SignalName.Pressed);
        try{
            expeditionStoreOverride=Path.Combine(folder,"checkpoint-expedition.json");
            string game=ProjectSettings.GlobalizePath("res://"),library=Path.Combine(game,"CharacterLibrary");
            var fixture=JsonNode.Parse(File.ReadAllText(Directory.EnumerateFiles(root,"fixture.json",SearchOption.AllDirectories).Order().Last()))!;
            var player=CharacterLibrary.Read(library,fixture["player"]!.GetValue<string>()).DeepClone().AsObject();
            var guard=CharacterLibrary.Read(library,fixture["enemy"]!.GetValue<string>());
            string stamp=DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"),pid="campaign_player_"+stamp;
            player["id"]=pid;player["name"]="Expedição · paladino do editor";
            var counter=new PassiveDefinition{Id="campaign-counter",Name="Memória de caras",Goal=1000,Persistence="Campaign",Events=["COIN_HEADS"],Actions=[new(){Operation="Shield",Amount=0}]};
            player["passives"]=new JsonArray(new JsonObject{["id"]=counter.Id,["name"]=counter.Name,["description"]="Conta caras entre encontros",["enabled"]=true,["rules"]=JsonSerializer.SerializeToNode(counter,DuelCatalog.Json)});
            CharacterLibrary.Save(library,game,player,false);
            selectedDuelCharacter=pid;ShowNewDuelExpedition();await Frames();
            var pickers=Walk(content).OfType<OptionButton>().ToArray();
            int enemyIndex=Enumerable.Range(0,pickers[1].ItemCount).Single(i=>pickers[1].GetItemText(i).EndsWith(guard["id"]!.GetValue<string>()));
            pickers[1].Select(enemyIndex);Press("StartV2Expedition");await Frames();
            Need(duelExpedition!.Player==pid&&duelExpedition.CurrentNode=="gate","New campaign uses a character from the shared editor catalog");
            await Shot("01-campaign-map");
            Press("EditV2CampaignCharacter");await Frames();
            Need(characterStudio!.CurrentCharacterId==pid,"Campaign opens the actual selected character in Character Editor");
            characterStudio.CloseSharedAudit();await Frames();
            Need(title.Text.Contains("Portão"),"Closing Character Editor returns to the current campaign node");
            Press("ConfigureV2Encounter");await Frames();
            Need(combatManager!.Profile.Ally.Character==pid&&combatManager.LockedRoster is not null,"Campaign manager keeps the chosen roster and edits the real encounter profile");
            Walk(combatManager).OfType<Button>().Single(b=>b.Text=="Fechar").EmitSignal(BaseButton.SignalName.Pressed);await Frames();
            Press("EnterV2Encounter");await Frames(10);
            Need(duelView is{IsCampaignEncounter:true}&&duelView.Session.IsV2,"Campaign launches the actual V2 DuelView");
            Need(duelView!.PlayerDocumentSnapshot["id"]!.GetValue<string>()==pid&&duelView.Session.Cards("player").Count==1,"Saved editor deck and animation document reach campaign combat");
            duelView.Select(0);duelView.Confirm();await Finish(true);
            Need(duelView.Session.Phase=="Planning"&&duelExpedition.Battle is not null,"Full rendered round produces a resumable campaign checkpoint");
            var visual=duelView.VerifyCampaignVisualEvidence();
            File.WriteAllText(Path.Combine(folder,"campaign-visuals.json"),JsonSerializer.Serialize(visual,DuelCatalog.Json));
            Need(true,"Campaign renders each saved CARA/COROA animation and its exact damage impact frame");
            await Shot("02-rendered-round");
            string journal=JsonSerializer.Serialize(duelView.Session.Journal,DuelCatalog.Json);
            var reference=DuelSession.Restore(duelView.Session.ExportCheckpoint());
            bool speedTest=OS.GetCmdlineUserArgs().Any(a=>a.StartsWith("--duel-preferences="));
            if(speedTest)Walk(duelView).OfType<Button>().Single(b=>b.Name=="DuelSpeed4").EmitSignal(BaseButton.SignalName.Pressed);
            ExitDuel();await Frames();duelExpedition=null;ContinueDuelExpedition();await Frames();Press("EnterV2Encounter");await Frames(10);
            Need(JsonSerializer.Serialize(duelView!.Session.Journal,DuelCatalog.Json)==journal,"Save, close and reopen restore the same complete campaign journal");
            if(speedTest){Need(duelView.SpeedLevel==4,"User-selected playback speed survives closing and reopening the encounter");Walk(duelView).OfType<Button>().Single(b=>b.Name=="DuelSpeed3").EmitSignal(BaseButton.SignalName.Pressed);}
            Need(duelView.Session.PlayerV2.Passives[0].Progress==reference.PlayerV2.Passives[0].Progress,"Campaign passive progress survives reopening");
            reference.SelectCards("player",[reference.Cards("player").First(c=>c.State==CardZone.HAND).Id]);reference.ResolveSelected();
            duelView.Select(0);duelView.Confirm();await Finish(false);
            Need(JsonSerializer.Serialize(duelView.Session.Journal,DuelCatalog.Json)==JsonSerializer.Serialize(reference.Journal,DuelCatalog.Json),"Next resumed round matches uninterrupted deterministic replay");
            ExitDuel();await Frames();
            var loaded=DuelExpeditionStore.Load(expeditionStoreOverride,db);
            Need(loaded.Battle is not null&&Directory.EnumerateFiles(folder,"*.bak").Any(),"Campaign repository keeps active battle and previous save backups");
            string corrupt=Path.Combine(folder,"corrupt.json");File.WriteAllText(corrupt,File.ReadAllText(expeditionStoreOverride).Replace("\"Sha256\": \"","\"Sha256\": \"wrong"));
            try{DuelExpeditionStore.Load(corrupt,db);Need(false,"Corrupt campaign accepted");}catch(InvalidDataException){Need(true,"Corrupted campaign hash is rejected");}

            var weak=guard.DeepClone().AsObject();weak["id"]="campaign_target_"+stamp;weak["name"]="Expedição · alvo de validação";weak["stats"]!["hp"]=3;
            CharacterLibrary.Save(library,game,weak,false);
            expeditionStoreOverride=Path.Combine(folder,"full-expedition.json");CreateDuelExpedition(player,weak);await Frames();
            int encounters=0;
            while(!duelExpedition!.Completed){
                var node=db.Nodes.Single(n=>n.Id==duelExpedition.CurrentNode);
                if(node.Kind=="Battle"){
                    Press("EnterV2Encounter");await Frames();
                    int before=duelExpedition.BattlesWon;
                    duelView!.Select(0);duelView.Confirm();await Finish(encounters++==0);
                    Need(duelView.Session.Phase=="Won"&&duelView.Session.Journal.Count(e=>e.Kind=="Hit")==1,"Fatal first hit cancels later strikes in campaign node "+node.Id);
                    Need(duelExpedition.BattlesWon==before+1&&duelExpedition.Visited.Contains(node.Id),"Victory advances exactly one campaign node "+node.Id);
                    await Shot("victory-"+node.Id);ExitDuel();await Frames();
                    Need(duelExpedition.BattlesWon==before+1&&duelExpedition.Battle is null,"Exiting won duel does not duplicate campaign victory "+node.Id);
                }else{AdvanceDuelExpedition(node.Kind=="Event"?"rest":null);await Frames();}
            }
            Need(duelExpedition.BattlesWon==3&&duelExpedition.Visited.Contains("exit"),"Complete V2 route reaches the beacon with three real duels");
            Need(duelExpedition.Passives["campaign-counter"].Progress>0,"Campaign-scope coin counter carries between encounters");
            await Shot("03-campaign-complete");

            expeditionStoreOverride=Path.Combine(folder,"defeat-expedition.json");CreateDuelExpedition(weak,player);LaunchDuelExpedition();await Frames();
            duelView!.Select(0);duelView.Confirm();await Finish(false);
            Need(duelExpedition!.Defeated&&duelExpedition.Hp==0&&duelExpedition.CurrentNode=="gate","Defeat records zero HP without advancing campaign");
            ExitDuel();await Frames();
            Walk(content).OfType<Button>().Single(b=>b.Text=="Tentar o encontro novamente").EmitSignal(BaseButton.SignalName.Pressed);await Frames();
            Need(!duelExpedition.Defeated&&duelExpedition.Hp==3,"Explicit retry restores selected fighter's full HP");
            var final=DuelExpeditionStore.Load(expeditionStoreOverride,db);
            Need(!final.Defeated&&final.Battle is null,"Retry state survives repository reload");
            File.WriteAllText(Path.Combine(folder,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,player=pid,enemy=guard["id"]!.GetValue<string>()},DuelCatalog.Json));
            GD.Print("DUEL_EXPEDITION_PASS "+folder);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(folder,"failure.txt"),e.ToString());await Shot("failure");GD.PushError(e.ToString());GetTree().Quit(9);}
    }
}
