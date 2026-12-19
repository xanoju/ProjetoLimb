using Godot;
using Threadbound.ArtStudio;
using Threadbound.Lighting;
using Threadbound.Presentation;

namespace Threadbound.MapParallaxStudio;

internal sealed partial class MapParallaxStudioView
{
    private SubViewportContainer? climateSurface;
    private Control? previewWorld;
    private DuelLitAtmosphere previewLight = new();
    private AirPreview? previewAir;

    private Control BeginClimatePreview(MapCompositionDocument map)
    {
        if (climateSurface != null)
        {
            stageCanvas.ContentRoot.RemoveChild(climateSurface);
            climateSurface.QueueFree();
            climateSurface = null;
            previewWorld = null;
            previewAir = null;
        }
        if (!ClimateActive) return stageCanvas.ContentRoot;

        // Never attach a light, canvas modulate or post effect to the game's viewport.
        var size = new Vector2I(map.CanvasWidth, map.CanvasHeight);
        climateSurface = new SubViewportContainer { Size = size, MouseFilter = MouseFilterEnum.Ignore };
        var viewport = new SubViewport { Size = size, World2D = new World2D(), Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always, GuiDisableInput = true };
        stageCanvas.ContentRoot.AddChild(climateSurface);
        climateSurface.AddChild(viewport);
        previewWorld = new Control { Size = size };
        viewport.AddChild(previewWorld);
        previewLight = PreviewLighting();
        var post = new LitNodeFactory.LitPostStack();
        viewport.AddChild(post.Host);
        post.Sync(previewLight);
        return previewWorld;
    }

    private void StylePreviewLayer(SubViewportContainer layerView, MapParallaxLayerDoc layer)
    {
        bool moon = previewLight.SkyLight == "moon";
        bool outdoors = moon || previewLight.SkyLight == "sun";
        Color depth = layer.Id switch
        {
            "sky" when outdoors => moon ? new(.28f, .52f, .87f) : new(.86f, 1.36f, 1.88f),
            "far_skyline" => !outdoors ? new(.79f, .78f, .88f) : moon ? new(.62f,.84f,1.14f) : new(1.1f,1.16f,1.34f),
            "mid_hangar" or "mid_structures" => !outdoors ? new(.83f,.81f,.88f) : moon ? new(.68f,.87f,1.02f) : new(1.16f,1.12f,1.08f),
            "stage_floor" when outdoors => moon ? new(.86f,1.09f,1.34f) : new(1.42f,1.45f,1.42f),
            _ => Colors.White
        };
        var tint = ArtFilterShader.ParseColor(layer.TintHex, Colors.White);
        var ambient = new Color(previewLight.AmbientColor) * previewLight.AmbientIntensity;
        ambient.A = 1;
        layerView.Modulate = previewLight.Enabled ? tint * ambient * depth : tint;
        if (layer.Pass == "foreground") layerView.ZIndex = 4;
        if (layer.Id == "sky" && layer.Visible && outdoors && previewLight.Enabled) AddSkyPlane(true);
    }

    private void AddSkyPlane(bool sky)
    {
        var world = previewWorld!;
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/ArenaSkyLight.gdshader") };
        float angle = Mathf.DegToRad(previewLight.DirectionalAngleDeg);
        mat.SetShaderParameter("sky_pass", sky);
        mat.SetShaderParameter("moon", previewLight.SkyLight == "moon");
        mat.SetShaderParameter("shadows", previewLight.ShadowsEnabled);
        mat.SetShaderParameter("aspect", world.Size.X / world.Size.Y);
        mat.SetShaderParameter("source", new Vector2(.5f - MathF.Cos(angle) * .45f, .06f));
        mat.SetShaderParameter("ray_dir", new Vector2(MathF.Cos(angle), MathF.Sin(angle)));
        mat.SetShaderParameter("strength", previewLight.DirectionalEnabled ? Math.Clamp(previewLight.DirectionalEnergy * 1.8f, 0, 1.5f) : 0);
        mat.SetShaderParameter("key_color", new Color(previewLight.DirectionalColor));
        world.AddChild(new ColorRect { Name = sky ? "Disc" : "Irradiance", Size = world.Size,
            Material = mat, MouseFilter = MouseFilterEnum.Ignore });
    }

    private void AlignClimatePreview(float pan, float zoom)
    {
        if (previewWorld?.GetNodeOrNull<ColorRect>("Irradiance")?.Material is not ShaderMaterial mat) return;
        mat.SetShaderParameter("deck", new Vector4(document.GroundY + (document.HorizonY - document.GroundY) * zoom,
            document.GroundY, .5f - pan * 260f / document.CanvasWidth, zoom));
    }

    private void FinishClimatePreview()
    {
        if (previewLight.Enabled && previewLight.SkyLight is "moon" or "sun") AddSkyPlane(false);
        previewAir = new AirPreview { Size = previewWorld!.Size, MouseFilter = MouseFilterEnum.Ignore };
        previewWorld.AddChild(previewAir);
        RefreshClimateAir();
    }

    private void RefreshClimateAir()
    {
        var particles = document.BattleParticles ?? InheritedMapParticles();
        SyncClimateControls(particles);
        previewAir?.SetWeather(particles, rainDirection.Selected == 1);
    }

    // The original parallax reader only moves layers horizontally. Two transparent,
    // repeating sheets of diagonal streaks provide wind-driven rain without a runtime script.
    private static float RainSpeed(BattleAtmosphereParticles p, bool right, bool near) =>
        (right ? 1 : -1) * (near ? 156f : 77f) * p.Speed;

    private static Image RainSheet(BattleAtmosphereParticles p, bool right, bool near, int width, int height)
    {
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        image.Fill(Colors.Transparent);
        var rng = new Random(near ? 1397 : 8123);
        float lean = (right ? 1 : -1) * (near ? .36f : .32f);
        for (int i = 0; i < (near ? 185 : 365) * p.Density; i++)
        {
            int x = rng.Next(width), y = rng.Next(height);
            int length = near ? rng.Next(34, 77) : rng.Next(14, 40);
            var c = new Color(!near ? p.DustColorHex : i % 2 == 0 ? p.PrimaryColorHex : p.SecondaryColorHex);
            float alpha = (near ? .66f : .43f) * (.35f + rng.NextSingle() * .65f);
            for (int j = 0; j < length && j + y < height; j++)
            {
                float xPos = x + j * lean + width;
                int xi = (int)xPos;
                float a = alpha * MathF.Sin(MathF.PI * j / length);
                float frac = xPos - xi;
                image.SetPixel(xi % width, y + j, new Color(c, a * (1 - frac)));
                image.SetPixel((xi + 1) % width, y + j, new Color(c, a * (near ? 1 : frac)));
                if (near) image.SetPixel((xi + 2) % width, y + j, new Color(c, a * frac));
            }
        }
        return image;
    }

    private sealed partial class AirPreview : Control
    {
        private BattleAtmosphereParticles air = new();
        private bool right;
        private float seconds;
        private readonly List<ImageTexture> sheets = [];

        public void SetWeather(BattleAtmosphereParticles p, bool windRight)
        {
            air = p.Clone();
            right = windRight;
            sheets.Clear();
            bool active = air.Enabled && air.Density > .01f;
            if (active && IsRain(air.PresetId))
            {
                for (int k = 0; k < 2; k++)
                {
                    using var image = RainSheet(air, right, k == 1, (int)Size.X, (int)Size.Y);
                    sheets.Add(ImageTexture.CreateFromImage(image));
                }
            }
            Visible = active;
            SetProcess(active);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            seconds += (float)delta;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (sheets.Count > 0)
            {
                for (int k = 0; k < sheets.Count; k++)
                {
                    float dx = Mathf.PosMod(seconds * RainSpeed(air, right, k == 1) * Size.Y / 810.4f, Size.X);
                    DrawTexture(sheets[k], new Vector2(dx - Size.X, 0));
                    DrawTexture(sheets[k], new Vector2(dx, 0));
                }
                return;
            }
            // Sample the duel's two streams locally without opening a duel or advancing its clock.
            DrawSetTransform(Vector2.Zero, 0, Size / new Vector2(1672, 941));
            var dust = new Color(air.DustColorHex);
            var main = new Color(air.PrimaryColorHex);
            var second = new Color(air.SecondaryColorHex);
            for (int group = 0; group < 2; group++)
            {
                bool front = group == 1;
                int count = Mathf.RoundToInt((front ? 14 : 57) * air.Density);
                for (int i = 0; i < count; i++)
                {
                    float t = seconds * air.Speed;
                    float speed = front ? 86 + i % 5 * 12 : 16 + i % 8 * 7;
                    float x = ((front ? 184.7f : 481.6f) * i + speed * t) % 1840f - 84;
                    float y = (front ? 279 + i * 256.3f % 409 : 177 + i * 149.3f % 518)
                        + MathF.Sin(i * 7 + t * (front ? 2.2f : 1.7f)) * (front ? 43 : 21);
                    float glint = .5f + .5f * MathF.Sin(i + seconds * 2.4f);
                    Vector2 pos = new(x,y);
                    Color c = front ? i % 3 == 0 ? main : second : dust;
                    if (front) DrawCircle(pos, 9, new Color(c, .12f));
                    DrawLine(pos, pos + new Vector2(front ? -8 : 4, -1), new Color(c, (front ? .52f : .13f) + .46f * glint), front ? 3 : 2, true);
                }
            }
        }
    }
}
