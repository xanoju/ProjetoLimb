using System.Text.Json.Nodes;
using Threadbound.Presentation;

public static class WorkspacePreferenceAssertions {
    public static void Run(Action<bool,string> need,string output){
        string folder=Path.Combine(output,"workspace-preferences");Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"layout.json");
        const string legacy="{\"Version\":1,\"PreviewFraction\":0.63,\"future_setting\":\"preserved\"}";
        File.WriteAllText(file,legacy);
        need(CharacterWorkspacePreferences.Load(file,"paladin").PreviewFraction==.63,"Legacy divider remains the default for existing characters");
        need(File.ReadAllText(file)==legacy,"Reading preferences never migrates or changes a file");
        var a=new CharacterWorkspacePreference{PreviewFraction=.61,TimelineZoom=4.2,PreviewZoom=1.7,PreviewRate=.5,Mirror=true,
            SkillId="skill_a",Coin=3,Face="destroyed",Frame=7,FrameId="frame_7",Sequence=2,FrameOffsetMs=31,
            TimelineX=120,TimelineY=25,DetailsY=30,InspectorY=40};
        CharacterWorkspacePreferences.Save(file,"paladin",a);
        var backup=Directory.GetFiles(folder,"*.before-v2-*.json");
        need(backup.Length==1&&File.ReadAllText(backup[0])==legacy,"Version 1 migration preserves an exact uniquely named backup");
        var root=JsonNode.Parse(File.ReadAllText(file))!;
        need(root["Version"]!.GetValue<int>()==2&&root["future_setting"]!.GetValue<string>()=="preserved","Migration retains unknown root fields and records format 2");
        var b=new CharacterWorkspacePreference{PreviewFraction=.38,TimelineZoom=.6,PreviewZoom=.8,SkillId="skill_b",Face="tails",Coin=1};
        CharacterWorkspacePreferences.Save(file,"knight",b);
        var loaded=CharacterWorkspacePreferences.Load(file,"paladin");
        need(loaded.PreviewFraction==.61&&loaded.TimelineZoom==4.2&&loaded.PreviewZoom==1.7&&loaded.PreviewRate==.5&&loaded.Mirror,"A second character does not overwrite the first character's viewport");
        need(loaded.SkillId=="skill_a"&&loaded.Coin==3&&loaded.Face=="destroyed"&&loaded.FrameId=="frame_7"&&loaded.Frame==7&&loaded.Sequence==2&&loaded.FrameOffsetMs==31,"Stable authoring selection survives save and reopen");
        need(loaded.TimelineX==120&&loaded.TimelineY==25&&loaded.DetailsY==30&&loaded.InspectorY==40,"All four scroll positions survive reopening");
        need(CharacterWorkspacePreferences.Load(file,"knight").PreviewFraction==.38&&CharacterWorkspacePreferences.Load(file,"unknown").PreviewFraction==.63,"Per-character layout and legacy fallback stay independent");
        string content=File.ReadAllText(file);var stamp=File.GetLastWriteTimeUtc(file);
        CharacterWorkspacePreferences.Save(file,"paladin",loaded);
        need(File.ReadAllText(file)==content&&File.GetLastWriteTimeUtc(file)==stamp&&Directory.GetFiles(folder,"*.before-v2-*.json").Length==1,"Saving unchanged preferences performs no write or additional migration");
        root=JsonNode.Parse(content)!;root["Characters"]!["paladin"]!["future_ui"]=42;File.WriteAllText(file,root.ToJsonString());
        loaded=CharacterWorkspacePreferences.Load(file,"paladin");loaded.Frame=8;CharacterWorkspacePreferences.Save(file,"paladin",loaded);
        need(JsonNode.Parse(File.ReadAllText(file))!["Characters"]!["paladin"]!["future_ui"]!.GetValue<int>()==42,"Unknown per-character fields survive editing supported properties");
        need(!Directory.GetFiles(folder,"*.tmp").Any(),"Atomic preference writes leave no temporary files");
        var invalid=new CharacterWorkspacePreference{PreviewFraction=double.NaN,TimelineZoom=999,PreviewZoom=-2,PreviewRate=double.PositiveInfinity,TimelineX=-4,Coin=0,Frame=-1,FrameOffsetMs=-8,Action="unknown",Face="unknown"}.Normalized();
        need(invalid.PreviewFraction==.5&&invalid.TimelineZoom==10&&invalid.PreviewZoom==.25&&invalid.PreviewRate==1&&invalid.TimelineX==0&&invalid.Coin==1&&invalid.Frame==0&&invalid.FrameOffsetMs==0&&invalid.Action=="coin"&&invalid.Face=="heads","Invalid UI preferences normalize without affecting character data");
        need(new CharacterWorkspacePreference{Action="combo",Face="destroyed"}.Normalized().Face=="heads","Post-Clash selection supports only real coin faces");
        string future=Path.Combine(folder,"future.json");const string futureData="{\"Version\":99,\"Characters\":{}}";File.WriteAllText(future,futureData);
        bool blocked=false;try{CharacterWorkspacePreferences.Save(future,"paladin",a);}catch(InvalidDataException){blocked=true;}
        need(blocked&&File.ReadAllText(future)==futureData,"Unsupported future versions are preserved instead of overwritten");
        string corrupt=Path.Combine(folder,"corrupt.json");File.WriteAllText(corrupt,"{broken");blocked=false;
        try{CharacterWorkspacePreferences.Save(corrupt,"paladin",a);}catch(System.Text.Json.JsonException){blocked=true;}
        need(blocked&&File.ReadAllText(corrupt)=="{broken","Corrupt preferences are reported and preserved");
    }
}
