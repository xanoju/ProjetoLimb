using System.Diagnostics;
using System.Text.Json;
using Threadbound.Presentation;

if(args.Length!=1)throw new ArgumentException("Passe um diretório novo de evidências.");
string output=Path.GetFullPath(args[0]);if(Directory.Exists(output))throw new IOException("Evidências existentes preservadas.");Directory.CreateDirectory(output);
int assertions=0;var checks=new List<string>();void Need(bool condition,string name){assertions++;if(!condition)throw new Exception(name);}
int w=31,h=27;byte[] source=new byte[w*h*4],mask=new byte[w*h];
for(int y=0;y<h;y++)for(int x=0;x<w;x++){int i=y*w+x;source[i*4]=255;source[i*4+1]=240;source[i*4+2]=220;source[i*4+3]=255;if(x>=9&&x<=21&&y>=7&&y<=23)mask[i]=255;}
byte[] before=(byte[])source.Clone(),beforeMask=(byte[])mask.Clone();
var identity=SpriteMaskRefinement.Apply(w,h,source,mask,new());
Need(identity.Mask.SequenceEqual(mask),"Identity preserves original mask exactly");
Need(source.SequenceEqual(before)&&mask.SequenceEqual(beforeMask),"Input RGB and baseline masks are immutable");
foreach(int radius in new[]{1,2,4,8})foreach(bool dilation in new[]{true,false}){
    var actual=SpriteMaskRefinement.Apply(w,h,source,mask,new(){Expand=dilation?radius:-radius});
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
        byte expected=dilation?(byte)0:(byte)255;
        for(int yy=y-radius;yy<=y+radius;yy++)for(int xx=x-radius;xx<=x+radius;xx++){
            byte value=xx<0||xx>=w||yy<0||yy>=h?(byte)0:mask[yy*w+xx];expected=dilation?Math.Max(expected,value):Math.Min(expected,value);
        }
        Need(actual.Mask[y*w+x]==expected,"Separable morphology matches independent 2D neighborhood oracle");
    }
}
checks.Add("positive_and_negative_pixel_morphology_matches_independent_oracle");
var outlined=SpriteMaskRefinement.Apply(w,h,source,mask,new(){Outline=3,OutlineR=200,OutlineG=10,OutlineB=30});
Need(outlined.Mask.SequenceEqual(mask),"External outline never changes cutout alpha");
int external=10*w+7;Need(outlined.Rgba[external*4+3]==255&&outlined.Rgba[external*4]==200&&outlined.Rgba[external*4+1]==10,"External outline receives its own color and alpha");
Need(outlined.Width==w&&outlined.Height==h&&outlined.Rgba.Length==source.Length,"No implicit crop or canvas resize");
var white=(byte[])source.Clone();for(int i=0;i<w*h;i++)white[i*4]=white[i*4+1]=white[i*4+2]=255;
var defringed=SpriteMaskRefinement.Apply(w,h,white,mask,new(){Defringe=1});int center=14*w+15;
Need(defringed.Rgba[center*4]==255&&defringed.Rgba[center*4+1]==255&&defringed.Rgba[center*4+2]==255,"Legitimate opaque white armor is preserved with halo cleanup enabled");
var haloSource=(byte[])white.Clone();for(int i=0;i<w*h;i++)if(mask[i]>0){haloSource[i*4]=180;haloSource[i*4+1]=30;haloSource[i*4+2]=25;}
var haloRemoved=SpriteMaskRefinement.Apply(w,h,haloSource,mask,new(){Expand=2,Defringe=1});
Need(haloRemoved.Rgba[(10*w+8)*4]==180&&haloRemoved.Rgba[(10*w+8)*4+1]==30,"Cleanup replaces a revealed white background fringe with nearby trusted foreground color");
var soft=SpriteMaskRefinement.Apply(w,h,source,mask,new(){Feather=1.5});
Need(soft.Mask.Any(a=>a>0&&a<255)&&soft.Mask[center]>230,"Feather creates a finite soft edge while preserving the interior");
var high=SpriteMaskRefinement.Apply(w,h,source,soft.Mask,new(){Threshold=100});Need(high.Mask.Count(a=>a>0)<soft.Mask.Count(a=>a>0),"Transparency threshold removes only configured low-alpha pixels");
byte[] islands=(byte[])mask.Clone();islands[2*w+2]=255;
var cleaned=SpriteMaskRefinement.Apply(w,h,source,islands,new(){MinimumComponent=3});Need(cleaned.Mask[2*w+2]==0&&cleaned.Mask[center]==255,"Explicit component cleanup removes a small residue and preserves the main body");
int sword=4*w+15;byte[] swordMask=(byte[])mask.Clone();for(int y=4;y<8;y++)swordMask[y*w+15]=255;
var unchangedSword=SpriteMaskRefinement.Apply(w,h,source,swordMask,new());Need(unchangedSword.Mask[sword]==255,"Default refinement preserves a one-pixel sword tip");
var protectedSword=SpriteMaskRefinement.Apply(w,h,source,swordMask,new(){Expand=-2},new Dictionary<int,byte>{{sword,255}});
Need(protectedSword.Mask[sword]==255,"Localized protection is applied after global erosion");
var erased=SpriteMaskRefinement.Apply(w,h,source,mask,new(),new Dictionary<int,byte>{{center,0}});Need(erased.Mask[center]==0&&mask[center]==255,"Local erase is reversible from immutable original mask");
byte[] transparent=(byte[])source.Clone();for(int i=0;i<w*h;i++)transparent[i*4+3]=mask[i];
var expandedPng=SpriteMaskRefinement.Apply(w,h,transparent,mask,new(){Expand=2});Need(expandedPng.Mask[10*w+8]==255,"PNG alpha can expand beyond original silhouette");
Need(expandedPng.Rgba[10*w*4+8*4]>0,"New transparent-edge pixels inherit nearby foreground color");
var alphaIdentity=SpriteMaskRefinement.Apply(w,h,transparent,mask,new());Need(alphaIdentity.Rgba.SequenceEqual(transparent),"Transparent PNG is an exact no-op when no edits are configured");
var glow=(byte[])mask.Clone();glow[6*w+12]=128;var translucent=(byte[])source.Clone();translucent[(6*w+12)*4+3]=128;
Need(SpriteMaskRefinement.Apply(w,h,translucent,glow,new()).Mask[6*w+12]==128,"A luminous semi-transparent pixel is not multiplied twice");
bool rejected=false;try{SpriteMaskRefinement.Apply(w,h,source,new byte[3],new());}catch(ArgumentException){rejected=true;}Need(rejected,"Mismatched dimensions are refused");
rejected=false;try{SpriteMaskRefinement.Apply(w,h,source,mask,new(){Feather=double.NaN});}catch(ArgumentException){rejected=true;}Need(rejected,"Invalid non-finite parameters are refused");
using(var ct=new CancellationTokenSource()){ct.Cancel();bool stopped=false;try{SpriteMaskRefinement.Apply(w,h,source,mask,new(){Feather=12},cancel:ct.Token);}catch(OperationCanceledException){stopped=true;}Need(stopped,"Cancellation is observed without a server call");}
checks.Add("white_armor_sword_glow_existing_alpha_local_restore_outline_independence");
int n=512;byte[] bigSource=new byte[n*n*4],bigMask=new byte[n*n];for(int y=0;y<n;y++)for(int x=0;x<n;x++){int i=y*n+x;bigSource[i*4]=200;bigSource[i*4+1]=180;bigSource[i*4+2]=100;bigSource[i*4+3]=255;if(x>100&&x<400&&y>20&&y<490)bigMask[i]=255;}
var times=new List<double>();for(int i=0;i<6;i++){var timer=Stopwatch.StartNew();var r=SpriteMaskRefinement.Apply(n,n,bigSource,bigMask,new(){Expand=3,Feather=1,Outline=2});timer.Stop();if(i>0)times.Add(timer.Elapsed.TotalMilliseconds);Need(r.Width==512&&r.Height==512,"Batch refinements preserve fixed frame dimensions");}
File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new{passed=true,assertions,checks,refinement_512x512_ms=new{samples=times,mean=times.Average(),min=times.Min(),max=times.Max()}},new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine($"SPRITE_ENGINE_MASK_TESTS_PASS {assertions} assertions · {times.Average():0.00} ms mean · {output}");
