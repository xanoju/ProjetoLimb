using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CharacterStudio {
    private void OpenBodySettings(){
        var modal=Modal("CORPO, PÉS E ENQUADRAMENTO",1160,800,out var panel);
        doc["presentation"]??=new JsonObject();doc["presentation"]!["body"]??=new JsonObject();var data=doc["presentation"]!["body"]!.AsObject();data["framing"]??=new JsonObject();var frame=data["framing"]!.AsObject();
        var raw=doc.DeepClone().AsObject();raw["presentation"]!.AsObject().Remove("body");var prepared=CombatActorVisuals.Prepare(raw);
        var preview=Place(new BodyPresentationPreview{ClipContents=true,Sprite=Texture(S(Idle["frames"]![0]!,"sprite")),Document=doc,Idle=Idle,RawArea=prepared.Area},panel,530,90,606,625);
        var scroll=Place(new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled},panel,24,88,480,640);var fields=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};fields.AddThemeConstantOverride("separation",10);scroll.AddChild(fields);
        void Number(string text,JsonObject node,string key,float fallback,float min,float max,float step=1){var row=new HBoxContainer();fields.AddChild(row);var label=new Label{Text=text,SizeFlagsHorizontal=SizeFlags.ExpandFill};label.AddThemeFontSizeOverride("font_size",16);row.AddChild(label);var value=new SpinBox{MinValue=min,MaxValue=max,Step=step,Value=EditorDuelCatalog.Number(node,key,fallback),CustomMinimumSize=new(125,34)};row.AddChild(value);value.ValueChanged+=v=>{node[key]=(float)v;Changed();preview.QueueRedraw();};}
        fields.AddChild(new Label{Text="CORPO · escala uniforme, sem deformação"});
        Number("Escala corporal padrão",data,"scale",1,.25f,3,.05f);Number("Altura visual desejada",data,"visual_height",300,60,800);Number("Altura corporal na calibração",data,"reference_height",300,30,1000);
        Number("Offset visual X",data,"offset_x",0,-500,500);Number("Offset visual Y",data,"offset_y",0,-500,500);
        fields.AddChild(new Label{Text="PÉS · ajuste da âncora sobre o chão"});Number("Posição dos pés X",data,"foot_x",0,-500,500);Number("Posição dos pés Y",data,"foot_y",0,-500,500);
        var automatic=new CheckBox{Text="Enquadramento automático seguro",ButtonPressed=CharacterBodySettings.Read(doc).AutomaticFrame};fields.AddChild(automatic);automatic.Toggled+=v=>{frame["automatic"]=v;Changed();preview.QueueRedraw();};
        Number("Área mínima · esquerda",frame,"left",-240,-4000,4000);Number("Área mínima · topo",frame,"top",-340,-4000,4000);Number("Área mínima · largura",frame,"width",480,50,8000);Number("Área mínima · altura",frame,"height",380,50,8000);
        var help=new Label{Text="A área manual amplia o enquadramento mínimo. A segurança continua incluindo armas e animações. A altura corporal de referência é uma calibração do corpo, não da espada.",AutowrapMode=TextServer.AutowrapMode.WordSmart};help.AddThemeFontSizeOverride("font_size",14);fields.AddChild(help);
        Label(panel,"Cruz dourada: raiz/pés · azul: área mínima · a sombra continua no chão.",25,742,820,30,14,Dim);
        Btn(panel,"Concluir edição",866,741,270,36,()=>{CharacterBodySettings.Read(doc).Validate();CloseModal(modal);Changed();},true);
    }
}

public partial class BodyPresentationPreview:Control {
    public Texture2D? Sprite;public JsonObject Document=null!,Idle=null!;public VisualBounds RawArea=new(-200,-300,200,0);
    public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;}
    public override void _Draw(){
        DrawRect(new(Vector2.Zero,Size),new Color("101316"));if(Sprite is not{} sprite)return;var body=CharacterBodySettings.Read(Document);using var image=sprite.GetImage();var used=image.GetUsedRect();float source=Idle["duel_render_scale"]?.GetValue<float>()??300f/Math.Max(1,used.Size.Y);
        var area=body.AutomaticFrame?RawArea:CombatActorVisuals.Union(RawArea,new(body.FrameLeft,body.FrameTop,body.FrameLeft+body.FrameWidth,body.FrameTop+body.FrameHeight));area=CombatActorVisuals.Scaled(area,body.Factor).Offset((body.OffsetX-body.FootX)*body.Factor,(body.OffsetY-body.FootY)*body.Factor);
        area=CombatActorVisuals.Union(area,new VisualBounds(0,0,0,0));float fit=Math.Min((Size.X-60)/Math.Max(300,area.Right-area.Left),(Size.Y-100)/Math.Max(360,area.Bottom-area.Top));var root=Size/2-new Vector2((area.Left+area.Right)/2,(area.Top+area.Bottom)/2)*fit;DrawSetTransform(root,0,Vector2.One*fit);
        DrawLine(new(-1000,0),new(1000,0),new Color("76654b"),1/fit);var shadow=FighterShadowLayout.Place(body.OffsetX*body.Factor,0,body.Factor,CharacterShadowSettings.Read(Document),new());if(shadow.Visible){DrawSetTransform(root+new Vector2(shadow.X,shadow.GroundY)*fit,0,new Vector2(shadow.Width/2,shadow.Height/2)*fit);DrawCircle(Vector2.Zero,1,new Color(0,0,0,shadow.Opacity));}
        DrawSetTransform(root,0,Vector2.One*fit);float scale=source*body.Factor;var origin=new Vector2(Idle["origin"]?[0]?.GetValue<float>()??.5f,Idle["origin"]?[1]?.GetValue<float>()??.85f);var offset=new Vector2(body.OffsetX-body.FootX,body.OffsetY-body.FootY)*body.Factor;
        DrawTextureRect(sprite,new Rect2(offset-sprite.GetSize()*origin*scale,sprite.GetSize()*scale),false);DrawRect(new(area.Left,area.Top,area.Right-area.Left,area.Bottom-area.Top),new Color("83aab9"),false,1/fit);DrawLine(new(-12,0),new(12,0),new Color("d1ad6f"),2/fit);DrawLine(new(0,-12),new(0,12),new Color("d1ad6f"),2/fit);DrawSetTransform(Vector2.Zero);
    }
}
