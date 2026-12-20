using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    private Control Modal(string title,float width,float height,out Control body,Action? onDismiss=null) {
        var shade=Place(new Control(),canvas,0,0,1680,945);
        Place(new ColorRect{Color=new Color(0,0,0,.78f)},shade,0,0,1680,945);
        body=Panel(shade,(1680-width)/2,(945-height)/2,width,height);
        var modalTitle=Label(body,title,24,14,width-85,36,21,IAPunkTheme.InkText);
        modalTitle.Name="ModalTitleLabel";
        IAPunkWorkshopTheme.Caption(modalTitle);
        Place(new ColorRect{Color=IAPunkTheme.Ink,MouseFilter=MouseFilterEnum.Ignore},body,20,62,width-40,3);
        Btn(body,"×",width-60,17,36,34,()=>{CloseModal(shade);onDismiss?.Invoke();}).Name="CEModalDismiss";
        return shade;
    }
    private void CloseModal(Control modal) {if(IsInstanceValid(modal)){modal.GetParent().RemoveChild(modal);modal.QueueFree();}}
    private void Confirm(string message,Action confirmed,Action? cancelled=null) {
        var modal=Modal("CONFIRMAR ALTERAÇÃO",650,245,out var body);
        var text=Label(body,message,25,78,600,88,18);text.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        Btn(body,"Cancelar",285,187,150,36,()=>{CloseModal(modal);cancelled?.Invoke();});
        Btn(body,"Confirmar",451,187,174,36,()=>{CloseModal(modal);confirmed();},true);
    }
    private void ConfirmLeave(Action next) {
        if(!dirty){next();return;}
        Confirm("Existem alterações não salvas. Deseja descartá-las e continuar?",next,RefreshAll);
    }
    private void Load(string id) {doc=CharacterLibrary.Read(Root,id);lastSavedCharacterId=id;selectedSkill=selectedCoin=0;bodyRole="idle";dirty=false;ClearCoinHistory();RefreshAll();}
    private void BrowseAndLoadCharacter() => ConfirmLeave(() =>
    {
        Directory.CreateDirectory(Root);
        NativeFilePicker.Open(
            this,
            FileDialog.FileModeEnum.OpenFile,
            "Abrir ficha salva de personagem",
            ["*.json ; Ficha de personagem (JSON)"],
            files => { try { LoadCharacterFile(files[0]); } catch (Exception e) { Report("Não foi possível abrir a ficha: " + e.Message, true); } },
            scope: "character",
            fallbackDir: Root,
            size: new Vector2I(1000, 680),
            forceInitialDir: Root);
    });
    private void LoadCharacterFile(string filePath) {
        string dir = System.IO.Path.GetFullPath(System.IO.Path.GetDirectoryName(filePath) ?? "");
        string lib = System.IO.Path.GetFullPath(Root);
        if (string.Equals(System.IO.Path.TrimEndingDirectorySeparator(dir), System.IO.Path.TrimEndingDirectorySeparator(lib), StringComparison.OrdinalIgnoreCase)) {
            Load(System.IO.Path.GetFileNameWithoutExtension(filePath));
            return;
        }
        var loaded = JsonNode.Parse(File.ReadAllText(filePath))?.AsObject() ?? throw new InvalidDataException("JSON inválido.");
        if (loaded["animations"] is not JsonArray || loaded["skills"] is not JsonArray)
            throw new InvalidDataException("O arquivo selecionado não é uma ficha de personagem.");
        if (string.IsNullOrWhiteSpace(S(loaded, "id")))
            loaded["id"] = Id("personagem");
        doc = loaded;
        lastSavedCharacterId = CurrentCharacterId;
        selectedSkill = selectedCoin = 0;
        bodyRole = "idle";
        dirty = false;
        ClearCoinHistory();
        RefreshAll();
        Report($"Ficha carregada: {S(doc, "name", S(doc, "id"))}");
    }
    private void NewCharacter() => ConfirmLeave(()=> {
        doc=CharacterLibrary.Demo(Id("personagem"));doc["name"]="Novo personagem";doc["lore"]="";
        doc["skills"]=new JsonArray();doc["passives"]=new JsonArray();
        var idle=Idle.DeepClone();doc["animations"]=new JsonArray(idle);
        selectedSkill=selectedCoin=0;bodyRole="idle";dirty=true;ClearCoinHistory();RefreshAll();
    });
    private void DuplicateCharacter() {
        doc=doc.DeepClone().AsObject();doc["id"]=Id("personagem");doc["name"]=S(doc,"name")+" · cópia";
        bodyRole="idle";dirty=true;ClearCoinHistory();RefreshAll();
    }
    private void PreserveDocument(string path) {
        if(!File.Exists(path))return;
        string backup=ProjectSettings.GlobalizePath("res://../.preservation/CharacterLibrarySaves");Directory.CreateDirectory(backup);
        File.Copy(path,System.IO.Path.Combine(backup,System.IO.Path.GetFileNameWithoutExtension(path)+"-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffffZ")+".json"),false);
    }
    private void Save() {
        try {
            if(string.IsNullOrWhiteSpace(S(doc,"id")))doc["id"]=Id("personagem");
            PreserveDocument(CharacterLibrary.PathFor(Root,S(doc,"id")));
            CharacterLibrary.SaveDraft(Root,doc);Threadbound.Loading.CharacterLoadManifests.Refresh(Root,S(doc,"id"));lastSavedCharacterId=CurrentCharacterId;dirty=false;
            var errors=CharacterLibrary.Validate(doc,GameRoot);
            RefreshAll();
            Report(errors.Count==0?"Personagem e skills salvos e validados.":$"Ficha salva com todas as alterações ({errors.Count} pendência(s) para duelo · veja Validar ficha).");
        } catch(Exception e){Report("Não salvo: "+e.Message,true);}
    }
    private void Validate() {var errors=CharacterLibrary.Validate(doc,GameRoot);if(errors.Count==0)Report("Ficha válida · disponível no catálogo do Duel Mode. Salve para publicar as alterações.");else ShowValidation(errors);}
    private void ShowValidation(List<string> errors) {
        Report($"Pendências para o duelo: {errors.Count}.",true);
        var modal=Modal("PENDÊNCIAS PARA USAR NO DUELO",840,470,out var body);
        Place(new TextEdit{Text=string.Join("\n\n",errors),Editable=false,WrapMode=TextEdit.LineWrappingMode.Boundary},body,24,80,792,310);
        Btn(body,"Voltar à ficha",565,410,250,36,()=>CloseModal(modal));
    }
    private void DeleteCharacter() => Confirm("Excluir esta ficha da biblioteca? Uma cópia será preservada no histórico local.",()=>{
        var path=CharacterLibrary.PathFor(Root,S(doc,"id"));PreserveDocument(path);if(File.Exists(path))File.Delete(path);
        var next=Directory.GetFiles(Root,"*.json").Order().FirstOrDefault();
        doc=next is null?CharacterLibrary.Demo(Id("personagem")):CharacterLibrary.Read(Root,System.IO.Path.GetFileNameWithoutExtension(next));
        dirty=next is null;selectedSkill=selectedCoin=0;bodyRole="idle";RefreshAll();
    });
    private JsonObject NewAnimation() {
        var a=new JsonObject{["id"]=Id("anim"),["frames"]=new JsonArray(),["impact_frame"]=-1,["speed"]=1.0};Animations.Add(a);return a;
    }
    private JsonObject NewCoin(){var c=new JsonObject{["power"]=2,["heads"]=S(NewAnimation(),"id"),["tails"]=S(NewAnimation(),"id")};EnsureDestroyed(c);return c;}
    private void EnsureSkillInV2Deck(JsonObject skill) {
        if(doc["combat_v2"]?["deck"] is not JsonArray deck||S(skill,"type")=="passive"||skill["special"]?.GetValue<bool>()==true)return;
        string sid=S(skill,"id");
        if(sid.Length==0||deck.Any(c=>S(c!,"skill_id")==sid))return;
        deck.Add(new JsonObject{["id"]=Id("card"),["skill_id"]=sid});
    }
    private void AddSkill() {
        var skill=new JsonObject{["id"]=Id("skill"),["name"]="Nova skill",["description"]="",["type"]="attack",["base_power"]=4,["coins"]=new JsonArray(NewCoin())};
        Skills.Add(skill);EnsureSkillInV2Deck(skill);
        ResetCoinEditorSelection();selectedSkill=Skills.Count-1;selectedCoin=0;Changed();RefreshSkill();RefreshCards();RefreshSheetSummary();SelectSheetPage(2);skillName.GrabFocus();skillName.SelectAll();
    }
    private void AddPassiveCard() {
        var passiveCard=new JsonObject{["id"]=Id("passive_card"),["name"]="Nova passiva",["description"]="Passiva lateral · preencha sprites e regra de ativação.",["type"]="passive",["base_power"]=0,["coins"]=new JsonArray(NewCoin())};
        CharacterCombatV2.EnsurePassiveRules(passiveCard);
        Skills.Add(passiveCard);
        ResetCoinEditorSelection();selectedSkill=Skills.Count-1;selectedCoin=0;Changed();RefreshSkill();RefreshCards();RefreshSheetSummary();SelectSheetPage(2);skillName.GrabFocus();skillName.SelectAll();
    }
    private static readonly string[] CoinVisualKeys = ["heads","tails","victory","destroyed","heads_timing","tails_timing","victory_timing","destroyed_timing","heads_sequence","tails_sequence"];
    private static readonly string[] CoinFaceKeys = ["heads","tails","victory","destroyed"];
    private static JsonObject SnapshotCoinMode(JsonObject coin) {
        var snap=new JsonObject();
        foreach(string k in CoinVisualKeys)if(coin[k] is not null)snap[k]=coin[k]!.DeepClone();
        return snap;
    }
    private static IEnumerable<string> CollectModeIds(JsonObject? source) {
        if(source is null)yield break;
        foreach(string f in CoinFaceKeys)if(source[f] is JsonNode node){string id=node.GetValue<string>();if(id.Length>0)yield return id;}
        foreach(string seqKey in new[]{"heads_sequence","tails_sequence"})if(source[seqKey] is JsonArray seq)
            foreach(var step in seq)if(step?["animation"] is JsonNode animNode){string id=animNode.GetValue<string>();if(id.Length>0)yield return id;}
    }
    private static IEnumerable<string> CollectCoinAnimationIds(JsonObject coin) {
        foreach(string id in CollectModeIds(coin))yield return id;
        if(coin["mode_animations"] is JsonObject modes)foreach(var m in modes)foreach(string id in CollectModeIds(m.Value as JsonObject))yield return id;
    }
    private bool HasModeSprites(JsonObject snap) {
        foreach(string id in CollectModeIds(snap))if(FindAnimation(id)?["frames"] is JsonArray fs&&fs.Count>0)return true;
        return false;
    }
    private void SwitchSkillMode(JsonObject skill,string nextType) {
        string prevType=S(skill,"type","attack");
        if(prevType==nextType)return;
        var stale=new List<string>();
        foreach(var node in skill["coins"]!.AsArray()) {
            if(node is not JsonObject c)continue;
            var modes=c["mode_animations"] as JsonObject??new JsonObject();
            c["mode_animations"]=modes;
            var prevSnap=SnapshotCoinMode(c);
            if(HasModeSprites(prevSnap))modes[prevType]=prevSnap;
            else {modes.Remove(prevType);stale.AddRange(CollectModeIds(prevSnap));}
            foreach(string k in CoinVisualKeys)c.Remove(k);
            if(modes[nextType] is JsonObject nextSnap) {
                foreach(string k in CoinVisualKeys)if(nextSnap[k] is not null)c[k]=nextSnap[k]!.DeepClone();
                modes.Remove(nextType);
            }
            if(string.IsNullOrEmpty(S(c,"heads"))||FindAnimation(S(c,"heads")) is null)c["heads"]=S(NewAnimation(),"id");
            if(string.IsNullOrEmpty(S(c,"tails"))||FindAnimation(S(c,"tails")) is null)c["tails"]=S(NewAnimation(),"id");
            if(modes.Count==0)c.Remove("mode_animations");
        }
        skill["type"]=nextType;
        if(nextType=="passive"){
            CharacterCombatV2.EnsurePassiveRules(skill);
            if(doc["combat_v2"]?["deck"] is JsonArray deck){
                string sid=S(skill,"id");
                foreach(var entry in deck.Where(c=>S(c!,"skill_id")==sid).ToArray())deck.Remove(entry);
            }
        }else{
            EnsureSkillInV2Deck(skill);
        }
        ReleaseAnimations(stale);
    }
    // Only discard animations belonging to removed coin references, and only if no remaining reference uses them.
    private void ReleaseAnimations(IEnumerable<string> candidates) {
        var used=new HashSet<string>{S(doc,"idle_animation")};
        if(doc["duel_visuals"] is JsonObject roles)foreach(var role in roles)if(role.Value is not null)used.Add(role.Value.GetValue<string>());
        if(doc["animation_roles"] is JsonObject assigned)foreach(var role in assigned)if(role.Value is not null)used.Add(role.Value.GetValue<string>());
        foreach(var sk in Skills)foreach(var c in sk!["coins"]!.AsArray())if(c is JsonObject coin)foreach(string id in CollectCoinAnimationIds(coin))used.Add(id);
        foreach(string id in candidates.Distinct())if(!used.Contains(id)&&FindAnimation(id) is{} a)Animations.Remove(a);
    }
    private void ResizeCoins(int n) {
        if(Skill is not{} sk)return;var cc=sk["coins"]!.AsArray();int old=cc.Count;
        void Apply(){var removed=new List<string>();while(cc.Count<n)cc.Add(NewCoin());while(cc.Count>n){if(cc[^1] is JsonObject last)removed.AddRange(CollectCoinAnimationIds(last));cc.RemoveAt(cc.Count-1);}ReleaseAnimations(removed);Changed();RefreshSkill();RefreshCards();}
        if(n<old){filling=true;coinCount.Value=old;filling=false;Confirm("Remover as moedas excedentes e suas animações exclusivas desta skill?",Apply);}else Apply();
    }
    private void ResizeFrames(JsonObject animation,int n,Action refresh) {
        var fs=animation["frames"]!.AsArray();
        void Apply(){while(fs.Count<n)fs.Add(new JsonObject{["sprite"]="",["duration_ms"]=120});while(fs.Count>n)fs.RemoveAt(fs.Count-1);if((animation["impact_frame"]?.GetValue<int>()??-1)>=n)animation["impact_frame"]=-1;Changed();refresh();}
        if(n<fs.Count){refresh();Confirm("Remover os slots excedentes? Os arquivos de imagem serão preservados.",Apply);}else Apply();
    }
    private void DuplicateSkillAt(int index) {
        if(index<0||index>=Skills.Count||Skills[index] is not JsonObject sk)return;
        var copy=sk.DeepClone().AsObject();copy["id"]=Id("skill");copy.Remove("core_skill_id");copy["name"]=S(copy,"name")+" · cópia";
        void CloneFaces(JsonObject target){foreach(string f in CoinFaceKeys.Where(f=>target[f] is not null)){if(FindAnimation(S(target,f)) is{} orig){var a=orig.DeepClone().AsObject();a["id"]=Id("anim");Animations.Add(a);target[f]=S(a,"id");}}}
        foreach(var node in copy["coins"]!.AsArray())if(node is JsonObject c){CloneFaces(c);if(c["mode_animations"] is JsonObject modes)foreach(var m in modes)if(m.Value is JsonObject modeObj)CloneFaces(modeObj);}
        Skills.Add(copy);EnsureSkillInV2Deck(copy);ResetCoinEditorSelection();selectedSkill=Skills.Count-1;selectedCoin=0;Changed();RefreshSkill();RefreshCards();RefreshSheetSummary();
    }
    private void DeleteSkillAt(int index) {
        if(index<0||index>=Skills.Count||Skills[index] is not JsonObject sk)return;
        string title=S(sk,"name","esta skill");
        Confirm($"Excluir a skill \"{title}\" e suas animações exclusivas?",()=>{
            var ids=sk["coins"]!.AsArray().OfType<JsonObject>().SelectMany(CollectCoinAnimationIds).ToArray();
            if(doc["combat_v2"]?["deck"] is JsonArray deck)foreach(var entry in deck.Where(c=>S(c!,"skill_id")==S(sk,"id")).ToArray())deck.Remove(entry);
            Skills.Remove(sk);ReleaseAnimations(ids);
            ResetCoinEditorSelection();selectedSkill=Math.Clamp(index,0,Math.Max(0,Skills.Count-1));selectedCoin=0;Changed();RefreshSkill();RefreshCards();RefreshSheetSummary();
        });
    }
    private void SkillMenu() {
        if(Skill is not{} sk)return;
        var modal=Modal("OPÇÕES DA SKILL",510,230,out var body);
        Btn(body,"Duplicar skill e animações",25,85,460,44,()=>{CloseModal(modal);DuplicateSkillAt(selectedSkill);});
        Btn(body,"Excluir skill",25,148,460,44,()=>{CloseModal(modal);DeleteSkillAt(selectedSkill);});
    }
    private void ChoosePngs(string title,Action<string[]> chosen,bool multiple=true) {
        NativeFilePicker.Open(
            this,
            multiple?FileDialog.FileModeEnum.OpenFiles:FileDialog.FileModeEnum.OpenFile,
            title,
            ["*.png ; Imagens PNG"],
            files=>{try{chosen(files);}catch(Exception e){Report("Importação: "+e.Message,true);}},
            size:new Vector2I(900,650));
    }
    private string CopySprite(string source) {
        if(!source.EndsWith(".png",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Escolha um arquivo PNG.");
        var im=Image.LoadFromFile(source);if(im is null||im.IsEmpty())throw new InvalidDataException("PNG inválido: "+System.IO.Path.GetFileName(source));
        string folder=System.IO.Path.Combine(Root,"assets");Directory.CreateDirectory(folder);string name=Guid.NewGuid().ToString("N")+".png";
        string destination=System.IO.Path.Combine(folder,name);File.Copy(source,destination,false);
        return "res://"+System.IO.Path.GetRelativePath(GameRoot,destination).Replace('\\','/');
    }
    private void ImportPortrait() => ChoosePngs("Escolher retrato PNG",files=>{if(files.Length==0)return;doc["portrait"]=CopySprite(files[0]);Changed();RefreshAll();},multiple:false);
    private void ImportFrames(JsonObject anim,int index,Action refresh) => ImportFrames(()=>anim,index,refresh);
    private void ImportFrames(Func<JsonObject> resolveAnimation,int index,Action refresh) => ChoosePngs("Importar sprites PNG · ordem dos arquivos selecionados",files=>{if(files.Length>0)ApplyImportedFrames(resolveAnimation(),index,files,refresh);});
    private void ApplyImportedFrames(JsonObject anim,int index,string[] files,Action refresh) {
        var frames=anim["frames"]!.AsArray();int target=index;
        foreach(string source in files){string path=CopySprite(source);JsonObject? slot=null;if(target>=0&&target<frames.Count)slot=frames[target++]!.AsObject();else if(index<0)slot=frames.OfType<JsonObject>().FirstOrDefault(f=>S(f,"sprite").Length==0);
            if(slot is not null)slot["sprite"]=path;else frames.Add(new JsonObject{["sprite"]=path,["duration_ms"]=120});}
        Changed();refresh();
    }
    private void OpenPasteFromOtherCoinModal(Func<JsonObject> resolveTarget,Action onPasted,bool useCoinEdit=false) {
        string targetId=useCoinEdit?(ActiveAnimation is{} cur?S(cur,"id"):""):S(resolveTarget(),"id");
        var candidates=new List<(string Label,JsonObject Anim,string FirstSprite,int FrameCount,double TotalMs,double Speed)>();
        var seenAnimIds=new HashSet<string>(StringComparer.Ordinal);
        var faces=new (string Key,string Label)[]{("heads","CARA"),("tails","COROA"),("victory","VITÓRIA"),("destroyed","DEFESA/DERROTA")};

        for(int si=0;si<Skills.Count;si++){
            if(Skills[si] is not JsonObject sk)continue;
            string skillName=S(sk,"name",$"Skill {si+1}");
            var coins=(sk["coins"] as JsonArray)?.OfType<JsonObject>().ToArray()??[];
            for(int ci=0;ci<coins.Length;ci++){
                var coin=coins[ci];
                foreach(var (faceKey,faceLabel) in faces){
                    string animId=S(coin,faceKey);
                    if(string.IsNullOrEmpty(animId)||animId==targetId||!seenAnimIds.Add(animId))continue;
                    var anim=FindAnimation(animId);
                    if(anim?["frames"] is not JsonArray fs||fs.Count==0)continue;
                    var nonEmpty=fs.OfType<JsonObject>().Where(f=>S(f,"sprite").Length>0).ToArray();
                    if(nonEmpty.Length==0)continue;
                    string firstSprite=S(nonEmpty[0],"sprite");
                    double totalMs=Threadbound.Presentation.CharacterAnimationProfile.Milliseconds(anim);
                    double spd=Threadbound.Presentation.CharacterAnimationProfile.Number(anim,"speed",1);
                    candidates.Add(($"{skillName} · Moeda {ci+1} · {faceLabel} ({nonEmpty.Length} sprites)",anim,firstSprite,fs.Count,totalMs,spd));
                }
            }
        }

        if(candidates.Count==0){
            Report("Nenhuma outra moeda com sprites encontrada neste personagem.",true);
            return;
        }

        var modal=Modal("COLAR SPRITES DE OUTRA MOEDA",760,480,out var body);
        modal.Name="CEPasteCoinShade";
        body.Name="CEPasteCoinModal";
        Label(body,"Escolha outra moeda deste personagem. Os sprites serão colados como cópia independente.",24,72,712,28,14,Dim);

        var list=Place(new ItemList{Name="CEPasteCoinSourceList"},body,24,110,430,294);
        list.AddThemeFontSizeOverride("font_size",15);
        foreach(var c in candidates)list.AddItem(c.Label);

        Panel(body,472,110,264,240);
        var preview=Place(new TextureRect{
            Name="CEPasteCoinPreview",
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter=MouseFilterEnum.Ignore
        },body,482,120,244,220);
        var summary=Label(body,"",472,360,264,44,14,Gold);
        summary.AutowrapMode=TextServer.AutowrapMode.WordSmart;

        int picked=0;
        void ShowPreview(int idx){
            picked=Math.Clamp(idx,0,candidates.Count-1);
            var item=candidates[picked];
            preview.Texture=FullSprite(item.FirstSprite);
            summary.Text=$"{item.FrameCount} frames · {Math.Round(item.TotalMs)} ms · vel. {item.Speed:0.##}×";
        }
        list.ItemSelected+=i=>ShowPreview((int)i);
        list.Select(0);
        ShowPreview(0);

        void ApplyPaste(){
            var chosen=candidates[picked];
            if(useCoinEdit){
                CoinEdit(()=>{
                    Threadbound.Presentation.CharacterAnimationProfile.CopyAnimationContent(chosen.Anim,resolveTarget());
                    coinSelectedFrame=0;
                    coinFittedAnimation="";
                });
            }else{
                Threadbound.Presentation.CharacterAnimationProfile.CopyAnimationContent(chosen.Anim,resolveTarget());
                Changed();
            }
            CloseModal(modal);
            onPasted();
            Report($"Sprites colados de {chosen.Label} (cópia independente).");
        }
        list.ItemActivated+=i=>{ShowPreview((int)i);ApplyPaste();};

        Btn(body,"Cancelar",436,420,140,40,()=>CloseModal(modal));
        Btn(body,"Colar sprites",588,420,148,40,ApplyPaste,true).Name="CEPasteCoinConfirm";
    }
    private void OpenJson() {
        var modal=Modal("DADOS COMPARTILHADOS · CODEX / CLI",1080,740,out var body);
        Label(body,"Mesmo documento usado pela ficha visual. Aplicar valida os dados; Salvar grava a biblioteca.",24,71,1032,35,14,Dim);
        var edit=Place(new TextEdit{Text=doc.ToJsonString(CharacterLibrary.Pretty)},body,24,116,1032,540);edit.AddThemeFontOverride("font",sans);edit.AddThemeFontSizeOverride("font_size",14);
        Btn(body,"Aplicar à ficha",796,682,260,36,()=>{try{var next=JsonNode.Parse(edit.Text)!.AsObject();var errors=CharacterLibrary.Validate(next,GameRoot);if(errors.Count>0){ShowValidation(errors);return;}doc=next;ClearCoinHistory();Changed();RefreshAll();CloseModal(modal);}catch(Exception e){Report(e.Message,true);}},true);
    }
    private void OpenPassives()=>OpenV2Passives();
    private void OpenLegacyPassives() {
        var modal=Modal("PASSIVAS DO PERSONAGEM",960,610,out var body);
        Label(body,doc["duel_visuals"] is null?"Nome, lore e condição. Novas passivas ainda não são executadas no combate.":"Sete Caras já funciona no Core. Aqui você consulta e edita sua descrição; novas regras não são executadas.",25,71,910,35,14,Dim);
        if(doc["passives"] is not JsonArray)doc["passives"]=new JsonArray();var passives=doc["passives"]!.AsArray();
        var list=Place(new ItemList(),body,25,122,270,387);list.AddThemeFontSizeOverride("font_size",17);
        Label(body,"Nome da passiva",322,120,610);var name=Place(new LineEdit(),body,322,157,610,42);
        Label(body,"Descrição e condição de ativação",322,221,610);var desc=Place(new TextEdit{WrapMode=TextEdit.LineWrappingMode.Boundary},body,322,258,610,251);
        int index=0;bool loading=false;
        void Refresh(){loading=true;list.Clear();foreach(var p in passives)list.AddItem(S(p!,"name"));index=Math.Clamp(index,0,Math.Max(0,passives.Count-1));if(passives.Count>0)list.Select(index);name.Editable=desc.Editable=passives.Count>0;name.Text=passives.Count>0?S(passives[index]!,"name"):"";desc.Text=passives.Count>0?S(passives[index]!,"description"):"";loading=false;}
        list.ItemSelected+=i=>{index=(int)i;Refresh();};
        name.TextChanged+=v=>{if(!loading&&passives.Count>0){passives[index]!["name"]=v;list.SetItemText(index,v);Changed();}};
        desc.TextChanged+=()=>{if(!loading&&passives.Count>0){passives[index]!["description"]=desc.Text;Changed();}};
        Btn(body,"+ Nova passiva",25,539,195,39,()=>{passives.Add(new JsonObject{["id"]=Id("passiva"),["name"]="Nova passiva",["description"]="",["enabled"]=false,["effect"]="unavailable"});index=passives.Count-1;Changed();Refresh();});
        Btn(body,"Excluir",235,539,120,39,()=>{if(passives.Count==0)return;Confirm("Excluir esta passiva?",()=>{passives.RemoveAt(index);Changed();Refresh();});});
        Btn(body,"Concluir",722,539,210,39,()=>CloseModal(modal),true);Refresh();
    }
    private void OpenRoleAnimation(string role,string caption) => SelectBodyRole(role);
    private void OpenAnimation(JsonObject animation,string caption,string mannequinRole="idle",bool isCoin=false,bool openLitPanel=false,bool inlineSaveMode=false,int initialFrame=0,Action? onInlineConclude=null,Action? onInlineCancel=null) {
        const float ModalW=1260f,ClosedH=690f,ExpandedH=920f;
        var modal=Modal("ANIMAÇÃO · "+caption,ModalW,ClosedH,out var body,inlineSaveMode?onInlineCancel:()=>RefreshSkillFrames());
        modal.Name="CEAnimationModalShade";
        body.Name="CEAnimationModal";
        if(inlineSaveMode&&modal.GetChild(0) is ColorRect backdropRect)backdropRect.Color=new Color(0,0,0,0.48f);
        if(body.GetNodeOrNull<Label>("ModalTitleLabel") is{} titleLbl)titleLbl.Size=new Vector2(ModalW-536f,36f);
        var fs=animation["frames"]!.AsArray();
        int selected=fs.Count>0?Math.Clamp(initialFrame,0,fs.Count-1):0,lastLoopImpact=-1,lastLoopSound=-1;
        bool setting=false,playing=false,eventsOpen=false,mannequinSetting=false,frameSetting=false,litFilling=false,vfxSetting=false;
        bool litEnabled=true,litNormals=true,litShadows=true,litRim=true;
        float litAmbient=0.54f;
        string modalSelectedLight="";
        string modalSelectedVfx="";
        string? modalDragBeforeJson=null;
        double modalFrameElapsedMs=0;
        var modalUndo=new List<string>();
        var modalRedo=new List<string>();

        var previewPanel=Panel(body,24,76,500,412);
        var previewHost=Place(new Control{Name="CEModalPreviewHost",ClipContents=true},previewPanel,10,10,480,392);
        var modalLitPreview=new CharacterLitPreviewStage{Name="CEModalLitPreview"};
        previewHost.AddChild(modalLitPreview);
        var preview=Place(new CharacterFrameCanvas{Name="CEModalPreviewCanvas",Tool="view",ShowContacts=true,ShowMannequin=true,MannequinRole=mannequinRole,MannequinOpacity=0.36f},previewHost,0,0,480,392);

        var mannequinCheck=Place(new CheckBox{Name="CEModalMannequinToggle",Text="Manequim",ButtonPressed=true},body,24,494,150,38);
        mannequinCheck.Toggled+=v=>{preview.ShowMannequin=v;preview.QueueRedraw();};
        var mirrorCheck=Place(new CheckBox{Name="CEModalMirror",Text="Espelhar",ButtonPressed=false},body,192,494,140,38);
        mirrorCheck.Toggled+=v=>{preview.Mirror=v;preview.QueueRedraw();};
        var contactsCheck=Place(new CheckBox{Name="CEModalShowContacts",Text="Colisões",ButtonPressed=true},body,350,494,150,38);
        contactsCheck.Toggled+=v=>{preview.ShowContacts=v;preview.QueueRedraw();};

        var strip=FrameScroller(body,548,76,688,152);
        Label(body,"Frame selecionado",548,240,220,34);
        var frameLabel=Label(body,"",775,240,460,34,17,Gold);
        Label(body,"Duração do frame (ms)",548,284,260,38);
        var duration=Spin(body,856,284,170,1,60000,n=>{if(!setting&&selected<fs.Count){fs[selected]!["duration_ms"]=n;Changed();}});
        duration.Name="CEModalFrameDuration";
        Label(body,"Velocidade da animação",548,334,280,38);
        var speed=Place(new SpinBox{Name="CEModalSpeed",MinValue=.05,MaxValue=10,Step=.05,Value=animation["speed"]?.GetValue<double>()??1},body,856,334,170,38);
        speed.ValueChanged+=v=>{if(!setting){animation["speed"]=v;Changed();}};
        Label(body,"Início do golpe (frame)",548,384,260,38);
        var begin=Spin(body,856,384,170,1,Math.Max(1,fs.Count),n=>{if(!setting){animation["start_frame"]=n-1;Changed();}});
        begin.Name="CEModalStartFrame";
        setting=true;begin.Value=(animation["start_frame"]?.GetValue<int>()??0)+1;setting=false;
        var eventSummaryLabel=Label(body,"",548,428,688,28,14,Dim);

        var timer=new Godot.Timer{OneShot=true};
        modal.AddChild(timer);
        var stripButtons=new List<(Button Btn,Label Lbl)>();

        var eventsArea=Place(new Control{Name="CEModalEventsArea",Visible=false},body,24,676,1212,230);
        var eventBar=Place(new FrameEventTrackBar{Name="CEFrameEventBar",Animation=animation},eventsArea,0,0,1212,96);
        var eventFrameStatus=Label(eventsArea,"",0,100,1212,24,14,Gold);

        Button impactHereBtn=null!,impactClearBtn=null!,soundHereBtn=null!,soundTestBtn=null!,soundClearBtn=null!;
        Button yellowBtn=null!,yellowClearBtn=null!,redBtn=null!,redClearBtn=null!,cursorBtn=null!,eventsToggleBtn=null!,mDragBtn=null!,fDragBtn=null!,vDragBtn=null!,vfxEditBtn=null!,prepToggleBtn=null!;
        OptionButton soundPhasePicker=null!,prepSlotPicker=null!;
        Action? syncFrameTransformUi=null;
        Action? syncModalLitUi=null;
        Action? rebuildModalLitPanel=null;
        Action? syncVfxPanelUi=null;

        string ActiveSoundPhase()=>IsInstanceValid(soundPhasePicker)&&soundPhasePicker.Selected switch{1=>"damage",2=>"both",_=>"clash"} is string ph?ph:"clash";
        string CurrentFrameSoundForPhase(){
            if(fs.Count==0)return "";
            var fr=fs[selected]!;
            string ph=ActiveSoundPhase();
            string cue=ph=="both"
                ?Threadbound.Presentation.CharacterAnimationProfile.FrameSound(fr,"any")
                :Threadbound.Presentation.CharacterAnimationProfile.FrameSound(fr,ph);
            return cue.Length>0?cue:Threadbound.Presentation.CharacterAnimationProfile.FrameSound(fr,"any");
        }
        void UpdateEventsLayout(){
            float h=eventsOpen?ExpandedH:ClosedH;
            body.Size=new Vector2(ModalW,h);
            body.Position=new Vector2((1680f-ModalW)/2f,(945f-h)/2f);
            eventsArea.Visible=eventsOpen;
            if(IsInstanceValid(eventsToggleBtn))
                eventsToggleBtn.Text=eventsOpen?"▾ Ocultar Barra de Eventos":"▸ Barra de Eventos (Impacto · Som · Colisão)";
        }
        void RefreshEventControls(){
            if(fs.Count==0){
                eventSummaryLabel.Text="Sem frames · adicione PNGs para editar timing e eventos.";
                eventFrameStatus.Text="Sem frames nesta animação.";
                eventBar.SelectedFrame=0;
                eventBar.QueueRedraw();
                return;
            }
            var impacts=Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(animation);
            bool impactHere=impacts.Contains(selected);
            string impactDesc=impacts.Count==0?"Nenhum":impacts.Count==1?$"F{impacts[0]+1}":$"({impacts.Count}) "+string.Join(", ",impacts.Select(ix=>$"F{ix+1}"));
            var fr=fs[selected]!.AsObject();
            var (sndClash,sndDamage,_)=Threadbound.Presentation.CharacterAnimationProfile.FrameSounds(fr);
            string phase=ActiveSoundPhase();
            string phaseLabel=phase=="damage"?"Dano":phase=="clash"?"Clash":"Ambos";
            string soundCue=phase=="damage"?sndDamage:phase=="clash"?sndClash:Threadbound.Presentation.CharacterAnimationProfile.FrameSound(fr,"any");
            bool anySound=sndClash.Length>0||sndDamage.Length>0;
            string soundDesc=sndClash==sndDamage
                ?(sndClash.Length>0?$"{MotionSoundSynth.LabelFor(sndClash)} (Ambos)":"Nenhum")
                :$"Clash: {MotionSoundSynth.LabelFor(sndClash)} · Dano: {MotionSoundSynth.LabelFor(sndDamage)}";
            bool hasY=fr["contacts"]?["offense"] is not null;
            bool hasR=fr["contacts"]?["receiver"] is not null;
            bool hasPrep=Threadbound.Presentation.CharacterAnimationProfile.IsPrepFrame(fr);
            int prepSlot=Threadbound.Presentation.CharacterAnimationProfile.PrepSlot(fr);
            int vfxCount=(fr["vfx"] as JsonArray)?.Count??0;
            string prepDesc=hasPrep?$"  ·  Prep: {prepSlot}":"";
            eventSummaryLabel.Text=$"Impactos: {impactDesc}  ·  {soundDesc}  ·  VFX: {vfxCount}  ·  Amarelo: {(hasY?"Sim":"—")}{prepDesc}";
            eventFrameStatus.Text=$"Frame {selected+1}/{fs.Count}  ·  Impactos: {impactDesc}  ·  {soundDesc}  ·  VFX: {vfxCount}  ·  Amarelo: {(hasY?"Sim":"—")}{prepDesc}";

            impactHereBtn.Text=impactHere?$"★ Remover Impacto (F{selected+1})":"★ Marcar Impacto de Tela";
            IAPunkWorkshopTheme.StyleChoice(impactHereBtn,impactHere,IAPunkTile.Clash);
            soundHereBtn.Text=soundCue.Length>0?$"♪ Trocar Som ({phaseLabel})":$"♪ + Marcar Som ({phaseLabel})";
            soundHereBtn.TooltipText=soundCue.Length>0
                ?$"Som atual ({phaseLabel}): {System.IO.Path.GetFileName(soundCue)} · clique para escolher outro áudio"
                :$"Escolher arquivo de áudio e marcar na fase {phaseLabel} neste frame";
            IAPunkWorkshopTheme.StyleChoice(soundHereBtn,soundCue.Length>0,IAPunkTile.Player);

            bool yActive=preview.ContactTool=="offense";
            bool rActive=preview.ContactTool=="receiver";
            yellowBtn.Text=yActive?"● Amarela (Ativo)":"● Colisão Amarela";
            redBtn.Text=rActive?"● Vermelha (Ativo)":"● Colisão Vermelha";
            Color yellowTint=new("ffdc39"),redTint=new("ff455b"),prepTint=new("52e0a8");
            yellowBtn.AddThemeColorOverride("font_color",yellowTint);
            redBtn.AddThemeColorOverride("font_color",redTint);
            if(yActive)yellowBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("3E3422"),10,6,outline:yellowTint));
            else yellowBtn.RemoveThemeStyleboxOverride("normal");
            if(rActive)redBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("422229"),10,6,outline:redTint));
            else redBtn.RemoveThemeStyleboxOverride("normal");

            prepToggleBtn.Text=hasPrep?$"◆ Prep ({prepSlot})":"◆ Preparação";
            prepToggleBtn.AddThemeColorOverride("font_color",prepTint);
            IAPunkWorkshopTheme.StyleChoice(prepToggleBtn,hasPrep,IAPunkTile.Player);
            setting=true;
            prepSlotPicker.Select(Math.Clamp(-prepSlot,0,5));
            setting=false;

            IAPunkWorkshopTheme.StyleChoice(cursorBtn,!yActive&&!rActive,IAPunkTile.Tool);

            impactClearBtn.Disabled=impacts.Count==0;
            soundTestBtn.Disabled=phase=="both"?!anySound:soundCue.Length==0;
            soundClearBtn.Disabled=phase=="both"?!anySound:soundCue.Length==0;
            yellowClearBtn.Disabled=!hasY;
            redClearBtn.Disabled=!hasR;

            eventBar.Animation=animation;
            eventBar.SelectedFrame=selected;
            eventBar.QueueRedraw();
        }
        void Select(int i,bool triggerPlaybackEvents=false){
            if(fs.Count==0){
                preview.Frame=null;preview.FrameData=null;preview.QueueRedraw();
                frameLabel.Text="Sem frames · importe PNGs";
                RefreshEventControls();
                syncFrameTransformUi?.Invoke();
                return;
            }
            selected=Math.Clamp(i,0,fs.Count-1);
            modalFrameElapsedMs=0;
            setting=true;
            duration.Value=fs[selected]?["duration_ms"]?.GetValue<int>()??120;
            begin.MaxValue=Math.Max(1,fs.Count);
            begin.Value=Math.Clamp((animation["start_frame"]?.GetValue<int>()??0)+1,1,Math.Max(1,fs.Count));
            setting=false;
            // Anchor each frame by its own bounds so adding/removing other frames never resizes or shifts existing frames.
            preview.FitArea=CharacterFrameCanvas.SingleFrameFitArea(S(fs[selected]!,"sprite"));
            preview.Frame=FullSprite(S(fs[selected]!,"sprite"));
            preview.FrameData=fs[selected]!.AsObject();
            if(fs[selected]?["vfx"] is JsonArray vfxArr&&vfxArr.Count>0){
                if(!vfxArr.OfType<JsonObject>().Any(v=>S(v,"id")==modalSelectedVfx))
                    modalSelectedVfx=S(vfxArr[0]!,"id");
            }else modalSelectedVfx="";
            preview.SelectedVfxId=modalSelectedVfx;
            preview.QueueRedraw();
            frameLabel.Text=$"{selected+1} de {fs.Count}";
            for(int si=0;si<stripButtons.Count;si++){
                bool active=si==selected;
                IAPunkWorkshopTheme.StyleChoice(stripButtons[si].Btn,active,IAPunkTile.Clash);
                stripButtons[si].Lbl.AddThemeColorOverride("font_color",active?Gold:Dim);
            }

            if(triggerPlaybackEvents){
                bool imp=Threadbound.Presentation.CharacterAnimationProfile.HasImpactFrame(animation,selected);
                if(imp&&lastLoopImpact!=selected){
                    lastLoopImpact=selected;
                    TriggerModalShake(preview);
                }else if(!imp){
                    lastLoopImpact=-1;
                }
                string cue=Threadbound.Presentation.CharacterAnimationProfile.FrameSound(fs[selected]!,ActiveSoundPhase());
                if(cue.Length==0)cue=Threadbound.Presentation.CharacterAnimationProfile.FrameSound(fs[selected]!,"any");
                if(cue.Length>0&&lastLoopSound!=selected){
                    lastLoopSound=selected;
                    PlayStudioSound(cue);
                }else if(cue.Length==0){
                    lastLoopSound=-1;
                }
            }
            RefreshEventControls();
            syncFrameTransformUi?.Invoke();
            syncVfxPanelUi?.Invoke();
            syncModalLitUi?.Invoke();
        }
        void Refresh(){
            fs=animation["frames"]!.AsArray();
            ClearChildren(strip);
            stripButtons.Clear();
            var impactSet=Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(animation);
            for(int i=0;i<fs.Count;i++){
                int ix=i;
                var fr=fs[i]!.AsObject();
                var cell=new Control{CustomMinimumSize=new Vector2(104,132)};
                strip.AddChild(cell);
                var b=Btn(cell,"",0,0,102,96,()=>{playing=false;timer.Stop();Select(ix);Refresh();});
                if(ix==selected)IAPunkWorkshopTheme.StyleChoice(b,true,IAPunkTile.Clash);
                Place(new MannequinBackdropControl{Role=mannequinRole,Opacity=0.25f,BottomMargin=3f},b,5,5,92,86);
                Picture(b,S(fr,"sprite"),5,5,92,86);
                string tags="";
                if(impactSet.Contains(i))tags+="★";
                if(Threadbound.Presentation.CharacterAnimationProfile.HasAnyFrameSound(fr))tags+="♪";
                if((fr["vfx"] as JsonArray)?.Count>0)tags+="✦";
                if(fr["contacts"]?["offense"] is not null)tags+="A";
                if(fr["contacts"]?["receiver"] is not null)tags+="V";
                if(Threadbound.Presentation.CharacterAnimationProfile.IsPrepFrame(fr))tags+="P";
                string captionSlot=tags.Length>0?$"{i+1} {tags}":$"{i+1}";
                var lbl=Label(cell,captionSlot,0,98,102,26,12,ix==selected?Gold:Dim);
                lbl.HorizontalAlignment=HorizontalAlignment.Center;
                stripButtons.Add((b,lbl));
            }
            Select(selected);
            RefreshIdle();
            RefreshSkillFrames();
        }

        preview.ContactPlaced+=(kind,point)=>{
            if(fs.Count==0)return;
            Threadbound.Presentation.CharacterAnimationProfile.Configure(animation);
            var f=fs[selected]!.AsObject();
            f["contacts"]??=new JsonObject();
            f["contacts"]![kind]=new JsonObject{["x"]=Math.Round(point.X,1),["y"]=Math.Round(point.Y,1),["radius"]=Threadbound.Presentation.CharacterAnimationProfile.Number(f["contacts"]?[kind],"radius",8)};
            Changed();
            Refresh();
            Report((kind=="offense"?"Ponto amarelo (colisão)":"Ponto vermelho (colisão)")+$" salvo no frame {selected+1}.");
        };

        void Tick(){
            if(!playing||fs.Count==0)return;
            int next=(selected+1)%fs.Count;
            if(next==0){lastLoopImpact=-1;lastLoopSound=-1;}
            Select(next,triggerPlaybackEvents:true);
            timer.Start(Math.Max(.02,(fs[selected]?["duration_ms"]?.GetValue<int>()??120)/1000.0/(animation["speed"]?.GetValue<double>()??1)));
        }
        timer.Timeout+=Tick;
        modal.TreeExited+=()=>{
            playing=false;
            timer.Stop();
            if(modalShakeCanvas==preview){modalShakeCanvas=null;preview.ShakeOffset=Vector2.Zero;}
        };

        void Move(int step){
            int next=selected+step;
            if(next<0||next>=fs.Count)return;
            Threadbound.Presentation.CharacterAnimationProfile.Move(animation,selected,next);
            selected=next;
            Changed();
            Refresh();
        }
        void Step(int delta){
            if(fs.Count==0)return;
            playing=false;
            timer.Stop();
            Select(Math.Clamp(selected+delta,0,fs.Count-1));
            Refresh();
        }

        Btn(body,"◀",24,540,52,42,()=>Step(-1)).Name="CEModalPrevFrame";
        var playBtn=Btn(body,"▶ Reproduzir",84,540,210,42,()=>{
            if(fs.Count==0)return;
            playing=true;
            lastLoopImpact=-1;
            lastLoopSound=-1;
            Select(selected,triggerPlaybackEvents:true);
            timer.Start(Math.Max(.02,(fs[selected]?["duration_ms"]?.GetValue<int>()??120)/1000.0/(animation["speed"]?.GetValue<double>()??1)));
        },true);
        playBtn.Name="CEModalPlay";
        playBtn.TooltipText="Reproduzir os frames em sequência em loop com impacto e som.";
        Btn(body,"Ⅱ Pausar",302,540,158,42,()=>{playing=false;timer.Stop();}).Name="CEModalPause";
        Btn(body,"▶",468,540,56,42,()=>Step(1)).Name="CEModalNextFrame";

        Btn(body,"← Mover",548,462,130,40,()=>Move(-1));
        Btn(body,"Mover →",686,462,130,40,()=>Move(1));
        Btn(body,"Trocar PNG",824,462,198,40,()=>ImportFrames(animation,selected,Refresh));
        Btn(body,"Duplicar",1030,462,206,40,()=>{
            if(fs.Count==0)return;
            selected=Threadbound.Presentation.CharacterAnimationProfile.Duplicate(animation,selected);
            Changed();
            Refresh();
        });
        Btn(body,"+ Importar PNGs",548,510,226,42,()=>ImportFrames(animation,-1,Refresh),true);
        Btn(body,"Limpar slot",784,510,215,42,()=>{
            if(selected<fs.Count)Confirm("Limpar este slot? O arquivo de imagem será preservado.",()=>{fs[selected]!["sprite"]="";Changed();Refresh();});
        });
        Btn(body,"Remover frame",1009,510,227,42,()=>{
            if(fs.Count==0)return;
            if(fs.Count==1){Confirm("Limpar o único frame desta animação?",()=>{fs[0]!["sprite"]="";Changed();Refresh();});return;}
            Threadbound.Presentation.CharacterAnimationProfile.Remove(animation,selected);
            selected=Math.Clamp(selected,0,fs.Count-1);
            Changed();
            Refresh();
        });

        void AssignCustomAudioToSelected(string phase,string resPath){
            if(fs.Count==0)return;
            Threadbound.Presentation.CharacterAnimationProfile.SetFrameSound(fs[selected]!.AsObject(),phase,resPath);
            animation["sound_frame"]=selected;
            Changed();
            PlayStudioSound(resPath);
            Refresh();
            string phLabel=phase=="damage"?"DANO":phase=="clash"?"CLASH":"CLASH + DANO";
            Report($"Som '{System.IO.Path.GetFileName(resPath)}' ({phLabel}) marcado no frame {selected+1}.");
        }

        Action? openVfxPanelAction=null;
        var vfxBtn=Btn(body,"✦ VFX",548,558,176,42,()=>{
            playing=false;timer.Stop();
            OpenSeparatedVfxPickerDialog(animation,()=>selected,createdId=>{
                if(createdId.Length>0)modalSelectedVfx=createdId;
                Changed();
                Refresh();
                openVfxPanelAction?.Invoke();
                Report("VFX inserido dentro do sprite! Arraste no preview ou ajuste na janela de VFX.");
            });
        },true);
        vfxBtn.Name="CEModalVfxBtn";
        vfxBtn.TooltipText="Abre os sprites separados dos VFX para selecionar frames e colocar dentro do sprite.";

        vfxEditBtn=Btn(body,"⚙ Ajustar VFX",734,558,216,42,()=>{});
        vfxEditBtn.Name="CEModalVfxEditBtn";
        vfxEditBtn.TooltipText="Ajustar posição, tamanho, rotação, opacidade e camada dos VFX deste frame.";

        var pasteCoinBtn=Btn(body,"Colar de outra moeda",960,558,276,42,()=>{
            playing=false;timer.Stop();
            OpenPasteFromOtherCoinModal(()=>animation,()=>{
                selected=0;
                setting=true;
                speed.Value=animation["speed"]?.GetValue<double>()??1;
                setting=false;
                Refresh();
            });
        });
        pasteCoinBtn.Name="CEModalPasteFromCoin";
        pasteCoinBtn.TooltipText="Colar grupo de sprites de outra moeda deste personagem como cópia independente.";

        if(inlineSaveMode){
            Btn(body,"Selecionar animação pronta",24,624,280,42,()=>ChooseReadyAnimation(animation));
            eventsToggleBtn=Btn(body,"▸ Barra de Eventos (Impacto · Som · Colisão)",316,624,536,42,()=>{
                eventsOpen=!eventsOpen;
                UpdateEventsLayout();
            });
            eventsToggleBtn.Name="CEModalEventsToggle";
            Btn(body,"Cancelar",864,624,178,42,()=>{
                playing=false;
                timer.Stop();
                CloseModal(modal);
                onInlineCancel?.Invoke();
            }).Name="CEModalCancel";
            Btn(body,"Concluir",1054,624,182,42,()=>{
                playing=false;
                timer.Stop();
                RefreshIdle();
                RefreshSkillFrames();
                CloseModal(modal);
                onInlineConclude?.Invoke();
            },true).Name="CEModalDone";
        }else{
            Btn(body,"Selecionar animação pronta",24,624,326,42,()=>ChooseReadyAnimation(animation));
            eventsToggleBtn=Btn(body,"▸ Barra de Eventos (Impacto · Som · Colisão)",366,624,580,42,()=>{
                eventsOpen=!eventsOpen;
                UpdateEventsLayout();
            });
            eventsToggleBtn.Name="CEModalEventsToggle";
            Btn(body,"Concluir",962,624,274,42,()=>{
                playing=false;
                timer.Stop();
                RefreshIdle();
                RefreshSkillFrames();
                CloseModal(modal);
            },true).Name="CEModalDone";
        }

        eventBar.FrameSelected+=ix=>{
            playing=false;
            timer.Stop();
            Select(ix);
            Refresh();
        };
        impactHereBtn=Btn(eventsArea,"★ Marcar Impacto de Tela",0,128,256,42,()=>{
            if(fs.Count==0)return;
            Threadbound.Presentation.CharacterAnimationProfile.Configure(animation);
            bool added=Threadbound.Presentation.CharacterAnimationProfile.ToggleImpactFrame(animation,selected);
            Changed();
            if(added)TriggerModalShake(preview);
            Refresh();
            var list=Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(animation);
            Report(added
                ?$"Impacto de tela marcado no frame {selected+1} ({list.Count} hit(s) marcados)."
                :$"Impacto removido do frame {selected+1}.");
        });
        impactHereBtn.Name="CEModalImpactHere";
        impactClearBtn=Btn(eventsArea,"Limpar",264,128,96,42,()=>{
            Threadbound.Presentation.CharacterAnimationProfile.ClearImpactFrames(animation);
            Changed();
            Refresh();
            Report("Todos os impactos de tela removidos.");
        });
        impactClearBtn.Name="CEModalImpactClear";
        impactClearBtn.TooltipText="Limpar todos os impactos de tela desta animação";

        soundPhasePicker=Place(new OptionButton{Name="CEModalSoundPhase",FitToLongestItem=false,ClipText=true},eventsArea,392,128,178,42);
        soundPhasePicker.AddItem("Fase: Clash");
        soundPhasePicker.AddItem("Fase: Dano");
        soundPhasePicker.AddItem("Ambos");
        soundPhasePicker.Select(2);
        soundPhasePicker.TooltipText="Define se o som será marcado na fase de Clash, na fase de Dano ou em Ambos.";
        soundPhasePicker.ItemSelected+=_=>RefreshEventControls();

        soundHereBtn=Btn(eventsArea,"♪ + Marcar Som (Clash)",578,128,274,42,()=>{
            if(fs.Count==0)return;
            PickHitAudioFile(res=>AssignCustomAudioToSelected(ActiveSoundPhase(),res));
        },true);
        soundHereBtn.Name="CEModalSoundHere";
        soundTestBtn=Btn(eventsArea,"▶ Ouvir",860,128,224,42,()=>PlayStudioSound(CurrentFrameSoundForPhase()));
        soundTestBtn.Name="CEModalSoundTest";
        soundTestBtn.TooltipText="Ouvir o som vinculado à fase selecionada neste frame";
        soundClearBtn=Btn(eventsArea,"Limpar",1092,128,120,42,()=>{
            if(fs.Count==0)return;
            string ph=ActiveSoundPhase();
            Threadbound.Presentation.CharacterAnimationProfile.ClearFrameSound(fs[selected]!.AsObject(),ph);
            Changed();
            Refresh();
            Report($"Som ({ph}) removido do frame {selected+1}.");
        });
        soundClearBtn.Name="CEModalSoundClear";
        soundClearBtn.TooltipText="Remover som deste frame na fase selecionada";

        void ClearPreviewInteractionModes(){
            preview.MannequinDragMode=false;
            preview.FrameTransformMode=false;
            preview.VfxTransformMode=false;
            if(IsInstanceValid(mDragBtn)){mDragBtn.SetPressedNoSignal(false);IAPunkWorkshopTheme.StyleChoice(mDragBtn,false,IAPunkTile.Clash);}
            if(IsInstanceValid(fDragBtn)){fDragBtn.SetPressedNoSignal(false);IAPunkWorkshopTheme.StyleChoice(fDragBtn,false,IAPunkTile.Clash);}
            if(IsInstanceValid(vDragBtn)){vDragBtn.SetPressedNoSignal(false);IAPunkWorkshopTheme.StyleChoice(vDragBtn,false,IAPunkTile.Clash);}
        }

        yellowBtn=Btn(eventsArea,"● Colisão Amarela",0,178,206,42,()=>{
            ClearPreviewInteractionModes();
            preview.ContactTool="offense";
            RefreshEventControls();
            Report("Clique no preview acima para posicionar o ponto de colisão amarelo.");
        });
        yellowBtn.Name="CEModalYellowContact";
        yellowClearBtn=Btn(eventsArea,"×",210,178,56,42,()=>{
            if(fs.Count==0)return;
            fs[selected]!["contacts"]?.AsObject().Remove("offense");
            Changed();
            Refresh();
        });
        yellowClearBtn.Name="CEModalYellowClear";
        yellowClearBtn.TooltipText="Remover ponto de colisão amarelo deste frame";

        redBtn=Btn(eventsArea,"● Colisão Vermelha",274,178,206,42,()=>{
            ClearPreviewInteractionModes();
            preview.ContactTool="receiver";
            RefreshEventControls();
            Report("Clique no preview acima para posicionar o ponto de colisão vermelho.");
        });
        redBtn.Name="CEModalRedContact";
        redClearBtn=Btn(eventsArea,"×",484,178,56,42,()=>{
            if(fs.Count==0)return;
            fs[selected]!["contacts"]?.AsObject().Remove("receiver");
            Changed();
            Refresh();
        });
        redClearBtn.Name="CEModalRedClear";
        redClearBtn.TooltipText="Remover ponto de colisão vermelho deste frame";

        prepSlotPicker=Place(new OptionButton{Name="CEModalPrepSlot",FitToLongestItem=false,ClipText=true},eventsArea,738,178,222,42);
        prepSlotPicker.AddItem("Posição: 0 (No lugar)");
        prepSlotPicker.AddItem("Posição: -1 (Recuar 1)");
        prepSlotPicker.AddItem("Posição: -2 (Recuar 2)");
        prepSlotPicker.AddItem("Posição: -3 (Recuar 3)");
        prepSlotPicker.AddItem("Posição: -4 (Recuar 4)");
        prepSlotPicker.AddItem("Posição: -5 (Recuar 5)");
        prepSlotPicker.Select(0);
        prepSlotPicker.TooltipText="Define se o personagem fica no lugar (0) ou recua (-1 a -5 marcos) durante a preparação.";
        prepSlotPicker.ItemSelected+=idx=>{
            if(setting||fs.Count==0)return;
            int slot=-(int)idx;
            Threadbound.Presentation.CharacterAnimationProfile.SetPrepFrame(fs[selected]!.AsObject(),true,slot);
            Changed();
            Refresh();
            Report($"Preparação marcada no frame {selected+1} (posição {slot}).");
        };

        prepToggleBtn=Btn(eventsArea,"◆ Preparação",554,178,178,42,()=>{
            if(fs.Count==0)return;
            var frObj=fs[selected]!.AsObject();
            bool active=Threadbound.Presentation.CharacterAnimationProfile.IsPrepFrame(frObj);
            int slot=IsInstanceValid(prepSlotPicker)?-prepSlotPicker.Selected:0;
            Threadbound.Presentation.CharacterAnimationProfile.SetPrepFrame(frObj,!active,slot);
            Changed();
            Refresh();
            Report(!active
                ?$"Ponto de preparação marcado no frame {selected+1} (posição {slot})."
                :$"Ponto de preparação removido do frame {selected+1}.");
        });
        prepToggleBtn.Name="CEModalPrepToggle";
        prepToggleBtn.TooltipText="Marca ou desmarca este frame como preparação do Dash ou ataque.";

        cursorBtn=Btn(eventsArea,"Cursor Normal",970,178,242,42,()=>{
            preview.ContactTool="";
            ClearPreviewInteractionModes();
            RefreshEventControls();
            syncFrameTransformUi?.Invoke();
            syncVfxPanelUi?.Invoke();
            syncModalLitUi?.Invoke();
        });
        cursorBtn.Name="CEModalContactOff";

        var frameTransformBtn=Btn(body,"✥ Frame",916,16,124,34,()=>{});
        frameTransformBtn.Name="CEModalFrameTransform";
        frameTransformBtn.TooltipText="Mover, aumentar/diminuir e reposicionar o sprite deste frame";
        frameTransformBtn.AddThemeFontSizeOverride("font_size",14);
        frameTransformBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("252A33"),8,4,2,1,2,IAPunkTheme.Steel));

        bool isDashProfile=MannequinReferenceRenderer.NormalizeProfile(mannequinRole)=="dash";
        var mannequinBtn=Btn(body,"⚙ Manequim",1048,16,140,34,()=>{});
        mannequinBtn.Name="CEModalMannequinConfig";
        mannequinBtn.TooltipText=isDashProfile
            ?"Configurar posição, tamanho e linhas do manequim de Dash (independente do parado)"
            :"Configurar posição, tamanho e linhas do manequim parado (independente do Dash)";
        mannequinBtn.AddThemeFontSizeOverride("font_size",14);
        mannequinBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("252A33"),8,4,2,1,2,IAPunkTheme.Steel));

        var configPanel=Place(new Panel{Name="CEMannequinConfigPanel",Visible=false,MouseFilter=MouseFilterEnum.Stop},body,860,66,376,426);
        configPanel.AddThemeStyleboxOverride("panel",IAPunkTheme.InkedPlate(new Color("1B2028"),0,0,2,2,6,IAPunkTheme.Hazard));
        Label(configPanel,isDashProfile?"MANEQUIM GLOBAL · DASH":"MANEQUIM GLOBAL · PARADO",16,10,340,26,16,Gold);
        var cfgHint=Label(configPanel,isDashProfile
            ?"Aplica apenas ao manequim de Dash/aproximação (não altera o parado)."
            :"Aplica apenas ao manequim parado em Idle e moedas (não altera o Dash).",16,36,344,34,12,Dim);
        cfgHint.AutowrapMode=TextServer.AutowrapMode.WordSmart;

        Label(configPanel,"Tamanho ×",16,78,120,36,14);
        Btn(configPanel,"−",146,78,40,36,()=>MannequinReferenceRenderer.UpdateConfig(mannequinRole,scale:MannequinReferenceRenderer.GetConfig(mannequinRole).Scale-0.05f)).Name="CEMannequinScaleDown";
        var mScaleSpin=Place(new SpinBox{Name="CEMannequinScale",MinValue=.25,MaxValue=3.0,Step=.05,UpdateOnTextChanged=false},configPanel,192,78,122,36);
        Btn(configPanel,"+",320,78,40,36,()=>MannequinReferenceRenderer.UpdateConfig(mannequinRole,scale:MannequinReferenceRenderer.GetConfig(mannequinRole).Scale+0.05f)).Name="CEMannequinScaleUp";

        Label(configPanel,"Mover",16,124,120,36,14);
        Btn(configPanel,"←",146,124,50,36,()=>MannequinReferenceRenderer.UpdateConfig(mannequinRole,offsetX:MannequinReferenceRenderer.GetConfig(mannequinRole).OffsetX-10f)).Name="CEMannequinMoveLeft";
        Btn(configPanel,"↑",201,124,50,36,()=>MannequinReferenceRenderer.UpdateConfig(mannequinRole,offsetY:MannequinReferenceRenderer.GetConfig(mannequinRole).OffsetY-10f)).Name="CEMannequinMoveUp";
        Btn(configPanel,"↓",256,124,50,36,()=>MannequinReferenceRenderer.UpdateConfig(mannequinRole,offsetY:MannequinReferenceRenderer.GetConfig(mannequinRole).OffsetY+10f)).Name="CEMannequinMoveDown";
        Btn(configPanel,"→",311,124,49,36,()=>MannequinReferenceRenderer.UpdateConfig(mannequinRole,offsetX:MannequinReferenceRenderer.GetConfig(mannequinRole).OffsetX+10f)).Name="CEMannequinMoveRight";

        Label(configPanel,"Offset X / Y",16,168,120,36,14);
        var mOffXSpin=Place(new SpinBox{Name="CEMannequinOffsetX",MinValue=-300,MaxValue=300,Step=5,UpdateOnTextChanged=false},configPanel,146,168,104,36);
        var mOffYSpin=Place(new SpinBox{Name="CEMannequinOffsetY",MinValue=-300,MaxValue=300,Step=5,UpdateOnTextChanged=false},configPanel,256,168,104,36);

        mDragBtn=Btn(configPanel,"✥ Arrastar / Zoom direto no preview",16,214,344,38,()=>{});
        mDragBtn.Name="CEMannequinDragMode";
        mDragBtn.ToggleMode=true;

        var mGuidesCheck=Place(new CheckBox{Name="CEMannequinGuidesToggle",Text="Linhas horizontais transparentes",ButtonPressed=MannequinReferenceRenderer.GetConfig(mannequinRole).ShowHorizontalGuides},configPanel,16,262,344,36);
        Label(configPanel,"Opacidade / Linhas",16,306,130,36,13);
        var mOpacitySpin=Place(new SpinBox{Name="CEMannequinOpacity",MinValue=.05,MaxValue=.90,Step=.05,UpdateOnTextChanged=false},configPanel,146,306,104,36);
        mOpacitySpin.TooltipText="Transparência do manequim";
        var mGuideOpacitySpin=Place(new SpinBox{Name="CEMannequinGuideOpacity",MinValue=.05,MaxValue=.80,Step=.05,UpdateOnTextChanged=false},configPanel,256,306,104,36);
        mGuideOpacitySpin.TooltipText="Transparência das linhas horizontais";

        var framePanel=Place(new Panel{Name="CEFrameTransformPanel",Visible=false,MouseFilter=MouseFilterEnum.Stop},body,860,66,376,512);
        framePanel.AddThemeStyleboxOverride("panel",IAPunkTheme.InkedPlate(new Color("1B2028"),0,0,2,2,6,IAPunkTheme.Hazard));
        Label(framePanel,"MOVER E ESCALAR FRAME",16,10,340,26,16,Gold);
        var fHint=Label(framePanel,"Reposiciona e redimensiona o sprite (uniforme ou X/Y separados) no preview e no duelo.",16,36,344,34,12,Dim);
        fHint.AutowrapMode=TextServer.AutowrapMode.WordSmart;

        JsonObject? CurrentFrameObj()=>selected>=0&&selected<fs.Count?fs[selected]?.AsObject():null;
        void ApplyFrameTransform(float? uniformScaleVal=null,float? scaleXVal=null,float? scaleYVal=null,float? offXVal=null,float? offYVal=null,bool recordUndo=true){
            if(CurrentFrameObj() is not{} f)return;
            var (curScaleX,curScaleY)=Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f);
            float curUniform=(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"scale",(curScaleX+curScaleY)*0.5f);
            float curX=(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"offset_x",0.0);
            float curY=(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"offset_y",0.0);

            float nextScaleX=curScaleX;
            float nextScaleY=curScaleY;
            if(uniformScaleVal is float u){
                float nextU=Math.Clamp(u,0.25f,3.00f);
                if(MathF.Abs(curScaleX-curScaleY)<0.001f){
                    nextScaleX=nextU;
                    nextScaleY=nextU;
                }else{
                    float ratio=nextU/Math.Max(0.01f,curUniform);
                    nextScaleX=Math.Clamp(curScaleX*ratio,0.25f,3.00f);
                    nextScaleY=Math.Clamp(curScaleY*ratio,0.25f,3.00f);
                }
            }
            if(scaleXVal is float sx)nextScaleX=Math.Clamp(sx,0.25f,3.00f);
            if(scaleYVal is float sy)nextScaleY=Math.Clamp(sy,0.25f,3.00f);

            float nextX=Math.Clamp(offXVal??curX,-300f,300f);
            float nextY=Math.Clamp(offYVal??curY,-300f,300f);
            Threadbound.Presentation.CharacterAnimationProfile.SetFrameScale(f,nextScaleX,nextScaleY);
            f["offset_x"]=Math.Round(nextX,1);
            f["offset_y"]=Math.Round(nextY,1);
            if(recordUndo)Changed();
            preview.QueueRedraw();
            syncFrameTransformUi?.Invoke();
        }

        Label(framePanel,"Tamanho ×",16,76,120,34,14);
        Btn(framePanel,"−",146,76,40,34,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(uniformScaleVal:(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"scale",1.0)-0.05f);}).Name="CEFrameScaleDown";
        var fScaleSpin=Place(new SpinBox{Name="CEFrameScale",MinValue=.25,MaxValue=3.0,Step=.05,UpdateOnTextChanged=false},framePanel,192,76,122,34);
        Btn(framePanel,"+",320,76,40,34,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(uniformScaleVal:(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"scale",1.0)+0.05f);}).Name="CEFrameScaleUp";

        Label(framePanel,"Largura X",16,118,120,34,14);
        Btn(framePanel,"−",146,118,40,34,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(scaleXVal:Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f).X-0.05f);}).Name="CEFrameScaleXDown";
        var fScaleXSpin=Place(new SpinBox{Name="CEFrameScaleX",MinValue=.25,MaxValue=3.0,Step=.05,UpdateOnTextChanged=false},framePanel,192,118,122,34);
        Btn(framePanel,"+",320,118,40,34,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(scaleXVal:Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f).X+0.05f);}).Name="CEFrameScaleXUp";

        Label(framePanel,"Altura Y",16,160,120,34,14);
        Btn(framePanel,"−",146,160,40,34,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(scaleYVal:Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f).Y-0.05f);}).Name="CEFrameScaleYDown";
        var fScaleYSpin=Place(new SpinBox{Name="CEFrameScaleY",MinValue=.25,MaxValue=3.0,Step=.05,UpdateOnTextChanged=false},framePanel,192,160,122,34);
        Btn(framePanel,"+",320,160,40,34,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(scaleYVal:Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f).Y+0.05f);}).Name="CEFrameScaleYUp";

        Label(framePanel,"Mover",16,206,120,36,14);
        Btn(framePanel,"←",146,206,50,36,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(offXVal:(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"offset_x",0.0)-10f);}).Name="CEFrameMoveLeft";
        Btn(framePanel,"↑",201,206,50,36,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(offYVal:(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"offset_y",0.0)-10f);}).Name="CEFrameMoveUp";
        Btn(framePanel,"↓",256,206,50,36,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(offYVal:(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"offset_y",0.0)+10f);}).Name="CEFrameMoveDown";
        Btn(framePanel,"→",311,206,49,36,()=>{if(CurrentFrameObj() is{} f)ApplyFrameTransform(offXVal:(float)Threadbound.Presentation.CharacterAnimationProfile.Number(f,"offset_x",0.0)+10f);}).Name="CEFrameMoveRight";

        Label(framePanel,"Offset X / Y",16,250,120,36,14);
        var fOffXSpin=Place(new SpinBox{Name="CEFrameOffsetX",MinValue=-300,MaxValue=300,Step=5,UpdateOnTextChanged=false},framePanel,146,250,104,36);
        var fOffYSpin=Place(new SpinBox{Name="CEFrameOffsetY",MinValue=-300,MaxValue=300,Step=5,UpdateOnTextChanged=false},framePanel,256,250,104,36);

        fDragBtn=Btn(framePanel,"✥ Arrastar / Escalar X·Y no preview",16,296,344,38,()=>{});
        fDragBtn.Name="CEFrameDragMode";
        fDragBtn.ToggleMode=true;
        fDragBtn.TooltipText="Arraste o sprite para mover, puxe as alças laterais (X) ou superior (Y), ou use Roda / Shift+Roda (X) / Alt+Roda (Y).";

        Btn(framePanel,"Aplicar a todos os frames",16,346,344,40,()=>{
            if(CurrentFrameObj() is not{} f||fs.Count==0)return;
            var (sx,sy)=Threadbound.Presentation.CharacterAnimationProfile.FrameScale(f);
            double ox=Threadbound.Presentation.CharacterAnimationProfile.Number(f,"offset_x",0.0);
            double oy=Threadbound.Presentation.CharacterAnimationProfile.Number(f,"offset_y",0.0);
            foreach(var item in fs){
                if(item is not JsonObject fr)continue;
                Threadbound.Presentation.CharacterAnimationProfile.SetFrameScale(fr,sx,sy);
                fr["offset_x"]=Math.Round(ox,1);
                fr["offset_y"]=Math.Round(oy,1);
            }
            Changed();
            preview.QueueRedraw();
            syncFrameTransformUi?.Invoke();
            Report($"Escala ({sx:0.00}×{sy:0.00}) e posição ({ox:0}, {oy:0}) aplicadas a todos os {fs.Count} frames.");
        }).Name="CEFrameApplyAll";

        var litBtn=Btn(body,"✦ Luzes Lit",758,16,150,34,()=>{});
        litBtn.Name="CEModalLitConfig";
        litBtn.TooltipText="Adicionar, editar e arrastar luzes dinâmicas Lit, Normal Map e sombras neste clip";
        litBtn.AddThemeFontSizeOverride("font_size",14);
        litBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("252A33"),8,4,2,1,2,IAPunkTheme.Steel));

        var litPanel=Place(new Panel{Name="CELitConfigPanel",Visible=false,MouseFilter=MouseFilterEnum.Stop},body,544,66,692,548);
        litPanel.AddThemeStyleboxOverride("panel",IAPunkTheme.InkedPlate(new Color("1B2028"),0,0,2,2,6,IAPunkTheme.Hazard));

        var vfxPanel=Place(new Panel{Name="CEModalVfxPanel",Visible=false,MouseFilter=MouseFilterEnum.Stop},body,860,66,376,458);
        vfxPanel.AddThemeStyleboxOverride("panel",IAPunkTheme.InkedPlate(new Color("1B2028"),0,0,2,2,6,IAPunkTheme.Hazard));
        Label(vfxPanel,"VFX DENTRO DO SPRITE",16,10,340,26,16,Gold);
        var vLayerPicker=Place(new OptionButton{Name="CEVfxLayerSelect",ClipText=true,FitToLongestItem=false},vfxPanel,16,42,344,34);
        Label(vfxPanel,"Posição X / Y",16,84,120,34,13);
        var vPosXSpin=Place(new SpinBox{Name="CEVfxPosX",MinValue=-2048,MaxValue=2048,Step=4,UpdateOnTextChanged=false},vfxPanel,146,84,104,34);
        var vPosYSpin=Place(new SpinBox{Name="CEVfxPosY",MinValue=-2048,MaxValue=2048,Step=4,UpdateOnTextChanged=false},vfxPanel,256,84,104,34);
        Label(vfxPanel,"Largura X / Y",16,126,120,34,13);
        var vScaleXSpin=Place(new SpinBox{Name="CEVfxScaleX",MinValue=0.1,MaxValue=8.0,Step=0.05,UpdateOnTextChanged=false},vfxPanel,146,126,104,34);
        var vScaleYSpin=Place(new SpinBox{Name="CEVfxScaleY",MinValue=0.1,MaxValue=8.0,Step=0.05,UpdateOnTextChanged=false},vfxPanel,256,126,104,34);
        Label(vfxPanel,"Rot. ° / Opac.",16,168,120,34,13);
        var vRotSpin=Place(new SpinBox{Name="CEVfxRotation",MinValue=-360,MaxValue=360,Step=5,UpdateOnTextChanged=false},vfxPanel,146,168,104,34);
        var vOpacSpin=Place(new SpinBox{Name="CEVfxOpacity",MinValue=0.05,MaxValue=1.0,Step=0.05,UpdateOnTextChanged=false},vfxPanel,256,168,104,34);
        var vFrontBtn=Btn(vfxPanel,"Na frente",16,212,168,36,()=>{}); vFrontBtn.Name="CEVfxOrderToggle";
        var vAddBtn=Btn(vfxPanel,"Blend: Aditivo",192,212,168,36,()=>{}); vAddBtn.Name="CEVfxBlendToggle";
        vDragBtn=Btn(vfxPanel,"✥ Arrastar / Escalar VFX no preview",16,258,344,38,()=>{});
        vDragBtn.Name="CEVfxDragMode";
        vDragBtn.ToggleMode=true;
        vDragBtn.TooltipText="Arraste o VFX no preview, puxe o canto amarelo para escalar, ou use Roda / Shift+Roda (X) / Alt+Roda (Y).";
        var vApplyAllBtn=Btn(vfxPanel,"Copiar posição/escala p/ todos os VFX",16,306,344,38,()=>{});
        vApplyAllBtn.Name="CEVfxApplyAll";
        var vRemoveBtn=Btn(vfxPanel,"Remover este VFX",16,354,168,38,()=>{});
        vRemoveBtn.Name="CEVfxRemoveOne";
        var vAddMoreBtn=Btn(vfxPanel,"+ Mais VFX",192,354,168,38,()=>{
            playing=false;timer.Stop();
            OpenSeparatedVfxPickerDialog(animation,()=>selected,createdId=>{
                if(createdId.Length>0)modalSelectedVfx=createdId;
                Changed();
                Refresh();
                openVfxPanelAction?.Invoke();
            });
        });
        vAddMoreBtn.Name="CEVfxAddMore";

        void CloseLitPanel(){
            litPanel.Visible=false;
            litBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("252A33"),8,4,2,1,2,IAPunkTheme.Steel));
        }
        void CloseMannequinPanel(){
            configPanel.Visible=false;
            preview.MannequinDragMode=false;
            mDragBtn.SetPressedNoSignal(false);
            IAPunkWorkshopTheme.StyleChoice(mDragBtn,false,IAPunkTile.Clash);
            mannequinBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("252A33"),8,4,2,1,2,IAPunkTheme.Steel));
        }
        void CloseFramePanel(){
            framePanel.Visible=false;
            preview.FrameTransformMode=false;
            fDragBtn.SetPressedNoSignal(false);
            IAPunkWorkshopTheme.StyleChoice(fDragBtn,false,IAPunkTile.Clash);
            frameTransformBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("252A33"),8,4,2,1,2,IAPunkTheme.Steel));
        }
        void CloseVfxPanel(){
            vfxPanel.Visible=false;
            preview.VfxTransformMode=false;
            vDragBtn.SetPressedNoSignal(false);
            IAPunkWorkshopTheme.StyleChoice(vDragBtn,false,IAPunkTile.Clash);
            IAPunkWorkshopTheme.StyleChoice(vfxEditBtn,false,IAPunkTile.Tool);
            preview.QueueRedraw();
        }

        Btn(vfxPanel,"Fechar",224,404,136,38,CloseVfxPanel,true).Name="CEModalVfxClose";

        JsonObject? CurrentVfxObj(){
            if(CurrentFrameObj() is not{} f||f["vfx"] is not JsonArray arr||arr.Count==0)return null;
            return arr.OfType<JsonObject>().FirstOrDefault(v=>S(v,"id")==modalSelectedVfx)??arr[0]?.AsObject();
        }

        syncVfxPanelUi=()=>{
            if(!IsInstanceValid(vfxPanel))return;
            vfxSetting=true;
            vLayerPicker.Clear();
            var arr=CurrentFrameObj()?["vfx"] as JsonArray;
            var cur=CurrentVfxObj();
            if(arr is not null&&arr.Count>0){
                int selIx=0;
                for(int i=0;i<arr.Count;i++){
                    var v=arr[i]!.AsObject();
                    string id=S(v,"id");
                    string sp=System.IO.Path.GetFileName(S(v,"sprite"));
                    string pack=System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(S(v,"sprite"))??"");
                    vLayerPicker.AddItem($"{i+1:00} · {pack}/{sp}");
                    if(id==modalSelectedVfx)selIx=i;
                }
                vLayerPicker.Select(selIx);
                if(cur is not null){modalSelectedVfx=S(cur,"id");preview.SelectedVfxId=modalSelectedVfx;}
            }else{
                vLayerPicker.AddItem("(Nenhum VFX neste frame)");
                modalSelectedVfx="";
                preview.SelectedVfxId="";
            }
            bool has=cur is not null;
            vPosXSpin.Editable=vPosYSpin.Editable=vScaleXSpin.Editable=vScaleYSpin.Editable=vRotSpin.Editable=vOpacSpin.Editable=has;
            vFrontBtn.Disabled=vAddBtn.Disabled=vRemoveBtn.Disabled=vApplyAllBtn.Disabled=vDragBtn.Disabled=!has;
            if(cur is not null){
                var texSize=preview.Frame?.GetSize()??new Vector2(512,512);
                var p=Threadbound.Presentation.FrameVfxDefinition.Resolve(cur,texSize.X*0.5,texSize.Y*0.5);
                vPosXSpin.SetValueNoSignal(p.X);
                vPosYSpin.SetValueNoSignal(p.Y);
                vScaleXSpin.SetValueNoSignal(p.ScaleX);
                vScaleYSpin.SetValueNoSignal(p.ScaleY);
                vRotSpin.SetValueNoSignal(p.RotationDeg);
                vOpacSpin.SetValueNoSignal(p.Opacity);
                vFrontBtn.Text=p.Order>=0?"Camada: Na frente":"Camada: Atrás";
                IAPunkWorkshopTheme.StyleChoice(vFrontBtn,p.Order>=0,IAPunkTile.Clash);
                vAddBtn.Text=p.Blend=="add"?"Blend: Aditivo":"Blend: Normal";
                IAPunkWorkshopTheme.StyleChoice(vAddBtn,p.Blend=="add",IAPunkTile.Player);
            }else{
                vFrontBtn.Text="Camada: Na frente";
                vAddBtn.Text="Blend: Aditivo";
            }
            vfxSetting=false;
        };

        void EditSelectedVfx(Action<JsonObject> mutate){
            if(vfxSetting||CurrentVfxObj() is not{} v)return;
            mutate(v);
            Changed();
            preview.QueueRedraw();
            syncVfxPanelUi?.Invoke();
        }
        vLayerPicker.ItemSelected+=ix=>{
            if(vfxSetting||CurrentFrameObj()?["vfx"] is not JsonArray arr||ix<0||ix>=arr.Count)return;
            modalSelectedVfx=S(arr[(int)ix]!,"id");
            preview.SelectedVfxId=modalSelectedVfx;
            preview.QueueRedraw();
            syncVfxPanelUi?.Invoke();
        };
        vPosXSpin.ValueChanged+=v=>EditSelectedVfx(o=>o["x"]=Math.Round(v,1));
        vPosYSpin.ValueChanged+=v=>EditSelectedVfx(o=>o["y"]=Math.Round(v,1));
        vScaleXSpin.ValueChanged+=v=>EditSelectedVfx(o=>o["scale_x"]=Math.Clamp(Math.Round(v,3),0.1,8.0));
        vScaleYSpin.ValueChanged+=v=>EditSelectedVfx(o=>o["scale_y"]=Math.Clamp(Math.Round(v,3),0.1,8.0));
        vRotSpin.ValueChanged+=v=>EditSelectedVfx(o=>o["rotation"]=Math.Clamp(Math.Round(v,1),-360,360));
        vOpacSpin.ValueChanged+=v=>EditSelectedVfx(o=>o["opacity"]=Math.Clamp(Math.Round(v,3),0.05,1.0));
        vFrontBtn.Pressed+=()=>EditSelectedVfx(o=>{int cur=(int)Threadbound.Presentation.CharacterAnimationProfile.Number(o,"order",1);o["order"]=cur>=0?-1:1;});
        vAddBtn.Pressed+=()=>EditSelectedVfx(o=>{o["blend"]=S(o,"blend","normal")=="add"?"normal":"add";});
        vRemoveBtn.Pressed+=()=>{
            if(CurrentFrameObj() is not{} f||f["vfx"] is not JsonArray arr||CurrentVfxObj() is not{} v)return;
            arr.Remove(v);
            if(arr.Count==0)f.Remove("vfx");
            modalSelectedVfx="";
            Changed();
            Refresh();
        };
        vApplyAllBtn.Pressed+=()=>{
            if(CurrentVfxObj() is not{} src)return;
            var texSize=preview.Frame?.GetSize()??new Vector2(512,512);
            var p=Threadbound.Presentation.FrameVfxDefinition.Resolve(src,texSize.X*0.5,texSize.Y*0.5);
            int updated=0;
            foreach(var item in fs.OfType<JsonObject>()){
                if(item["vfx"] is not JsonArray arr)continue;
                foreach(var targetVfx in arr.OfType<JsonObject>()){
                    targetVfx["x"]=Math.Round(p.X,1);
                    targetVfx["y"]=Math.Round(p.Y,1);
                    targetVfx["scale_x"]=Math.Round(p.ScaleX,3);
                    targetVfx["scale_y"]=Math.Round(p.ScaleY,3);
                    targetVfx["rotation"]=Math.Round(p.RotationDeg,1);
                    targetVfx["opacity"]=Math.Round(p.Opacity,3);
                    targetVfx["order"]=p.Order;
                    targetVfx["blend"]=p.Blend;
                    updated++;
                }
            }
            Changed();
            preview.QueueRedraw();
            syncVfxPanelUi?.Invoke();
            Report($"Posição/escala/camada aplicada a {updated} VFX(s) deste clip.");
        };
        vDragBtn.Toggled+=v=>{
            preview.VfxTransformMode=v;
            if(v){
                preview.FrameTransformMode=false;
                preview.MannequinDragMode=false;
                fDragBtn.SetPressedNoSignal(false);
                mDragBtn.SetPressedNoSignal(false);
                IAPunkWorkshopTheme.StyleChoice(fDragBtn,false,IAPunkTile.Clash);
                IAPunkWorkshopTheme.StyleChoice(mDragBtn,false,IAPunkTile.Clash);
                preview.ContactTool="";
                RefreshEventControls();
                Report("Arraste o VFX no preview, puxe o canto amarelo p/ escalar, ou Roda / Shift+Roda / Alt+Roda.");
            }
            preview.QueueRedraw();
            IAPunkWorkshopTheme.StyleChoice(vDragBtn,v,IAPunkTile.Clash);
        };
        preview.VfxSelected+=vid=>{modalSelectedVfx=vid;syncVfxPanelUi?.Invoke();};
        preview.VfxTransformed+=(vid,commit)=>{if(commit)Changed();syncVfxPanelUi?.Invoke();};

        openVfxPanelAction=()=>{
            CloseFramePanel();
            CloseMannequinPanel();
            CloseLitPanel();
            vfxPanel.Visible=true;
            vDragBtn.SetPressedNoSignal(true);
            preview.VfxTransformMode=true;
            preview.FrameTransformMode=false;
            preview.MannequinDragMode=false;
            preview.ContactTool="";
            IAPunkWorkshopTheme.StyleChoice(vDragBtn,true,IAPunkTile.Clash);
            IAPunkWorkshopTheme.StyleChoice(vfxEditBtn,true,IAPunkTile.Clash);
            syncVfxPanelUi?.Invoke();
            vfxPanel.MoveToFront();
            preview.QueueRedraw();
        };
        vfxEditBtn.Pressed+=()=>{
            if(vfxPanel.Visible)CloseVfxPanel();
            else openVfxPanelAction?.Invoke();
        };

        Btn(configPanel,"Restaurar padrão",16,368,198,40,()=>MannequinReferenceRenderer.ResetConfig(mannequinRole)).Name="CEMannequinReset";
        Btn(configPanel,"Fechar",224,368,136,40,CloseMannequinPanel,true).Name="CEMannequinClose";

        Btn(framePanel,"Restaurar frame",16,456,198,40,()=>{
            if(CurrentFrameObj() is not{} f)return;
            f["scale"]=1.0;f.Remove("scale_x");f.Remove("scale_y");f["offset_x"]=0.0;f["offset_y"]=0.0;
            Changed();
            preview.QueueRedraw();
            syncFrameTransformUi?.Invoke();
            Report($"Posição e tamanho do frame {selected+1} restaurados.");
        }).Name="CEFrameReset";
        Btn(framePanel,"Fechar",224,456,136,40,CloseFramePanel,true).Name="CEFrameTransformClose";

        syncFrameTransformUi=()=>{
            if(!IsInstanceValid(framePanel))return;
            frameSetting=true;
            var cur=CurrentFrameObj();
            fScaleSpin.Editable=fScaleXSpin.Editable=fScaleYSpin.Editable=fOffXSpin.Editable=fOffYSpin.Editable=cur is not null;
            var (sx,sy)=Threadbound.Presentation.CharacterAnimationProfile.FrameScale(cur);
            fScaleSpin.SetValueNoSignal(cur is null?1.0:Threadbound.Presentation.CharacterAnimationProfile.Number(cur,"scale",(sx+sy)*0.5f));
            fScaleXSpin.SetValueNoSignal(cur is null?1.0:sx);
            fScaleYSpin.SetValueNoSignal(cur is null?1.0:sy);
            fOffXSpin.SetValueNoSignal(cur is null?0.0:Threadbound.Presentation.CharacterAnimationProfile.Number(cur,"offset_x",0.0));
            fOffYSpin.SetValueNoSignal(cur is null?0.0:Threadbound.Presentation.CharacterAnimationProfile.Number(cur,"offset_y",0.0));
            frameSetting=false;
        };
        fScaleSpin.ValueChanged+=v=>{if(!frameSetting)ApplyFrameTransform(uniformScaleVal:(float)v);};
        fScaleXSpin.ValueChanged+=v=>{if(!frameSetting)ApplyFrameTransform(scaleXVal:(float)v);};
        fScaleYSpin.ValueChanged+=v=>{if(!frameSetting)ApplyFrameTransform(scaleYVal:(float)v);};
        fOffXSpin.ValueChanged+=v=>{if(!frameSetting)ApplyFrameTransform(offXVal:(float)v);};
        fOffYSpin.ValueChanged+=v=>{if(!frameSetting)ApplyFrameTransform(offYVal:(float)v);};
        fDragBtn.Toggled+=v=>{
            preview.FrameTransformMode=v;
            if(v){
                preview.MannequinDragMode=false;
                preview.VfxTransformMode=false;
                mDragBtn.SetPressedNoSignal(false);
                vDragBtn.SetPressedNoSignal(false);
                IAPunkWorkshopTheme.StyleChoice(mDragBtn,false,IAPunkTile.Clash);
                IAPunkWorkshopTheme.StyleChoice(vDragBtn,false,IAPunkTile.Clash);
                preview.ContactTool="";
                RefreshEventControls();
                Report("Arraste para mover, puxe as alças laterais (X) / superior (Y), ou use Roda / Shift+Roda (X) / Alt+Roda (Y).");
            }
            preview.QueueRedraw();
            IAPunkWorkshopTheme.StyleChoice(fDragBtn,v,IAPunkTile.Clash);
        };
        preview.FrameTransformChanged+=(sc,ox,oy,commit)=>{
            if(commit)Changed();
            syncFrameTransformUi?.Invoke();
        };
        frameTransformBtn.Pressed+=()=>{
            bool next=!framePanel.Visible;
            CloseMannequinPanel();
            CloseLitPanel();
            CloseVfxPanel();
            if(next){
                framePanel.Visible=true;
                syncFrameTransformUi?.Invoke();
                framePanel.MoveToFront();
                frameTransformBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("3B3220"),8,4,2,1,2,Gold));
            }else{
                CloseFramePanel();
            }
        };

        void SyncMannequinConfigUi(){
            if(!IsInstanceValid(configPanel))return;
            var cur=MannequinReferenceRenderer.GetConfig(mannequinRole);
            mannequinSetting=true;
            mScaleSpin.SetValueNoSignal(cur.Scale);
            mOffXSpin.SetValueNoSignal(cur.OffsetX);
            mOffYSpin.SetValueNoSignal(cur.OffsetY);
            mOpacitySpin.SetValueNoSignal(cur.Opacity);
            mGuideOpacitySpin.SetValueNoSignal(cur.GuideOpacity);
            mGuidesCheck.SetPressedNoSignal(cur.ShowHorizontalGuides);
            mannequinSetting=false;
        }
        mScaleSpin.ValueChanged+=v=>{if(!mannequinSetting)MannequinReferenceRenderer.UpdateConfig(mannequinRole,scale:(float)v);};
        mOffXSpin.ValueChanged+=v=>{if(!mannequinSetting)MannequinReferenceRenderer.UpdateConfig(mannequinRole,offsetX:(float)v);};
        mOffYSpin.ValueChanged+=v=>{if(!mannequinSetting)MannequinReferenceRenderer.UpdateConfig(mannequinRole,offsetY:(float)v);};
        mOpacitySpin.ValueChanged+=v=>{if(!mannequinSetting)MannequinReferenceRenderer.UpdateConfig(mannequinRole,opacity:(float)v);};
        mGuideOpacitySpin.ValueChanged+=v=>{if(!mannequinSetting)MannequinReferenceRenderer.UpdateConfig(mannequinRole,guideOpacityValue:(float)v);};
        mGuidesCheck.Toggled+=v=>{if(!mannequinSetting)MannequinReferenceRenderer.UpdateConfig(mannequinRole,showGuides:v);};
        mDragBtn.Toggled+=v=>{
            preview.MannequinDragMode=v;
            if(v){
                preview.FrameTransformMode=false;
                preview.VfxTransformMode=false;
                fDragBtn.SetPressedNoSignal(false);
                vDragBtn.SetPressedNoSignal(false);
                IAPunkWorkshopTheme.StyleChoice(fDragBtn,false,IAPunkTile.Clash);
                IAPunkWorkshopTheme.StyleChoice(vDragBtn,false,IAPunkTile.Clash);
                preview.ContactTool="";
                RefreshEventControls();
                Report("Arraste no preview para mover o manequim ou use a roda do mouse para escalar.");
            }
            IAPunkWorkshopTheme.StyleChoice(mDragBtn,v,IAPunkTile.Clash);
        };
        mannequinBtn.Pressed+=()=>{
            bool next=!configPanel.Visible;
            CloseFramePanel();
            CloseLitPanel();
            CloseVfxPanel();
            if(next){
                configPanel.Visible=true;
                SyncMannequinConfigUi();
                configPanel.MoveToFront();
                mannequinBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("3B3220"),8,4,2,1,2,Gold));
            }else{
                CloseMannequinPanel();
            }
        };
        void ModalRecordAndRun(bool rebuildLit,Action act){
            string before=animation.ToJsonString();
            act();
            if(animation.ToJsonString()!=before){
                modalUndo.Add(before);
                modalRedo.Clear();
                Changed();
            }
            Refresh();
            if(rebuildLit)rebuildModalLitPanel?.Invoke();
        }
        bool ApplyModalHistory(bool redo){
            var from=redo?modalRedo:modalUndo;
            var to=redo?modalUndo:modalRedo;
            if(from.Count==0)return false;
            to.Add(animation.ToJsonString());
            var restored=JsonNode.Parse(from[^1])!.AsObject();
            from.RemoveAt(from.Count-1);
            animation.Clear();
            foreach(var kv in restored)animation[kv.Key]=kv.Value?.DeepClone();
            fs=animation["frames"]!.AsArray();
            selected=Math.Clamp(selected,0,Math.Max(0,fs.Count-1));
            dirty=true;
            modalSelectedLight="";
            Refresh();
            rebuildModalLitPanel?.Invoke();
            Report(redo?"Alteração refeita (Ctrl+Y).":"Alteração desfeita (Ctrl+Z).");
            return true;
        }
        syncModalLitUi=()=>{
            if(!IsInstanceValid(preview)||!IsInstanceValid(modalLitPreview))return;
            string sp=fs.Count>0&&selected>=0&&selected<fs.Count?S(fs[selected]!,"sprite"):"";
            double frameStart=fs.Count>0?Threadbound.Presentation.CharacterAnimationProfile.FrameStart(animation,selected):0;
            double timeMs=frameStart+modalFrameElapsedMs;
            preview.AnimationData=animation;
            preview.FrameIndex=selected;
            preview.TimeMs=timeMs;
            preview.SelectedLightId=modalSelectedLight;
            ConfigureStageFromAnimationMeta(modalLitPreview,animation,litEnabled,litNormals,litShadows,litRim,litAmbient);
            modalLitPreview.SetPreviewActive(IsInstanceValid(modal)&&IsVisibleInTree());
            modalLitPreview.Sync(preview,animation,selected,timeMs,sp);
        };
        var litScroll=new ScrollContainer{Name="CEModalLitScroll",Position=new Vector2(14,50),Size=new Vector2(664,484),HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        litPanel.AddChild(litScroll);
        var litBody=new VBoxContainer{Name="CEModalLitBody",SizeFlagsHorizontal=SizeFlags.ExpandFill};
        litBody.AddThemeConstantOverride("separation",8);
        litScroll.AddChild(litBody);
        Label(litPanel,"ILUMINAÇÃO LIT · SPRITES E SKILLS",16,10,342,30,17,Gold);
        var mUndoBtn=Btn(litPanel,"↶ Desfazer",364,8,114,34,()=>ApplyModalHistory(false));mUndoBtn.Name="CEModalLitUndo";
        var mRedoBtn=Btn(litPanel,"↷ Refazer",484,8,110,34,()=>ApplyModalHistory(true));mRedoBtn.Name="CEModalLitRedo";
        Btn(litPanel,"Fechar",600,8,78,34,CloseLitPanel,true).Name="CEModalLitClose";

        rebuildModalLitPanel=()=>{
            if(!IsInstanceValid(litPanel)||!IsInstanceValid(litBody))return;
            litFilling=true;
            ClearChildren(litBody);
            try{
                mUndoBtn.Disabled=modalUndo.Count==0;
                mRedoBtn.Disabled=modalRedo.Count==0;
                var ctrlRow=StudioWorkbenchUi.Flow(litBody);
                var rimChk=new CheckBox{Name="CEModalLitRim",Text="Luz de Borda (Rim)",ButtonPressed=litRim,CustomMinimumSize=new(0,38)};
                rimChk.Toggled+=v=>{if(!litFilling){litRim=v;syncModalLitUi?.Invoke();}};
                ctrlRow.AddChild(rimChk);
                var ambLbl=StudioWorkbenchUi.Text(ctrlRow,"Ambiente Estúdio:",15);ambLbl.VerticalAlignment=VerticalAlignment.Center;
                var ambSlider=new HSlider{Name="CEModalLitAmbient",MinValue=0.15,MaxValue=1.0,Step=0.02,Value=litAmbient,CustomMinimumSize=new(140,38)};
                ambSlider.ValueChanged+=v=>{if(!litFilling){litAmbient=(float)v;syncModalLitUi?.Invoke();}};
                ctrlRow.AddChild(ambSlider);

                PopulateSkillLightInspectorBody(
                    litBody,
                    animation,
                    selected,
                    preview.Frame,
                    modalSelectedLight,
                    ()=>litFilling,
                    (rebuild,act)=>ModalRecordAndRun(rebuild,act),
                    pid=>{
                        if(fs.Count==0){Report("Importe PNGs antes de criar luzes.",true);return;}
                        ModalRecordAndRun(true,()=>{
                            var fr=fs[selected]!.AsObject();
                            var created=CreateLightForFrame(fr,pid,preview.Frame);
                            modalSelectedLight=S(created,"id");
                            modalFrameElapsedMs=1.0;
                        });
                        if(litPanel.Visible)Report("Luz Lit adicionada ao frame "+(selected+1)+". Arraste o marcador sobre o sprite!");
                    },
                    lid=>{
                        modalSelectedLight=lid;
                        if(lid.Length>0&&CharacterDirectorData.Lights(animation).FirstOrDefault(x=>S(x.Layer,"id")==lid) is{Layer:not null} found){
                            playing=false;timer.Stop();
                            Select(found.FrameIndex);
                        }
                        syncModalLitUi?.Invoke();
                        rebuildModalLitPanel?.Invoke();
                    },
                    lid=>ModalRecordAndRun(true,()=>{
                        var found=CharacterDirectorData.Lights(animation).FirstOrDefault(x=>S(x.Layer,"id")==lid);
                        if(found?.Frame["lights"] is JsonArray arr)arr.Remove(found.Layer);
                        if(modalSelectedLight==lid)modalSelectedLight="";
                    }),
                    lid=>ModalRecordAndRun(true,()=>{
                        var src=CharacterDirectorData.Lights(animation).FirstOrDefault(x=>S(x.Layer,"id")==lid);
                        if(src is null)return;
                        var copy=src.Layer.DeepClone()!.AsObject();
                        copy["id"]=Threadbound.Presentation.CharacterAnimationProfile.NewId("light");
                        copy["x"]=Math.Round(Threadbound.Presentation.CharacterAnimationProfile.Number(copy,"x",0)+24,1);
                        copy["name"]=S(copy,"name","Luz")+" (cópia)";
                        src.Frame["lights"]!.AsArray().Add(copy);
                        modalSelectedLight=S(copy,"id");
                    }),
                    ()=>rebuildModalLitPanel?.Invoke(),
                    "CEModalLight");
            }finally{
                litFilling=false;
            }
        };

        var modalLitCheck=Place(new CheckBox{Name="CEModalLitToggle",Text="Lit 2D",ButtonPressed=true},body,24,586,96,32);
        modalLitCheck.Toggled+=v=>{litEnabled=v;syncModalLitUi?.Invoke();preview.QueueRedraw();};
        var modalNormCheck=Place(new CheckBox{Name="CEModalLitNormals",Text="Normal",ButtonPressed=true},body,130,586,104,32);
        modalNormCheck.Toggled+=v=>{litNormals=v;syncModalLitUi?.Invoke();};
        var modalShadCheck=Place(new CheckBox{Name="CEModalLitShadows",Text="Sombras",ButtonPressed=true},body,244,586,116,32);
        modalShadCheck.Toggled+=v=>{litShadows=v;syncModalLitUi?.Invoke();};
        var quickAddLight=Btn(body,"+ Luz",370,586,154,32,()=>{
            if(fs.Count==0){Report("Importe PNGs antes de criar luzes.",true);return;}
            ModalRecordAndRun(true,()=>{
                var fr=fs[selected]!.AsObject();
                var created=CreateLightForFrame(fr,"impact_flash",preview.Frame);
                modalSelectedLight=S(created,"id");
                modalFrameElapsedMs=1.0;
            });
            CloseFramePanel();CloseMannequinPanel();
            litPanel.Visible=true;litPanel.MoveToFront();
            litBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("3B3220"),8,4,2,1,2,Gold));
            rebuildModalLitPanel?.Invoke();
        },true);quickAddLight.Name="CEModalQuickAddLight";quickAddLight.AddThemeFontSizeOverride("font_size",13);

        preview.LightSelected+=lid=>{
            modalSelectedLight=lid;
            syncModalLitUi?.Invoke();
            if(litPanel.Visible)rebuildModalLitPanel?.Invoke();
        };
        preview.LightDragged+=(lid,handle,px,commit)=>{
            modalDragBeforeJson??=animation.ToJsonString();
            void ApplyCoord(JsonObject t){
                if(handle=="end"){t["end_x"]=Math.Round(px.X,1);t["end_y"]=Math.Round(px.Y,1);}
                else{t["x"]=Math.Round(px.X,1);t["y"]=Math.Round(px.Y,1);}
            }
            if(!commit){
                var item=CharacterDirectorData.Lights(animation).FirstOrDefault(x=>S(x.Layer,"id")==lid);
                if(item is null)return;
                ApplyCoord(item.Layer);
                syncModalLitUi?.Invoke();
                preview.QueueRedraw();
                return;
            }
            string before=modalDragBeforeJson!;
            modalDragBeforeJson=null;
            modalUndo.Add(before);
            modalRedo.Clear();
            var itemCommit=CharacterDirectorData.Lights(animation).FirstOrDefault(x=>S(x.Layer,"id")==lid);
            if(itemCommit is not null)ApplyCoord(itemCommit.Layer);
            Changed();
            Refresh();
            rebuildModalLitPanel?.Invoke();
        };
        preview.SpotAngleDragged+=(lid,deg,commit)=>{
            modalDragBeforeJson??=animation.ToJsonString();
            if(!commit){
                var item=CharacterDirectorData.Lights(animation).FirstOrDefault(x=>S(x.Layer,"id")==lid);
                if(item is null)return;
                item.Layer["angle_deg"]=Math.Round(deg,1);
                syncModalLitUi?.Invoke();
                preview.QueueRedraw();
                return;
            }
            string before=modalDragBeforeJson!;
            modalDragBeforeJson=null;
            modalUndo.Add(before);
            modalRedo.Clear();
            var itemCommit=CharacterDirectorData.Lights(animation).FirstOrDefault(x=>S(x.Layer,"id")==lid);
            if(itemCommit is not null)itemCommit.Layer["angle_deg"]=Math.Round(deg,1);
            Changed();
            Refresh();
            rebuildModalLitPanel?.Invoke();
        };

        litBtn.Pressed+=()=>{
            bool next=!litPanel.Visible;
            CloseFramePanel();
            CloseMannequinPanel();
            CloseVfxPanel();
            if(next){
                litPanel.Visible=true;
                rebuildModalLitPanel?.Invoke();
                litPanel.MoveToFront();
                litBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("3B3220"),8,4,2,1,2,Gold));
            }else{
                CloseLitPanel();
            }
        };

        activeModalUndoHandler=ApplyModalHistory;
        activeModalProcessCallback=dt=>{
            if(playing&&fs.Count>0){modalFrameElapsedMs+=dt*1000.0*(animation["speed"]?.GetValue<double>()??1.0);}
            syncModalLitUi?.Invoke();
        };
        void OnMannequinChanged(){
            SyncMannequinConfigUi();
            if(IsInstanceValid(preview))preview.QueueRedraw();
        }
        MannequinReferenceRenderer.ConfigChanged+=OnMannequinChanged;
        modal.TreeExited+=()=>{
            if(activeModalUndoHandler==ApplyModalHistory)activeModalUndoHandler=null;
            activeModalProcessCallback=null;
            MannequinReferenceRenderer.ConfigChanged-=OnMannequinChanged;
            if(IsInstanceValid(preview)){preview.MannequinDragMode=false;preview.FrameTransformMode=false;preview.VfxTransformMode=false;}
        };

        SyncMannequinConfigUi();
        syncFrameTransformUi();
        syncVfxPanelUi();
        UpdateEventsLayout();
        Refresh();
        if(openLitPanel){
            CloseFramePanel();CloseMannequinPanel();CloseVfxPanel();
            litPanel.Visible=true;
            rebuildModalLitPanel?.Invoke();
            litPanel.MoveToFront();
            litBtn.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedPlate(new Color("3B3220"),8,4,2,1,2,Gold));
        }
    }
}


