using Godot;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    private enum SamState { Waiting, Running, Done, Cached, Attention, Failed, Cancelled }

    private SamRun? samRun;
    private int samActive = -1;
    private int samLastSecond = -1;
    private readonly Stopwatch samClock = new();
    private ConcurrentQueue<JsonObject>? samEvents;
    private PanelContainer samPanel = null!;
    private Label samHeading = null!, samStage = null!, samMetrics = null!;
    private ProgressBar samBar = null!, samBatchBar = null!;
    private Button samCancel = null!, samRetry = null!, samClose = null!, samDetailsButton = null!, samOpen = null!;
    private VBoxContainer samDetails = null!;
    private ItemList samFrames = null!;
    private CheckBox samMarked = null!;

    private void BuildSamProgress(Node host)
    {
        samPanel = new PanelContainer { Name = "RigSamProgress", Visible = false };
        samPanel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool, 13, 8, true));
        host.AddChild(samPanel);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 3);
        samPanel.AddChild(body);
        var header = Row(body);
        samHeading = IAPunkWorkshopTheme.Heading(Label(header, "", true));
        samHeading.AddThemeFontSizeOverride("font_size", 15);
        samDetailsButton = Button(header, "Frames", () => samDetails.Visible = samDetailsButton.ButtonPressed,
            false, "Mostra o estado e o resultado de cada frame do lote.");
        samDetailsButton.ToggleMode = true;
        samCancel = Button(header, "Cancelar", CancelSam, false, "Interrompe o worker atual e mantém os rigs que já foram salvos.");
        samCancel.Name = "RigSamCancel";
        samRetry = Button(header, "Tentar novamente", () => StartSam(samRun!), false,
            "Repete o diagnóstico ou tenta somente os frames ainda sem resultado.");
        samClose = Button(header, "Fechar", () => samPanel.Hide(), false, "Recolhe o painel de progresso.");

        samStage = Label(body, "");
        samStage.ClipText = true;
        samStage.MouseFilter = MouseFilterEnum.Pass;
        samStage.AddThemeFontSizeOverride("font_size", 14);
        samBar = SamBar(body, 10, "Atividade da etapa. O percentual só aparece quando há unidades concluídas.");
        samMetrics = Label(body, "");
        samMetrics.ClipText = true;
        samMetrics.MouseFilter = MouseFilterEnum.Pass;
        samMetrics.AddThemeFontSizeOverride("font_size", 13);
        samBatchBar = SamBar(body, 6, "Frames concluídos em relação ao total do lote.");

        samDetails = new VBoxContainer();
        samDetails.AddThemeConstantOverride("separation", 2);
        body.AddChild(samDetails);
        samFrames = new ItemList { CustomMinimumSize = new Vector2(0, 76), AllowReselect = true, Name = "RigSamFrames" };
        samFrames.AddThemeFontSizeOverride("font_size", 13);
        samDetails.AddChild(samFrames);
        samFrames.ItemSelected += _ => UpdateSamOpen();
        samFrames.ItemActivated += _ => { if (!samOpen.Disabled) Guard(OpenSamFrame); };
        samOpen = Button(samDetails, "Abrir rig do frame", OpenSamFrame, false, "Carrega a cópia gravada para o frame selecionado acima.");
    }

    private static ProgressBar SamBar(Node host, int height, string hint)
    {
        var bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, height), TooltipText = hint };
        host.AddChild(bar);
        return bar;
    }

    private static Color SamColor(SamState state) => new(state switch
    {
        SamState.Done or SamState.Cached => "83dc9b",
        SamState.Attention or SamState.Cancelled => "ffd070",
        SamState.Failed => "ff9a88",
        SamState.Running => "67dfe9",
        _ => "c9bca6"
    });

    private void TintSam(SamState state)
    {
        var color = SamColor(state);
        samHeading.AddThemeColorOverride("font_color", color);
        samStage.AddThemeColorOverride("font_color", color);
        foreach (var bar in new[] { samBar, samBatchBar })
        {
            bar.AddThemeStyleboxOverride("background", IAPunkTheme.Flat(new Color("121617"), color.Darkened(.55f), 2, 0));
            bar.AddThemeStyleboxOverride("fill", IAPunkTheme.Flat(color, color.Darkened(.28f), 2, 0));
        }
    }

    private void ShowSamRun(SamRun run)
    {
        samRun = run;
        samActive = samLastSecond = -1;
        samClock.Restart();
        samHeading.Text = samHeading.TooltipText = $"{run.Engine} · {run.Operation}";
        samHeading.MouseFilter = MouseFilterEnum.Pass;
        samPanel.Show();
        samRetry.Hide();
        samClose.Hide();
        samCancel.Disabled = false;
        samDetailsButton.Visible = samDetails.Visible = samBatchBar.Visible = run.Batch;
        samDetailsButton.SetPressedNoSignal(run.Batch);
        samFrames.Clear();
        foreach (var frame in run.Frames)
        {
            if (!frame.Finished)
            {
                frame.State = SamState.Waiting;
                frame.Stage = frame.Detail = "";
            }
            UpdateSamFrame(samFrames.AddItem(frame.Label));
        }
        TintSam(SamState.Running);
        UpdateSamMetrics();
        UpdateSamOpen();
    }

    private void SetSamStage(string stage, int? done = null, int? total = null)
    {
        if (samRun is null || samActive < 0) return;
        samRun.Frames[samActive].Stage = stage;
        bool known = done is >= 0 && total is > 0 && done <= total;
        samBar.Indeterminate = !known;
        if (known) samBar.SetValueNoSignal(100d * done!.Value / total!.Value);
        samStage.Text = samStage.TooltipText = known ? $"{stage} · {done}/{total} ({samBar.Value:0}%)" : stage;
        UpdateSamMetrics();
    }

    private void DrainSamEvents()
    {
        if (samEvents is null) return;
        while (samEvents.TryDequeue(out var progress))
            if (job?.IsCancellationRequested != true && progress["stage"] is JsonValue value && value.TryGetValue<string>(out var stage))
                SetSamStage(stage, ReadProgressCount(progress["done"]), ReadProgressCount(progress["total"]));
    }

    private static int? ReadProgressCount(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out int count) ? count : null;

    private void RefreshSamProgress()
    {
        if (!samClock.IsRunning) return;
        DrainSamEvents();
        if ((int)samClock.Elapsed.TotalSeconds != samLastSecond) UpdateSamMetrics();
    }

    private void UpdateSamMetrics()
    {
        if (samRun is not { } run) return;
        samLastSecond = (int)samClock.Elapsed.TotalSeconds;
        string elapsed = $"Tempo {samClock.Elapsed:hh\\:mm\\:ss}";
        if (run.Probe) { samMetrics.Text = elapsed; return; }

        int count = run.Frames.Length;
        int finished = run.Frames.Count(f => f.Finished);
        int failed = run.Frames.Count(f => f.State == SamState.Failed);
        double percent = 100d * finished / count;
        samBatchBar.SetValueNoSignal(percent);
        string current = run.Batch && samActive >= 0 ? $"Processando frame {samActive + 1} de {count} · " : "";
        samMetrics.Text = $"{current}Frames concluídos {finished}/{count}{(run.Batch ? $" ({percent:0}%)" : "")} · {elapsed}";
        if (failed > 0) samMetrics.Text += $" · Falhas {failed}";
        samMetrics.TooltipText = samMetrics.Text;
    }

    private void UpdateSamFrame(int index)
    {
        var frame = samRun!.Frames[index];
        string state = frame.State switch
        {
            SamState.Running => "EM ANDAMENTO",
            SamState.Done => "CONCLUÍDO",
            SamState.Cached => "RESULTADO RECUPERADO DO CACHE",
            SamState.Failed => "FALHA",
            SamState.Cancelled => "CANCELADO",
            _ => "NA FILA"
        };
        samFrames.SetItemText(index, $"{frame.Label}  ·  {state}");
        samFrames.SetItemCustomFgColor(index, SamColor(frame.State));
        samFrames.SetItemTooltip(index, frame.Detail.Length == 0 ? state : frame.Detail);
    }

    private void CompleteSamFrame(SamFrame frame, SamResult result)
    {
        frame.State = result.Cached ? SamState.Cached : SamState.Done;
        frame.RigFile = result.File;
        string outcome = result.Cached ? "RESULTADO RECUPERADO DO CACHE" : "Segmentação concluída";
        frame.Detail = $"{outcome} · {result.MaskCount} máscara(s)";
        if (result.File is not null) frame.Detail += $" · {result.File}";
        UpdateSamFrame(samActive);
        UpdateSamMetrics();
    }

    private void MarkSamFailure(SamFrame frame, Exception error)
    {
        frame.State = SamState.Failed;
        frame.Detail = $"Falha na etapa “{frame.Stage}”. {error.Message}";
        UpdateSamFrame(samActive);
        UpdateSamMetrics();
    }

    private void CancelSam()
    {
        if (job is not { IsCancellationRequested: false } running) return;
        samCancel.Disabled = true;
        samStage.Text = samStage.TooltipText = "Cancelando o trabalho local…";
        samBar.Indeterminate = true;
        TintSam(SamState.Attention);
        _ = running.CancelAsync();
    }

    private void StopSam(Exception error)
    {
        DrainSamEvents();
        var frame = samActive >= 0 ? samRun!.Frames[samActive] : null;
        if (error is OperationCanceledException)
        {
            if (frame is { State: SamState.Running })
            {
                frame.State = SamState.Cancelled;
                frame.Detail = $"Cancelado durante {frame.Stage.ToLowerInvariant()}.";
                UpdateSamFrame(samActive);
            }
            EndSam(SamState.Cancelled, "Tarefa cancelada · resultados já concluídos preservados.");
        }
        else
        {
            if (frame is not null) MarkSamFailure(frame, error);
            EndSam(SamState.Failed, frame?.Detail ?? error.Message);
        }
    }

    private void EndSam(SamState state, string text)
    {
        samActive = -1;
        samEvents = null;
        samClock.Stop();
        TintSam(state);
        samBar.Indeterminate = false;
        samBar.SetValueNoSignal(state is SamState.Done or SamState.Cached ? 100 : 0);
        samStage.Text = samStage.TooltipText = text;
        samRetry.Visible = state is SamState.Attention or SamState.Failed or SamState.Cancelled;
        samClose.Show();
        UpdateSamMetrics();
        UpdateSamOpen();
        Say(text, state == SamState.Failed);
    }

    private string? SelectedSamRig => samFrames.GetSelectedItems() is [var index] ? samRun?.Frames[index].RigFile : null;

    private void UpdateSamOpen() => samOpen.Disabled = samClock.IsRunning || SelectedSamRig is null;

    private void OpenSamFrame()
    {
        if (SelectedSamRig is { } path) Switch(() => OpenRig(path));
    }
}
