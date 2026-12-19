using System.Text.Json;
using System.Text.Json.Serialization;

namespace Threadbound.Presentation;

public sealed class CombatSpawn {
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Team {get;set;}="Ally";
    public string Character {get;set;}="paladino_duelo";
    public float X {get;set;}=300;public float Y {get;set;}=556;
    public float Scale {get;set;}=1;public bool FaceRight {get;set;}=true;
}
public sealed class CombatCinemaProfile {
    public int Version {get;set;}=1;public bool Enabled {get;set;}=false;
    public string Background {get;set;}="res://Art/Direction/background.png";
    public string Map {get;set;}="demo-arena";public string Encounter {get;set;}="duel";
    public bool Snap {get;set;}=true;public int Grid {get;set;}=24;
    public DynamicCameraSettings DynamicCamera {get;set;}=new();
    public CombatShadowSettings Shadows {get;set;}=new();
    public CombatHudSettings Hud {get;set;}=new();
    public CinematicHudSettings CinematicHud {get;set;}=new();
    public CombatMosaicSettings Mosaic {get;set;}=new();
    public ChoreographySettings Choreography {get;set;}=new();
    public MotionTrailSettings MotionTrail {get;set;}=new();
    public float ArenaLeft {get;set;}=-1080;public float ArenaRight {get;set;}=2520;
    public float ArenaTop {get;set;}=-700;public float ArenaBottom {get;set;}=1000;
    [JsonIgnore] public VisualBounds ArenaBounds=>new(ArenaLeft,ArenaTop,ArenaRight,ArenaBottom);
    public List<CombatSpawn> Actors {get;set;}=[new(){X=300},new(){Team="Enemy",Character="brawler_robot",X=1140,FaceRight=false}];
    public float WindupSpeed {get;set;}=1;
    public float StrikeSpeed {get;set;}=1;
    public float ReactionSpeed {get;set;}=1;
    public float RecoverySpeed {get;set;}=1;
    public float MinimumDashSeconds { get; set; } = .35f;
    public float AttackGapSeconds { get; set; } = .22f;
    public float MinimumAttackSeconds { get; set; } = .55f;
    public float DashSpeed {get;set;}=3200;public float ApproachDistance {get;set;}=1000;public float MeetingX {get;set;}=720;public float MeetingY {get;set;}=556;public float Separation {get;set;}=350;
    public float Acceleration {get;set;}=2;public float Deceleration {get;set;}=2;public float ReturnSeconds {get;set;}=.35f;
    public float NormalZoom {get;set;}=1;public float ClashZoom {get;set;}=1.18f;public float ZoomSpeed {get;set;}=12;public float TransitionSeconds {get;set;}=.15f;public float Smoothness {get;set;}=8;
    public float OffsetX {get;set;}=0;public float OffsetY {get;set;}=0;public float MarginX {get;set;}=35;public float MarginY {get;set;}=25;
    public bool Frame {get;set;}=true;public string FramePng {get;set;}="";public float FrameOpacity {get;set;}=.8f;public float FrameScale {get;set;}=1;public float FrameX {get;set;}=0;public float FrameY {get;set;}=0;
    public string Activation {get;set;}="Clash";public float Delay {get;set;}=0;public float EffectSeconds {get;set;}=0;public float FadeIn {get;set;}=.08f;public float FadeOut {get;set;}=.18f;
    public float Vignette {get;set;}=.35f;public float Flash {get;set;}=.15f;public float SpeedLines {get;set;}=.2f;public float Shake {get;set;}=0;public float ShakeSeconds {get;set;}=.08f;public float HitstopSeconds {get;set;}=0;public bool Transition {get;set;}=false;
    [JsonIgnore] public CombatSpawn Ally=>Actors.First(a=>a.Team=="Ally");
    [JsonIgnore] public CombatSpawn Enemy=>Actors.First(a=>a.Team=="Enemy");
    public static readonly JsonSerializerOptions Json=new(){WriteIndented=true,PropertyNameCaseInsensitive=true};
    public CombatCinemaProfile Copy()=>JsonSerializer.Deserialize<CombatCinemaProfile>(JsonSerializer.Serialize(this,Json),Json)!;
    public void Validate(){
        void Need(bool b,string m){if(!b)throw new InvalidDataException(m);}
        DynamicCamera.Validate();Shadows.Validate();Hud.Validate();CinematicHud.Validate();Mosaic.Validate();Choreography.Validate();MotionTrail.Validate();
        Need(float.IsFinite(ArenaLeft)&&float.IsFinite(ArenaRight)&&float.IsFinite(ArenaTop)&&float.IsFinite(ArenaBottom)&&ArenaRight-ArenaLeft is >=1440 and <=12000&&ArenaBottom-ArenaTop is >=800 and <=6000,"Limites da arena inválidos.");
        Need(Version==1&&Actors.Count>=2&&Actors.Any(a=>a.Team=="Ally")&&Actors.Any(a=>a.Team=="Enemy"),"O encontro precisa de aliado e inimigo.");
        Need(Actors.Select(a=>a.Id).Distinct().Count()==Actors.Count,"IDs de participantes duplicados.");
        foreach(var a in Actors)Need(float.IsFinite(a.X)&&float.IsFinite(a.Y)&&a.X>=ArenaLeft+50&&a.X<=ArenaRight-50&&a.Y is >=300 and <=590&&a.Scale is >=.25f and <=3&&a.Team is "Ally" or "Enemy","Participante fora da área válida ou escala inválida.");
        Need(Ally.X<Enemy.X,"O aliado principal deve ficar à esquerda do inimigo principal.");
        Need(new[]{WindupSpeed,StrikeSpeed,ReactionSpeed,RecoverySpeed}.All(speed=>speed is >=.25f and <=4),"Velocidade de trecho fora de 0,25–4.");
        Need(MinimumDashSeconds is >=0 and <=3 && AttackGapSeconds is >=0 and <=3 && MinimumAttackSeconds is >=0 and <=3,"Cadência fora de 0–3 segundos.");
        Need(DashSpeed is >=100 and <=20000&&ApproachDistance is >=0 and <=12000&&MeetingX>=ArenaLeft+150&&MeetingX<=ArenaRight-150&&MeetingY is >=300 and <=590&&Separation is >=100 and <=800,"Dash/ponto de encontro inválido.");
        Need(Math.Max(Math.Abs(Ally.X-(MeetingX-Separation/2)),Math.Abs(Enemy.X-(MeetingX+Separation/2)))<=ApproachDistance,"A aproximação máxima é insuficiente para alcançar o ponto de encontro.");
        Need(MeetingX-Separation/2>=ArenaLeft+50&&MeetingX+Separation/2<=ArenaRight-50,"O ponto de encontro e a separação colocam um participante fora do mapa.");
        Need(Acceleration is >=.2f and <=8&&Deceleration is >=.2f and <=8&&ReturnSeconds is >=.03f and <=5,"Curva/retorno inválido.");
        Need(NormalZoom is >=.3f and <=2&&ClashZoom is >=.3f and <=3&&ZoomSpeed is >=.1f and <=60&&TransitionSeconds is >=.01f and <=3&&Smoothness is >=.1f and <=60,"Parâmetros da câmera inválidos.");
        Need(MarginX is >=0 and <=300&&MarginY is >=0 and <=150&&Math.Abs(OffsetX)<=500&&Math.Abs(OffsetY)<=300,"Margens/offset da câmera inválidos.");
        Need(FrameOpacity is >=0 and <=1&&FrameScale is >=.25f and <=3&&Delay is >=0 and <=10&&EffectSeconds is >=0 and <=120&&FadeIn is >=0 and <=3&&FadeOut is >=.01f and <=3,"Configuração de moldura inválida.");
        Need(Activation is "Clash" or "Impact" or "Combat","Gatilho de efeito desconhecido.");
        Need(Vignette is >=0 and <=1&&Flash is >=0 and <=1&&SpeedLines is >=0 and <=1&&Shake is >=0 and <=30&&ShakeSeconds is >=.01f and <=2&&HitstopSeconds is >=0 and <=.3f,"Intensidade de efeito inválida.");
    }
}
public sealed record CombatCinemaFraming(float X,float Y,float Zoom);
public static class CombatCinemaCamera {
    public static CombatCinemaFraming Fit(float left,float top,float right,float bottom,CombatCinemaProfile p,float blend,float viewportHeight=468){
        float zoom=p.NormalZoom+(p.ClashZoom-p.NormalZoom)*blend;float mx=p.MarginX,my=Math.Max(p.MarginY,p.Frame?18*p.FrameScale:0);
        zoom=Math.Min(zoom,Math.Min((1440-2*mx)/Math.Max(1,right-left),(viewportHeight-2*my)/Math.Max(1,bottom-top)));zoom=Math.Max(.05f,zoom);
        float desiredX=720+(((left+right)/2)-720)*blend+p.OffsetX,desiredY=371+(((top+bottom)/2)-371)*blend+p.OffsetY;
        float hx=(720-mx)/zoom,hy=(viewportHeight/2-my)/zoom;float minX=right-hx,maxX=left+hx,minY=bottom-hy,maxY=top+hy;
        return new(minX<=maxX?Math.Clamp(desiredX,minX,maxX):(left+right)/2,minY<=maxY?Math.Clamp(desiredY,minY,maxY):(top+bottom)/2,zoom);
    }
}
public static class CombatMapGrid {
    public static float Position(float v,int size,bool snap,float min,float max)=>Math.Clamp(snap?MathF.Round(v/Math.Max(1,size))*Math.Max(1,size):v,min,max);
}
// Pure presentation clock; does not own or call the combat session/RNG.
public sealed class CombatCinematicDirector {
    public CombatCinemaProfile Profile {get;private set;}=new();
    public string Phase {get;private set;}="Normal";public float Blend {get;private set;}=0;
    public float PlayerX {get;private set;}=300;public float PlayerY {get;private set;}=556;public float EnemyX {get;private set;}=1140;public float EnemyY {get;private set;}=556;
    public float EffectAlpha {get;private set;}=0;public float ImpactAge {get;private set;}=100;public float HoldRemaining {get;private set;}=0;
    private float elapsed,dashSeconds=.15f,fromPx,fromPy,fromEx,fromEy,effectAge=100;private bool opened,beforeBusy;
    public void Configure(CombatCinemaProfile p){p.Validate();Profile=p.Copy();Reset();}
    public void Reset(){Phase="Normal";Blend=EffectAlpha=0;ImpactAge=effectAge=100;HoldRemaining=0;opened=beforeBusy=false;PlayerX=Profile.Ally.X;PlayerY=Profile.Ally.Y;EnemyX=Profile.Enemy.X;EnemyY=Profile.Enemy.Y;}
    public float DashDuration=>dashSeconds;public float DashProgress=>Phase=="Dash"?Math.Clamp(elapsed/dashSeconds,0,1):Phase=="Combat"?1:0;
    public float ReturnProgress=>Phase=="Return"?Math.Clamp(elapsed/Math.Max(.01f,Profile.ReturnSeconds),0,1):0;
    // Character-authored frames drive the travel clock. Null retains legacy pacing.
    public float? AuthoredDashSeconds {get;set;}
    public void Impact(){ImpactAge=0;HoldRemaining=Profile.HitstopSeconds;if(Profile.Activation=="Impact")effectAge=0;}
    public void Tick(float dt,bool busy,bool clash,float contactSeconds=.15f){
        if(!Profile.Enabled){Reset();return;}
        dt=Math.Max(0,dt);ImpactAge+=dt;effectAge+=dt;HoldRemaining=Math.Max(0,HoldRemaining-dt);
        if(busy&&!beforeBusy){opened=false;ImpactAge=100;if(Profile.Activation=="Combat")effectAge=0;}
        if(busy&&clash&&!opened){opened=true;Phase="Dash";elapsed=0;fromPx=PlayerX;fromPy=PlayerY;fromEx=EnemyX;fromEy=EnemyY;float Distance(float x,float y,float tx,float ty)=>MathF.Sqrt((x-tx)*(x-tx)+(y-ty)*(y-ty));float distance=Math.Max(Distance(PlayerX,PlayerY,Profile.MeetingX-Profile.Separation/2,Profile.MeetingY),Distance(EnemyX,EnemyY,Profile.MeetingX+Profile.Separation/2,Profile.MeetingY));dashSeconds=distance>0?Math.Max(Profile.MinimumDashSeconds,distance/Profile.DashSpeed):.02f;if(Profile.Activation=="Clash")effectAge=0;}
        if(!busy&&beforeBusy){Phase="Return";elapsed=0;fromPx=PlayerX;fromPy=PlayerY;fromEx=EnemyX;fromEy=EnemyY;}
        if(Phase=="Dash"&&AuthoredDashSeconds is >0 and <=120)dashSeconds=AuthoredDashSeconds.Value;
        beforeBusy=busy;elapsed+=dt;
        float Ease(float t){t=Math.Clamp(t,0,1);float a=MathF.Pow(t,Profile.Acceleration),b=MathF.Pow(1-t,Profile.Deceleration);return a/Math.Max(.00001f,a+b);}
        float Mix(float a,float b,float t)=>a+(b-a)*t;
        if(Phase=="Dash"){
            float t=Ease(elapsed/dashSeconds);float px=Profile.MeetingX-Profile.Separation/2,ex=Profile.MeetingX+Profile.Separation/2;
            px=fromPx+Math.Clamp(px-fromPx,-Profile.ApproachDistance,Profile.ApproachDistance);ex=fromEx+Math.Clamp(ex-fromEx,-Profile.ApproachDistance,Profile.ApproachDistance);
            PlayerX=Mix(fromPx,px,t);EnemyX=Mix(fromEx,ex,t);PlayerY=Mix(fromPy,Profile.MeetingY,t);EnemyY=Mix(fromEy,Profile.MeetingY,t);if(t>=1)Phase="Combat";
        }else if(Phase=="Return"){
            float t=Ease(elapsed/Profile.ReturnSeconds);PlayerX=Mix(fromPx,Profile.Ally.X,t);EnemyX=Mix(fromEx,Profile.Enemy.X,t);PlayerY=Mix(fromPy,Profile.Ally.Y,t);EnemyY=Mix(fromEy,Profile.Enemy.Y,t);if(t>=1)Phase="Normal";
        }
        Blend=Mix(Blend,busy&&opened?1:0,1-MathF.Exp(-dt*Math.Min(Profile.ZoomSpeed,Profile.Smoothness)/Math.Max(.1f,Profile.TransitionSeconds/.15f)));
        bool triggered=Profile.Activation=="Impact"?ImpactAge<100:Profile.Activation=="Combat"||opened;
        bool active=busy&&triggered&&(Profile.EffectSeconds<=0||effectAge<Profile.Delay+Profile.EffectSeconds);
        float target=active&&effectAge>=Profile.Delay?1:0;EffectAlpha=Mix(EffectAlpha,target,Math.Min(1,dt/Math.Max(.01f,target>0?Profile.FadeIn:Profile.FadeOut)));
    }
    public void TrackRoots(float px,float py,float ex,float ey){if(Phase=="Combat"){PlayerX=px;PlayerY=py;EnemyX=ex;EnemyY=ey;}}
}
