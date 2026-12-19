using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

public static class VideoSpriteBackend {
    public static async Task<JsonObject> Run(string projectRoot,JsonObject request,Action<string>? progress=null,CancellationToken cancellation=default,Action<JsonObject>? details=null) {
        string? operation=request["op"]?.ToString();
        bool sam=operation=="pose-rig-sam",inpaint=operation=="pose-rig-inpaint";
        using var poseWorker=sam||inpaint?AcquirePoseWorker(projectRoot):null;
        cancellation.ThrowIfCancellationRequested();
        string jobs=Path.Combine(projectRoot,"PrivateReview","VideoSpriteJobs");Directory.CreateDirectory(jobs);
        string id=DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffffZ")+"-"+Guid.NewGuid().ToString("N")[..8];
        string file=Path.Combine(jobs,id+".request.json");File.WriteAllText(file,request.ToJsonString(CharacterLibrary.Pretty));
        string python=Environment.GetEnvironmentVariable("VSS_PYTHON")??"python";
        bool sam31=sam&&request["provider"]?.ToString()=="sam31";
        if(sam31||inpaint) {
            const string desktop="C:/Users/User/AppData/Local/Comfy-Desktop/ComfyUI-Installs/ComfyUI (1)/ComfyUI";
            string prefix=inpaint?"VSS_POSE_FLUX":"VSS_POSE_SAM31";
            string comfyRoot=Environment.GetEnvironmentVariable(prefix+"_COMFY_ROOT")??desktop;
            string runtime=Path.Combine(comfyRoot,".venv","Scripts","python.exe");
            python=Environment.GetEnvironmentVariable(prefix+"_PYTHON")??(File.Exists(runtime)?runtime:python);
        }else if(sam) {
            const string portable="D:/ComfyUI-Easy-Install-Windows/ComfyUI-Easy-Install/python_embeded/python.exe";
            python=Environment.GetEnvironmentVariable("VSS_POSE_SAM_PYTHON")??(File.Exists(portable)?portable:python);
        }
        var start=new ProcessStartInfo(python){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=projectRoot,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        start.ArgumentList.Add("-B");
        string script=inpaint?"pose_inpaint.py":sam31?"pose_sam31.py":sam?"pose_sam.py":"studio.py";
        start.ArgumentList.Add(Path.Combine(projectRoot,"Tools","VideoSpriteStudio",script));start.ArgumentList.Add(file);start.Environment["PYTHONUTF8"]="1";
        using var process=new Process{StartInfo=start};var errors=new StringBuilder();
        process.ErrorDataReceived+=(_,e)=>{if(e.Data is{} text){lock(errors)errors.AppendLine(text);try{var p=JsonNode.Parse(text);if(p?["stage"] is not null){progress?.Invoke($"{p["stage"]} · {p["done"]}/{p["total"]}");if(p is JsonObject data)details?.Invoke(data);}}catch{ }}};
        process.Start();process.BeginErrorReadLine();var outputTask=process.StandardOutput.ReadToEndAsync();
        using var registration=cancellation.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch{ }});
        string output;
        try{await process.WaitForExitAsync(cancellation);output=await outputTask;process.WaitForExit();}
        catch(OperationCanceledException){
            // This is our own short-lived helper, never the existing ComfyUI process.
            if(poseWorker is not null) { await process.WaitForExitAsync(); process.WaitForExit(); }
            else { try{await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));}catch{ } }
            output=outputTask.IsCompletedSuccessfully?outputTask.Result:"";
            File.WriteAllText(Path.Combine(jobs,id+".cancelled.response.json"),output);lock(errors)File.WriteAllText(Path.Combine(jobs,id+".stderr.log"),errors.ToString());throw;
        }
        File.WriteAllText(Path.Combine(jobs,id+".response.json"),output);lock(errors)File.WriteAllText(Path.Combine(jobs,id+".stderr.log"),errors.ToString());
        var result=JsonNode.Parse(output)?.AsObject()??throw new InvalidDataException("Resposta inválida do processamento local.");
        if(process.ExitCode!=0||result["ok"]?.GetValue<bool>()!=true)throw new InvalidDataException(result["error"]?.GetValue<string>()??errors.ToString());
        return result;
    }

    private static FileStream AcquirePoseWorker(string projectRoot)
    {
        string folder=Path.Combine(projectRoot,"PrivateReview","PoseRigStudio");
        Directory.CreateDirectory(folder);
        try { return new FileStream(Path.Combine(folder,"local-ai.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); }
        catch(IOException e) when((e.HResult & 0xffff) is 32 or 33)
        {
            throw new InvalidOperationException("O SAM ou o FLUX já está em uso no Studio. Aguarde a tarefa atual terminar ou cancele-a.",e);
        }
    }
}
