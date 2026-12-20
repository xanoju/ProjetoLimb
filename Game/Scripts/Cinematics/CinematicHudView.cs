using Godot;
using Threadbound.Presentation;

public sealed record CinemaCoinData(string Id,int Index,bool? Heads,int? Value,bool Destroyed,bool Spinning,int Modifier=0);
public sealed record CinemaCardData(string Name,string Element,int BasePower,int CoinCount,int CurrentPower,CinemaCoinData[] Coins,Texture2D? Art=null)
{
    public int SlotIndex { get; init; } = 1;
    public CardVisualStyle? Visual { get; init; }
}
public sealed record CinemaPassiveData(string Id,string Actor,string Name,string Description,int Progress,int Goal,string State,bool Manual,Texture2D? Icon=null,string? RewardCardId=null,string? RewardCardName=null);
public sealed record CinemaHudData(string PlayerName,string EnemyName,int PlayerHp,int PlayerMax,int EnemyHp,int EnemyMax,string PlayerStatus,string EnemyStatus,int Round,string Phase,CinemaCardData? PlayerCard,CinemaCardData? EnemyCard,Vector2 PlayerHead,Vector2 EnemyHead,CinemaCoinData? PlayerCoin,CinemaCoinData? EnemyCoin)
{
    internal float CoinGold { get; init; } = 1;
    internal float PanelRetreat { get; init; }
    internal float CoinFeed { get; init; } = 1;
    internal float CoinBreak { get; init; } = 1;
    public int? PlayerSp { get; init; }
    public int? EnemySp { get; init; }
    public Texture2D? PlayerPortrait { get; init; }
    public Texture2D? EnemyPortrait { get; init; }
}

// Same functional renderer is used by the real duel and by the manager timeline.
public partial class CinematicHudView:Control {
    public CinematicHudSettings Settings=new();public CinematicHudDirector Director=new();public CombatMosaicSettings Mosaic=new();public CinemaHudData? Data;
    public bool Editing;public string SelectedLayer="Cards";public event Action? LayoutEdited;
    private readonly Dictionary<Texture2D,Rect2> artRegions=[];private readonly Dictionary<string,SystemFont> fonts=[];private readonly Dictionary<string,Texture2D> media=[];private bool drag;private Vector2 dragOrigin;private float fromX,fromY;
    public Rect2 PlayerCardRect {get;private set;}public Rect2 EnemyCardRect {get;private set;}public Rect2 TotalRect {get;private set;}public Rect2 PlayerCoinRect {get;private set;}public Rect2 EnemyCoinRect {get;private set;}
    public Rect2 PlayerVitalsRect { get; private set; }
    public Rect2 PlayerPortraitRect { get; private set; }
    public Rect2 EnemyVitalsRect { get; private set; }
    public Rect2 EnemyPortraitRect { get; private set; }
    public Rect2 ClashPanelRect { get; private set; }
    public Rect2 PlayerClashCardRect { get; private set; }
    public Rect2 EnemyClashCardRect { get; private set; }
    public float Unit=>Math.Min(Size.X/1672f,Size.Y/941f);
    public float TopPixels=>ReferenceSkin ? IAPunkHudSpace.Fit(Size).Arena.Position.Y : Math.Min(Size.Y*.22f,Size.Y*Settings.TopHeight*Settings.Frame.Height*Settings.Frame.Scale);
    public float BottomPixels=>ReferenceSkin ? Size.Y - IAPunkHudSpace.Fit(Size).Arena.End.Y : Math.Min(Size.Y*.32f,Size.Y*Settings.BottomHeight*Settings.Frame.Height*Settings.Frame.Scale);
    public Rect2 CombatRect=>ReferenceSkin ? IAPunkHudSpace.Fit(Size).Arena : new(0,TopPixels,Size.X,Math.Max(1,Size.Y-TopPixels-BottomPixels));
    public HudLayerSettings Selected=>SelectedLayer switch{"Planning"=>Settings.Planning,"Frame"=>Settings.Frame,"Coins"=>Settings.Coins,"Damage"=>Settings.Damage,_=>Settings.Cards};
    public override void _Ready(){MouseFilter=Editing?MouseFilterEnum.Stop:MouseFilterEnum.Ignore;ClipContents=true;}

    // Where the last HUD draw put each fighter dock (player, enemy) and its life ratio; null when not shown.
    private readonly (IAPunkHudSpace Space,float Life)?[] pulseDocks=new (IAPunkHudSpace,float)?[2];

    /// <summary>
    /// Draws the HP pulse dots on a surface that already redraws every frame (a sibling overlay the duel redraws each frame),
    /// so this heavy HUD keeps redrawing only on demand. <paramref name="toSurface"/> maps this view into the surface.
    /// </summary>
    internal void DrawPulseDots(CanvasItem surface,Transform2D toSurface,double seconds){
        if(!IsVisibleInTree())return;
        for(int i=0;i<2;i++)if(pulseDocks[i] is{} dock)IAPunkBattleArt.PulseDot(surface,toSurface,dock.Space,i==0,dock.Life,seconds+(i==0?0:.8),Modulate.A);
    }
    private Font Font(string name){if(!fonts.TryGetValue(name,out var f)){f=new(){FontNames=[name,"Georgia","Arial"]};fonts[name]=f;}return f;}
    private void Text(string text,Rect2 rect,float size,Color color,HorizontalAlignment align=HorizontalAlignment.Left,string? family=null){var face=family??Settings.TitleFont;var f=face is "Georgia" or "Times New Roman" ? IAPunkTheme.Title : Font(face);int n=Math.Max(10,(int)(size*Unit));DrawString(f,new(rect.Position.X,rect.GetCenter().Y+n*.34f),text,align,rect.Size.X,n,color);}
    private Color Gold=>new(Settings.StrokeColor);private static readonly Color Paper=IAPunkTheme.Paper, Red=IAPunkTheme.Rival;
    private void Border(Rect2 r,Color color,float alpha=1){var c=new Color(color,alpha);float k=7*Unit;DrawPolyline([r.Position+new Vector2(k,0),new(r.End.X-k,r.Position.Y),new(r.End.X,r.Position.Y+k),r.End-new Vector2(0,k),r.End-new Vector2(k,0),new(r.Position.X+k,r.End.Y),new(r.Position.X,r.End.Y-k),r.Position+new Vector2(0,k),r.Position+new Vector2(k,0)],c,Math.Max(1,1.7f*Unit),true);foreach(var p in new[]{r.Position,r.End})DrawLine(p-new Vector2(4,4)*Unit,p+new Vector2(13,13)*Unit,c,Math.Max(1,Unit),true);}
    public override void _Draw(){
        if(Data is null||Size.X<1||!Settings.Enabled)return;
        if (ReferenceSkin) { DrawReference(Data); return; }
        var d=Data;float a=Director.Blend;
        if(a<=.001f){if(Editing)DrawPlanning();return;}
        float top=TopPixels,bottom=BottomPixels,shift=(1-a)*Size.Y*Math.Max(.05f,Settings.SlideDistance*.65f);float elements=CinematicHudDirector.Ease((Director.Age-Math.Min(Settings.ElementDelay,Settings.EnterSeconds*.8f))/Math.Max(.01f,Settings.EnterSeconds-Math.Min(Settings.ElementDelay,Settings.EnterSeconds*.8f)),Settings.Easing);if(Director.Mode!="Entering")elements=a;float impulse=Settings.FrameDisplacement*Director.ImpactEnergy*Unit;
        if(Settings.Frame.Visible){
            DrawSetTransform(new(Settings.Frame.X*Size.X+impulse,Settings.Frame.Y*Size.Y));float slope=Settings.CutSlope*Size.Y;
            DrawColoredPolygon([new(0,-shift),new(Size.X,-shift),new(Size.X,top-shift-slope),new(Size.X*.70f,top-shift),new(0,top-shift+slope*.6f)],new Color(IAPunkTheme.Coal,a*Settings.Frame.Opacity));
            DrawColoredPolygon([new(0,Size.Y-bottom+shift+slope),new(Size.X*.27f,Size.Y-bottom+shift),new(Size.X,Size.Y-bottom+shift-slope*.4f),Size+new Vector2(0,shift),new(0,Size.Y+shift)],new Color(IAPunkTheme.Coal,a*Settings.Frame.Opacity));
            Strokes(top-shift,false,Director.TopTravel,a);Strokes(Size.Y-bottom+shift,true,Director.BottomTravel,a);
            DrawMedia(Settings.TopMedia,new(0,-shift,Size.X,top+slope),a);DrawMedia(Settings.BottomMedia,new(0,Size.Y-bottom+shift-slope,Size.X,bottom+slope),a);DrawSetTransform(Vector2.Zero);
        }
        a = Math.Min(a, elements);
        DrawIAPunkHeader(d, top, shift, a);
        if (d.Phase is not ("Planning" or "Won" or "Lost"))
        {
            var phaseBox = new Rect2(Size.X * .31f, top + 5 * Unit, Size.X * .38f, 30 * Unit);
            IAPunkTheme.DrawFrame(this, IAPunkTile.Tool, phaseBox, a * .95f);
            Text(d.Phase, phaseBox, 19, new Color(Paper, a), HorizontalAlignment.Center);
        }
        float cw=Math.Min(Size.X*.295f,Size.X*Settings.CardWidth*Settings.Cards.Width*Settings.Cards.Scale),ch=bottom*Settings.CardHeight*Settings.Cards.Height*Settings.Cards.Scale;ch=Math.Clamp(ch,60*Unit,bottom*.84f);
        float xOffset=Math.Clamp(Settings.Cards.X*Size.X,-Size.X*.01f,Size.X*.01f),y=Math.Clamp(Size.Y-bottom+(bottom-ch)/2+Settings.Cards.Y*bottom,Size.Y-bottom+4*Unit,Size.Y-ch-4*Unit)+shift;
        float enter=1-CinematicHudDirector.Ease(Math.Clamp(Director.CardAge/Settings.CardSwapSeconds,0,1),"Smooth");
        PlayerCardRect=new(Size.X*.493f-cw+xOffset,y+enter*12*Unit,cw,ch);EnemyCardRect=new(Size.X*.507f+xOffset,y+enter*12*Unit,cw,ch);
        if(Settings.Cards.Visible){Card(d.PlayerCard,PlayerCardRect,Gold,a*Settings.Cards.Opacity);Card(d.EnemyCard,EnemyCardRect,Red,a*Settings.Cards.Opacity);}
        if(Settings.Coins.Visible){PlayerCoinRect=Coin(d.PlayerCoin,d.PlayerHead,true,a*Settings.Coins.Opacity);EnemyCoinRect=Coin(d.EnemyCoin,d.EnemyHead,false,a*Settings.Coins.Opacity);}
        TotalRect=Director.DamageTarget=="player"?new(Size.X*.015f,y,Math.Max(1,PlayerCardRect.Position.X-Size.X*.03f),ch):new(EnemyCardRect.End.X+Size.X*.012f,y,Math.Max(1,Size.X-EnemyCardRect.End.X-Size.X*.027f),ch);
        if(Director.ShowTotal(Settings)){
            float fade=Math.Clamp(Director.DamageAge/Settings.DamageEnter,0,1)*Math.Clamp((Settings.DamageHold+Settings.DamageExit-Director.DamageAge)/Settings.DamageExit,0,1);float pulse=1+Settings.DamagePulse*MathF.Exp(-Director.ImpactAge*12);
            var r=TotalRect;var totalSize=new Vector2(r.Size.X*Math.Min(1,Settings.Damage.Width),r.Size.Y*Math.Min(1,Settings.Damage.Height));r=new(r.GetCenter()-totalSize/2,totalSize);float dx=Math.Clamp(Settings.Damage.X*Size.X,-Size.X*.01f,Size.X*.01f);r.Position+=new Vector2(dx,Math.Clamp(Settings.Damage.Y*bottom,-bottom*.08f,bottom*.08f));Color ink=new(new Color(Settings.DamageColor),a*fade*Settings.Damage.Opacity);Text("TOTAL",new(r.Position,r.Size*.45f),28,ink,HorizontalAlignment.Center,Settings.DamageFont);Text(Director.Total.ToString(),new(r.Position+new Vector2(0,r.Size.Y*.15f),new(r.Size.X,r.Size.Y*.85f)),Math.Min(Settings.DamageSize*Settings.Damage.Scale*pulse,r.Size.X/Math.Max(.5f,Unit)*.72f),ink,HorizontalAlignment.Center,Settings.DamageFont);
        }
        if(Director.Mode=="Ended")Text(d.Phase=="Won"?"VITÓRIA":d.Phase=="Lost"?"DERROTA":"FIM DO DUELO",new(Size.X*.25f,Size.Y*.39f,Size.X*.5f,70*Unit),56,Paper,HorizontalAlignment.Center);
        if(Editing){var r=SelectedLayer=="Damage"?TotalRect:SelectedLayer=="Coins"?PlayerCoinRect:SelectedLayer=="Frame"?new Rect2(0,0,Size.X,TopPixels):PlayerCardRect;DrawRect(r,new Color(.4f,.8f,1,.8f),false,2);}
    }
    private void DrawPlanning(){if(!Settings.Planning.Visible)return;var l=Settings.Planning;float y=Size.Y*.79f+l.Y*Size.Y;Text("PRÉVIA DE PLANEJAMENTO · 2 AÇÕES",new(10,y-60*Unit,Size.X-20,25*Unit),20,Gold,HorizontalAlignment.Center);for(int i=0;i<2;i++){var r=new Rect2(Size.X*(.22f+i*.29f)+l.X*Size.X,y-28*Unit,Size.X*.27f,25*Unit);DrawRect(r,new Color(.03f,.03f,.03f,l.Opacity));Border(r,Gold,l.Opacity);Text($"0{i+1}  SLOT DE AÇÃO",r,15,Paper,HorizontalAlignment.Center);}for(int i=0;i<5;i++){var r=new Rect2(Size.X*(.03f+i*.19f)+l.X*Size.X,y,Size.X*.18f*l.Width,Size.Y*.15f*l.Height*l.Scale);DrawRect(r,new Color(.03f,.03f,.03f,l.Opacity));Border(r,Gold,l.Opacity);Text($"CARTA {i+1}",r,17,Paper,HorizontalAlignment.Center);}}
    private void Strokes(float y,bool bottom,float travel,float alpha){int count=(int)Settings.DetailFrequency;float period=Size.X*1.3f;for(int i=0;i<count;i++){float x=((i*period/count+travel)%period+period)%period-Size.X*.15f;float length=(80+80*MathF.Sin(i*1.73f+2))*Unit*Settings.Frame.Width;float slope=(bottom?-1:1)*(6+i%3*5)*Unit;float yy=y+(i%3-1)*4*Unit;var color=new Color(Gold,alpha*Settings.StrokeIntensity*(.4f+.15f*(i%4)));DrawLine(new(x,yy),new(x+length,yy+slope),color,Settings.StrokeThickness*Unit,true);DrawLine(new(x+length*.15f,yy+2*Unit),new(x+length*1.05f,yy+slope),new Color(Paper,color.A*.3f),Math.Max(1,Unit),true);}}
    private void Hp(Rect2 r,int hp,int max,Color color,float a){DrawColoredPolygon([r.Position+new Vector2(8*Unit,0),new(r.End.X-8*Unit,r.Position.Y),new(r.End.X,r.GetCenter().Y),r.End-new Vector2(8*Unit,0),new(r.Position.X+8*Unit,r.End.Y),new(r.Position.X,r.GetCenter().Y)],new Color(.12f,.09f,.07f,a));Border(r,new Color(Gold,a));var fill=r.Grow(-3*Unit);fill.Size=new(fill.Size.X*Math.Clamp(hp/(float)Math.Max(1,max),0,1),fill.Size.Y);DrawRect(fill,new Color(color,a));DrawLine(fill.Position+new Vector2(0,2*Unit),new(fill.End.X,fill.Position.Y+2*Unit),new Color(Paper,a*.65f),Math.Max(1,Unit));}
    private Rect2 Coin(CinemaCoinData? coin, Vector2 head, bool player, float alpha)
    {
        if (coin is null) return new();
        float diameter = Mathf.Clamp(Settings.CoinDiameter * .57f * Unit * Settings.Coins.Scale * Settings.Coins.Width,
            28 * Unit, 76 * Unit);
        float radius = diameter / 2;
        float ellipse = Mathf.Clamp(Settings.Coins.Height / Math.Max(.01f, Settings.Coins.Width), .5f, 1.5f);
        float ry = radius * ellipse;
        Vector2 at = head + new Vector2(Settings.Coins.X * Size.X, Settings.Coins.Y * Size.Y - ry - Settings.CoinHeadGap * Unit);
        at.X = Mathf.Clamp(at.X, radius + 12, Math.Max(radius + 12, Size.X - radius - 12));
        at.Y = Mathf.Clamp(at.Y, TopPixels + ry + 8, Math.Max(TopPixels + ry + 8, Size.Y - BottomPixels - ry - 30 * Unit));
        var bounds = new Rect2(at - new Vector2(radius, ry), new Vector2(diameter, diameter * ellipse));
        float spin = MathF.Cos(Director.Time * Settings.CoinSpinSpeed);
        float flip = coin.Spinning ? Math.Max(.08f, Math.Abs(spin)) : 1;
        bool heads = coin.Spinning ? spin >= 0 : coin.Heads ?? true;

        DrawSetTransform(at, 0, new Vector2(flip, ellipse));
        Color shade = coin.Destroyed ? new Color(.48f, .44f, .46f, alpha) : new Color(1, 1, 1, alpha);
        if (IAPunkArt.Tile(heads ? IAPunkTile.Heads : IAPunkTile.Tails) is { } token)
            DrawTextureRect(token, new Rect2(-radius, -radius, diameter, diameter), false, shade);
        else
        {
            DrawCircle(Vector2.Zero, radius, new Color(IAPunkTheme.Paper, alpha));
            Text(heads ? "◆" : "◐", new Rect2(-radius, -radius, diameter, diameter),
                24, new Color(IAPunkTheme.Ink, alpha), HorizontalAlignment.Center);
        }
        if (coin.Destroyed)
            DrawLine(new Vector2(-radius * .7f, radius * .7f), new Vector2(radius * .7f, -radius * .7f),
                new Color(IAPunkTheme.Player, alpha), Math.Max(2, 3 * Unit), true);
        DrawSetTransform(Vector2.Zero);

        string label = coin.Spinning ? "ROLANDO" : coin.Destroyed ? "DESTRUÍDA" :
            $"{(heads ? "CARA" : "COROA")}  {coin.Value}  ({coin.Modifier:+0;-0;0})";
        float labelWidth = 162 * Unit;
        var labelBox = new Rect2(at.X - labelWidth / 2, at.Y + ry + 3 * Unit, labelWidth, 23 * Unit);
        DrawRect(labelBox, new Color(IAPunkTheme.Ink, .86f * alpha));
        Text(label, labelBox, 15, new Color(IAPunkTheme.Paper, alpha), HorizontalAlignment.Center);
        return bounds;
    }
    private void DrawMedia(HudMediaSettings m,Rect2 box,float alpha){if(m.Frames.Count==0)return;double total=m.DurationsMs.Sum()/1000d,at=Director.Time%Math.Max(.001,total);int index=0;for(;index<m.Frames.Count-1;index++){at-=m.DurationsMs[index]/1000d;if(at<0)break;}string file=m.Frames[index];if(!media.TryGetValue(file,out var texture)){try{using var im=Image.LoadFromFile(ProjectSettings.GlobalizePath(file));if(im.IsEmpty())return;texture=ImageTexture.CreateFromImage(im);media[file]=texture;}catch{return;}}var size=texture.GetSize();if(m.Fit=="Contain"){float s=Math.Min(box.Size.X/size.X,box.Size.Y/size.Y);var fitted=size*s;DrawTextureRect(texture,new(box.GetCenter()-fitted/2,fitted),false,new Color(1,1,1,alpha));}else if(m.Fit=="Cover"){float s=Math.Max(box.Size.X/size.X,box.Size.Y/size.Y);var sourceSize=box.Size/s;DrawTextureRectRegion(texture,box,new((size-sourceSize)/2,sourceSize),new Color(1,1,1,alpha));}else DrawTextureRect(texture,box,false,new Color(1,1,1,alpha));}
    public override void _GuiInput(InputEvent ev){if(!Editing)return;if(ev is InputEventMouseButton b&&b.ButtonIndex==MouseButton.Left){drag=b.Pressed;dragOrigin=b.Position;fromX=Selected.X;fromY=Selected.Y;AcceptEvent();}if(ev is InputEventMouseMotion motion&&drag){var move=motion.Position-dragOrigin;Selected.X=Math.Clamp(fromX+move.X/Math.Max(1,Size.X),-.3f,.3f);Selected.Y=Math.Clamp(fromY+move.Y/Math.Max(1,Size.Y),-.3f,.3f);LayoutEdited?.Invoke();QueueRedraw();AcceptEvent();}}
}
