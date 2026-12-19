using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Core.Duel;

public partial class CharacterStudio {
    private Button victoryButton=null!;
    private string FaceLabel=>side=="heads"?"CARA":side=="tails"?"COROA":"VITÓRIA · ATAQUE";
    private JsonObject EnsureDestroyed(JsonObject coin){
        if(FindAnimation(S(coin,"destroyed")) is{} found)return found;var a=Idle.DeepClone().AsObject();a["id"]=Id("destroyed");a["name"]="Reação segura · substitua pela sua animação";a["impact_frame"]=0;Animations.Add(a);coin["destroyed"]=S(a,"id");coin["destroyed_timing"]=new JsonObject{["duration_seconds"]=.22,["impact_frame"]=0};Changed();return a;
    }
    private JsonObject EnsureVictory(JsonObject coin){if(FindAnimation(S(coin,"victory")) is{} a)return a;var source=FindAnimation(S(coin,"heads"))??Idle;var clone=source.DeepClone().AsObject();clone["id"]=Id("victory");clone["name"]="Ataque da vitória / empate";Animations.Add(clone);coin["victory"]=S(clone,"id");if(coin["heads_timing"] is not null)coin["victory_timing"]=coin["heads_timing"]!.DeepClone();Changed();return clone;}
    private void EnsureV2EditorData(){
        if(doc["combat_v2"] is not JsonObject)doc["combat_v2"]=new JsonObject();var data=doc["combat_v2"]!.AsObject();
        var legacy=DuelCatalog.Load(System.IO.Path.Combine(GameRoot,"Resources/Data/Duel/duel.json"));var original=S(doc,"duel_actor")=="enemy"?legacy.Enemy:legacy.Player;
        if(data["deck"] is not JsonArray)data["deck"]=new JsonArray(Skills.Where(s=>s!["type"]?.GetValue<string>()!="passive"&&s!["special"]?.GetValue<bool>()!=true&&S(s!,"core_skill_id")!=original.SpecialSkill).Select((s,i)=>(JsonNode?)new JsonObject{["id"]="card_"+(i+1),["skill_id"]=S(s!,"id")}).ToArray());
        if(data["passives_configured"]?.GetValue<bool>()!=true&&!(doc["passives"]?.AsArray().Any(p=>p?["rules"] is not null)??false)){
            var migrated=CharacterCombatV2.Apply(legacy,doc,original);foreach(var p in migrated.Passives){foreach(var action in p.Actions){var source=Skills.FirstOrDefault(s=>CharacterCombatV2.RuntimeId(doc,s!)==action.CardId);if(source is not null)action.CardId=S(source,"id");}doc["passives"]??=new JsonArray();doc["passives"]!.AsArray().Add(new JsonObject{["id"]=Id("passive"),["name"]=p.Name,["description"]=p.Description,["enabled"]=true,["rules"]=JsonSerializer.SerializeToNode(p,DuelCatalog.Json)});}
        }
        data["passives_configured"]=true;
    }
    private VBoxContainer V2Scroll(Control body,float x,float y,float w,float h){var scroll=Place(new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled},body,x,y,w,h);var box=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};box.AddThemeConstantOverride("separation",10);scroll.AddChild(box);return box;}
    private Label V2Text(Container p,string text,int size=16){var l=new Label{Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart,SizeFlagsHorizontal=SizeFlags.ExpandFill};l.AddThemeFontSizeOverride("font_size",size);p.AddChild(l);return l;}
    private void V2Button(Container p,string text,Action action,string name=""){var b=new Button{Text=text,Name=name.Length>0?name:"Button",CustomMinimumSize=new(0,34)};p.AddChild(b);b.Pressed+=()=>{try{action();}catch(Exception ex){Report(ex.Message,true);}};}
    private LineEdit V2Line(Container p,string label,string value,Action<string> change,string name=""){V2Text(p,label,14);var e=new LineEdit{Text=value,Name=name.Length>0?name:"LineEdit",CustomMinimumSize=new(0,34)};p.AddChild(e);e.TextChanged+=v=>change(v);return e;}
    private SpinBox V2Number(Container p,string label,double value,double min,double max,double step,Action<double> change,string name=""){var row=new HBoxContainer();p.AddChild(row);V2Text(row,label,14);var s=new SpinBox{MinValue=min,MaxValue=max,Step=step,Value=value,CustomMinimumSize=new(150,34),Name=name.Length>0?name:"Number"};row.AddChild(s);s.ValueChanged+=v=>change(v);return s;}
    private OptionButton V2Option(Container p,string label,string[] options,string current,Action<string> change,string name=""){var row=new HBoxContainer();p.AddChild(row);V2Text(row,label,14);var e=new OptionButton{CustomMinimumSize=new(270,34),Name=name.Length>0?name:"Option",SizeFlagsHorizontal=SizeFlags.ExpandFill};row.AddChild(e);foreach(string option in options)e.AddItem(option);e.Select(Math.Max(0,Array.IndexOf(options,current)));e.ItemSelected+=i=>change(options[(int)i]);return e;}
    private CheckBox V2Check(Container p,string label,bool value,Action<bool> change,string name=""){var b=new CheckBox{Text=label,ButtonPressed=value,Name=name.Length>0?name:"Check"};p.AddChild(b);b.Toggled+=v=>change(v);return b;}
    private void OpenV2Deck(){
        EnsureV2EditorData();var deck=doc["combat_v2"]!["deck"]!.AsArray();var modal=Modal("DECK · INSTÂNCIAS E CARTAS ESPECIAIS",1180,790,out var body);
        Label(body,"Mão normal: 5 (+1 recompensa) · cartas PASSIVA vão direto para a barra lateral e não entram na mão.",25,75,1125,35,17,Gold);
        var available=Place(new ItemList(),body,25,125,475,485);var list=Place(new ItemList(),body,530,125,625,485);int source=0,target=0;
        var combatSkills=new List<JsonObject>();
        void Refresh(){
            combatSkills=Skills.OfType<JsonObject>().Where(s=>S(s,"type")!="passive").ToList();
            available.Clear();foreach(var s in combatSkills)available.AddItem(S(s,"name")+(s["special"]?.GetValue<bool>()==true?" [ESPECIAL]":""));
            list.Clear();foreach(var c in deck){var sk=Skills.FirstOrDefault(s=>S(s!,"id")==S(c!,"skill_id"));string suffix=sk is not null&&S(sk,"type")=="passive"?" [PASSIVA · LATERAL]":"";list.AddItem((sk is null?"REFERÊNCIA AUSENTE":S(sk,"name"))+suffix+" · "+S(c!,"id"));}
            if(available.ItemCount>0)available.Select(Math.Clamp(source,0,available.ItemCount-1));if(list.ItemCount>0)list.Select(Math.Clamp(target,0,list.ItemCount-1));
        }
        available.ItemSelected+=i=>source=(int)i;list.ItemSelected+=i=>target=(int)i;
        Btn(body,"+ Adicionar cópia ao deck",25,630,475,39,()=>{if(combatSkills.Count==0)return;deck.Add(new JsonObject{["id"]=Id("card"),["skill_id"]=S(combatSkills[Math.Clamp(source,0,combatSkills.Count-1)],"id")});Changed();Refresh();});
        Btn(body,"Remover instância",530,630,210,39,()=>{if(deck.Count==0)return;deck.RemoveAt(Math.Min(target,deck.Count-1));Changed();Refresh();});
        void Move(int d){int n=target+d;if(target<0||target>=deck.Count||n<0||n>=deck.Count)return;var c=deck[target]!.DeepClone();deck.RemoveAt(target);deck.Insert(n,c);target=n;Changed();Refresh();}
        Btn(body,"↑ Ordem",752,630,145,39,()=>Move(-1));Btn(body,"↓ Ordem",910,630,145,39,()=>Move(1));
        Btn(body,"Criar nova carta",25,703,260,39,()=>{CloseModal(modal);AddSkill();OpenV2CardData();});
        Btn(body,"HP / SP / DEFESA",305,703,285,39,OpenV2Attributes);
        Btn(body,"Salvar ficha",615,703,260,39,Save,true);Btn(body,"Concluir",895,703,260,39,()=>CloseModal(modal));Refresh();
    }
    private void OpenV2Attributes(){
        doc["stats"]??=new JsonObject();var stats=doc["stats"]!.AsObject();var modal=Modal("ATRIBUTOS DO PERSONAGEM",760,610,out var body);var box=V2Scroll(body,25,85,710,440);
        V2Number(box,"HP máximo",CharacterCombatV2.Number(stats,"hp",120),1,10000,1,v=>{stats["hp"]=(int)v;Changed();},"V2CharacterHp");V2Number(box,"Sanidade inicial",CharacterCombatV2.Number(stats,"sanity",0),-45,45,1,v=>{stats["sanity"]=(int)v;Changed();});V2Number(box,"Defesa (atributo técnico existente)",CharacterCombatV2.Number(stats,"defense_level",10),1,1000,1,v=>{stats["defense_level"]=(int)v;Changed();});
        var catalog=DuelCatalog.Load(System.IO.Path.Combine(GameRoot,"Resources/Data/Duel/duel.json"));var original=S(doc,"duel_actor")=="enemy"?catalog.Enemy:catalog.Player;var thresholds=(stats["stagger_thresholds"] as JsonArray)?.Select(x=>x!.GetValue<int>()).ToList()??original.StaggerThresholds;
        int[] values=Enumerable.Range(0,3).Select(i=>i<thresholds.Count?thresholds[i]:0).ToArray();V2Text(box,"LIMIARES DE STAGGER · 0 desativa o slot; devem ser distintos e inferiores ao HP.",14);
        for(int i=0;i<3;i++){int slot=i;V2Number(box,"Limiar "+(i+1),values[i],0,9999,1,v=>{values[slot]=(int)v;stats["stagger_thresholds"]=new JsonArray(values.Where(x=>x>0).Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());Changed();});}
        Btn(body,"Concluir",475,545,260,36,()=>CloseModal(modal),true);
    }
    private void OpenV2CardData(){
        if(Skill is not{} sk)return;EnsureV2EditorData();
        if(S(sk,"type")=="passive"){OpenV2PassiveCardRules(sk);return;}
        var source=DuelCatalog.Load(System.IO.Path.Combine(GameRoot,"Resources/Data/Duel/duel.json"));var known=source.Skills.FirstOrDefault(s=>s.Id==S(sk,"core_skill_id"));sk["element"]??=known?.Affinity??"Ember";sk["physical"]??=known?.Physical??"Slash";sk["effects"]??=JsonSerializer.SerializeToNode(known?.Effects??new List<DuelEffect>(),DuelCatalog.Json);if(known is not null)sk["special"]??=known.Id==source.Player.SpecialSkill||known.Id==source.Enemy.SpecialSkill;
        var modal=Modal("CARTA · PODER, ELEMENTO, EFEITOS E EVOLUÇÃO",1100,850,out var body);var box=V2Scroll(body,25,80,1050,690);
        V2Text(box,"Regras V2: cada moeda = base + modificador da face. Configuração por carta; sprites e timings continuam independentes por moeda.",16);
        V2Number(box,"Poder base",CharacterCombatV2.Number(sk,"base_power",4),0,100,1,v=>{sk["base_power"]=(int)v;Changed();RefreshSkill();},"V2CardBase");
        V2Number(box,"Modificador CARA",CharacterCombatV2.Number(sk,"heads_modifier",CharacterCombatV2.Number(sk["coins"]![0],"power",2)),-30,30,1,v=>{sk["heads_modifier"]=(int)v;foreach(var c in sk["coins"]!.AsArray())c!["power"]=(int)v;Changed();},"V2CardHeads");
        V2Number(box,"Modificador COROA",CharacterCombatV2.Number(sk,"tails_modifier",0),-30,30,1,v=>{sk["tails_modifier"]=(int)v;Changed();},"V2CardTails");
        V2Option(box,"Elemento (Ember = FOGO)",["Ember","Tide","Thorn","Gale","Gloom","Gold","Spark"],S(sk,"element","Ember"),v=>{sk["element"]=v;Changed();},"V2CardElement");
        V2Option(box,"Tipo físico",["Slash","Pierce","Blunt"],S(sk,"physical","Slash"),v=>{sk["physical"]=v;Changed();});
        V2Check(box,"Retenção explícita: permanece na mão no fim da rodada",sk["retain"]?.GetValue<bool>()??false,v=>{sk["retain"]=v;Changed();},"V2CardRetain");
        V2Check(box,"Carta especial (recompensa de passiva; não entra automaticamente no deck)",sk["special"]?.GetValue<bool>()??false,v=>{sk["special"]=v;Changed();});
        V2Text(box,"EFEITOS EXECUTÁVEIS · Sanity, Shield e Burn; somente os gatilhos listados. Nenhuma economia ou nível de upgrade é inventado.",15);
        sk["effects"]??=new JsonArray();var effects=sk["effects"]!.AsArray();var effectBox=new VBoxContainer();box.AddChild(effectBox);
        void Effects(){ClearChildren(effectBox);foreach(var e in effects.OfType<JsonObject>().ToArray()){var panel=new VBoxContainer();effectBox.AddChild(panel);V2Option(panel,"Quando",["OnClashWin","OnClashLose","OnHit","OnHeadsHit","OnTailsHit","SkillEnd"],S(e,"Trigger","OnHit"),v=>{e["Trigger"]=v;Changed();});V2Option(panel,"Operação",["Sanity","Shield","Burn"],S(e,"Operation","Shield"),v=>{e["Operation"]=v;Changed();});V2Option(panel,"Alvo",["Self","Enemy"],S(e,"Target","Self"),v=>{e["Target"]=v;Changed();});V2Number(panel,"Quantidade",CharacterCombatV2.Number(e,"Amount",1),-45,45,1,v=>{e["Amount"]=(int)v;Changed();});V2Number(panel,"Moeda (0 = todas; somente efeitos de impacto)",CharacterCombatV2.Number(e,"Coin",0),0,sk["coins"]!.AsArray().Count,1,v=>{e["Coin"]=v==0?null:JsonValue.Create((int)v);Changed();});V2Button(panel,"Remover efeito",()=>{effects.Remove(e);Changed();Effects();});}}
        V2Button(box,"+ Efeito de combate",()=>{effects.Add(new JsonObject{["Trigger"]="OnHit",["Operation"]="Shield",["Target"]="Self",["Amount"]=1});Changed();Effects();});Effects();
        sk["evolution"]??=new JsonObject();V2Line(box,"ID/referência de evolução (metadado; sem níveis automáticos)",S(sk["evolution"]!,"source"),v=>{sk["evolution"]!["source"]=v;Changed();});V2Line(box,"Notas de aprimoramento",S(sk["evolution"]!,"note"),v=>{sk["evolution"]!["note"]=v;Changed();});
        V2Text(box,string.Join("\n",CharacterCombatV2.Warnings(doc)),14);Btn(body,"Concluir",810,790,265,36,()=>{RefreshSkill();RefreshCards();CloseModal(modal);},true);
    }
    private void BuildPassiveDefinitionEditor(VBoxContainer fields,PassiveDefinition p,JsonObject? identityNode,Action store,Action? onIdentityChanged=null){
        V2Line(fields,"Nome",identityNode is not null?S(identityNode,"name"):p.Name,v=>{if(identityNode is not null)identityNode["name"]=v;p.Name=v;store();onIdentityChanged?.Invoke();},"V2PassiveName");
        V2Line(fields,"Descrição/tooltip",identityNode is not null?S(identityNode,"description"):p.Description,v=>{if(identityNode is not null)identityNode["description"]=v;p.Description=v;store();onIdentityChanged?.Invoke();});
        V2Line(fields,"Ícone opcional (caminho res:// · vazio usa sprite do card)",p.Icon,v=>{p.Icon=v;store();});
        V2Check(fields,"Regra habilitada",p.Enabled,v=>{p.Enabled=v;store();});
        V2Number(fields,"Objetivo do contador",p.Goal,1,1000000,1,v=>{p.Goal=(int)v;store();},"V2PassiveGoal");
        V2Number(fields,"Incremento por evento correspondente",p.Increment,1,1000000,1,v=>{p.Increment=(int)v;store();});
        V2Option(fields,"Ativação",["Automatic","Manual","ClashReaction","PreDamageReaction"],p.Activation,v=>{p.Activation=v;store();},"V2PassiveActivation");
        var reactionBox=new VBoxContainer();fields.AddChild(reactionBox);
        void RenderReactionWindow(){
            ClearChildren(reactionBox);
            if(p.Activation=="ClashReaction"){
                string[] opts=["OnExchangeLost","OnExchangeWon","OnExchangeTie","Any"];
                if(!opts.Contains(p.ReactionTrigger)){p.ReactionTrigger="OnExchangeLost";store();}
                V2Option(reactionBox,"Janela de reação",opts,p.ReactionTrigger,v=>{p.ReactionTrigger=v;store();},"V2PassiveReactionTrigger");
                V2Text(reactionBox,"Pausa no impacto da troca do Clash se esta passiva estiver disponível e o gatilho bater.",13);
            }else if(p.Activation=="PreDamageReaction"){
                string[] opts=["OnClashWon","OnClashLost","Any"];
                if(!opts.Contains(p.ReactionTrigger)){p.ReactionTrigger="Any";store();}
                V2Option(reactionBox,"Janela de reação",opts,p.ReactionTrigger,v=>{p.ReactionTrigger=v;store();},"V2PassiveReactionTrigger");
                V2Text(reactionBox,"Pausa no Cut-in / Aura de vitória antes de iniciar a fase de dano.",13);
            }
        }
        RenderReactionWindow();
        if(fields.GetChildren().OfType<HBoxContainer>().LastOrDefault(r=>r.GetChildren().OfType<OptionButton>().Any(o=>o.Name=="V2PassiveActivation")) is{} actRow
            && actRow.GetChildren().OfType<OptionButton>().FirstOrDefault(o=>o.Name=="V2PassiveActivation") is{} actOpt){
            actOpt.ItemSelected+=_=>RenderReactionWindow();
        }
        V2Check(fields,"Repetível após consumo/reset",p.Repeatable,v=>{p.Repeatable=v;store();});
        V2Number(fields,"Consumir do contador",p.Consume,0,1000000,1,v=>{p.Consume=(int)v;store();});
        V2Option(fields,"Consumir quando",["Activation","CardPlayed","Never"],p.ConsumeOn,v=>{p.ConsumeOn=v;store();});
        V2Option(fields,"Reset explícito",["Never","TurnStarted","TurnEnded","Activation","RewardPlayed"],p.Reset,v=>{p.Reset=v;store();});
        V2Option(fields,"Persistência do contador",["Battle","Campaign"],p.Persistence,v=>{p.Persistence=v;store();});
        V2Text(fields,"EVENTOS · CoinRolled/Heads/Tails preservam a face original (estado PENDING); COIN_SURVIVED filtra as preservadas. Sem condição Actor, conta eventos do próprio personagem.",14);
        foreach(string ev in CombatV2Validation.Events)V2Check(fields,ev,p.Events.Contains(ev),v=>{if(v&&!p.Events.Contains(ev))p.Events.Add(ev);else if(!v)p.Events.Remove(ev);store();});
        V2Text(fields,"CONDIÇÕES COMPOSTAS · ALL = todas; ANY = alguma. Campos numéricos aceitam Gte/Lte.",15);var tree=new VBoxContainer();fields.AddChild(tree);
        void Conditions(){ClearChildren(tree);ConditionEditor(tree,p.Condition,store,Conditions,0);}Conditions();
        V2Text(fields,"AÇÕES / RECOMPENSAS · AddCardToHand pode ocupar o sexto espaço de passiva; se os seis estiverem ocupados, guarda. UnlockCard/StoreCard aguardam o usuário trazer para a mão.",14);var actions=new VBoxContainer();fields.AddChild(actions);
        void Actions(){ClearChildren(actions);foreach(var a in p.Actions.ToArray()){var area=new VBoxContainer();area.AddThemeConstantOverride("separation",6);actions.AddChild(area);V2Option(area,"Operação",CombatV2Validation.Operations,a.Operation,v=>{a.Operation=v;store();Actions();});V2Option(area,"Alvo",["Self","Enemy"],a.Target,v=>{a.Target=v;store();});
            if(a.Operation is "UnlockCard" or "StoreCard" or "AddCardToHand"){var choices=Skills.Where(s=>S(s!,"type")!="passive").ToDictionary(s=>S(s!,"name")+" · "+S(s!,"id"),s=>S(s!,"id"));if(choices.Count>0){if(!choices.Values.Contains(a.CardId)){a.CardId=choices.Values.First();store();}V2Option(area,"Carta",choices.Keys.ToArray(),choices.First(x=>x.Value==a.CardId).Key,v=>{a.CardId=choices[v];store();});}V2Check(area,"Exaurir após uso (senão vai ao cemitério)",a.ExhaustAfterPlay,v=>{a.ExhaustAfterPlay=v;store();});}
            else if(a.Operation=="Transform")V2Option(area,"Animação de transformação / Idle",Animations.Select(x=>S(x!,"id")).ToArray(),a.Value,v=>{a.Value=v;store();});
            else if(a.Operation=="DestroyOpponentCoin")V2Text(area,"Destrói a moeda do oponente que venceu a troca atual do Clash (ideal para ClashReaction).",13);
            else V2Number(area,a.Operation=="ReduceIncomingDamage"?"Redução (0,5 = 50%)":"Quantidade",a.Amount,a.Operation=="ReduceIncomingDamage"?0:a.Operation=="Sanity"||a.Operation=="PowerModifier"?-100:0,a.Operation=="ReduceIncomingDamage"?1:10000,a.Operation=="ReduceIncomingDamage"?.05:1,v=>{a.Amount=v;store();});
            if(a.Operation is "ReduceIncomingDamage" or "PowerModifier" or "Transform" or "PreventDefeat")V2Option(area,"Duração do modificador",["Clash","Turn","Battle"],a.Duration,v=>{a.Duration=v;store();});V2Button(area,"− Remover ação",()=>{p.Actions.Remove(a);store();Actions();});}}
        Actions();V2Button(fields,"+ Ação",()=>{p.Actions.Add(new(){Operation="Shield",Amount=1});store();Actions();});V2Text(fields,"PowerModifier substitui o modificador de poder pelo período configurado; Transform troca o Idle por uma animação da própria ficha; PreventDefeat concede cargas explícitas de sobrevivência com 1 HP. Reduções não se multiplicam: a última regra correspondente define o valor.",14);
    }
    private void OpenV2PassiveCardRules(JsonObject sk){
        var modal=Modal("CARTA PASSIVA (LATERAL) · REGRA E GATILHO",1100,850,out var body);
        var fields=V2Scroll(body,25,80,1050,690);
        var rulesNode=CharacterCombatV2.EnsurePassiveRules(sk);
        var p=JsonSerializer.Deserialize<PassiveDefinition>(rulesNode.ToJsonString(),DuelCatalog.Json)!;
        p.Id="card_passive_"+S(sk,"id");
        p.Name=S(sk,"name");
        p.Description=S(sk,"description");
        void Store(){sk["passive_rules"]=JsonSerializer.SerializeToNode(p,DuelCatalog.Json);Changed();}
        V2Text(fields,"Esta carta tem tipo PASSIVA: aparece automaticamente na barra lateral do combate (sem ocupar a mão) e acumula progresso conforme a regra configurada abaixo.",15);
        BuildPassiveDefinitionEditor(fields,p,sk,Store,()=>{RefreshSkill();RefreshCards();});
        Btn(body,"Concluir",810,790,265,36,()=>{RefreshSkill();RefreshCards();CloseModal(modal);},true);
    }
    private void OpenV2Passives(){
        EnsureV2EditorData();doc["passives"]??=new JsonArray();var passives=doc["passives"]!.AsArray();var modal=Modal("PASSIVAS · CONSTRUTOR VISUAL DE REGRAS V2",1320,870,out var body);var list=Place(new ItemList(),body,25,86,300,625);var fields=V2Scroll(body,345,86,950,690);int selected=0;
        void Refresh(){list.Clear();foreach(var n in passives)list.AddItem(S(n!,"name")+(n?["rules"] is null?" [DESCRIÇÃO]":""));if(passives.Count>0)list.Select(selected=Math.Clamp(selected,0,passives.Count-1));}
        void Edit(){ClearChildren(fields);if(passives.Count==0){V2Text(fields,"Crie uma regra. Operações disponíveis são listadas e validadas; não há execução de C# ou lógica arbitrária.");return;}var node=passives[selected]!.AsObject();
            if(node["rules"] is not JsonObject){V2Text(fields,S(node,"description"));V2Text(fields,"Descrição legada preservada; sem regra executável. Crie uma nova passiva no construtor abaixo.");return;}
            var p=JsonSerializer.Deserialize<PassiveDefinition>(node["rules"]!.ToJsonString(),DuelCatalog.Json)!;
            void Store(){node["rules"]=JsonSerializer.SerializeToNode(p,DuelCatalog.Json);node["enabled"]=p.Enabled;Changed();}
            BuildPassiveDefinitionEditor(fields,p,node,Store,Refresh);
        }
        list.ItemSelected+=i=>{selected=(int)i;Edit();};
        Btn(body,"+ Nova regra",25,735,300,39,()=>{var p=new PassiveDefinition{Id=Id("passive"),Name="Nova passiva",Events=["COIN_HEADS"],Goal=1,Actions=[new(){Operation="Shield",Amount=1}]};passives.Add(new JsonObject{["id"]=p.Id,["name"]=p.Name,["description"]="",["enabled"]=true,["rules"]=JsonSerializer.SerializeToNode(p,DuelCatalog.Json)});selected=passives.Count-1;Changed();Refresh();Edit();});
        Btn(body,"Excluir regra selecionada",25,785,300,39,()=>{if(passives.Count==0)return;Confirm("Excluir esta definição de passiva?",()=>{passives.RemoveAt(selected);Changed();Refresh();Edit();});});Btn(body,"Salvar ficha",765,795,250,39,Save,true);Btn(body,"Concluir",1035,795,260,39,()=>CloseModal(modal));Refresh();Edit();
    }
    private void ConditionEditor(VBoxContainer parent,PassiveCondition c,Action store,Action rebuild,int depth){
        var panel=new VBoxContainer();panel.AddThemeConstantOverride("separation",5);parent.AddChild(panel);V2Text(panel,new string('·',depth*2)+" CONDIÇÃO",13);string mode=c.Mode=="ANY"?"ANY":c.All.Count>0?"ALL":c.Any.Count>0?"ANY":c.Field.Length>0?"FIELD":"ALL";
        V2Option(panel,"Combinação",["ALL","ANY","FIELD"],mode,v=>{c.Mode=v;c.All.Clear();c.Any.Clear();c.Field=v=="FIELD"?"Element":"";c.Value=v=="FIELD"?"Ember":"";if(v=="ANY")c.Any.Add(new(){Field="Element",Value="Ember"});store();rebuild();});
        if(mode=="FIELD"){V2Option(panel,"Campo",CombatV2Validation.Fields,c.Field,v=>{c.Field=v;store();});V2Option(panel,"Operador",["Eq","NotEq","Gte","Lte"],c.Operator,v=>{c.Operator=v;store();});if(c.Field=="CardId"){var choices=Skills.ToDictionary(s=>S(s!,"name")+" · "+S(s!,"id"),s=>S(s!,"id"));if(choices.Count>0)V2Option(panel,"Carta",choices.Keys.ToArray(),choices.FirstOrDefault(p=>p.Value==c.Value).Key??choices.Keys.First(),v=>{c.Value=choices[v];store();});}else V2Line(panel,"Valor (HEADS/TAILS, SURVIVED/DESTROYED, Ember…)",c.Value,v=>{c.Value=v;store();});}
        else{var children=mode=="ANY"?c.Any:c.All;foreach(var child in children.ToArray()){ConditionEditor(panel,child,store,rebuild,depth+1);V2Button(panel,"Remover condição acima",()=>{children.Remove(child);store();rebuild();});}V2Button(panel,"+ Condição neste grupo",()=>{children.Add(new(){Field="Element",Value="Ember"});store();rebuild();});}
    }
}
