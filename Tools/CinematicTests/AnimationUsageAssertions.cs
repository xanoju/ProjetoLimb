using System.Text.Json.Nodes;
using Threadbound.Presentation;

public static class AnimationUsageAssertions {
    public static void Run(Action<bool,string> need){
        var animation=new JsonObject{["impact_frame"]=1,["frames"]=new JsonArray(
            new JsonObject{["duration_ms"]=100},new JsonObject{["duration_ms"]=350},new JsonObject{["duration_ms"]=50})};
        var timing=new JsonObject{["duration_seconds"]=1.0,["pause_seconds"]=.15,["speed"]=2,["impact_frame"]=1,["scale"]=1.2,["offset_x"]=7};
        var plan=new AnimationUsagePlan(animation,timing);
        need(Math.Abs(plan.Duration-1)<1e-8&&Math.Abs(plan.Length-1.15)<1e-8,"Explicit duration overrides source speed once");
        need(Math.Abs(plan.Contact-.2)<1e-8,"Weighted contact uses frame durations");
        need(plan.FrameAtFraction(.1)==0&&plan.FrameAtFraction(.3)==1&&plan.FrameAtFraction(.95)==2,"Weighted frame selection differs from uniform indexing");
        need(plan.FrameAtFraction(plan.ContactProgress(plan.Contact/plan.Length,plan.Contact/plan.Length))==1,"Contact samples the actual impact frame");
        need(Math.Abs(Enumerable.Range(0,3).Sum(plan.FrameSeconds)-plan.Length)<1e-8,"Editor per-frame waits equal renderer duration including hold");
        need(plan.OffsetX==7&&plan.Scale==1.2,"Visual usage offsets and scale preserved");
        bool invalid=false;try{_ = new AnimationUsagePlan(animation,new JsonObject{["start_frame"]=2,["end_frame"]=2,["impact_frame"]=0});}catch(InvalidDataException){invalid=true;}
        need(invalid,"Impact outside selected range is rejected");
        var auto=new AnimationUsagePlan(animation,new JsonObject{["impact_frame"]=-1});
        need(auto.ImpactFrame==1,"Auto impact has a defined shared interpretation");
        var first=new AnimationUsagePlan(animation,new JsonObject{["impact_frame"]=0});
        need(Math.Abs(Enumerable.Range(0,3).Sum(first.FrameSeconds)-first.Length)<1e-8,"First-frame impact includes opening epsilon once");
        var native=new AnimationUsagePlan(animation,new JsonObject{["duration_seconds"]=.4,["impact_seconds"]=.3,["impact_frame"]=1});
        need(Math.Abs(native.FrameSeconds(0)-.3)<1e-8&&native.FrameAtTime(.3)==1,"Inherited authored contact is shared by frame timer and sampling");
    }
}
