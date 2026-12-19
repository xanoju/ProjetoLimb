using System.Text.Json;
using Threadbound.Core.Duel;

internal static class CheckpointAssertions {
    internal static void Run(Action<bool,string> need){
        static string Json<T>(T data)=>JsonSerializer.Serialize(data,DuelCatalog.Json);
        static DuelCheckpoint Roundtrip(DuelCheckpoint data)=>JsonSerializer.Deserialize<DuelCheckpoint>(Json(data),DuelCatalog.Json)!;
        static DuelCatalog Catalog()=>new(){Policy="threadbound-v2",
            Player=new(){Name="Hero",MaxHp=1000,Skills=["a"],Deck=Enumerable.Range(0,9).Select(i=>new DeckCardDefinition{Id="copy"+i,SkillId="a"}).ToList()},
            Enemy=new(){Name="Enemy",MaxHp=1000,Skills=["b"],Deck=Enumerable.Range(0,9).Select(i=>new DeckCardDefinition{Id="copy"+i,SkillId="b"}).ToList()},
            Skills=[new(){Id="a",Name="A",BasePower=0,HeadsModifier=0,CoinCount=3},new(){Id="b",Name="B",BasePower=0,HeadsModifier=0,CoinCount=2}]};
        static void Pick(DuelSession s){
            foreach(string actor in new[]{"player","enemy"})s.SelectCards(actor,s.Cards(actor).Where(c=>c.State is CardZone.HAND or CardZone.SELECTED).Take(s.ActionLimit).Select(c=>c.Id));
        }
        var original=new DuelSession(Catalog(),912,continuation:new(734,13));
        for(int i=0;i<6;i++){Pick(original);original.ResolveSelected();}
        Pick(original);
        var checkpoint=Roundtrip(original.ExportCheckpoint());
        var restored=DuelSession.Restore(checkpoint);
        need(Json(original.Journal)==Json(restored.Journal),"Checkpoint restores complete event journal across six rounds and recycling");
        need(Json(original.Snapshot())==Json(restored.Snapshot()),"Checkpoint restores HP, SP, hands and draft selections");
        need(original.Draws==restored.Draws,"Checkpoint reproduces every RNG draw");
        original.ResolveSelected();restored.ResolveSelected();
        need(Json(original.Journal)==Json(restored.Journal),"Next round after reopening uses identical RNG, powers and damage");
        need(restored.Player.Hp==734&&checkpoint.InitialPlayer==new DuelContinuation(734,13),"Campaign initial HP/SP are included before first turn");
        checkpoint.Catalog.Player.Name="Snapshot independent";
        need(original.Catalog.Player.Name=="Hero","Export deep copies the mathematical catalog");

        var manual=Catalog();manual.Player.Passives=[new(){Id="manual",Name="Manual reward",Events=["TURN_STARTED"],Activation="Manual",Persistence="Campaign",Goal=1,Actions=[new(){Operation="StoreCard",CardId="a"}]}];
        var state=new DuelSession(manual,72);Pick(state);state.ActivatePassive("player","manual");
        string reward=state.Cards("player").Single(c=>c.State==CardZone.AVAILABLE).Id;
        state.TakeAvailableCard("player",reward);state.DrawCards("player",8);
        var recovered=DuelSession.Restore(Roundtrip(state.ExportCheckpoint()));
        need(Json(recovered.Journal)==Json(state.Journal),"Manual passive and reward replay preserve selection snapshots at each event");
        need(Json(recovered.Snapshot())==Json(state.Snapshot()),"Manual availability, activation, reward identity and extra hand slot persist");
        need(recovered.Cards("player").Count(c=>c.State is CardZone.HAND or CardZone.SELECTED)==6,"Passive-only sixth card survives save and reopen");
        need(Json(recovered.ExportPassiveProgress("player"))==Json(state.ExportPassiveProgress("player")),"Campaign passive counter/reward metadata persist");
        state.ResolveSelected();recovered.ResolveSelected();
        need(Json(state.Journal)==Json(recovered.Journal),"Manual actions followed by resolution remain deterministic");

        var passive=Catalog();passive.Player.Passives=[new(){Id="count",Name="Count",Events=["COIN_HEADS"],Goal=100,Persistence="Campaign",Actions=[new(){Operation="Shield",Amount=0}]}];
        var progress=new Dictionary<string,PassiveSavedState>{{"count",new(7,false,false,[])}};
        var imported=new DuelSession(passive,8,playerProgress:progress);progress["count"]=new(99,false,false,[]);
        var copy=DuelSession.Restore(Roundtrip(imported.ExportCheckpoint()));
        need(copy.PlayerV2.Passives[0].Progress==7,"Initial campaign progress is copied, independent of caller mutations");
        var external=new DuelSession(passive,8);external.ImportPassiveProgress("player",new Dictionary<string,PassiveSavedState>{{"count",new(4,false,false,[])}});
        need(DuelSession.Restore(Roundtrip(external.ExportCheckpoint())).PlayerV2.Passives[0].Progress==4,"Explicit pre-combat progress import is replayed");

        var terminal=Catalog();terminal.Skills[1].BasePower=10;var dead=new DuelSession(terminal,9,continuation:new(1,0));
        Pick(dead);dead.ResolveSelected();var loadedDead=DuelSession.Restore(Roundtrip(dead.ExportCheckpoint()));
        need(loadedDead.Phase=="Lost"&&loadedDead.Player.Hp==0,"Terminal checkpoint does not resurrect defeated fighter");
        need(Json(loadedDead.Journal)==Json(dead.Journal),"Fatal hit and cancellation of later hits persist");
        var bad=Roundtrip(imported.ExportCheckpoint());bad.JournalHash="wrong";
        try{DuelSession.Restore(bad);need(false,"Corrupt replay accepted");}catch(InvalidDataException){need(true,"Replay with invalid journal hash is rejected");}
        bad=Roundtrip(imported.ExportCheckpoint());bad.Version=2;
        try{DuelSession.Restore(bad);need(false,"Unknown checkpoint version accepted");}catch(InvalidDataException){need(true,"Unknown checkpoint version is rejected");}
        try{new DuelSession(Catalog(),1,continuation:new(0,0));need(false,"Zero initial HP accepted");}catch(InvalidDataException){need(true,"Invalid campaign continuation is rejected");}
    }
}
