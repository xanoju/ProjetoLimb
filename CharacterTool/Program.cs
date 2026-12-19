using System.Text.Json.Nodes;
try {
 if(args.Length<3) throw new ArgumentException("Uso: CharacterTool <game-root> <list|get|validate|put|delete|demo> <id|arquivo>");
 string game=Path.GetFullPath(args[0]), root=Path.Combine(game,"CharacterLibrary"), cmd=args[1], arg=args[2];
 switch(cmd) {
 case "validate-duel": var bindings=DuelVisualLibrary.Load(game);Console.WriteLine("VALID DUEL: "+bindings.Count+" visual bindings");break;
 case "attach-animation":
 case "attach-coin":
     var document=CharacterLibrary.Read(root,arg);
     string target, manifest;
     if(cmd=="attach-animation") { if(args.Length!=5)throw new ArgumentException("attach-animation <character-id> <animation-id> <manifest>");target=args[3];manifest=args[4]; }
     else {if(args.Length!=7)throw new ArgumentException("attach-coin <character-id> <skill-id> <coin-index-0> <heads|tails|victory|defeat> <manifest>");target=CharacterAnimationImport.CoinAnimation(document,args[3],int.Parse(args[4]),args[5]);manifest=args[6];}
     CharacterAnimationImport.Apply(document,target,manifest,game);
     var issues=CharacterLibrary.Validate(document,game);if(issues.Count>0)throw new InvalidDataException(string.Join("\n",issues));
     string oldPath=CharacterLibrary.PathFor(root,arg),backup=Path.Combine(root,".history");Directory.CreateDirectory(backup);
     File.Copy(oldPath,Path.Combine(backup,arg+"-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffffZ")+".json"),false);
     CharacterLibrary.Save(root,game,document);Console.WriteLine("ATTACHED "+target);break;
 case "list": Directory.CreateDirectory(root); foreach(var f in Directory.GetFiles(root,"*.json")) Console.WriteLine(Path.GetFileNameWithoutExtension(f)); break;
 case "import-png":
     if(!File.Exists(arg) || !string.Equals(Path.GetExtension(arg),".png",StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Arquivo PNG inválido.");
     using(var stream=File.OpenRead(arg)) { byte[] signature=new byte[8]; if(stream.Read(signature)!=8 || !signature.SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})) throw new InvalidDataException("Assinatura PNG inválida."); }
     string assetRoot=Path.Combine(root,"assets"); Directory.CreateDirectory(assetRoot); string name=Guid.NewGuid().ToString("N")+".png"; File.Copy(arg,Path.Combine(assetRoot,name),false); Console.WriteLine("res://CharacterLibrary/assets/"+name); break;
 case "get": Console.WriteLine(CharacterLibrary.Read(root,arg).ToJsonString(CharacterLibrary.Pretty)); break;
 case "validate": var errors=CharacterLibrary.Validate(JsonNode.Parse(File.ReadAllText(arg))!.AsObject(),game); if(errors.Count>0) throw new InvalidDataException(string.Join("\n",errors)); Console.WriteLine("VALID"); break;
 case "put":
     var replacement=JsonNode.Parse(File.ReadAllText(arg))!.AsObject();
     var problems=CharacterLibrary.Validate(replacement,game);if(problems.Count>0)throw new InvalidDataException(string.Join("\n",problems));
     Archive(root,replacement["id"]!.GetValue<string>());
     CharacterLibrary.Save(root,game,replacement);Console.WriteLine("SAVED");break;
 case "demo": CharacterLibrary.Save(root,game,CharacterLibrary.Demo(arg),false); Console.WriteLine("CREATED"); break;
 case "delete": Archive(root,arg);File.Delete(CharacterLibrary.PathFor(root,arg));Console.WriteLine("DELETED · original preservado em .history");break;
 default: throw new ArgumentException("Comando desconhecido."); }
} catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; } return 0;

static void Archive(string root,string id){
 string path=CharacterLibrary.PathFor(root,id);if(!File.Exists(path))return;
 string history=Path.Combine(root,".history");Directory.CreateDirectory(history);
 File.Copy(path,Path.Combine(history,id+"-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff")+"-"+Guid.NewGuid().ToString("N")+".json"),false);
}
