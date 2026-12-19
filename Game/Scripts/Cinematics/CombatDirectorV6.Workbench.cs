using Godot;

public partial class CombatDirectorV6
{
    private AuthoringWorkbench directorWorkbench=null!;
    private Control? directorLibraryPanel,directorInspectorPanel,directorTimelinePanel;
    private Control CreateDirectorWorkbench()
    {
        Theme=StudioWorkbenchUi.Theme();Theme.DefaultFontSize=18;
        directorWorkbench=new AuthoringWorkbench{Name="CombatDirectorWorkbench"};AddChild(directorWorkbench);IAPunkWorkshopTheme.Backdrop(directorWorkbench);return directorWorkbench;
    }
    private void DirectorWorkspaceNavigation(Node parent)
    {
        var nav=new HFlowContainer{Name="CDWorkspaceNavigation"};parent.AddChild(nav);
        ToolButton(nav,"Editar personagens e animações","Abrir o Editor de Personagens para editar sprites, frames e contatos.",()=>EditCharacterRequested?.Invoke(S(Doc(selectedActor),"id")),"CDEditCharacters");
        ToolButton(nav,"Biblioteca","Recolher ou mostrar a coluna de seleção.",()=>{if(IsInstanceValid(directorLibraryPanel))directorLibraryPanel!.Visible=!directorLibraryPanel.Visible;},"CDToggleLibrary");
        ToolButton(nav,"Propriedades","Recolher ou mostrar o inspetor contextual.",()=>{if(IsInstanceValid(directorInspectorPanel))directorInspectorPanel!.Visible=!directorInspectorPanel.Visible;},"CDToggleProperties");
        ToolButton(nav,"Timeline","Mostrar ou recolher a linha do tempo sem interromper a prévia.",()=>{if(IsInstanceValid(directorTimelinePanel))directorTimelinePanel!.Visible=!directorTimelinePanel.Visible;},"CDToggleTimeline");
    }
    private void PolishDirectorUi(){if(IsInstanceValid(directorWorkbench))AuthoringUiStyle.Apply(directorWorkbench);}
    private void OrganizeCharacterInspector()
    {
        if(selectedGhost.Length>0||selectedFrameEvent.Length>0||characterInspector.GetChildCount()==0)return;
        // Move the existing native controls; their callbacks and document fields remain the same.
        var controls=characterInspector.GetChildren().OfType<Control>().ToArray();VBoxContainer? group=null;
        foreach(var control in controls)
        {
            if(control is Godot.Label {Text:"CONTATOS EM PIXELS DO PNG"})
            {
                group=DirectorFold(characterInspector,"Marcadores de contato",false,"character_contacts");
                characterInspector.MoveChild(group.GetParent(),control.GetIndex());
            }
            if(control is CheckBox {Name:var name}&&name=="CDLoop")
            {
                group=DirectorFold(characterInspector,"Reprodução e exibição",false,"character_display");
                characterInspector.MoveChild(group.GetParent(),control.GetIndex());
            }
            if(group is not null)control.Reparent(group,false);
        }
    }
    private VBoxContainer DirectorFold(Node parent,string title,bool open,string key)
    {
        bool expanded=expandedSections.GetValueOrDefault(key,open);
        var holder=new VBoxContainer();parent.AddChild(holder);
        var toggle=new Button{Name="CDGroup_"+key,Text=(expanded?"▾  ":"▸  ")+title,ToggleMode=true,ButtonPressed=expanded,Alignment=HorizontalAlignment.Left,CustomMinimumSize=new(0,44)};
        IAPunkWorkshopTheme.StyleAccordion(toggle);
        holder.AddChild(toggle);
        var body=new VBoxContainer{Visible=expanded};holder.AddChild(body);
        toggle.Toggled+=value=>{if(!value&&GetViewport().GuiGetFocusOwner() is Control focus&&body.IsAncestorOf(focus))toggle.GrabFocus();body.Visible=value;expandedSections[key]=value;toggle.Text=(value?"▾  ":"▸  ")+title;};return body;
    }
}
