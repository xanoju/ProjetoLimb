namespace Threadbound.Presentation;

public sealed class CombatHudSettings {
    public float Scale {get;set;}=1;
    public float CardScale {get;set;}=1;
    public float CardSpacing {get;set;}=12;
    public float FontScale {get;set;}=1;
    public float PanelOpacity {get;set;}=.94f;
    public bool SecondaryVisible {get;set;}=true;
    public void Validate(){if(!(Scale is >=.7f and <=1.4f&&CardScale is >=.75f and <=1.35f&&CardSpacing is >=0 and <=40&&FontScale is >=.8f and <=1.4f&&PanelOpacity is >=.4f and <=1))throw new InvalidDataException("Configuração visual da HUD inválida.");}
}
