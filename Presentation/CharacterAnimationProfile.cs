using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

// Optional version-1 character presentation extension. PNGs stay references.
// The same document and operations serve the editor, CLI and runtime adapter.
public static class CharacterAnimationProfile {
    public static string Text(JsonNode? n,string key,string fallback="")=>n?[key]?.ToString()??fallback;
    public static double Number(JsonNode? n,string key,double fallback)=>AnimationUsagePlan.Number(n,key,fallback);
    public static (float X,float Y) FrameScale(JsonNode? frame){
        float uniform=Math.Clamp((float)Number(frame,"scale",1.0),0.25f,3.0f);
        float x=Math.Clamp((float)Number(frame,"scale_x",uniform),0.25f,3.0f);
        float y=Math.Clamp((float)Number(frame,"scale_y",uniform),0.25f,3.0f);
        return (x,y);
    }
    public static void SetFrameScale(JsonObject frame,float scaleX,float scaleY){
        float x=Math.Clamp((float)Math.Round(scaleX,3),0.25f,3.0f);
        float y=Math.Clamp((float)Math.Round(scaleY,3),0.25f,3.0f);
        if(MathF.Abs(x-y)<0.001f){
            frame["scale"]=Math.Round(x,3);
            frame.Remove("scale_x");
            frame.Remove("scale_y");
        }else{
            frame["scale"]=Math.Round((x+y)*0.5f,3);
            frame["scale_x"]=Math.Round(x,3);
            frame["scale_y"]=Math.Round(y,3);
        }
    }
    public static (string Clash,string Damage,string Legacy) FrameSounds(JsonNode? frame){
        string legacy=Text(frame,"sound_cue").Trim();
        string clash=Text(frame,"sound_clash").Trim();
        string damage=Text(frame,"sound_damage").Trim();
        return (clash.Length>0?clash:legacy,damage.Length>0?damage:legacy,legacy);
    }
    public static string FrameSound(JsonNode? frame,string phase="any"){
        var (clash,damage,legacy)=FrameSounds(frame);
        return phase switch{
            "clash"=>clash,
            "damage"=>damage,
            _=>clash.Length>0?clash:damage.Length>0?damage:legacy
        };
    }
    public static bool HasAnyFrameSound(JsonNode? frame)=>FrameSound(frame,"any").Length>0;
    public static void SetFrameSound(JsonObject frame,string phase,string cue){
        cue=cue.Trim();
        if(cue.Length==0){ClearFrameSound(frame,phase);return;}
        string legacy=Text(frame,"sound_cue").Trim();
        if(phase=="both"){
            frame["sound_cue"]=cue;
            frame.Remove("sound_clash");
            frame.Remove("sound_damage");
            return;
        }
        if(legacy.Length>0){
            if(Text(frame,"sound_clash").Length==0)frame["sound_clash"]=legacy;
            if(Text(frame,"sound_damage").Length==0)frame["sound_damage"]=legacy;
            frame.Remove("sound_cue");
        }
        frame[phase=="damage"?"sound_damage":"sound_clash"]=cue;
    }
    public static void ClearFrameSound(JsonObject frame,string phase="all"){
        if(phase is "both" or "all"){
            frame.Remove("sound_cue");
            frame.Remove("sound_clash");
            frame.Remove("sound_damage");
            return;
        }
        string legacy=Text(frame,"sound_cue").Trim();
        if(legacy.Length>0){
            if(phase=="clash"&&Text(frame,"sound_damage").Length==0)frame["sound_damage"]=legacy;
            if(phase=="damage"&&Text(frame,"sound_clash").Length==0)frame["sound_clash"]=legacy;
            frame.Remove("sound_cue");
        }
        frame.Remove(phase=="damage"?"sound_damage":"sound_clash");
    }
    public static bool IsPrepFrame(JsonNode? frame)=>frame?["prep_point"]?.GetValue<bool>()==true;
    public static int PrepSlot(JsonNode? frame)=>Math.Clamp((int)Number(frame,"prep_slot",0),-5,0);
    public static void SetPrepFrame(JsonObject frame,bool enabled,int slot=0){
        if(!enabled){frame.Remove("prep_point");frame.Remove("prep_slot");return;}
        frame["prep_point"]=true;
        int clamped=Math.Clamp(slot,-5,0);
        if(clamped==0)frame.Remove("prep_slot");
        else frame["prep_slot"]=clamped;
    }
    private static int ContactFrameIndex(JsonObject animation,string kind,bool last){
        if(animation["frames"] is not JsonArray fs)return -1;
        int found=-1;
        for(int i=0;i<fs.Count;i++){
            if(fs[i]?["contacts"]?[kind] is null)continue;
            found=i;
            if(!last)break;
        }
        return found;
    }
    public static int FirstOffenseContactFrame(JsonObject animation)=>ContactFrameIndex(animation,"offense",false);
    public static int LastOffenseContactFrame(JsonObject animation)=>ContactFrameIndex(animation,"offense",true);
    public static int FirstReceiverContactFrame(JsonObject animation)=>ContactFrameIndex(animation,"receiver",false);
    public static int DefaultImpactFrame(JsonObject animation,int first=0,int last=-1){
        var frames=animation["frames"] as JsonArray;
        int count=frames?.Count??0;
        if(count==0)return 0;
        int f=Math.Clamp(first,0,count-1);
        int l=last<0?count-1:Math.Clamp(last,f,count-1);
        int explicitImp=(int)Number(animation,"impact_frame",-1);
        if(explicitImp>=f&&explicitImp<=l)return explicitImp;
        var multi=ImpactFrames(animation).Where(i=>i>=f&&i<=l).ToList();
        if(multi.Count>0)return multi[0];
        for(int i=f;i<=l;i++)if(frames![i]?["contacts"]?["offense"] is not null)return i;
        return Math.Clamp((f+l+1)/2,f,l);
    }
    public static double DashPrepEndFraction(JsonObject animation){
        if(animation["frames"] is not JsonArray fs||fs.Count==0)return 0.2;
        double totalMs=Math.Max(1.0,Milliseconds(animation));
        int prepCount=0;
        while(prepCount<fs.Count&&IsPrepFrame(fs[prepCount]))prepCount++;
        if(prepCount>0){
            if(prepCount>=fs.Count)return 0.55;
            double prepMs=0;
            for(int i=0;i<prepCount;i++)prepMs+=Math.Max(1.0,Number(fs[i],"duration_ms",120.0));
            return Math.Clamp(prepMs/totalMs,0.05,0.75);
        }
        if(fs.Count>=2)return Math.Clamp(Number(fs[0],"duration_ms",120.0)/totalMs,0.15,0.50);
        return 0.20;
    }
    public static string NewId(string prefix)=>prefix+"_"+Guid.NewGuid().ToString("N")[..16];
    public static JsonObject Animation(JsonObject doc,string id)=>doc["animations"]!.AsArray().OfType<JsonObject>().Single(a=>Text(a,"id")==id);
    public static JsonObject Skill(JsonObject doc,string id)=>doc["skills"]!.AsArray().OfType<JsonObject>().Single(s=>Text(s,"id")==id);
    public static bool Authored(JsonObject animation)=>animation["director"]?["version"]?.ToString()=="1";
    public static (double X,double Y) Origin(JsonObject animation,JsonNode? frame=null){var origin=frame?["clip_origin"]??animation["origin"];return origin is JsonArray a&&a.Count==2?(double.Parse(a[0]!.ToString(),System.Globalization.CultureInfo.InvariantCulture),double.Parse(a[1]!.ToString(),System.Globalization.CultureInfo.InvariantCulture)):(.5,.85);}
    public static void EnsureFrameIds(JsonObject animation){foreach(var f in animation["frames"]!.AsArray())f!["id"]??=NewId("frame");}
    public static JsonObject Configure(JsonObject animation){
        EnsureFrameIds(animation);animation["director"]??=new JsonObject{["version"]=1};
        var data=animation["director"]!.AsObject();data["version"]=1;data["exact_frames"]=true;
        return data;
    }
    public static double Milliseconds(JsonObject animation)=>animation["frames"]!.AsArray().Sum(f=>Number(f,"duration_ms",120));
    public static double FrameStart(JsonObject animation,int index)=>animation["frames"]!.AsArray().Take(index).Sum(f=>Number(f,"duration_ms",120));
    public static int FrameAt(JsonObject animation,double ms){var frames=animation["frames"]!.AsArray();if(frames.Count==0)return 0;double at=0;for(int i=0;i<frames.Count-1;i++){at+=Number(frames[i],"duration_ms",120);if(ms<at)return i;}return frames.Count-1;}
    public static string Binding(JsonObject doc,string action,string skill,int coin,string face){
        if(action=="coin"||action=="combo")return Text(Skill(doc,skill)["coins"]![coin],face);
        return action=="idle"?Text(doc,"idle_animation"):Text(doc["animation_roles"],action,Text(doc["duel_visuals"],Text(doc,"duel_actor","player")+"_"+action));
    }
    public static void Bind(JsonObject doc,string action,string skill,int coin,string face,string animation){
        _=Animation(doc,animation);
        if(action is "coin" or "combo"){
            var c=Skill(doc,skill)["coins"]![coin]!.AsObject();string previous=Text(c,face);c[face]=animation;c.Remove(face+"_timing");
            if(c[face+"_sequence"] is JsonArray sequence)foreach(var step in sequence.Where(e=>Text(e,"animation")==previous))step!["animation"]=animation;
        }else if(action=="idle"){doc["idle_animation"]=animation;if(doc["duel_visuals"] is JsonObject roles)roles[Text(doc,"duel_actor","player")+"_idle"]=animation;}
        else {doc["animation_roles"]??=new JsonObject();doc["animation_roles"]![action]=animation;}
    }
    public static int References(JsonObject doc,string id){
        int count=Text(doc,"idle_animation")==id?1:0;
        static int CoinCount(JsonNode? coin,string target){
            if(coin is null)return 0;
            int total=0;
            foreach(string face in new[]{"heads","tails","victory","destroyed"}){if(Text(coin,face)==target)total++;if(coin[face+"_sequence"] is JsonArray sequence)total+=sequence.Count(e=>Text(e,"animation")==target);}
            return total;
        }
        foreach(var s in doc["skills"]!.AsArray())foreach(var c in s!["coins"]!.AsArray()){
            count+=CoinCount(c,id);
            if(c?["mode_animations"] is JsonObject modes)foreach(var mode in modes)count+=CoinCount(mode.Value,id);
        }
        if(doc["animation_roles"] is JsonObject roles)count+=roles.Count(p=>p.Value?.ToString()==id);
        return count;
    }
    public static JsonObject Editable(JsonObject doc,string action,string skill,int coin,string face){
        string id=Binding(doc,action,skill,coin,face);
        if(id.Length==0)id=action is "coin" or "combo"?Text(Skill(doc,skill)["coins"]![coin],face=="destroyed"?"tails":"heads"):Text(doc,"idle_animation");
        var source=Animation(doc,id);
        int ownedSequenceReferences=action is "coin" or "combo"&&Skill(doc,skill)["coins"]![coin]?[face+"_sequence"] is JsonArray owned?owned.Count(e=>Text(e,"animation")==id):0;
        if(References(doc,id)>1+ownedSequenceReferences||Binding(doc,action,skill,coin,face).Length==0){
            var copy=source.DeepClone().AsObject();copy["id"]=NewId("director");copy["name"]=Text(source,"name",id)+" · "+(action is "coin" or "combo"?$"moeda {coin+1} {face}":action);copy["source_animation_id"]=id;
            doc["animations"]!.AsArray().Add(copy);Bind(doc,action,skill,coin,face,Text(copy,"id"));source=copy;
        }
        Configure(source);
        if(action is "coin" or "combo")Skill(doc,skill)["coins"]![coin]!.AsObject().Remove(face+"_timing");
        return source;
    }
    /// <summary>
    /// One-way deep-clone of a coin's COROA (tails) animation into independent CARA (heads) and VITÓRIA (victory)
    /// animations. Guarantees distinct animation IDs so later edits to heads/victory never affect tails or each other.
    /// </summary>
    public static void MirrorCoinTailsToHeadsAndVictory(JsonObject doc,JsonObject coin){
        string tailsId=Text(coin,"tails");
        if(string.IsNullOrEmpty(tailsId))return;
        var animations=doc["animations"]?.AsArray();
        if(animations is null)return;
        var tailsAnim=animations.OfType<JsonObject>().FirstOrDefault(a=>Text(a,"id")==tailsId);
        if(tailsAnim is null)return;

        foreach(string face in new[]{"heads","victory"}){
            string existingId=Text(coin,face);
            var existingAnim=string.IsNullOrEmpty(existingId)?null:animations.OfType<JsonObject>().FirstOrDefault(a=>Text(a,"id")==existingId);
            int ownedSeqRefs=coin[face+"_sequence"] is JsonArray owned?owned.Count(e=>Text(e,"animation")==existingId):0;
            bool sharedWithSibling=existingId==tailsId||existingId==Text(coin,"destroyed")||(face=="victory"&&existingId==Text(coin,"heads"));
            bool needsFreshId=existingAnim is null||sharedWithSibling||References(doc,existingId)>1+ownedSeqRefs;

            var clone=tailsAnim.DeepClone().AsObject();
            if(needsFreshId){
                string freshId=NewId(face=="victory"?"victory":"anim");
                clone["id"]=freshId;
                clone["name"]=face=="victory"?"Ataque da vitória / empate":Text(tailsAnim,"name",freshId);
                animations.Add(clone);
                string previous=Text(coin,face);
                coin[face]=freshId;
                if(coin[face+"_sequence"] is JsonArray seq&&!string.IsNullOrEmpty(previous))
                    foreach(var step in seq.Where(e=>Text(e,"animation")==previous))step!["animation"]=freshId;
            }else{
                string preservedId=Text(existingAnim!,"id");
                string preservedName=Text(existingAnim,"name");
                clone["id"]=preservedId;
                if(!string.IsNullOrEmpty(preservedName))clone["name"]=preservedName;
                int index=animations.IndexOf(existingAnim);
                animations[index]=clone;
            }

            if(coin["tails_timing"] is not null)coin[face+"_timing"]=coin["tails_timing"]!.DeepClone();
            else coin.Remove(face+"_timing");
        }
    }
    /// <summary>
    /// Copies frames and presentation metadata from <paramref name="source"/> into <paramref name="target"/>
    /// as an independent deep clone while preserving <paramref name="target"/>'s id and name.
    /// </summary>
    public static void CopyAnimationContent(JsonObject source,JsonObject target){
        var frameIdMap=new Dictionary<string,string>(StringComparer.Ordinal);
        var clonedFrames=new JsonArray();
        if(source["frames"] is JsonArray srcFrames){
            foreach(var node in srcFrames){
                if(node is not JsonObject f)continue;
                var copy=f.DeepClone().AsObject();
                string oldId=Text(copy,"id");
                string newId=NewId("frame");
                if(oldId.Length>0)frameIdMap[oldId]=newId;
                copy["id"]=newId;
                if(copy["ghosts"] is JsonArray ghosts)foreach(var g in ghosts)if(g is JsonObject go)go["id"]=Guid.NewGuid().ToString("N");
                if(copy["lights"] is JsonArray lights)foreach(var l in lights)if(l is JsonObject lo)lo["id"]=NewId("light");
                if(copy["vfx"] is JsonArray vfxs)foreach(var v in vfxs)if(v is JsonObject vo)vo["id"]=NewId("vfx");
                clonedFrames.Add(copy);
            }
        }
        target["frames"]=clonedFrames;

        foreach(string key in new[]{"speed","impact_frame","impact_frames","start_frame","sound_frame","origin","duel_render_scale","lit"}){
            if(source[key] is JsonNode val)target[key]=val.DeepClone();
            else target.Remove(key);
        }

        if(source["director"] is JsonNode srcDirector){
            target["director"]=srcDirector.DeepClone();
            if(target["director"]?["events"] is JsonObject events){
                foreach(var pair in events){
                    if(pair.Value is JsonObject ev){
                        string oldFrame=Text(ev,"frame");
                        if(oldFrame.Length>0&&frameIdMap.TryGetValue(oldFrame,out string? mapped))
                            ev["frame"]=mapped;
                    }
                }
            }
        }else{
            target.Remove("director");
        }

        EnsureFrameIds(target);
        if(Authored(target))Configure(target);
    }
    public static List<int> ImpactFrames(JsonObject animation){
        var frames=animation["frames"] as JsonArray;
        int count=frames?.Count??0;
        var result=new SortedSet<int>();
        if(animation["impact_frames"] is JsonArray arr){
            foreach(var item in arr){
                if(item is not null&&int.TryParse(item.ToString(),System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int ix)&&ix>=0&&(count==0||ix<count))
                    result.Add(ix);
            }
        }
        int primary=(int)Number(animation,"impact_frame",-1);
        if(primary>=0&&(count==0||primary<count))result.Add(primary);
        return result.ToList();
    }
    public static bool HasImpactFrame(JsonObject animation,int index)=>ImpactFrames(animation).Contains(index);
    public static void SetImpactFrames(JsonObject animation,IEnumerable<int> indices){
        int count=(animation["frames"] as JsonArray)?.Count??0;
        var valid=indices.Where(i=>i>=0&&(count==0||i<count)).Distinct().Order().ToList();
        if(valid.Count==0){
            animation["impact_frame"]=-1;
            animation.Remove("impact_frames");
            if(animation["director"]?["events"] is JsonObject evs){
                evs.Remove("contact");
                evs.Remove("impact");
                evs.Remove("result");
            }
            return;
        }
        animation["impact_frame"]=valid[0];
        animation["impact_frames"]=new JsonArray(valid.Select(i=>(JsonNode?)JsonValue.Create(i)).ToArray());
    }
    public static bool ToggleImpactFrame(JsonObject animation,int index){
        var list=ImpactFrames(animation);
        bool added;
        if(list.Contains(index)){list.Remove(index);added=false;}
        else{list.Add(index);added=true;}
        SetImpactFrames(animation,list);
        if(list.Count>0)SetEvent(animation,"contact",FrameStart(animation,list[0]));
        return added;
    }
    public static void ClearImpactFrames(JsonObject animation)=>SetImpactFrames(animation,Array.Empty<int>());
    private static void PreserveImpact(JsonObject animation,Action<JsonArray> change){
        EnsureFrameIds(animation);var frames=animation["frames"]!.AsArray();
        if(frames.Count==0){change(frames);SetImpactFrames(animation,frames.Count>0?[0]:Array.Empty<int>());return;}
        var prevIndices=ImpactFrames(animation);
        var ids=prevIndices.Where(i=>i>=0&&i<frames.Count).Select(i=>Text(frames[i],"id")).ToArray();
        change(frames);if(frames.Count==0){ClearImpactFrames(animation);return;}
        if(ids.Length==0){animation["impact_frame"]=-1;animation.Remove("impact_frames");return;}
        var next=new List<int>();
        foreach(string id in ids){
            int found=Enumerable.Range(0,frames.Count).FirstOrDefault(i=>Text(frames[i],"id")==id,-1);
            if(found>=0)next.Add(found);
        }
        if(next.Count==0&&prevIndices.Count>0)next.Add(Math.Clamp(prevIndices[0],0,frames.Count-1));
        SetImpactFrames(animation,next);
        if(next.Count>0)SetEvent(animation,"contact",FrameStart(animation,next[0]));
    }
    public static void Duration(JsonObject animation,int index,int ms){if(ms<1||ms>120000)throw new InvalidDataException("Duração deve ser 1–120000 ms.");Configure(animation);animation["frames"]![index]!["duration_ms"]=ms;}
    public static int Duplicate(JsonObject animation,int index){Configure(animation);PreserveImpact(animation,frames=>{var copy=frames[index]!.DeepClone();copy!["id"]=NewId("frame");if(copy["ghosts"] is JsonArray ghosts)foreach(var g in ghosts)g!["id"]=Guid.NewGuid().ToString("N");if(copy["lights"] is JsonArray lights)foreach(var l in lights)l!["id"]=NewId("light");if(copy["vfx"] is JsonArray vfxs)foreach(var v in vfxs)v!["id"]=NewId("vfx");frames.Insert(index+1,copy);});return index+1;}
    public static void Remove(JsonObject animation,int index){if(animation["frames"]!.AsArray().Count<=1)throw new InvalidDataException("A animação precisa manter um frame.");Configure(animation);string removed=Text(animation["frames"]![index],"id");PreserveImpact(animation,f=>f.RemoveAt(index));if(animation["director"]?["events"] is JsonObject events)foreach(var e in events.Select(p=>p.Value).Where(e=>Text(e,"frame")==removed)){e!["frame"]=Text(animation["frames"]![Math.Min(index,animation["frames"]!.AsArray().Count-1)],"id");e["offset_ms"]=0;}}
    public static void Move(JsonObject animation,int from,int to){Configure(animation);PreserveImpact(animation,frames=>{var item=frames[from];frames.RemoveAt(from);frames.Insert(Math.Clamp(to,0,frames.Count),item);});}
    public static void Insert(JsonObject animation,int index,IEnumerable<JsonObject> source){Configure(animation);var copies=source.Select(f=>{var c=f.DeepClone().AsObject();c["id"]=NewId("frame");return c;}).ToArray();PreserveImpact(animation,frames=>{int at=Math.Clamp(index,0,frames.Count);foreach(var f in copies)frames.Insert(at++,f);});}
    public static void Replace(JsonObject animation,int index,JsonObject source){Configure(animation);string id=Text(animation["frames"]![index],"id");var copy=source.DeepClone().AsObject();copy["id"]=id;copy["duration_ms"]=animation["frames"]![index]!["duration_ms"]!.DeepClone();animation["frames"]![index]=copy;}
    public static JsonObject Events(JsonObject animation){
        var data=Configure(animation);data["events"]??=new JsonObject();var events=data["events"]!.AsObject();var fs=animation["frames"]!.AsArray();
        if(fs.Count==0)return events;
        int contact=DefaultImpactFrame(animation);
        foreach(var semantic in ChoreographySemantics.All){int i=semantic.Id is "contact" or "impact" or "result" or "defense" or "destruction"?contact:semantic.Id=="recovery"?fs.Count-1:0;events[semantic.Id]??=new JsonObject{["frame"]=Text(fs[i],"id"),["offset_ms"]=semantic.Id=="roll"?1:semantic.Id=="recovery"?Math.Max(0,Number(fs[i],"duration_ms",1)-1):0};}
        return events;
    }
    public static double EventTime(JsonObject animation,string id){
        var frames=animation["frames"]!.AsArray();if(frames.Count==0)return 0;
        if(animation["director"]?["events"]?[id] is not JsonObject e)return id is "contact" or "impact" or "result"?FrameStart(animation,DefaultImpactFrame(animation)):0;
        int index=Enumerable.Range(0,frames.Count).FirstOrDefault(i=>Text(frames[i],"id")==Text(e,"frame"),0);return FrameStart(animation,index)+Math.Clamp(Number(e,"offset_ms",0),0,Math.Max(0,Number(frames[index],"duration_ms",1)-1));
    }
    public static void SetEvent(JsonObject animation,string id,double milliseconds){
        var events=Events(animation);var frames=animation["frames"]!.AsArray();if(frames.Count==0)return;
        milliseconds=Math.Clamp(milliseconds,0,Math.Max(0,Milliseconds(animation)-1));int i=FrameAt(animation,milliseconds);
        string[] linked=id is "contact" or "impact" or "result"?["contact","impact","result"]:[id];
        foreach(string key in linked){events[key]!["frame"]=Text(frames[i],"id");events[key]!["offset_ms"]=milliseconds-FrameStart(animation,i);}
        if(linked.Length>1)animation["impact_frame"]=i;
    }
    public static IEnumerable<ChoreographyRecipe> Recipes(JsonObject doc,string actor){
        if(doc["skills"] is not JsonArray)yield break;
        foreach(var skill in doc["skills"]!.AsArray().OfType<JsonObject>()){if(Text(skill,"type")=="passive")continue;for(int index=0;index<skill["coins"]!.AsArray().Count;index++)foreach(string face in new[]{"heads","tails","victory","destroyed"}){
            var coin=skill["coins"]![index]!;
            string animationId=face=="destroyed"
                ?(Text(coin["mode_animations"]?["defense"],"heads") is{Length:>0} dh?dh:Text(coin["mode_animations"]?["defense"],"tails") is{Length:>0} dt?dt:Text(coin,face))
                :Text(coin,face);
            if(animationId.Length==0)continue;
            var animation=CoinVisual(doc,skill,index,face);if(!Authored(animation))continue;
            double rawDuration=Milliseconds(animation)/1000;
            double duration=Math.Max(.012,rawDuration);
            double contact=Math.Clamp(EventTime(animation,face is "heads" or "tails"?"impact":"contact")/1000,.003,duration-.003);
            var recipe=ChoreographyRecipe.Create(actor,Text(doc,"id"),Text(skill,"id"),index+1,face,animationId,duration,contact,true);
            recipe.Id="character_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Text(doc,"id")+"/"+Text(skill,"id")+"/"+index+"/"+face+"/"+actor)))[..24].ToLowerInvariant();recipe.Blocks[0].Id="body";
            foreach(var m in recipe.Markers){
                m.Block="body";
                if(animation["director"]?["events"]?[m.Id] is not null)m.Time=Math.Clamp(EventTime(animation,m.Id)/1000,0,duration-.001);
                if(m.Id is "anticipation" or "preparation" or "approach" or "roll")m.Time=Math.Min(m.Time,contact);
                else if(m.Id is "recovery" or "destruction")m.Time=Math.Clamp(Math.Max(m.Time,contact),contact,duration-.001);
                m.Fraction=m.Time/duration;
            }
            double anti=recipe.Marker("anticipation").Time;
            double prep=Math.Clamp(recipe.Marker("preparation").Time,anti,contact);
            double appr=Math.Clamp(recipe.Marker("approach").Time,prep,contact);
            recipe.Marker("preparation").Time=prep;recipe.Marker("preparation").Fraction=prep/duration;
            recipe.Marker("approach").Time=appr;recipe.Marker("approach").Fraction=appr/duration;
            recipe.SetMarker(recipe.IsClash?"contact":"impact",contact);
            if(animation["director"]?["events"]?["recovery"] is null){recipe.Marker("recovery").Time=duration-.001;recipe.Marker("recovery").Fraction=recipe.Marker("recovery").Time/duration;}
            if(recipe.Variant=="destroyed"){recipe.Marker("destruction").Time=Math.Clamp(recipe.Marker("destruction").Time,contact,recipe.Marker("recovery").Time);recipe.Marker("destruction").Fraction=recipe.Marker("destruction").Time/duration;}
            recipe.Blocks[0].PivotX=Number(animation["origin"] is JsonArray o?new JsonObject{["x"]=o[0]!.DeepClone()}:null,"x",.5);recipe.Blocks[0].PivotY=animation["origin"] is JsonArray org?double.Parse(org[1]!.ToString(),System.Globalization.CultureInfo.InvariantCulture):.85;
            recipe.Validate();yield return recipe;
        }}
    }
    public static JsonObject CoinVisual(JsonObject doc,JsonObject skill,int index,string face){
        var coin=skill["coins"]![index]!;
        string animId=face=="destroyed"
            ?(Text(coin["mode_animations"]?["defense"],"heads") is{Length:>0} dh?dh:Text(coin["mode_animations"]?["defense"],"tails") is{Length:>0} dt?dt:Text(coin,face))
            :Text(coin,face);
        var source=Animation(doc,animId);
        if(face is not ("heads" or "tails")||coin[face+"_sequence"] is not JsonArray sequence||sequence.Count==0)return source;
        var animation=source.DeepClone().AsObject();var frames=new JsonArray();int impact=0;double impactMs=0;bool found=false;var allImpacts=new List<int>();
        foreach(var entry in sequence){var clip=Animation(doc,Text(entry,"animation"));var fs=clip["frames"]!.AsArray();int gap=(int)Number(entry,"gap_ms",0);
            if(gap>0){var hold=(frames.LastOrDefault()??fs[0])!.DeepClone();hold!["duration_ms"]=gap;hold["id"]=Text(entry,"id")+"_gap";hold.AsObject().Remove("ghosts");hold.AsObject().Remove("lights");hold.AsObject().Remove("vfx");hold.AsObject().Remove("transition_from");hold.AsObject().Remove("transition_ms");frames.Add(hold);}
            foreach(int clipImp in ImpactFrames(clip))allImpacts.Add(frames.Count+Math.Clamp(clipImp,0,Math.Max(0,fs.Count-1)));
            if(entry?["impact"]?.ToString()=="true"){impact=frames.Count+Math.Clamp((int)Number(clip,"impact_frame",0),0,fs.Count-1);impactMs=frames.Sum(f=>Number(f,"duration_ms",1))+EventTime(clip,"impact");found=true;}
            string? previous=frames.LastOrDefault()?["sprite"]?.ToString();double start=frames.Sum(f=>Number(f,"duration_ms",1));
            foreach(var f in fs){var copy=f!.DeepClone();copy!["id"]=Text(entry,"id")+"_"+Text(f,"id",frames.Count.ToString());copy["clip_id"]=Text(entry,"animation");copy["clip_origin"]=clip["origin"]?.DeepClone()??new JsonArray(.5,.85);copy["clip_render_scale"]=clip["duel_render_scale"]?.DeepClone();copy["segment_start_ms"]=start;copy["transition_ms"]=Number(entry,"transition_ms",0);if(previous is not null)copy["transition_from"]=previous;frames.Add(copy);}
        }
        if(!found)throw new InvalidDataException("A sequência precisa de um único clipe de impacto.");
        animation["frames"]=frames;SetImpactFrames(animation,allImpacts.Append(impact));animation["impact_frame"]=impact;animation["director"]=new JsonObject{["version"]=1,["exact_frames"]=true};Events(animation);SetEvent(animation,"impact",impactMs);return animation;
    }
    public static List<string> Validate(JsonObject doc){
        var errors=new List<string>();if(doc["animations"] is not JsonArray||doc["skills"] is not JsonArray)return errors;var ids=doc["animations"]!.AsArray().Select(a=>Text(a,"id")).ToHashSet();
        foreach(var a in doc["animations"]!.AsArray().OfType<JsonObject>()){
            if(!Authored(a))continue;var frames=a["frames"]!.AsArray();
            if(frames.Any(f=>Text(f,"id").Length==0)||frames.Select(f=>Text(f,"id")).Distinct().Count()!=frames.Count)errors.Add(Text(a,"id")+": IDs de frames ausentes/duplicados.");
            if(frames.Any(f=>Number(f,"duration_ms",0)<1)||Milliseconds(a)<10||Milliseconds(a)>120000)errors.Add(Text(a,"id")+": duração inválida (total entre 10 ms e 120 s por clip).");
            foreach(var f in frames){if(f?["contacts"] is JsonObject contacts)foreach(var p in contacts)if(p.Value is{} point&&new[]{Number(point,"x",double.NaN),Number(point,"y",double.NaN),Number(point,"radius",8)}.Any(v=>!double.IsFinite(v)||v<0||v>32768))errors.Add("Contato inválido: "+Text(f,"id"));
                if(f?["ghosts"] is JsonArray ghosts)foreach(var ghost in ghosts)errors.AddRange(AfterimageDefinition.Validate(ghost!));
                if(f?["lights"] is JsonArray lights)foreach(var light in lights)errors.AddRange(SkillLightDefinition.Validate(light!));
                if(f?["vfx"] is JsonArray vfxs)foreach(var vfx in vfxs)errors.AddRange(FrameVfxDefinition.Validate(vfx!));}
        }
        foreach(var skill in doc["skills"]!.AsArray())foreach(var coin in skill!["coins"]!.AsArray())foreach(string face in new[]{"heads","tails"})if(coin?[face+"_sequence"] is JsonArray sequence){
            if(sequence.Count==0||sequence.Count(s=>Text(s,"impact")=="true")!=1)errors.Add("A sequência deve conter exatamente um clipe de impacto.");
            foreach(var step in sequence)if(!ids.Contains(Text(step,"animation"))||Number(step,"gap_ms",0)<0||Number(step,"transition_ms",0)<0)errors.Add("Referência/intervalo de sequência inválido.");
        }
        if(errors.Count==0)try{foreach(var recipe in Recipes(doc,"player"))recipe.Validate();}catch(Exception e){errors.Add("Eventos/seqüência do Director: "+e.Message);}
        return errors;
    }
}
