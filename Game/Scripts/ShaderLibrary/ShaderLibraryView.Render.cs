using Godot;

namespace Threadbound.ShaderLibrary;

internal sealed partial class ShaderLibraryView
{
    /// <summary>
    /// <c>--shader-library-render=&lt;dir&gt;</c>: grade com todos os efeitos, 50 por página, capturada em três momentos
    /// (golpes únicos em 15 %, 40 % e 70 % do progresso) como &lt;dir&gt;/pagina_NN_tT.png. Só leitura.
    /// </summary>
    internal async Task RunRender(string outputDir)
    {
        try
        {
            Directory.CreateDirectory(outputDir);
            await Frames(3);
            leftPanel.Visible = rightPanel.Visible = false;
            SetPlaying(false);
            var everything = all.ToList();
            const int page = 50;
            for (int start = 0, number = 1; start < everything.Count; start += page, number++)
            {
                filtered.Clear();
                filtered.AddRange(everything.Skip(start).Take(page));
                gridMode = true;
                gridScroll.Visible = true;
                effectRect.Visible = reference.Visible = false;
                BuildGrid(150);
                foreach (var (moment, tag) in new[] { (0.15f, "a"), (0.4f, "b"), (0.7f, "c") })
                {
                    frozenProgress = moment;
                    await Frames(4);
                    await Capture(Path.Combine(outputDir, $"pagina_{number:00}_{tag}.png"));
                }
            }
            // The viewer itself: one effect with its parameter panel, then the grid.
            leftPanel.Visible = rightPanel.Visible = true;
            frozenProgress = null;
            ApplyFilter();
            SetGridMode(false);
            Select(everything.First(e => e.Path.Contains("explosao_arcana")));
            SetPlaying(false);
            clock = Math.Max(current!.Duration, 0.1f) * 0.35f;
            await Frames(4);
            image(Path.Combine(outputDir, "tela_efeito.png"));
            SetGridMode(true);
            await Frames(4);
            image(Path.Combine(outputDir, "tela_grade.png"));
            GD.Print("SHADER_LIBRARY_RENDER_DONE " + everything.Count);
            void image(string path) => GetViewport().GetTexture().GetImage().SavePng(path);
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("SHADER_LIBRARY_RENDER_FAIL: " + ex);
            GetTree().Quit(1);
        }
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Capture(string path)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        var rect = stage.GetGlobalRect();
        var scale = image.GetSize() / GetViewportRect().Size;
        image.GetRegion(new Rect2I((Vector2I)(rect.Position * scale), (Vector2I)(rect.Size * scale))).SavePng(path);
    }
}
