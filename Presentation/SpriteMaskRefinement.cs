namespace Threadbound.Presentation;

/// <summary>Pure local pixel operations. Never changes canvas, pivots, files or inference.</summary>
public sealed record SpriteMaskParameters {
    public int Expand {get;init;}
    public double Feather {get;init;}
    public int Threshold {get;init;}
    public int MinimumComponent {get;init;}
    public double Defringe {get;init;}
    public int Outline {get;init;}
    public byte OutlineR {get;init;}=20;
    public byte OutlineG {get;init;}=16;
    public byte OutlineB {get;init;}=20;
    public byte OutlineA {get;init;}=255;
    public byte BackgroundR {get;init;}=255;
    public byte BackgroundG {get;init;}=255;
    public byte BackgroundB {get;init;}=255;
    public void Validate(){
        if(Expand is < -64 or >64||!double.IsFinite(Feather)||Feather is <0 or >32||Threshold is <0 or >254||MinimumComponent is <0 or >100000||!double.IsFinite(Defringe)||Defringe is <0 or >1||Outline is <0 or >64)throw new ArgumentException("Parâmetros de borda fora do intervalo suportado.");
    }
}
public sealed record SpriteMaskPixels(int Width,int Height,byte[] Mask,byte[] Rgba);

public static class SpriteMaskRefinement {
    private static byte Byte(float value)=>(byte)Math.Clamp((int)Math.Round(value*255),0,255);
    public static SpriteMaskPixels Apply(int width,int height,byte[] source,byte[] baseline,SpriteMaskParameters p,IReadOnlyDictionary<int,byte>? corrections=null,CancellationToken cancel=default){
        p.Validate();int count=checked(width*height);
        if(width<=0||height<=0||source.Length!=checked(count*4)||baseline.Length!=count)throw new ArgumentException("Máscara e RGBA devem ter as mesmas dimensões e canvas.");
        cancel.ThrowIfCancellationRequested();var mask=new float[count];for(int i=0;i<count;i++)mask[i]=Math.Min(baseline[i],source[i*4+3])/255f;
        if(p.Expand!=0)mask=Morph(mask,width,height,Math.Abs(p.Expand),p.Expand>0,cancel);
        if(p.Feather>0){int radius=Math.Max(1,(int)Math.Ceiling(p.Feather));for(int i=0;i<3;i++)mask=Blur(mask,width,height,radius,cancel);}
        float threshold=p.Threshold/255f;
        if(p.Threshold>0)for(int i=0;i<count;i++)mask[i]=Math.Clamp((mask[i]-threshold)/(1-threshold),0,1);
        if(p.MinimumComponent>0)RemoveSmall(mask,width,height,p.MinimumComponent,cancel);
        // Local restore/erase follows global operations, so a protected sword tip
        // is not immediately removed by the erosion it was meant to correct.
        if(corrections is not null)foreach(var (index,alpha) in corrections){if(index<0||index>=count)throw new ArgumentException("Correção local fora do canvas.");mask[index]=alpha/255f;}
        var rgb=(byte[])source.Clone();
        ExtendTransparentColors(rgb,source,mask,width,height,cancel);
        if(p.Defringe>0)Defringe(rgb,source,mask,baseline,width,height,p,corrections,cancel);
        var outline=p.Outline>0?Morph(mask,width,height,p.Outline,true,cancel):null;
        var cutout=new byte[count];
        for(int i=0;i<count;i++){
            if((i&65535)==0)cancel.ThrowIfCancellationRequested();
            float a=mask[i],back=outline is null?0:outline[i]*(p.OutlineA/255f)*(1-a),combined=a+back;
            cutout[i]=Byte(a);
            if(combined>0&&back>0){rgb[i*4]=Byte((rgb[i*4]/255f*a+p.OutlineR/255f*back)/combined);rgb[i*4+1]=Byte((rgb[i*4+1]/255f*a+p.OutlineG/255f*back)/combined);rgb[i*4+2]=Byte((rgb[i*4+2]/255f*a+p.OutlineB/255f*back)/combined);}
            rgb[i*4+3]=Byte(combined);
        }
        return new(width,height,cutout,rgb);
    }
    private static void ExtendTransparentColors(byte[] rgb,byte[] source,float[] mask,int w,int h,CancellationToken cancel){
        if(!Enumerable.Range(0,mask.Length).Any(i=>mask[i]>0&&source[i*4+3]==0))return;
        var nearest=Enumerable.Repeat(-1,mask.Length).ToArray();var queue=new Queue<int>();
        for(int i=0;i<nearest.Length;i++)if(source[i*4+3]>0){nearest[i]=i;queue.Enqueue(i);}
        while(queue.Count>0){int n=queue.Dequeue();if((n&65535)==0)cancel.ThrowIfCancellationRequested();int x=n%w,y=n/w;
            void Add(int p){if(nearest[p]<0){nearest[p]=nearest[n];queue.Enqueue(p);}}
            if(x>0)Add(n-1);if(x+1<w)Add(n+1);if(y>0)Add(n-w);if(y+1<h)Add(n+w);
        }
        for(int i=0;i<nearest.Length;i++)if(mask[i]>0&&source[i*4+3]==0&&nearest[i]>=0)for(int c=0;c<3;c++)rgb[i*4+c]=source[nearest[i]*4+c];
    }
    private static float[] Morph(float[] values,int w,int h,int radius,bool dilate,CancellationToken cancel){
        var horizontal=new float[values.Length];var output=new float[values.Length];
        // Sliding monotonic queue: work is linear in pixels, independent of radius.
        void Pass(float[] from,float[] to,int lines,int length,bool vertical){
            int[] queue=new int[length+radius*2+2];
            for(int line=0;line<lines;line++){
                cancel.ThrowIfCancellationRequested();int head=0,tail=0;
                float Value(int n)=>n<0||n>=length?0:from[vertical?n*w+line:line*w+n];
                for(int n=-radius;n<length+radius;n++){
                    float value=Value(n);
                    while(tail>head&&(dilate?Value(queue[tail-1])<=value:Value(queue[tail-1])>=value))tail--;
                    queue[tail++]=n;int start=n-radius*2;
                    while(tail>head&&queue[head]<start)head++;
                    int target=n-radius;if(target>=0&&target<length)to[vertical?target*w+line:line*w+target]=Value(queue[head]);
                }
            }
        }
        Pass(values,horizontal,h,w,false);Pass(horizontal,output,w,h,true);return output;
    }
    private static float[] Blur(float[] input,int w,int h,int radius,CancellationToken cancel){
        var middle=new float[input.Length];var result=new float[input.Length];
        for(int y=0;y<h;y++){cancel.ThrowIfCancellationRequested();float sum=0;for(int x=-radius;x<=radius;x++)sum+=input[y*w+Math.Clamp(x,0,w-1)];
            for(int x=0;x<w;x++){middle[y*w+x]=sum/(radius*2+1);sum-=input[y*w+Math.Clamp(x-radius,0,w-1)];sum+=input[y*w+Math.Clamp(x+radius+1,0,w-1)];}}
        for(int x=0;x<w;x++){cancel.ThrowIfCancellationRequested();float sum=0;for(int y=-radius;y<=radius;y++)sum+=middle[Math.Clamp(y,0,h-1)*w+x];
            for(int y=0;y<h;y++){result[y*w+x]=sum/(radius*2+1);sum-=middle[Math.Clamp(y-radius,0,h-1)*w+x];sum+=middle[Math.Clamp(y+radius+1,0,h-1)*w+x];}}
        return result;
    }
    private static void RemoveSmall(float[] mask,int w,int h,int minimum,CancellationToken cancel){
        var visited=new bool[mask.Length];var queue=new Queue<int>();var component=new List<int>();
        for(int i=0;i<mask.Length;i++){
            if((i&65535)==0)cancel.ThrowIfCancellationRequested();if(visited[i]||mask[i]<=.01f)continue;
            component.Clear();queue.Enqueue(i);visited[i]=true;
            while(queue.Count>0){int n=queue.Dequeue();if((component.Count&4095)==0)cancel.ThrowIfCancellationRequested();component.Add(n);int x=n%w,y=n/w;
                for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){int xx=x+dx,yy=y+dy;if(xx<0||xx>=w||yy<0||yy>=h)continue;int next=yy*w+xx;if(!visited[next]&&mask[next]>.01f){visited[next]=true;queue.Enqueue(next);}}}
            if(component.Count<minimum)foreach(int n in component)mask[n]=0;
        }
    }
    private static void Defringe(byte[] output,byte[] source,float[] mask,byte[] baseline,int w,int h,SpriteMaskParameters p,IReadOnlyDictionary<int,byte>? corrections,CancellationToken cancel){
        for(int y=0;y<h;y++){cancel.ThrowIfCancellationRequested();for(int x=0;x<w;x++){
            int n=y*w+x;if(mask[n]<=.01f||baseline[n]>=250||source[n*4+3]<255||corrections?.ContainsKey(n)==true)continue;int offset=n*4;
            int dr=source[offset]-p.BackgroundR,dg=source[offset+1]-p.BackgroundG,db=source[offset+2]-p.BackgroundB;
            if(dr*dr+dg*dg+db*db>80*80)continue;
            int nearest=-1,distance=100;
            for(int dy=-3;dy<=3;dy++)for(int dx=-3;dx<=3;dx++){int xx=x+dx,yy=y+dy,d=dx*dx+dy*dy;if(xx<0||xx>=w||yy<0||yy>=h||d>=distance)continue;int i=yy*w+xx;if(mask[i]>=.98f&&baseline[i]>=250){nearest=i;distance=d;}}
            if(nearest<0)continue;float strength=(float)p.Defringe*(1-baseline[n]/255f);for(int c=0;c<3;c++)output[offset+c]=(byte)Math.Round(source[offset+c]*(1-strength)+source[nearest*4+c]*strength);
        }}
    }
}
