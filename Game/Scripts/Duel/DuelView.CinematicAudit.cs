using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    private sealed record CinemaSample(ulong Frame,ulong Milliseconds,string Phase,bool Busy,string Section,float Px,float Py,float Ex,float Ey,float Zoom,float CenterX,float CenterY,float Blend,float Effect,VisualBounds Player,VisualBounds Enemy,float ViewHeight);
    private readonly List<CinemaSample> cinemaSamples=[];
    private void SampleCinematicAudit(){if(!CinemaEnabled||!OS.GetCmdlineUserArgs().Any(x=>x is "--editor-runtime-audit" or "--video-duel-audit" or "--cinematic-duel-audit"))return;cinemaSamples.Add(new(Engine.GetProcessFrames(),Time.GetTicksMsec(),cinema.Phase,Busy,ActiveSection,cinema.PlayerX,cinema.PlayerY,cinema.EnemyX,cinema.EnemyY,ArenaZoom,ArenaCenter,cinemaCenterY,cinema.Blend,cinema.EffectAlpha,arenaPlacement.Player.Bounds,arenaPlacement.Enemy.Bounds,ArenaLogicalHeight));}
    public object CinematicAuditEvidence()=>VerifyCinematicAudit();
    private object VerifyCinematicAudit(){
        if(!CinemaEnabled)return new{enabled=false};
        void Need(bool ok,string message){if(!ok)throw new Exception("Cinematic audit: "+message);}
        Need(cinemaSamples.Any(s=>s.Phase=="Dash"&&s.Px>cinema.Profile.Ally.X&&s.Ex<cinema.Profile.Enemy.X&&s.Blend>0),"simultaneous dash/zoom not rendered");
        Need(cinemaSamples.Any(s=>s.Phase=="Combat"&&s.Effect>.1),"frame effect not rendered in combat");
        Need(cinemaSamples.Any(s=>s.Phase=="Return"),"return not rendered");
        Need(cinemaSamples.All(s=>s.Px<s.Ex),"roots crossed");
        foreach(var s in cinemaSamples){foreach(var b in new[]{s.Player,s.Enemy}){float l=720+(b.Left-s.CenterX)*s.Zoom,r=720+(b.Right-s.CenterX)*s.Zoom,t=s.ViewHeight/2+(b.Top-s.CenterY)*s.Zoom,d=s.ViewHeight/2+(b.Bottom-s.CenterY)*s.Zoom;float mx=cinema.Profile.DynamicCamera.Enabled?cinema.Profile.DynamicCamera.MarginX:cinema.Profile.MarginX,my=cinema.Profile.DynamicCamera.Enabled?cinema.Profile.DynamicCamera.MarginY:cinema.Profile.MarginY;Need(l>=mx-.2&&r<=1440-mx+.2&&t>=my-.2&&d<=s.ViewHeight-my+.2,$"sprite or weapon escaped camera bounds at frame {s.Frame}: {l},{t} → {r},{d}");}}
        Need(Math.Abs(cinema.PlayerX-cinema.Profile.Ally.X)<.1&&Math.Abs(cinema.EnemyX-cinema.Profile.Enemy.X)<.1,"final spawn positions not restored");
        return new{enabled=true,simultaneousDashZoom=true,screenEffect=true,noCrossing=true,allTransformedSpriteBoundsVisible=true,returnedToSpawns=true,participants=cinema.Profile.Actors.Count,samples=cinemaSamples};
    }
}
