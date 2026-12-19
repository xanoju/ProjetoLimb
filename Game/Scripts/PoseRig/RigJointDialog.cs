using Godot;

namespace Threadbound.PoseRig;

internal sealed partial class RigJointDialog : Window
{
    private RigJointCandidate[] candidates = [];
    private readonly HashSet<string> approved = [];
    private ItemList parts = null!;
    private Button review = null!, save = null!, sam = null!, close = null!;
    private Label detail = null!;
    private bool saving;
    private Action<RigJointCandidate> openReview = null!;
    private PanelContainer? inlinePanel;
    private Action? inlineClosed;
    internal Node UiRoot => inlinePanel is null ? this : inlinePanel;

    internal void Open(RigJointCandidate[] items, Action<RigJointCandidate> open, Action saveRig, Action segment, Container? inlineHost=null, Action? onClosed=null)
    {
        candidates = items;
        openReview = open;
        inlineClosed=onClosed;
        Title = "Pose & Rig Studio · Completar articulações · IA";
        Theme = IAPunkWorkshopTheme.Shared;
        Transient = Exclusive = true;
        MinSize = new Vector2I(530, 330);
        CloseRequested += Close;
        foreach (var item in items)
            if (item.Part.CompletionAssetId is not null) approved.Add(item.Part.Id);

        var frame = new PanelContainer();
        frame.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool));
        if(inlineHost is null){AddChild(frame);frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);}
        else{inlinePanel=frame;inlineHost.AddChild(frame);frame.SizeFlagsHorizontal=frame.SizeFlagsVertical=Control.SizeFlags.ExpandFill;}
        var body = new VBoxContainer();
        frame.AddChild(body);
        var heading = IAPunkWorkshopTheme.Heading(new Label { Text = "COMPLETAR ARTICULAÇÕES · IA" });
        body.AddChild(heading);
        body.AddChild(new Label
        {
            Text = "Selecione uma parte para revisar a máscara da pose de origem e aprovar seu preenchimento.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        });
        parts = new ItemList { Name = "RigJointParts", AllowReselect = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddChild(parts);
        for (int i = 0; i < candidates.Length; i++)
        {
            parts.AddItem(PartLabel(i));
            parts.SetItemTooltip(i, candidates[i].CanReview ? "Área coberta por camadas à frente na pose de origem." : candidates[i].Status);
        }
        parts.ItemSelected += _ => UpdateButtons();
        parts.ItemActivated += _ => Review();
        detail = new Label { ClipText = true, Text = candidates.Length == 0 ? "Crie camadas antes de completar uma articulação." : "" };
        body.AddChild(detail);

        var actions = new HFlowContainer();
        body.AddChild(actions);
        review = IAPunkWorkshopTheme.Emphasize(new Button { Text = "Revisar parte" });
        review.Pressed += Review;
        actions.AddChild(review);
        save = new Button { Text = "Salvar rig e PNGs" };
        save.Pressed += saveRig;
        actions.AddChild(save);
        sam = new Button { Text = "Segmentar com SAM 3.1" };
        sam.TooltipText = "Abre IA e camadas para segmentar as partes que faltam.";
        sam.Pressed += () => { Close(); segment(); };
        actions.AddChild(sam);
        close = new Button { Text = "Fechar" };
        close.Pressed += Close;
        actions.AddChild(close);
        int first = Array.FindIndex(candidates, c => c.CanReview);
        if (first >= 0) parts.Select(first);
        UpdateButtons();
        if(inlineHost is null)PopupCentered(new Vector2I(660, 420));
        else foreach(var b in StudioWorkbenchUi.Walk(frame).OfType<Button>())b.CustomMinimumSize=new Vector2(0,36);
    }

    internal void ShowReviewList(bool visible)
    {
        if(inlinePanel is not null)inlinePanel.Visible=visible;
        else if(visible)Show();else Hide();
    }

    internal void MarkApproved(string id)
    {
        approved.Add(id);
        int index = Array.FindIndex(candidates, candidate => candidate.Part.Id == id);
        if (index >= 0) parts.SetItemText(index, PartLabel(index));
        detail.Text = $"{approved.Count} parte(s) completada(s) · salve uma cópia para reusar o rig.";
        UpdateButtons();
    }

    internal void Saving(bool active, string? message = null, string? path = null)
    {
        saving = active;
        close.Disabled = active;
        detail.Text = message ?? "Salvando camadas PNG RGBA…";
        detail.TooltipText = path ?? detail.Text;
        UpdateButtons();
    }

    private string PartLabel(int i)
    {
        var candidate = candidates[i];
        return $"{candidate.Part.Name}  ·  {(approved.Contains(candidate.Part.Id) ? "Completada" : candidate.Status)}";
    }

    private RigJointCandidate? SelectedCandidate => parts.GetSelectedItems() is [int index] ? candidates[index] : null;

    private void UpdateButtons()
    {
        review.Disabled = saving || SelectedCandidate is not { CanReview: true } item || approved.Contains(item.Part.Id);
        save.Disabled = saving || approved.Count == 0;
        sam.Disabled = saving;
    }

    private void Review()
    {
        if (review.Disabled || SelectedCandidate is not { } item) return;
        try { openReview(item); }
        catch (Exception error) { detail.Text = detail.TooltipText = error.Message; }
    }

    private void Close()
    {
        if (saving) return;
        Hide();
        if(inlinePanel is not null){inlinePanel.Hide();inlinePanel.QueueFree();}
        inlineClosed?.Invoke();
        QueueFree();
    }
}
