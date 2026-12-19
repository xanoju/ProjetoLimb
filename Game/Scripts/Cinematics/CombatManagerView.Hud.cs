using Godot;

public partial class CombatManagerView {
    private void BuildHudControls(VBoxContainer panel){
        Label(panel,"HUD · identidade visual Threadbound",18);
        Number(panel,"Escala geral da HUD",()=>Profile.Hud.Scale,v=>Profile.Hud.Scale=v,.7f,1.4f,.05f);
        Number(panel,"Tamanho dos cards",()=>Profile.Hud.CardScale,v=>Profile.Hud.CardScale=v,.75f,1.35f,.05f);
        Number(panel,"Espaçamento dos cards",()=>Profile.Hud.CardSpacing,v=>Profile.Hud.CardSpacing=v,0,40,1);
        Number(panel,"Tamanho das fontes",()=>Profile.Hud.FontScale,v=>Profile.Hud.FontScale=v,.8f,1.4f,.05f);
        Number(panel,"Opacidade dos painéis",()=>Profile.Hud.PanelOpacity,v=>Profile.Hud.PanelOpacity=v,.4f,1,.01f);
        Toggle(panel,"Mostrar informações secundárias",()=>Profile.Hud.SecondaryVisible,v=>Profile.Hud.SecondaryVisible=v);
        Label(panel,"As alterações são aplicadas ao duelo entre rodadas e salvas nos mesmos presets. A câmera amplia o cenário; a HUD mantém sua escala própria. Descrições completas continuam nos tooltips quando o card está compacto.",13);
    }
}
