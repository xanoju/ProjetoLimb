using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    internal async Task<JsonObject> CreateSharedAuthoringFixture(string folder){
        string stamp=DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"),pid="integracao_player_"+stamp,eid="integracao_guard_"+stamp;
        doc=CharacterLibrary.Read(Root,"paladino_duelo").DeepClone().AsObject();doc["id"]=pid;doc["name"]="Integração · Paladino";
        doc["stats"]!["hp"]=600;doc["stats"]!["stagger_thresholds"]=new JsonArray();
        doc["skills"]=new JsonArray();doc["passives"]=new JsonArray();doc.Remove("combat_v2");
        selectedSkill=selectedCoin=0;RefreshAll();AddSkill();
        skillName.Text="Três moedas · animações independentes";skillName.EmitSignal(LineEdit.SignalName.TextChanged,skillName.Text);
        basePower.Value=8;coinCount.Value=3;
        var manifests=Directory.GetFiles(Path.Combine(GameRoot,"Animations/Ready"),"animation.json",SearchOption.AllDirectories)
            .Select(path=>(Path:path,Data:CharacterAnimationImport.ReadValidated(path,GameRoot))).ToArray();
        var expected=new JsonArray();
        IEnumerable<Node> Walk(Node node){yield return node;foreach(var child in node.GetChildren())foreach(var n in Walk(child))yield return n;}
        for(int i=0;i<3;i++)foreach(string variant in new[]{"heads","tails","victory","destroyed"}){
            int face=variant=="tails"?1:0;char letter=(char)('A'+i*2+face);
            string target=CharacterAnimationImport.CoinAnimation(doc,S(Skill!,"id"),i,variant);
            var ready=variant=="destroyed"?manifests.First(x=>S(x.Data,"name").StartsWith("V2 - Defesa destruida "+(i+1),StringComparison.Ordinal)):manifests.First(x=>S(x.Data,"name").StartsWith("Teste "+letter+" ",StringComparison.Ordinal));
            CharacterAnimationImport.Apply(doc,target,ready.Path,GameRoot);selectedCoin=i;side=variant;RefreshSkillFrames();
            OpenCoinTiming();var modal=canvas.GetChildren().OfType<Control>().Last();var inputs=Walk(modal).OfType<SpinBox>().ToArray();
            inputs[0].Value=1;inputs[1].Value=.6+i*.12+face*.07;inputs[4].Value=2;inputs[5].Value=.04;inputs[6].Value=3+i;inputs[7].Value=2;inputs[8].Value=1+i*.05;
            expected.Add(new JsonObject{["coin"]=i+1,["variant"]=variant,["animation"]=target,["timing"]=Skill!["coins"]![i]![variant+"_timing"]!.DeepClone(),["first_sprite"]=FindAnimation(target)!["frames"]![0]!["sprite"]!.DeepClone()});
            if(i==1&&variant=="tails"){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder,"timing-moeda2-coroa.png"));}
            CloseModal(modal);
        }
        Save();if(dirty){File.WriteAllText(Path.Combine(folder,"fixture-validation-failure.json"),doc.ToJsonString(CharacterLibrary.Pretty));throw new Exception("A ficha não foi salva pelo editor: "+string.Join(" | ",CharacterLibrary.Validate(doc,GameRoot)));}
        var enemy=CharacterLibrary.Read(Root,"brawler_robot").DeepClone().AsObject();
        enemy["id"]=eid;enemy["name"]="Integração · alvo com guarda";enemy["stats"]!["hp"]=600;enemy["stats"]!["stagger_thresholds"]=new JsonArray();
        var guard=enemy["skills"]!.AsArray().First(s=>s!["type"]!.GetValue<string>()=="defense")!.DeepClone();
        guard["base_power"]=0;guard["heads_modifier"]=0;guard["tails_modifier"]=0;guard["coins"]![0]!["power"]=0;
        enemy["skills"]=new JsonArray(guard);enemy["passives"]=new JsonArray();enemy.Remove("combat_v2");
        CharacterLibrary.Save(Root,GameRoot,enemy,false);
        return new JsonObject{["player"]=pid,["enemy"]=eid,["skill"]=S(Skill!,"id"),["bindings"]=expected};
    }
    internal void VerifySharedAuthoringFixture(JsonObject fixture){
        if(S(doc,"id")!=S(fixture,"player"))throw new Exception("Editor reabriu outra ficha.");
        foreach(var item in fixture["bindings"]!.AsArray()){
            int i=item!["coin"]!.GetValue<int>()-1;string variant=S(item,"variant");
            var coin=Skills[0]!["coins"]![i]!;
            if(S(coin,variant)!=S(item,"animation")||coin[variant+"_timing"]!.ToJsonString()!=item["timing"]!.ToJsonString())
                throw new Exception("Vínculo/timing mudou após reabrir: "+i+"/"+variant);
        }
    }
    internal void CloseSharedAudit()=>ExitRequested?.Invoke();
    internal SharedCombatPreview OpenSharedAuditPreview(){
        OpenSharedCombatPreview();
        IEnumerable<Node> Walk(Node n){yield return n;foreach(var c in n.GetChildren())foreach(var d in Walk(c))yield return d;}
        return Walk(canvas).OfType<SharedCombatPreview>().Last();
    }
}
