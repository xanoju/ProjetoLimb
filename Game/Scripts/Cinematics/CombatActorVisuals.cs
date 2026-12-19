using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public sealed record CombatActorVisualProfile(VisualBounds Area,VisualBounds? Summon,CharacterShadowSettings Shadow,CharacterBodySettings Body,CharacterThemeColor ThemeColor,CharacterCutInSettings CutIn);

// Prepared once when a character loads. No per-frame alpha-mask camera feedback.
public static class CombatActorVisuals {
    private static readonly Dictionary<string,(long CheckedTick,long Modified,CombatActorVisualProfile Profile)> encounterCache=new(StringComparer.OrdinalIgnoreCase);
    private static readonly long CacheTtlTicks = System.Diagnostics.Stopwatch.Frequency;
    public static VisualBounds Union(VisualBounds a,VisualBounds b)=>new(Math.Min(a.Left,b.Left),Math.Min(a.Top,b.Top),Math.Max(a.Right,b.Right),Math.Max(a.Bottom,b.Bottom));
    public static VisualBounds Scaled(VisualBounds b,float scale,bool mirror=false)=>new((mirror?-b.Right:b.Left)*scale,b.Top*scale,(mirror?-b.Left:b.Right)*scale,b.Bottom*scale);
    private static CombatActorVisualProfile CachedForEncounter(string root,string characterId,CombatCinemaProfile profile,string actor){
        string path=CharacterLibrary.PathFor(root,characterId);
        int choreoHash=profile.Choreography.Recipes.Count==0?0:System.Text.Json.JsonSerializer.Serialize(profile.Choreography,CombatCinemaProfile.Json).GetHashCode();
        string key=$"{path}|{actor}|{choreoHash}";
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        if(encounterCache.TryGetValue(key,out var cached)&&now-cached.CheckedTick<CacheTtlTicks)return cached.Profile;
        long mtime=File.Exists(path)?File.GetLastWriteTimeUtc(path).Ticks:0;
        if(encounterCache.TryGetValue(key,out cached)&&cached.Modified==mtime){encounterCache[key]=(now,mtime,cached.Profile);return cached.Profile;}
        var doc=CharacterLibrary.Read(root,characterId).DeepClone().AsObject();
        CharacterCombatV2.PrepareFallbacks(doc,ProjectSettings.GlobalizePath("res://"));
        var built=Prepare(doc,profile,actor);
        encounterCache[key]=(now,mtime,built);
        return built;
    }
    public static void ValidateEncounter(CombatCinemaProfile profile){
        if(!profile.Enabled||!profile.DynamicCamera.Enabled)return;
        var root=ProjectSettings.GlobalizePath("res://CharacterLibrary");var a=CachedForEncounter(root,profile.Ally.Character,profile,"player");var b=CachedForEncounter(root,profile.Enemy.Character,profile,"enemy");
        void Check(float ax,float ay,float bx,float by){var camera=new DynamicTwoTargetCameraDirector().Follow(new(ax,ay,Scaled(a.Area,profile.Ally.Scale)),new(bx,by,Scaled(b.Area,profile.Enemy.Scale,true)),profile.DynamicCamera,profile.ArenaBounds,1440,468,0);if(!camera.Fits)throw new InvalidDataException("Zoom mínimo/limites do mapa não contêm os personagens e suas armas. Reduza o mínimo, reposicione os personagens ou reduza a escala.");}
        Check(profile.Ally.X,profile.Ally.Y,profile.Enemy.X,profile.Enemy.Y);Check(profile.MeetingX-profile.Separation/2,profile.MeetingY,profile.MeetingX+profile.Separation/2,profile.MeetingY);
    }
    public static CombatActorVisualProfile Prepare(JsonObject doc,CombatCinemaProfile? profile=null,string actor="",bool normalizeScale=false){
        var animations=doc["animations"]!.AsArray().OfType<JsonObject>().ToDictionary(a=>a["id"]!.GetValue<string>());
        var idle=animations[doc["idle_animation"]!.GetValue<string>()];
        var idleImage=SpriteSourceMetadata.Read(idle["frames"]![0]!["sprite"]!.GetValue<string>());
        var idleSolid=idleImage.SolidUsed.HasArea()?idleImage.SolidUsed:idleImage.Used;
        float genericScale=300f/Math.Max(1,idleSolid.Size.Y);float idleCanvasH=Math.Max(1,idleImage.Height);bool stock=!normalizeScale&&doc["duel_actor"] is not null;
        var timings=new Dictionary<string,List<JsonNode?>>();
        void Add(string id,JsonNode? timing=null){if(!timings.ContainsKey(id))timings[id]=[];timings[id].Add(timing);}
        Add(doc["idle_animation"]!.GetValue<string>());
        if(doc["duel_visuals"] is JsonObject roles)foreach(var role in roles)Add(role.Value!.GetValue<string>());
        if(doc["animation_roles"] is JsonObject assigned)foreach(var pair in assigned)Add(pair.Value!.GetValue<string>());
        foreach(var skill in doc["skills"]!.AsArray())foreach(var coin in skill!["coins"]!.AsArray())foreach(string face in new[]{"heads","tails","victory","destroyed"}.Where(face=>coin?[face] is not null))Add(coin![face]!.GetValue<string>(),coin[face+"_timing"]);
        foreach(var passive in doc["passives"]?.AsArray()??new JsonArray())foreach(var action in passive?["rules"]?["Actions"]?.AsArray()??new JsonArray())if(action?["Operation"]?.GetValue<string>()=="Transform"&&animations.ContainsKey(action["Value"]!.GetValue<string>()))Add(action["Value"]!.GetValue<string>());
        if(profile is not null)foreach(var recipe in ChoreographyBindings.Effective(profile,doc,actor))foreach(var block in recipe.Blocks.Where(b=>b.Enabled&&b.Track==actor&&animations.ContainsKey(b.Animation))){
            string key="bounds_"+recipe.Id+"_"+block.Id;var source=(recipe.ExactFrames?CharacterAnimationProfile.CoinVisual(doc,CharacterAnimationProfile.Skill(doc,recipe.Skill),recipe.Coin-1,recipe.Variant):animations[block.Animation]).DeepClone().AsObject();source["origin"]=new JsonArray((float)block.PivotX,(float)block.PivotY);animations[key]=source;
            Add(key,new JsonObject{["scale"]=block.Scale,["offset_x"]=block.OffsetX,["offset_y"]=block.OffsetY});
        }
        VisualBounds? body=null,summon=null;
        foreach(var pair in timings){var animation=animations[pair.Key];var frames=animation["frames"]!.AsArray();
            float ox=animation["origin"]?[0]?.GetValue<float>()??.5f,oy=animation["origin"]?[1]?.GetValue<float>()??.85f;
            var images=frames.Select(f=>SpriteSourceMetadata.Read(f!["sprite"]!.GetValue<string>())).ToArray();
            {var bounds=images.Select(im=>im.Used).ToArray();float fallback=Math.Min(300f/Math.Max(1,bounds[0].Size.Y),Math.Min(470f/Math.Max(1,bounds.Max(b=>b.Size.X)),340f/Math.Max(1,bounds.Max(b=>b.Size.Y))));float sourceScale=stock?animation["duel_render_scale"]?.GetValue<float>()??fallback:genericScale;
                // Ghosts are clipped to their owning sprite canvas by the shared
                // renderer. Include their visible silhouette in camera framing.
                var ghosts=CharacterDirectorData.Ghosts(animation).ToArray();
                for(int i=0;i<bounds.Length;i++)foreach(var ghost in ghosts){var image=images[i];var source=SpriteSourceMetadata.Read(ghost.Layer["sprite"]!.ToString());var placement=AfterimageDefinition.Resolve(ghost.Layer,image.Width,image.Height,image.Width*ox,image.Height*oy);var b=source.Used;
                    var rect=new Rect2((float)(image.Width*ox*(1-placement.ScaleX)+placement.X+b.Position.X*(double)image.Width/source.Width*placement.ScaleX),(float)(image.Height*oy*(1-placement.ScaleY)+placement.Y+b.Position.Y*(double)image.Height/source.Height*placement.ScaleY),(float)(b.Size.X*(double)image.Width/source.Width*placement.ScaleX),(float)(b.Size.Y*(double)image.Height/source.Height*placement.ScaleY)).Intersection(new(0,0,image.Width,image.Height));
                    if(rect.HasArea()){var union=new Rect2(bounds[i].Position,bounds[i].Size).Merge(rect);bounds[i]=new(new((int)Math.Floor(union.Position.X),(int)Math.Floor(union.Position.Y)),new((int)Math.Ceiling(union.Size.X),(int)Math.Ceiling(union.Size.Y)));}
                }
                foreach(var timing in pair.Value){int first=Math.Clamp((int)EditorDuelCatalog.Number(timing,"start_frame",0),0,frames.Count-1),last=Math.Clamp((int)EditorDuelCatalog.Number(timing,"end_frame",frames.Count-1),first,frames.Count-1);float scale=sourceScale*(float)EditorDuelCatalog.Number(timing,"scale",1),dx=(float)EditorDuelCatalog.Number(timing,"offset_x",0),dy=(float)EditorDuelCatalog.Number(timing,"offset_y",0);
                    for(int i=first;i<=last;i++){var origin=CharacterAnimationProfile.Origin(animation,frames[i]);ox=(float)origin.X;oy=(float)origin.Y;var b=bounds[i];if(!b.HasArea())continue;
                        VisualBounds area;
                        if(stock){
                            area=new VisualBounds((b.Position.X-images[i].Width*ox)*scale+dx,(b.Position.Y-images[i].Height*oy)*scale+dy,(b.End.X-images[i].Width*ox)*scale+dx,(b.End.Y-images[i].Height*oy)*scale+dy);
                        }else{
                            float timingScale=(float)EditorDuelCatalog.Number(timing,"scale",1);
                            var (uScaleX,uScaleY)=CharacterAnimationProfile.FrameScale(frames[i]);
                            float uOffX=Math.Clamp((float)CharacterAnimationProfile.Number(frames[i],"offset_x",0.0),-300f,300f);
                            float uOffY=Math.Clamp((float)CharacterAnimationProfile.Number(frames[i],"offset_y",0.0),-300f,300f);
                            float mannequinScale=300f/Math.Max(1,b.Size.Y);
                            float fScaleX=mannequinScale*uScaleX*timingScale;
                            float fScaleY=mannequinScale*uScaleY*timingScale;
                            float w=b.Size.X*fScaleX;float h=b.Size.Y*fScaleY;
                            float footBottom=uOffY*timingScale;
                            area=new VisualBounds(-w*0.5f+dx+uOffX*timingScale,footBottom-h+dy,w*0.5f+dx+uOffX*timingScale,footBottom+dy);
                        }
                        if(stock&&pair.Key.StartsWith("angel_",StringComparison.Ordinal)){area=area.Offset(80,-95);summon=summon is null?area:Union(summon,area);}else body=body is null?area:Union(body,area);
                    }
                }
            }
        }
        var settings=CharacterBodySettings.Read(doc);settings.Validate();var completeArea=body??new VisualBounds(-100,-300,100,0);
        if(!settings.AutomaticFrame)completeArea=Union(completeArea,new(settings.FrameLeft,settings.FrameTop,settings.FrameLeft+settings.FrameWidth,settings.FrameTop+settings.FrameHeight));
        VisualBounds Transform(VisualBounds b)=>Scaled(b,settings.Factor).Offset((settings.OffsetX-settings.FootX)*settings.Factor,(settings.OffsetY-settings.FootY)*settings.Factor);
        var transformed=Union(Transform(completeArea),new VisualBounds(0,0,0,0));
        return new(transformed,summon is null?null:Transform(summon),CharacterShadowSettings.Read(doc),settings,CharacterThemeColor.Read(doc,actor),CharacterCutInSettings.Read(doc,actor));
    }
}
