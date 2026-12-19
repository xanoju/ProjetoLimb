using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    private void OpenAnimationLibrary(){
        var modal=Modal("TODAS AS ANIMAÇÕES · "+S(doc,"name"),1160,745,out var body);
        Label(body,"Idle, dash, defesa, golpes, especiais e cada moeda — os mesmos sprites usados no duelo.",24,70,1110,32,15,Dim);
        var list=Place(new ItemList(),body,24,116,355,540);list.AddThemeFontSizeOverride("font_size",15);
        var frameRow=FrameScroller(body,403,220,728,155);
        var heading=Label(body,"",403,116,728,35,23,Gold);
        var usage=Label(body,"",403,157,728,52,14,Dim);usage.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        var source=Label(body,"",403,398,728,82,14,Paper);source.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        var note=Label(body,"Slots da moeda têm prioridade. Funções sem evento V2 ficam indisponíveis.\nUse a prévia do duelo para conferir o vínculo efetivamente executado.",403,482,728,55,14,Dim);note.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        var items=Animations.OfType<JsonObject>().ToArray();int selected=0;
        foreach(var a in items)list.AddItem(S(a,"name",S(a,"id")));
        void Refresh(){if(items.Length==0)return;var a=items[selected];heading.Text=S(a,"name",S(a,"id"));
            var roles=doc["duel_visuals"]?.AsObject().Where(p=>p.Value?.GetValue<string>()==S(a,"id")).Select(p=>p.Key).ToArray()??[];
            string id=S(a,"id");var bindings=roles.ToList();
            if(S(doc,"idle_animation")==id)bindings.Add("Idle");
            foreach(var skill in doc["skills"]!.AsArray()){
                int ordinal=0;foreach(var coin in skill!["coins"]!.AsArray()){
                    ordinal++;foreach(string face in new[]{"heads","tails","victory","destroyed"})
                        if(coin?[face]?.ToString()==id)bindings.Add($"{skill["name"]} / {ordinal} / {face}");
                }
            }
            if(doc["animation_roles"] is JsonObject assigned)
                bindings.AddRange(assigned.Where(pair=>pair.Value?.ToString()==id).Select(pair=>pair.Key));
            string links=bindings.Count==0?"Disponível · sem vínculo":string.Join(", ",bindings.Distinct());
            usage.Text=$"{id} · {a["frames"]!.AsArray().Count} frames · {links}";usage.TooltipText=links;
            FillFrames(frameRow,a,120,Refresh);
            source.Text="Vídeo de origem: "+((a["source"]?["files"] as JsonArray)?.FirstOrDefault()?["path"]?.GetValue<string>()??"Sprites importados manualmente");
        }
        var rolePicker=Place(new OptionButton(),body,403,544,300,38);
        var rolesAvailable=new[]{"dash","attack1","attack2","defense","hit","recovery","prepare","dash_back","approach","heavy","combo","parry","dodge","stagger","knockback","victory","death"};
        var labels=new[]{"Dash à frente","Ataque 1","Ataque 2","Defesa","Reação ao dano","Recuperação","Preparação","Dash atrás","Aproximação","Ataque pesado","Combo","Aparada","Esquiva","Stagger","Recuo","Vitória","Morte"};
        for(int i=0;i<labels.Length;i++){
            bool available=i<6||rolesAvailable[i]=="death";
            rolePicker.AddItem(labels[i]+(available?"":" · sem evento V2"));
            rolePicker.SetItemDisabled(i,!available);
        }
        rolePicker.TooltipText="Ataque/defesa globais são reservas quando o slot da moeda está ausente. Os slots por moeda têm prioridade.";

        Btn(body,"Vincular clip selecionado",715,544,416,38,()=>{
            if(items.Length==0)return;
            string role=rolesAvailable[rolePicker.Selected];
            doc["animation_roles"]??=new JsonObject();
            doc["animation_roles"]![role]=S(items[selected],"id");Changed();Refresh();
        });
        list.ItemSelected+=i=>{selected=(int)i;Refresh();};
        Btn(body,"▶ Editar / reproduzir",403,600,348,42,()=>{if(items.Length>0)OpenAnimation(items[selected],S(items[selected],"name",S(items[selected],"id")));},true);
        Btn(body,"Vídeo → extrair sprites",767,600,364,42,()=>{if(items.Length>0)OpenVideoStudio(items[selected],S(items[selected],"name",S(items[selected],"id")),Refresh);},true);
        Btn(body,"Concluir",895,680,236,38,()=>CloseModal(modal));if(items.Length>0){list.Select(0);Refresh();}
    }
}
