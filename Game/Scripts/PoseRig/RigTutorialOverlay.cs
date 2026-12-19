using System;
using System.Collections.Generic;
using Godot;

namespace Threadbound.PoseRig;

/// <summary>
/// Interactive 10-step speech-balloon tutorial overlay for Pose &amp; Rig Studio.
/// Points directly at target UI controls without darkening the workspace.
/// </summary>
internal sealed partial class RigTutorialOverlay : Control
{
    internal sealed record TutorialStep(int Stage, string TargetName, string Title, string Body);

    private static readonly IReadOnlyList<TutorialStep> Steps =
    [
        new(0, "Stage0", "01 · Importar Sprite",
            "Comece aqui na etapa Importar. Selecione o sprite ou frame do personagem que deseja transformar em rig articulado."),
        new(0, "LoadSelectedRig", "Carregar Frame no Rig",
            "Clique neste botão para enviar o frame selecionado diretamente para o canvas do Pose & Rig Studio."),
        new(1, "PoseSegmentationProvider", "02 · Separar com SAM 3.1",
            "Escolha o provedor de segmentação (SAM 3.1) para identificar e recortar cabeça, tronco, braços e pernas automaticamente."),
        new(1, "WorkbenchLayers", "Camadas e Ordem de Desenho",
            "Gerencie as partes separadas aqui. Você pode renomear, ocultar, reordenar ou ajustar cada camada do personagem."),
        new(2, "CompleteJoints", "03 · Completar Articulações (IA)",
            "Use esta ferramenta para preencher áreas ocultas atrás de membros ou roupas com IA antes de articular."),
        new(3, "RigToolMove", "04 · Articular Partes e Pivôs",
            "Com as ferramentas de Articular (Mover, Girar, Pivô), encaixe manualmente cada parte e defina os pontos de rotação."),
        new(3, "RigMannequinVisible", "Manequim de Referência (IDLE / DASH)",
            "Ative o manequim de fundo para alinhar altura e proporções. Escolha entre IDLE ou DASH e ajuste opacidade e escala."),
        new(4, "CaptureRigKey", "05 · Animar e Gravar Keyframes",
            "Posicione o personagem na linha do tempo e clique aqui para gravar keyframes da sua animação."),
        new(5, "InspectorStage5", "06 · Exportar (PNG / Ready)",
            "Na etapa final, revise o resultado e exporte a folha de sprites em PNG ou envie direto para o personagem no jogo."),
        new(5, "SaveRig", "Salvar Rig e Histórico",
            "Salve uma cópia do seu rig a qualquer momento para preservar camadas, pivôs, poses e keyframes.")
    ];

    private static readonly Color AccentColor = new("ffca61");
    private static readonly Color BalloonBgColor = new("161a24");
    private static readonly Color BodyTextColor = new("e8e2d5");
    private static readonly Color MutedTextColor = new("9ea7b8");

    private readonly Func<string, Control?> findTarget;
    private readonly Action<int> switchStage;

    private PanelContainer balloon = null!;
    private Label stepCounterLabel = null!;
    private Label titleLabel = null!;
    private Label bodyLabel = null!;
    private Button prevButton = null!;
    private Button nextButton = null!;

    private int currentIndex;
    private Rect2 targetRectLocal;
    private bool hasTargetRect;
    private Vector2 arrowTipLocal;
    private Vector2 arrowBaseA;
    private Vector2 arrowBaseB;
    private bool hasArrow;

    public RigTutorialOverlay(Func<string, Control?> findTarget, Action<int> switchStage)
    {
        this.findTarget = findTarget;
        this.switchStage = switchStage;
        Name = "RigTutorialOverlay";
        TopLevel = true;
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 200;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Visible = false;
        BuildBalloonUi();
    }

    public void Start()
    {
        Visible = true;
        GoToStep(0);
    }

    public void Stop()
    {
        Visible = false;
        hasTargetRect = false;
        hasArrow = false;
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what == NotificationResized && Visible)
            Callable.From(RefreshPosition).CallDeferred();
    }

    public override void _Draw()
    {
        if (!Visible)
            return;

        if (hasTargetRect)
        {
            var padRect = targetRectLocal.Grow(4f);
            DrawRect(padRect, new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.10f), true);
            DrawRect(padRect, AccentColor, false, 2.5f);
        }

        if (hasArrow)
        {
            var pts = new[] { arrowBaseA, arrowTipLocal, arrowBaseB };
            DrawColoredPolygon(pts, BalloonBgColor);
            DrawPolyline([arrowBaseA, arrowTipLocal, arrowBaseB], AccentColor, 2.2f, true);
        }
    }

    private void BuildBalloonUi()
    {
        balloon = new PanelContainer
        {
            Name = "TutorialBalloon",
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(330, 0)
        };
        var style = new StyleBoxFlat
        {
            BgColor = BalloonBgColor,
            BorderColor = AccentColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 14,
            ContentMarginBottom = 14,
            ShadowColor = new Color(0, 0, 0, 0.55f),
            ShadowSize = 10,
            ShadowOffset = new Vector2(0, 4)
        };
        balloon.AddThemeStyleboxOverride("panel", style);
        AddChild(balloon);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        balloon.AddChild(root);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        root.AddChild(header);

        stepCounterLabel = new Label
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        stepCounterLabel.AddThemeFontSizeOverride("font_size", 12);
        stepCounterLabel.AddThemeColorOverride("font_color", AccentColor);
        header.AddChild(stepCounterLabel);

        var closeBtn = new Button
        {
            Text = "× Fechar",
            Flat = true,
            FocusMode = FocusModeEnum.None
        };
        closeBtn.AddThemeFontSizeOverride("font_size", 12);
        closeBtn.AddThemeColorOverride("font_color", MutedTextColor);
        closeBtn.Pressed += Stop;
        header.AddChild(closeBtn);

        titleLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 16);
        titleLabel.AddThemeColorOverride("font_color", Colors.White);
        root.AddChild(titleLabel);

        bodyLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(300, 0)
        };
        bodyLabel.AddThemeFontSizeOverride("font_size", 13);
        bodyLabel.AddThemeColorOverride("font_color", BodyTextColor);
        root.AddChild(bodyLabel);

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        root.AddChild(footer);

        prevButton = new Button
        {
            Text = "← Anterior",
            FocusMode = FocusModeEnum.None
        };
        prevButton.Pressed += () => GoToStep(currentIndex - 1);
        footer.AddChild(prevButton);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        footer.AddChild(spacer);

        nextButton = new Button
        {
            Text = "Próximo →",
            FocusMode = FocusModeEnum.None
        };
        nextButton.Pressed += OnNextPressed;
        footer.AddChild(nextButton);
    }

    private void OnNextPressed()
    {
        if (currentIndex >= Steps.Count - 1)
        {
            Stop();
            return;
        }
        GoToStep(currentIndex + 1);
    }

    private void GoToStep(int index)
    {
        currentIndex = Math.Clamp(index, 0, Steps.Count - 1);
        var step = Steps[currentIndex];

        switchStage(step.Stage);

        stepCounterLabel.Text = $"PASSO {currentIndex + 1} / {Steps.Count}";
        titleLabel.Text = step.Title;
        bodyLabel.Text = step.Body;
        prevButton.Disabled = currentIndex == 0;
        nextButton.Text = currentIndex == Steps.Count - 1 ? "Concluir ✓" : "Próximo →";

        Callable.From(EnsureTargetVisibleAndPosition).CallDeferred();
    }

    private void EnsureTargetVisibleAndPosition()
    {
        if (!Visible)
            return;

        var step = Steps[currentIndex];
        var target = findTarget(step.TargetName);
        if (target != null && IsInstanceValid(target))
        {
            ScrollParentToTarget(target);
        }

        Callable.From(RefreshPosition).CallDeferred();
    }

    private static void ScrollParentToTarget(Control target)
    {
        Node? cursor = target.GetParent();
        while (cursor != null)
        {
            if (cursor is ScrollContainer scroll)
            {
                scroll.EnsureControlVisible(target);
                break;
            }
            cursor = cursor.GetParent();
        }
    }

    private void RefreshPosition()
    {
        if (!Visible)
            return;

        Position = Vector2.Zero;
        Size = GetViewportRect().Size;

        var step = Steps[currentIndex];
        var target = findTarget(step.TargetName);
        balloon.ResetSize();
        var balloonSize = balloon.GetCombinedMinimumSize();
        if (balloonSize.X < 330) balloonSize.X = 330;
        if (balloonSize.Y < 130) balloonSize.Y = 130;
        balloon.Size = balloonSize;

        var viewSize = Size;
        if (viewSize.X < 100 || viewSize.Y < 100)
            return;

        if (target == null || !IsInstanceValid(target) || !target.IsVisibleInTree())
        {
            hasTargetRect = false;
            hasArrow = false;
            balloon.Position = (viewSize - balloonSize) * 0.5f;
            QueueRedraw();
            return;
        }

        var inv = GetGlobalTransformWithCanvas().AffineInverse();
        var globalRect = target.GetGlobalRect();
        var topLeft = inv * globalRect.Position;
        var bottomRight = inv * globalRect.End;
        targetRectLocal = new Rect2(topLeft, bottomRight - topLeft);
        hasTargetRect = true;

        const float gap = 18f;
        const float margin = 12f;

        Vector2 candidate;
        bool placeBelow = targetRectLocal.End.Y + gap + balloonSize.Y + margin <= viewSize.Y;
        bool placeAbove = targetRectLocal.Position.Y - gap - balloonSize.Y >= margin;
        bool placeLeft = targetRectLocal.Position.X - gap - balloonSize.X >= margin;
        bool placeRight = targetRectLocal.End.X + gap + balloonSize.X + margin <= viewSize.X;

        if (placeBelow)
        {
            candidate = new Vector2(
                targetRectLocal.GetCenter().X - balloonSize.X * 0.5f,
                targetRectLocal.End.Y + gap);
        }
        else if (placeAbove)
        {
            candidate = new Vector2(
                targetRectLocal.GetCenter().X - balloonSize.X * 0.5f,
                targetRectLocal.Position.Y - gap - balloonSize.Y);
        }
        else if (placeLeft)
        {
            candidate = new Vector2(
                targetRectLocal.Position.X - gap - balloonSize.X,
                targetRectLocal.GetCenter().Y - balloonSize.Y * 0.5f);
        }
        else if (placeRight)
        {
            candidate = new Vector2(
                targetRectLocal.End.X + gap,
                targetRectLocal.GetCenter().Y - balloonSize.Y * 0.5f);
        }
        else
        {
            candidate = new Vector2(
                targetRectLocal.GetCenter().X - balloonSize.X * 0.5f,
                targetRectLocal.End.Y + gap);
        }

        candidate.X = Math.Clamp(candidate.X, margin, Math.Max(margin, viewSize.X - balloonSize.X - margin));
        candidate.Y = Math.Clamp(candidate.Y, margin, Math.Max(margin, viewSize.Y - balloonSize.Y - margin));
        balloon.Position = candidate;

        ComputeArrow(new Rect2(candidate, balloonSize), targetRectLocal);
        QueueRedraw();
    }

    private void ComputeArrow(Rect2 bRect, Rect2 tRect)
    {
        var tCenter = tRect.GetCenter();
        var bCenter = bRect.GetCenter();
        var delta = tCenter - bCenter;

        if (delta.LengthSquared() < 1f)
        {
            hasArrow = false;
            return;
        }

        hasArrow = true;
        if (Math.Abs(delta.Y) >= Math.Abs(delta.X))
        {
            bool targetIsAbove = delta.Y < 0;
            float baseY = targetIsAbove ? bRect.Position.Y : bRect.End.Y;
            float tipY = targetIsAbove ? tRect.End.Y + 4f : tRect.Position.Y - 4f;
            float cx = Math.Clamp(tCenter.X, bRect.Position.X + 24f, bRect.End.X - 24f);
            arrowTipLocal = new Vector2(Math.Clamp(tCenter.X, tRect.Position.X + 8f, tRect.End.X - 8f), tipY);
            arrowBaseA = new Vector2(cx - 10f, baseY);
            arrowBaseB = new Vector2(cx + 10f, baseY);
        }
        else
        {
            bool targetIsLeft = delta.X < 0;
            float baseX = targetIsLeft ? bRect.Position.X : bRect.End.X;
            float tipX = targetIsLeft ? tRect.End.X + 4f : tRect.Position.X - 4f;
            float cy = Math.Clamp(tCenter.Y, bRect.Position.Y + 24f, bRect.End.Y - 24f);
            arrowTipLocal = new Vector2(tipX, Math.Clamp(tCenter.Y, tRect.Position.Y + 8f, tRect.End.Y - 8f));
            arrowBaseA = new Vector2(baseX, cy - 10f);
            arrowBaseB = new Vector2(baseX, cy + 10f);
        }
    }
}
