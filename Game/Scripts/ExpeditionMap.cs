using Godot;
using Threadbound.Core;

public partial class ExpeditionMap : Control {
    public Database Data=null!;
    public CampaignState Campaign=null!;
    public override void _Ready(){CustomMinimumSize=new Vector2(0,142);Resized+=QueueRedraw;}
    public override void _Draw(){if(Data is null||Campaign is null)return;IAPunkTheme.DrawFrame(this,IAPunkTile.Tool,new Rect2(Vector2.Zero,Size),.98f);var depth=new Dictionary<string,int>{{"gate",0}};var queue=new Queue<string>();queue.Enqueue("gate");while(queue.Count>0){var id=queue.Dequeue();foreach(var next in Data.Nodes.First(n=>n.Id==id).Next)if(!depth.ContainsKey(next)){depth[next]=depth[id]+1;queue.Enqueue(next);}}int max=depth.Values.Max();var positions=new Dictionary<string,Vector2>();foreach(var group in Data.Nodes.Where(n=>depth.ContainsKey(n.Id)).GroupBy(n=>depth[n.Id])){var nodes=group.ToArray();for(int i=0;i<nodes.Length;i++)positions[nodes[i].Id]=new Vector2(46+(Size.X-92)*group.Key/Math.Max(1,max),nodes.Length==1?65:34+i*62);}
        foreach(var n in Data.Nodes)foreach(var next in n.Next)if(positions.ContainsKey(n.Id)&&positions.ContainsKey(next))DrawLine(positions[n.Id],positions[next],IAPunkTheme.Steel,2,true);
        foreach(var n in Data.Nodes){if(!positions.TryGetValue(n.Id,out var p))continue;bool current=n.Id==Campaign.CurrentNode,done=Campaign.Visited.Contains(n.Id);var color=current?IAPunkTheme.Amber:done?IAPunkTheme.Cyan:IAPunkTheme.Muted;DrawCircle(p,current?12:8,color);if(current)DrawArc(p,17,0,Mathf.Tau,40,color,1,true);string label=n.Name.Contains('/')?n.Name.Split('/')[1].Trim():n.Name;if(label.Length>15)label=label[..14]+"…";DrawString(IAPunkTheme.Body,p+new Vector2(-47,29),label,HorizontalAlignment.Center,94,11,color);}
    }
}
