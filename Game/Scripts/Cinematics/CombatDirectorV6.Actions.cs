using Godot;
using Threadbound.Presentation;
using System.Text.Json.Nodes;

public partial class CombatDirectorV6 {
    private void LoadPreset(){
        var directory=Path.Combine(CombatCinemaStore.Root(StoreRoot),"Presets");
        var paths=Directory.Exists(directory)?Directory.GetFiles(directory,"*.json").Order().ToArray():[];
        var dialog=new AcceptDialog{Name="V6PresetDialog",Title="Carregar preset",MinSize=new(560,350),OkButtonText="Carregar selecionado"};AddChild(dialog);
        var box=new VBoxContainer{CustomMinimumSize=new(520,0)};dialog.AddChild(box);
        SingleLine(box,"Seus presets",18,new("e5c58c"));SingleLine(box,"Escolha um preset da biblioteca.",13);
        var list=new ItemList{Name="V6SavedPresets",CustomMinimumSize=new(520,230),SizeFlagsVertical=SizeFlags.ExpandFill};box.AddChild(list);
        foreach(string path in paths)list.AddItem(Path.GetFileNameWithoutExtension(path));
        if(paths.Length==0){list.AddItem("Nenhum preset salvo nesta biblioteca.");list.SetItemDisabled(0,true);}
        string selected="";dialog.GetOkButton().Disabled=true;
        void Load(){if(selected.Length==0)return;try{LoadChoreographyPreset(selected);dialog.QueueFree();status.Text="Preset carregado: "+Path.GetFileNameWithoutExtension(selected);}catch(Exception e){status.Text=e.Message;}}
        list.ItemSelected+=i=>{selected=paths[(int)i];dialog.GetOkButton().Disabled=false;};list.ItemActivated+=_=>Load();dialog.Confirmed+=Load;
        Button(box,"Importar arquivo externo…",()=>{dialog.QueueFree();BrowsePreset();},"V6BrowsePreset");dialog.Canceled+=dialog.QueueFree;
        dialog.PopupCentered(new(580,420));list.GrabFocus();
    }
    private readonly List<(string Actor,int Coin,string Variant,int Exchange)> resolvedActions=[];
    private void AddBlock()=>AddTrackBlock(selectedActor);
    private void AddTrackBlock(string track){Edit(()=>{var recipe=EnsureRecipe();double start=track is "player" or "enemy"?recipe.Blocks.Where(b=>b.Track==track).Select(b=>b.End).DefaultIfEmpty(0).Max():0;var b=new ChoreographyBlock{Track=track,Start=start,Duration=.2,Animation=S(Doc(track is "player" or "enemy"?track:selectedActor),"idle_animation"),Stage=track is "camera" or "fx" or "hud"?track:"recovery"};recipe.Blocks.Add(b);selectedBlock=b.Id;selectedMarker="";});}
    private void SplitBlock(){var r=Recipe(selectedActor);var b=r.Blocks.FirstOrDefault(b=>b.Id==selectedBlock)??r.Blocks[0];Edit(()=>{var target=EnsureRecipe();var second=target.Split(b.Id,Math.Clamp(timeline.Cursor-timeline.Offset(r),b.Start+.006,b.End-.006));selectedBlock=second.Id;selectedMarker="";});}
    private void LinkMarker(){Edit(()=>{var r=EnsureRecipe();var b=r.Blocks.FirstOrDefault(b=>b.Id==selectedBlock)??r.Blocks.First();string id=selectedMarker.Length>0?selectedMarker:r.IsClash?"contact":"impact";var m=r.Marker(id);if(m.Time<b.Start||m.Time>b.End)throw new InvalidDataException("O marcador deve estar dentro do clip ao qual será vinculado.");m.Block=b.Id;m.Fraction=(m.Time-b.Start)/(b.End-b.Start);status.Text=m.Name+" vinculado ao clip. Mover/redimensionar o clip move o marcador.";});}
    private void AddMarker(){Edit(()=>{var r=EnsureRecipe();var marker=new ChoreographyMarker{Id="visual_"+Guid.NewGuid().ToString("N")[..12],Name="Evento visual",Time=Math.Max(0,timeline.Cursor-timeline.Offset(r)),Kind="Visual"};r.Markers.Add(marker);selectedMarker=marker.Id;selectedBlock="";});}
    private void RemoveSelection(){Edit(()=>{var r=EnsureRecipe();if(selectedMarker.Length>0){if(!selectedMarker.StartsWith("visual_"))throw new InvalidDataException("Os onze marcadores V5 são preservados. Apenas eventos visuais adicionais podem ser removidos.");r.Markers.RemoveAll(m=>m.Id==selectedMarker);selectedMarker="";}else{if(r.Blocks.Count<=1)throw new InvalidDataException("Mantenha ao menos um clip na ação.");r.Blocks.RemoveAll(b=>b.Id==selectedBlock);foreach(var marker in r.Markers.Where(m=>m.Block==selectedBlock))marker.Block="";selectedBlock="";}});}
    private void ImportReady(string blockId){
        var dialog=new AcceptDialog{Title="Biblioteca Animations/Ready",MinSize=new(650,400)};AddChild(dialog);var box=new VBoxContainer();dialog.AddChild(box);var picker=new ItemList{CustomMinimumSize=new(610,330)};box.AddChild(picker);
        var manifests=Directory.EnumerateFiles(Path.Combine(GameRoot,"Animations/Ready"),"animation.json",SearchOption.AllDirectories).Order().ToArray();foreach(string file in manifests){var a=CharacterAnimationImport.ReadValidated(file,GameRoot);picker.AddItem(S(a,"name",Path.GetFileName(Path.GetDirectoryName(file))??"Animation"));}
        picker.ItemSelected+=i=>{
            try{
                var recipe=Recipe(selectedActor);var block=recipe.Blocks.Single(b=>b.Id==blockId);string actor=block.Track is "player" or "enemy"?block.Track:selectedActor;var doc=Doc(actor).DeepClone().AsObject();string id="v6_"+Guid.NewGuid().ToString("N")[..16];
                doc["animations"]!.AsArray().Add(new JsonObject{["id"]=id,["frames"]=new JsonArray(new JsonObject{["sprite"]=doc["animations"]![0]!["frames"]![0]!["sprite"]!.DeepClone(),["duration_ms"]=120}),["impact_frame"]=0});
                CharacterAnimationImport.Apply(doc,id,manifests[(int)i],GameRoot);var errors=CharacterLibrary.Validate(doc,GameRoot);if(errors.Count>0)throw new InvalidDataException(string.Join("\n",errors));
                string path=CharacterLibrary.PathFor(Root,S(doc,"id"));string history=Path.Combine(Root,".history");Directory.CreateDirectory(history);File.Copy(path,Path.Combine(history,S(doc,"id")+"-v6-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff")+".json"),false);CharacterLibrary.Save(Root,GameRoot,doc);documents[S(doc,"id")]=doc;
                Edit(()=>EnsureRecipe().Blocks.Single(b=>b.Id==blockId).Animation=id);dialog.QueueFree();
            }catch(Exception e){status.Text=e.Message;}
        };dialog.PopupCentered(new(650,430));
    }
    private void PopulateActions(){actionPicker.Clear();resolvedActions.Clear();foreach(var step in duel.AuthoringSteps){
        if(step.Clash is{} ex){var coin=ex.Action(selectedActor).Coin;resolvedActions.Add((selectedActor,coin.OriginalIndex,coin.Variant is "defeat"?"destroyed":"victory",ex.Begin.Exchange));actionPicker.AddItem($"Troca {ex.Begin.Exchange} · {ex.Result.PlayerPower} × {ex.Result.EnemyPower}");}
        else if(step.Coin is{} coin){resolvedActions.Add((coin.Actor,coin.OriginalIndex,coin.Heads?"heads":"tails",0));var hit=step.Markers.Values.SelectMany(x=>x).FirstOrDefault(e=>e.Kind=="Hit");actionPicker.AddItem($"{(coin.Actor=="player"?"Aliado":"Inimigo")} · golpe/moeda {coin.OriginalIndex} · "+(coin.Heads?"CARA":"COROA")+(hit is not null?$" · {hit.Damage!.HpLost} HP":" · guarda"));}
    }}
    private void SelectResolvedAction(long i){if(i<0||i>=resolvedActions.Count)return;var choice=resolvedActions[(int)i];selectedActor=choice.Actor;coinIndex=choice.Coin-1;variant=choice.Variant;selectedBlock=selectedMarker="";RefreshSelection();Pause();duel.SeekAuthoringAction(choice.Actor,choice.Coin,choice.Exchange);RequestViewportRefresh();}

}
