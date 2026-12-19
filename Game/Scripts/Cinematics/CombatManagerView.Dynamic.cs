using Godot;

public partial class CombatManagerView {
    private void BuildDynamicCameraControls(VBoxContainer camera){
        Label(camera,"CÂMERA DINÂMICA · acompanha os dois alvos continuamente",17);
        Toggle(camera,"Ativar câmera dinâmica",()=>Profile.DynamicCamera.Enabled,v=>Profile.DynamicCamera.Enabled=v);
        Number(camera,"Zoom mínimo",()=>Profile.DynamicCamera.MinZoom,v=>Profile.DynamicCamera.MinZoom=v,.1f,3,.05f);
        Number(camera,"Zoom máximo",()=>Profile.DynamicCamera.MaxZoom,v=>Profile.DynamicCamera.MaxZoom=v,.1f,4,.05f);
        Number(camera,"Velocidade de aproximação",()=>Profile.DynamicCamera.ApproachSpeed,v=>Profile.DynamicCamera.ApproachSpeed=v,.1f,60,.1f);
        Number(camera,"Velocidade de afastamento",()=>Profile.DynamicCamera.RetreatSpeed,v=>Profile.DynamicCamera.RetreatSpeed=v,.1f,100,.1f);
        Number(camera,"Suavização da posição",()=>Profile.DynamicCamera.PositionSmoothing,v=>Profile.DynamicCamera.PositionSmoothing=v,.1f,60,.1f);
        Number(camera,"Suavização do zoom",()=>Profile.DynamicCamera.ZoomSmoothing,v=>Profile.DynamicCamera.ZoomSmoothing=v,.1f,60,.1f);
        Number(camera,"Tempo de resposta (s)",()=>Profile.DynamicCamera.ResponseSeconds,v=>Profile.DynamicCamera.ResponseSeconds=v,.01f,3,.01f);
        Number(camera,"Tolerância do zoom",()=>Profile.DynamicCamera.ZoomTolerance,v=>Profile.DynamicCamera.ZoomTolerance=v,0,.15f,.001f);
        Number(camera,"Margem horizontal dinâmica",()=>Profile.DynamicCamera.MarginX,v=>Profile.DynamicCamera.MarginX=v,0,300,1);
        Number(camera,"Margem vertical dinâmica",()=>Profile.DynamicCamera.MarginY,v=>Profile.DynamicCamera.MarginY=v,0,150,1);
        Label(camera,"As áreas são preparadas no carregamento. O zoom não segue a silhueta de cada frame. A segurança pode acelerar um afastamento brusco.",13);
    }
    private void BuildShadowControls(VBoxContainer effects){
        Label(effects,"SOMBRAS",17);Toggle(effects,"Ativar sombras dos combatentes",()=>Profile.Shadows.Enabled,v=>Profile.Shadows.Enabled=v);
        Number(effects,"Opacidade padrão",()=>Profile.Shadows.Opacity,v=>Profile.Shadows.Opacity=v,0,1,.01f);
        Number(effects,"Escala padrão das sombras",()=>Profile.Shadows.Scale,v=>Profile.Shadows.Scale=v,.1f,4,.05f);
        Number(effects,"Offset vertical das sombras",()=>Profile.Shadows.OffsetY,v=>Profile.Shadows.OffsetY=v,-200,200,1);
        Label(effects,"Largura, altura, offsets e opacidade individual: botão SOMBRAS no Character Editor.",13);
        Label(effects,"MOLDURAS E EFEITOS",17);
    }
    private void TickTrackingPreview(float delta){
        demoTime+=delta;float t=demoTime;
        preview.Tick(delta,t<7.2f,t>=1&&t<7.2f,.2f);
        float Ramp(float a,float b)=>Math.Clamp((t-a)/(b-a),0,1);
        map.ProbeEnemy=new(950*(Ramp(2.1f,2.4f)-Ramp(3.4f,4.1f)),0);
        map.ProbePlayer=new(0,-380*(Ramp(4.4f,4.7f)-Ramp(5.6f,6.2f)));
        map.PreviewSeconds=t;map.QueueRedraw();
        status.Text=t<1?"A · Afastados":t<2.1?"B · Dash e zoom":t<3.4?"C · Arremesso horizontal":t<4.4?"D · Reaproximação":t<6.2?"E/F · Salto: câmera acompanha; sombra fica no chão":"Retorno à arena";
        if(t>7.2f+Profile.ReturnSeconds+.5f){demoTime=-1;map.Playing=false;map.ProbePlayer=map.ProbeEnemy=Vector2.Zero;map.ResetTracking();}
    }
}
