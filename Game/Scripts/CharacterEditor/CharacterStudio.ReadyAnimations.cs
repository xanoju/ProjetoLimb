using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    private void ChooseReadyAnimation(JsonObject animation)=>ChooseReadyAnimation(()=>animation);
    private void ChooseReadyAnimation(Func<JsonObject> resolveAnimation){
        var modal=Modal("BIBLIOTECA DE ANIMAÇÕES PRONTAS",1000,690,out var body);
        Label(body,"Prepare um vídeo ou GIF no Video to Sprite Studio e salve na biblioteca.",25,68,940,35,14,Dim);
        var search=Place(new LineEdit{PlaceholderText="Pesquisar animação ou categoria"},body,25,112,550,35);
        var list=Place(new ItemList(),body,25,160,550,420);
        var detail=Label(body,"Selecione uma animação",600,160,360,180,15,Paper);detail.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        var preview=Place(new TextureRect{ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered},body,650,270,250,210);
        var timer=new Godot.Timer{OneShot=true};body.AddChild(timer);JsonArray? previewFrames=null;int frame=0;
        void ShowFrame(){if(previewFrames is null||previewFrames.Count==0)return;frame%=previewFrames.Count;preview.Texture=Texture(S(previewFrames[frame]!,"sprite"));timer.WaitTime=Math.Max(.01,(previewFrames[frame]!["duration_ms"]?.GetValue<int>()??120)/1000.0);frame++;timer.Start();}
        timer.Timeout+=ShowFrame;
        var paths=new List<string>();string? selected=null;
        void Refresh(){list.Clear();paths.Clear();selected=null;string root=Path.Combine(GameRoot,"Animations","Ready");if(!Directory.Exists(root))return;
            foreach(var file in Directory.EnumerateFiles(root,"animation.json",SearchOption.AllDirectories).OrderBy(x=>x))try{
                var m=CharacterAnimationImport.ReadValidated(file,GameRoot);string name=S(m,"name",S(m,"id"));string category=S(m,"category","Skills");
                if(!(name+" "+category).Contains(search.Text,StringComparison.OrdinalIgnoreCase))continue;
                paths.Add(file);list.AddItem(name+" · "+category);
            }catch(Exception e){GD.PushWarning("Biblioteca: "+e.Message);}}
        list.ItemSelected+=i=>{selected=paths[(int)i];var m=CharacterAnimationImport.ReadValidated(selected,GameRoot);var fs=m["frames"]!.AsArray();double seconds=fs.Sum(f=>f!["duration_ms"]!.GetValue<int>())/1000.0;detail.Text=$"{S(m,"name",S(m,"id"))}\n{seconds:0.00} s · {fs.Count/seconds:0.0} FPS\n{m["sprite_size"]![0]} × {m["sprite_size"]![1]}";previewFrames=fs;frame=0;ShowFrame();};
        search.TextChanged+=_=>Refresh();
        Btn(body,"Importar GIF pronto",25,592,260,38,()=>NativeFilePicker.Open(body,FileDialog.FileModeEnum.OpenFile,"Importar GIF pronto",["*.gif ; GIF animado"],async files=>{try{await VideoSpriteBackend.Run(ProjectSettings.GlobalizePath("res://../"),new JsonObject{["op"]="import-ready-gif",["source"]=files[0]});Refresh();Report("GIF importado para a biblioteca.");}catch(Exception e){Report("Não foi possível importar: "+e.Message);}}));
        Btn(body,"USAR ESTA ANIMAÇÃO",600,510,355,42,()=>{if(selected is null){Report("Selecione uma animação pronta.");return;}try{var target=resolveAnimation();CharacterAnimationImport.Apply(doc,S(target,"id"),selected,GameRoot);Changed();RefreshIdle();RefreshSkillFrames();CloseModal(modal);Report("Animação associada · salve o personagem. "+string.Join(" ",target["import_warnings"]?.AsArray().Select(w=>w!.GetValue<string>())??[]));}catch(Exception e){Report(e.Message);}},true);
        Btn(body,"Fechar",600,570,355,38,()=>CloseModal(modal));Refresh();
    }
}
