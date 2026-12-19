using System.Text.Json;

namespace Threadbound.Presentation;

public sealed record DuelPlaybackPreferences(int Version=1,int SpeedLevel=3,bool PauseBeforeStrike=false){
    private void Validate(){if(Version!=1||SpeedLevel is <1 or >5)throw new InvalidDataException("Preferências de reprodução inválidas.");}
    public static DuelPlaybackPreferences Load(string path){
        if(!File.Exists(path))return new();
        var data=JsonSerializer.Deserialize<DuelPlaybackPreferences>(File.ReadAllText(path))??throw new InvalidDataException("Preferências vazias.");
        data.Validate();return data;
    }
    public void Save(string path){
        Validate();Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,JsonSerializer.Serialize(this));File.Move(temp,path,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
