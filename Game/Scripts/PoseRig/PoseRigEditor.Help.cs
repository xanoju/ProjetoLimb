using Godot;

namespace Threadbound.PoseRig;

internal sealed partial class PoseRigEditor
{
    private void ShowHelp()
    {
        var dialog = new AcceptDialog { Title = "Pose & Rig Studio · Ajuda", OkButtonText = "Fechar", Theme = IAPunkWorkshopTheme.Shared };
        AddChild(dialog);
        dialog.Confirmed += dialog.QueueFree;
        dialog.Canceled += dialog.QueueFree;
        var content = new VBoxContainer();
        dialog.AddChild(content);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(610, 360) };
        content.AddChild(scroll);
        var topics = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(topics);

        if(ContextualLayout)
        {
            Heading(topics,"BANCADA CONTEXTUAL");
            Note(topics,"Importar escolhe a origem e os frames. Separar reúne Fundo e Partes. Completar revisa regiões ocultas. Articular movimenta as camadas. Animar exibe uma timeline por vez: Rig ou Sequência. Exportar identifica a origem e o destino da saída. A navegação é livre e não executa IA nem salva o documento.");
            Note(topics,"As camadas ficam à esquerda e as propriedades à direita. Arraste os divisores ou use Camadas e Propriedades para recolher as laterais. Opções avançadas ficam nos grupos com seta. Salvar rig grava partes, poses e chaves; Salvar sessão grava os frames e ajustes do vídeo. No topo do inspetor de Animar ou Exportar, escolha Rig ou Sequência.");
        }

        Heading(topics, "PRIMEIRO RECORTE");
        Note(topics, "Escolha uma miniatura em SUA SEQUÊNCIA e clique em Usar frame selecionado. Em Camadas, escolha um nome de parte, clique em + Camada e arraste um retângulo. A máscara define quais pixels acompanham a parte. Use o pincel para incluir pixels e a borracha para retirar sobras.");
        Heading(topics, "MOUSE E ATALHOS");
        foreach (var tool in QuickTools) Note(topics, $"{tool.Key} · {tool.Label} — {tool.Hint}");
        Note(topics, "Roda para aproximar ou afastar. Arraste com o botão do meio para navegar. Ctrl+Z desfaz e Ctrl+Y ou Ctrl+Shift+Z refaz quando o foco está fora de um campo de texto.");

        Heading(topics, "CAMADAS E ARTICULAÇÕES");
        Note(topics, ContextualLayout?"Na lista Camadas, a primeira linha fica à frente. O olho alterna a visibilidade; o menu ⋯ permite travar, ordenar, renomear e agrupar. Em Articular, 1,0 é o tamanho original. Travar proporção conserva a forma. Use Editar pivô no ombro e Rotacionar pela alça. Para que a mão siga o braço, escolha o braço em Ligada a. Ajustes precisos reúne os eixos, dimensões, pivô e espelhos.":"Em Camadas, a primeira linha fica à frente. Vis. oculta e Trava protege a parte. Em Transformar, 1,0 é o tamanho original. Deixe Travar proporção ligada para ajustar os dois eixos. Use Editar pivô no ombro e gire pela alça redonda. Para que a mão siga o braço, selecione a mão e escolha o braço em Articulação pai.");
        Heading(topics, "POSES, SALVAMENTO E EXPORTAÇÃO");
        Note(topics, ContextualLayout?"Em Animar → Rig, Gerenciar poses e chaves permite criar, renomear, importar e excluir poses. Gravar no cursor guarda a pose no tempo atual. Salvar rig cria uma cópia nova; Última cópia do rig fica em Importar → Camadas e última cópia. Em Exportar → Rig, escolha PNG, pacote de animação, biblioteca ou Enviar para a sequência. Os históricos da sequência permanecem em seus grupos de Alinhamento, Afterimage e Fundo.":"Em Poses e exportar, dê um nome e clique em Nova pose. Salvar rig grava a origem, as camadas e as poses numa nova pasta. Última cópia reabre o rig recente desta janela. Exportar pose PNG grava o sprite composto com transparência. Para animar, grave poses em pontos diferentes da timeline com Gravar no cursor.");
        Heading(topics, "IA E PROGRESSO");
        Note(topics, "Escolha um motor local e use um termo em inglês, pontos, caixa ou máscara guia. Para um lote, marque ✓ nas miniaturas e ative Processar frames marcados. O lote usa texto e salva um rig por frame. A barra ciano indica atividade. A contagem do lote avança quando cada rig é salvo. O cache aparece como estado próprio. Cancelar preserva os rigs concluídos e Tentar novamente retoma os pendentes.");
        Heading(topics, "RECONSTRUIR ÁREA OCULTA");
        Note(topics, "Em Articular → Reparar somente esta pose, clique em Reconstruir área oculta. Pinte a máscara na prévia Antes ou carregue uma máscara PNG. Compare o resultado do FLUX e clique em Aplicar Reparo IA para criar uma camada independente. Salvar rig guarda a camada com a pose e os pivôs.");
        Heading(topics, "COMPLETAR ARTICULAÇÕES · IA");
        Note(topics, "Recorte as partes e confira a ordem de desenho. Em Completar articulações · IA, selecione uma parte, revise a máscara e aprove a prévia. O preenchimento acompanha a parte quando ela se move. Salvar rig e PNGs cria uma cópia reutilizável com as camadas alinhadas.");
        Heading(topics, "SE O RECORTE OU O MOVIMENTO SAIR ERRADO");
        Note(topics, "Desmarque Original para editar. Se a parte estiver bloqueada, use Travar / destravar no menu de Camadas. Confira a ordem das camadas e selecione a parte certa antes de mexer no pivô. Ao separar uma espada, a área que ela cobria pode precisar de uma camada de reparo.");

        var links = Row(content);
        Button(links, "Abrir manual", () => OpenTutorialFile("POSE_RIG_MANUAL.md"), hint: "Abre a referência completa de controles.");
        Button(links, "Ver tutorial", () => OpenTutorialFile("POSE_RIG_TUTORIAL.mp4"), hint: "Abre a demonstração gravada com o Paladino.");
        dialog.PopupCentered(new Vector2I(740, 540));
    }

    private void OpenTutorialFile(string name)
    {
        string file = Path.Combine(ProjectRoot, "Docs", "Tutorials", "PoseRig", name);
        if (!File.Exists(file) || OS.ShellOpen(file) != Error.Ok)
            throw new IOException($"O material não pôde ser aberto. Procure {name} em Docs/Tutorials/PoseRig.");
    }
}
