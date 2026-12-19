using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CharacterStudio {
    private void OpenShadowSettings(){
        var modal=Modal("SOMBRA DO PERSONAGEM",940,640,out var body);
        Label(body,"A sombra usa medidas corporais estáveis. Espada, capa e efeitos não alteram seu tamanho.",24,73,890,36,15,Dim);
        doc["presentation"]??=new JsonObject();var presentation=doc["presentation"]!.AsObject();presentation["shadow"]??=new JsonObject();var settings=presentation["shadow"]!.AsObject();
        var preview=Place(new CharacterShadowPreview{Sprite=Texture(S(Idle["frames"]![0]!,"sprite")),Read=()=>CharacterShadowSettings.Read(doc)},body,495,126,420,420);
        void Number(string label,string key,float fallback,int row,float min,float max,float step,bool top=false){Label(body,label,26,169+row*52,270,32,16);var node=top?presentation:settings;var value=new SpinBox{MinValue=min,MaxValue=max,Step=step,Value=EditorDuelCatalog.Number(node,key,fallback)};Place(value,body,300,169+row*52,165,34);value.ValueChanged+=v=>{node[key]=(float)v;Changed();preview.QueueRedraw();};}
        var enabled=Place(new CheckBox{Text="Ativar sombra",ButtonPressed=CharacterShadowSettings.Read(doc).Enabled},body,26,123,420,34);enabled.Toggled+=v=>{settings["enabled"]=v;Changed();preview.QueueRedraw();};
        Number("Altura corporal de referência","body_height",300,0,30,1000,1,true);
        Number("Largura (0 = automática)","width",0,1,0,1500,1);Number("Altura (0 = automática)","height",0,2,0,500,1);
        var inherit=Place(new CheckBox{Text="Usar opacidade do encontro",ButtonPressed=settings["opacity"] is null},body,26,329,440,32);
        Number("Opacidade individual","opacity",.32f,4,0,1,.01f);var opacity=body.GetChildren().OfType<SpinBox>().Last();opacity.Editable=!inherit.ButtonPressed;
        inherit.Toggled+=v=>{if(v)settings.Remove("opacity");else settings["opacity"]=(float)opacity.Value;opacity.Editable=!v;Changed();preview.QueueRedraw();};
        Number("Offset X","offset_x",0,5,-500,500,1);Number("Offset Y","offset_y",0,6,-500,500,1);
        Label(body,"A ficha salva os mesmos dados usados pelo duelo e pelas ferramentas de automação.",26,554,890,32,14,Dim);
        Btn(body,"Concluir edição",656,590,260,34,()=>{CharacterShadowSettings.Read(doc).Validate();CloseModal(modal);Changed();},true);
    }
}

public partial class CharacterShadowPreview:Control {
    public Texture2D? Sprite;public Func<CharacterShadowSettings> Read=()=>new();
    public override void _Draw(){DrawRect(new(Vector2.Zero,Size),new Color("10171d"));float floor=Size.Y-55;DrawLine(new(12,floor),new(Size.X-12,floor),new Color("70644a"));var shadow=FighterShadowLayout.Place(Size.X/2,floor,1,Read(),new());if(shadow.Visible){DrawSetTransform(new(shadow.X,shadow.GroundY),0,new(shadow.Width/2,shadow.Height/2));DrawCircle(Vector2.Zero,1,new Color(0,0,0,shadow.Opacity));DrawSetTransform(Vector2.Zero);}if(Sprite is{} sprite){using var image=sprite.GetImage();var used=image.GetUsedRect();float scale=270f/Math.Max(1,used.Size.Y);var source=new AtlasTexture{Atlas=sprite,Region=new Rect2(used.Position,used.Size)};var size=(Vector2)used.Size*scale;DrawTextureRect(source,new Rect2(new Vector2(Size.X/2-size.X/2,floor-size.Y),size),false);}}
}
