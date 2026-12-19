using Godot;
public partial class CombatManagerView {
    private PanelContainer? sharedPreviewPanel;
    private SharedCombatPreview? sharedPreview;
    private void OpenSharedCombatPreview(bool dashOnly=false){
        if(sharedPreviewPanel is null || !IsInstanceValid(sharedPreviewPanel)){
            sharedPreviewPanel=new PanelContainer{Name="SharedCombatPreviewPanel"};
            sharedPreviewPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            sharedPreviewPanel.AddThemeStyleboxOverride("panel",GameApp.Box("#0b1018","#b29768"));
            AddChild(sharedPreviewPanel);
            sharedPreview=new SharedCombatPreview{
                Profile=Profile.Copy(),
                AllowOpponentSelection=LockedRoster is null,
                PlayerSkill=map.CoinChoices.GetValueOrDefault(Profile.Ally.Id).Skill,
                EnemySkill=map.CoinChoices.GetValueOrDefault(Profile.Enemy.Id).Skill
            };
            sharedPreviewPanel.AddChild(sharedPreview);
            sharedPreview.Closed+=()=>{
                Profile=sharedPreview.Profile.Copy();
                InvalidateSharedPreview();Build();Applied?.Invoke(Profile.Copy());
            };
        }
        sharedPreviewPanel.Show();
        if(dashOnly)sharedPreview!.DashOnly();else sharedPreview!.NextAction();
    }
    private void InvalidateSharedPreview(){
        if(sharedPreviewPanel is null)return;
        RemoveChild(sharedPreviewPanel);sharedPreviewPanel.QueueFree();sharedPreviewPanel=null;sharedPreview=null;
    }
}
