namespace Threadbound.Presentation;

public sealed class HudLayerSettings {
    public bool Visible {get;set;}=true;public float X {get;set;}=0;public float Y {get;set;}=0;
    public float Width {get;set;}=1;public float Height {get;set;}=1;public float Opacity {get;set;}=1;public float Scale {get;set;}=1;
}
public sealed class HudMediaSettings {public List<string> Frames {get;set;}=[];public List<int> DurationsMs {get;set;}=[];public string Fit {get;set;}="Contain";}
public sealed class CinematicHudSettings {
    public int Version {get;set;}=1;public bool Enabled {get;set;}=true;
    public HudLayerSettings Planning {get;set;}=new();public HudLayerSettings Frame {get;set;}=new();public HudLayerSettings Coins {get;set;}=new();public HudLayerSettings Cards {get;set;}=new();public HudLayerSettings Damage {get;set;}=new();
    public float EnterSeconds {get;set;}=.36f;public float ExitSeconds {get;set;}=.38f;public string Easing {get;set;}="Smooth";
    // Fração da altura total por faixa. A duração cabe na transição já autorizada pela câmera.
    public float LetterboxRatio { get; set; } = .08f;
    public float LetterboxSeconds { get; set; } = .25f;
    public string LetterboxCurve { get; set; } = "Smooth";
    public float SlideDistance {get;set;}=.32f;public float ElementDelay {get;set;}=.04f;public float CameraStart {get;set;}=.38f;public float CameraIntensity {get;set;}=1;
    public float TopHeight {get;set;}=.115f;public float BottomHeight {get;set;}=.20f;public float CutSlope {get;set;}=.018f;
    public float TopSpeed {get;set;}=110;public float BottomSpeed {get;set;}=95;public float StrokeIntensity {get;set;}=.8f;public float StrokeThickness {get;set;}=2;public float DetailFrequency {get;set;}=12;public string StrokeColor {get;set;}="#d4ad59";
    public float ImpactBoost {get;set;}=3;public float ImpactReturn {get;set;}=9;public float FrameDisplacement {get;set;}=0;
    public float CardSwapSeconds {get;set;}=.12f;public float CardWidth {get;set;}=.285f;public float CardHeight {get;set;}=.72f;
    public float CoinDiameter {get;set;}=112;public float CoinHeadGap {get;set;}=32;public float CoinSpinSpeed {get;set;}=24;
    public string TitleFont {get;set;}="Georgia";public float NameSize {get;set;}=27;public float StatusSize {get;set;}=19;
    public string DamageFont {get;set;}="Georgia";public string DamageColor {get;set;}="#f5ce79";public float DamageSize {get;set;}=78;
    public float DamagePulse {get;set;}=.20f;public float DamageHold {get;set;}=1.6f;public float DamageEnter {get;set;}=.09f;public float DamageExit {get;set;}=.18f;public string DamageScope {get;set;}="Clash";
    public bool ShowPassivesPlanning {get;set;}=true;public HudMediaSettings TopMedia {get;set;}=new();public HudMediaSettings BottomMedia {get;set;}=new();
    public void Validate(){
        void Need(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
        Need(Version==1,"Versão da HUD cinematográfica não suportada.");
        foreach(var l in new[]{Planning,Frame,Coins,Cards,Damage})Need(float.IsFinite(l.X)&&float.IsFinite(l.Y)&&Math.Abs(l.X)<=.3&&Math.Abs(l.Y)<=.3&&l.Width is >=.4f and <=1.5f&&l.Height is >=.4f and <=1.5f&&l.Scale is >=.5f and <=1.5f&&l.Opacity is >=0 and <=1,"Transformação de camada inválida.");
        Need(EnterSeconds is >=.05f and <=3&&ExitSeconds is >=.05f and <=3&&SlideDistance is >=0 and <=.8f&&ElementDelay is >=0 and <=.4f&&CameraStart is >=0 and <=1&&CameraIntensity is >=.3f and <=1.5f,"Transição cinematográfica inválida.");
        Need(LetterboxRatio is >= 0 and <= .12f && LetterboxSeconds is >= .05f and <= 3f &&
            LetterboxCurve is "Linear" or "Smooth" or "Cubic", "Faixas de cinema inválidas.");
        Need(Easing is "Linear" or "Smooth" or "Cubic"&&TopHeight is >=.08f and <=.20f&&BottomHeight is >=.13f and <=.30f&&TopHeight+BottomHeight<=.45f&&CutSlope is >=0 and <=.04f,"Geometria/easing inválidos.");
        Need(TopSpeed is >=0 and <=1000&&BottomSpeed is >=0 and <=1000&&StrokeIntensity is >=0 and <=1&&StrokeThickness is >=.5f and <=8&&DetailFrequency is >=3 and <=32&&ImpactBoost is >=0 and <=12&&ImpactReturn is >=1 and <=30&&FrameDisplacement is >=0 and <=12,"Movimento de moldura inválido.");
        Need(CardWidth is >=.18f and <=.30f&&CardHeight is >=.5f and <=.88f&&CardSwapSeconds is >=.03f and <=.5f&&CoinDiameter is >=48 and <=160&&CoinHeadGap is >=0 and <=80&&CoinSpinSpeed is >=1 and <=60,"Cartas/moedas fora do domínio.");
        Need(NameSize is >=16 and <=40&&StatusSize is >=12 and <=30&&DamageSize is >=30 and <=120&&DamagePulse is >=0 and <=.5f&&DamageHold is >=.2f and <=10&&DamageEnter is >=.01f and <=1&&DamageExit is >=.02f and <=2&&DamageScope is "Clash" or "Round","Contador TOTAL inválido.");
        foreach(string c in new[]{StrokeColor,DamageColor})Need(System.Text.RegularExpressions.Regex.IsMatch(c,"^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$"),"Use cor hexadecimal #RRGGBB.");
        foreach(var m in new[]{TopMedia,BottomMedia}){Need(m.Fit is "Contain" or "Cover" or "Stretch"&&m.Frames.Count==m.DurationsMs.Count&&m.DurationsMs.All(n=>n>0),"Mídia de moldura inválida.");Need(m.Frames.All(p=>p.StartsWith("res://")&&!p.Contains("..")),"Mídia deve estar dentro do projeto.");}
    }
}

// Presentation-only state machine. Receives delivered events, never a Session or RNG.
public sealed class CinematicHudDirector {
    public string Mode {get;private set;}="Planning";public float Blend {get;private set;}public float Age {get;private set;}public float Time {get;private set;}
    public float ImpactAge {get;private set;}=100;public float ImpactEnergy {get;private set;}public float TopTravel {get;private set;}public float BottomTravel {get;private set;}
    public int TopDirection {get;private set;}=1;public int BottomDirection {get;private set;}=-1;public int Total {get;private set;}public string DamageTarget {get;private set;}="";public float DamageAge {get;private set;}=100;
    public int Clash {get;private set;}public int ClashCount {get;set;}=1;public float CardAge {get;private set;}=100;private bool ending;private readonly Dictionary<string,int> damageTotals=[];
    // Separate clocks keep damage impacts from replaying a coin reveal or fracture.
    public (int Player, int Enemy, string Winner)? FinalScore { get; private set; }
    public void FinishClash(int player, int enemy, string winner) => FinalScore = (player, enemy, winner);
    public float RevealAge { get; private set; } = 100;
    public float BreakAge { get; private set; } = 100;
    public string BrokenCoin { get; private set; } = "";
    private void ClearCoinMotion()
    {
        FinalScore = null;
        RevealAge = BreakAge = 100;
        BrokenCoin = "";
    }
    public void RevealExchange() { RevealAge = 0; Impact(); }
    public void BreakCoin(string id) { BrokenCoin = id; BreakAge = 0; }

    // Keep visual staging independent from Blend, which also drives the camera and combat gates.
    public float HudProgress { get; private set; }
    public float LetterboxProgress { get; private set; }
    private float exitHudStart, exitBarStart;
    public bool BlocksFirstAction=>Mode=="Entering";
    public bool CameraAllowed(CinematicHudSettings s)=>Mode!="Entering"||Age>=s.EnterSeconds*s.CameraStart;
    public static float Ease(float x,string easing){x=Math.Clamp(x,0,1);return easing=="Linear"?x:easing=="Cubic"?1-MathF.Pow(1-x,3):x*x*(3-2*x);}
    public void Reset(){ClearCoinMotion();Mode="Planning";HudProgress=LetterboxProgress=Blend=Age=Time=TopTravel=BottomTravel=ImpactEnergy=0;ImpactAge=DamageAge=CardAge=100;Total=Clash=0;DamageTarget="";TopDirection=1;BottomDirection=-1;ending=false;damageTotals.Clear();}
    public void Enter(int clashes){Mode="Entering";HudProgress=LetterboxProgress=Age=0;ClashCount=clashes;Compare();}
    public void Exit(bool ended){if(Mode is "Exiting" or "Ended" or "Planning")return;
        exitHudStart=HudProgress;
        exitBarStart=LetterboxProgress;
        Mode=ended?"Ended":"Exiting";Blend=1;Age=0;ending=ended;}
    public void Compare(){ClearCoinMotion();TopDirection=1;BottomDirection=-1;}
    public void BeginClash(int index,CinematicHudSettings s){Clash=index;CardAge=0;Compare();if(s.DamageScope=="Clash"){Total=0;damageTotals.Clear();DamageTarget="";DamageAge=100;}}
    public void Winner(string actor){if(actor is not ("player" or "enemy"))return;TopDirection=BottomDirection=actor=="player"?1:-1;}
    public void Impact(){ImpactAge=0;ImpactEnergy=1;}
    public void Damage(string target,int applied){if(applied<=0)return;DamageTarget=target;Total=damageTotals.GetValueOrDefault(target)+applied;damageTotals[target]=Total;DamageAge=0;Impact();}
    public bool ShowTotal(CinematicHudSettings s)=>s.Damage.Visible&&Total>0&&DamageAge<s.DamageHold+s.DamageExit;
    public void Tick(float dt,CinematicHudSettings s,bool cameraReturned=true,float? transitionSecondsOverride=null){
        dt=Math.Max(0,dt);Time+=dt;Age+=dt;RevealAge+=dt;BreakAge+=dt;DamageAge+=dt;ImpactAge+=dt;CardAge+=dt;ImpactEnergy*=MathF.Exp(-s.ImpactReturn*dt);
        float gain=1+s.ImpactBoost*ImpactEnergy;TopTravel+=TopDirection*s.TopSpeed*gain*dt;BottomTravel+=BottomDirection*s.BottomSpeed*gain*dt;
        float enterSec = Math.Max(0.02f, transitionSecondsOverride ?? s.EnterSeconds);
        float exitSec = Math.Max(0.02f, transitionSecondsOverride ?? s.ExitSeconds);
        if (Mode is "Entering" or "Exiting" or "Ended")
        {
            bool entering = Mode == "Entering";
            float duration = entering ? enterSec : exitSec;
            float progress = Math.Clamp(Age / duration, 0, 1);
            float bars = Ease(Age / Math.Min(duration, s.LetterboxSeconds), s.LetterboxCurve);
            HudProgress = entering ? progress : exitHudStart * (1 - progress);
            LetterboxProgress = entering ? bars : exitBarStart * (1 - bars);
        }
        if(Mode=="Entering"){Blend=Ease(Age/enterSec,s.Easing);if(Age>=enterSec){Mode="Cinematic";Age=0;Blend=1;}}
        else if(Mode=="Exiting"){Blend=1-Ease(Age/exitSec,s.Easing);if(Age>=exitSec&&cameraReturned){Mode=ending?"Ended":"Planning";Blend=ending?1:0;Age=0;}}
    }
}
