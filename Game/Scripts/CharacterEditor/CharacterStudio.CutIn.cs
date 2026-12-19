using Godot;
using Threadbound.Cinematics;
using Threadbound.Presentation;

public partial class CharacterStudio
{
    private partial class CutInLivePreviewControl : Control
    {
        public Texture2D? Portrait { get; set; }
        public string FighterName { get; set; } = "LUTADOR";
        public string MoveName { get; set; } = "CLASH";
        public Color Accent { get; set; } = new("22b8ff");
        public CharacterCutInSettings Settings { get; set; } = CharacterCutInSettings.DefaultsFor(null);
        public bool PreviewAsPlayer { get; set; } = true;
        public Action<float, float>? DragFocusChanged;

        private bool dragging;

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                dragging = mb.Pressed;
                AcceptEvent();
            }
            else if (dragging && @event is InputEventMouseMotion mm && Size.X > 10f && Size.Y > 10f)
            {
                float sens = MathF.Max(0.20f, Settings.CropWidth) * 0.75f / MathF.Max(200f, Size.X);
                float dir = Settings.LooksLeft ? 1f : -1f;
                float fx = Math.Clamp(Settings.FocusX + mm.Relative.X * sens * dir * (PreviewAsPlayer ? 1f : -1f),
                    CharacterCutInSettings.MinFocus, CharacterCutInSettings.MaxFocus);
                float fy = Math.Clamp(Settings.FocusY - mm.Relative.Y * sens,
                    CharacterCutInSettings.MinFocus, CharacterCutInSettings.MaxFocus);
                DragFocusChanged?.Invoke(fx, fy);
                AcceptEvent();
            }
        }

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color("0a0d16"));
            if (!Settings.Enabled)
            {
                IAPunkBattleArt.Text(this, "CUT-IN DESATIVADO PARA ESTE PERSONAGEM",
                    new(20f, Size.Y * 0.5f - 18f, Size.X - 40f, 36f), 22, Dim, HorizontalAlignment.Center);
                return;
            }
            if (Portrait is null)
            {
                IAPunkBattleArt.Text(this, "IMPORTE UM RETRATO OU IMAGEM DE CUT-IN",
                    new(20f, Size.Y * 0.5f - 18f, Size.X - 40f, 36f), 22, Gold, HorizontalAlignment.Center);
                return;
            }
            var cue = new CutInBandCue(
                PreviewAsPlayer,
                FighterName.ToUpperInvariant(),
                MoveName.ToUpperInvariant(),
                Accent,
                Portrait,
                new Vector2(Settings.FocusX, Settings.FocusY),
                Settings.CropWidth,
                Settings.LooksLeft);
            CutInBandRenderer.DrawInBox(this, Size, cue);
        }
    }

    private void OpenCutInEditor()
    {
        string charId = S(doc, "id");
        string charName = S(doc, "name", "Lutador");
        string sampleSkill = Skill is { } sk ? S(sk, "name", "CLASH") : (Skills.FirstOrDefault()?["name"]?.GetValue<string>() ?? "CLASH");
        var current = CharacterCutInSettings.Read(doc, "player");
        var draft = CutInBandRenderer.FramePortrait(current, ResolvePreviewTex(current.ImagePath));
        var theme = CharacterThemeColor.Read(doc, "player");
        Color accent = CutInBandRenderer.AccentFor(charId, theme);
        bool previewAsPlayer = true;
        bool syncLock = false;

        Texture2D? ResolvePreviewTex(string customPath)
        {
            if (!string.IsNullOrWhiteSpace(customPath) && Texture(customPath) is { } custom) return custom;
            if (Texture(S(doc, "portrait")) is { } photo) return photo;
            string idle = S(doc, "idle_animation", "idle");
            var anim = FindAnimation(idle) ?? Animations.FirstOrDefault();
            return anim?["frames"] is System.Text.Json.Nodes.JsonArray { Count: > 0 } frames
                ? Texture(frames[0]?["sprite"]?.GetValue<string>() ?? "") : null;
        }

        var modal = Modal("CUT-IN DE CLASH · ENQUADRAMENTO AUTOMÁTICO OU PERSONALIZADO", 1340, 790, out var body);
        modal.Name = "CECutInModal";

        var previewPanel = Panel(body, 24, 78, 1292, 310, IAPunkTile.Tool);
        Label(previewPanel, "PRÉVIA AO VIVO DO CORTE DIAGONAL (ARRASTE COM O MOUSE PARA CENTRALIZAR NOS OLHOS)", 18, 10, 1020, 28, 17, Gold);

        var sideBtn = Btn(previewPanel, "Lado: Aliado (Esq)", 1068, 8, 206, 36, () => { });
        sideBtn.Name = "CECutInPreviewSide";

        var livePreview = Place(new CutInLivePreviewControl
        {
            Name = "CECutInLivePreview",
            FighterName = charName,
            MoveName = sampleSkill,
            Accent = accent,
            Settings = draft,
            Portrait = ResolvePreviewTex(draft.ImagePath),
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.Move
        }, previewPanel, 18, 44, 1256, 250);

        // Controls row below preview
        var leftCtrl = Panel(body, 24, 404, 620, 356, IAPunkTile.Rival);
        var rightCtrl = Panel(body, 668, 404, 648, 356, IAPunkTile.Player);

        Label(leftCtrl, "IMAGEM E ATIVAÇÃO", 20, 14, 580, 26, 19, Gold);
        var enabledCheck = new CheckBox
        {
            Name = "CECutInEnabled",
            Text = "Ativar Cut-in cinematográfico ao vencer Clash",
            ButtonPressed = draft.Enabled
        };
        enabledCheck.AddThemeFontSizeOverride("font_size", 18);
        Place(enabledCheck, leftCtrl, 20, 52, 580, 38);

        var looksLeftCheck = new CheckBox
        {
            Name = "CECutInLooksLeft",
            Text = "Rosto olha para a esquerda (inverter na faixa)",
            ButtonPressed = draft.LooksLeft
        };
        looksLeftCheck.AddThemeFontSizeOverride("font_size", 18);
        Place(looksLeftCheck, leftCtrl, 20, 96, 580, 38);

        var sourceLbl = Label(leftCtrl, "", 20, 144, 580, 52, 16, Paper);
        sourceLbl.Name = "CECutInSourceLabel";
        sourceLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        var importBtn = Btn(leftCtrl, "Importar imagem exclusiva (PNG)…", 20, 212, 340, 46, () => { });
        importBtn.Name = "CECutInImportImage";

        var usePortraitBtn = Btn(leftCtrl, "Usar foto de perfil", 374, 212, 226, 46, () => { });
        usePortraitBtn.Name = "CECutInUsePortrait";

        var autoHint = Label(leftCtrl,
            "Personagens novos já ganham Cut-in automático usando a foto de perfil e a Cor Base. Só ajuste se quiser destacar o olhar ou usar outra arte.",
            20, 272, 580, 68, 15, Dim);
        autoHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        Label(rightCtrl, "TOMADA DO ROSTO E PROPORÇÃO", 20, 14, 608, 26, 19, Gold);

        SpinBox MakeCutInSpin(string name, string caption, float top, double min, double max, double step, double val)
        {
            Label(rightCtrl, caption, 20, top + 4, 340, 34, 17, Paper);
            var spin = new SpinBox
            {
                Name = name,
                MinValue = min,
                MaxValue = max,
                Step = step,
                Value = val,
                CustomMinimumSize = new(160, 42)
            };
            spin.GetLineEdit().AddThemeFontSizeOverride("font_size", 20);
            Place(spin, rightCtrl, 370, top, 250, 42);
            return spin;
        }

        var focusXSpin = MakeCutInSpin("CECutInFocusX", "Foco Horizontal (X):", 56, CharacterCutInSettings.MinFocus, CharacterCutInSettings.MaxFocus, 0.01, draft.FocusX);
        var focusYSpin = MakeCutInSpin("CECutInFocusY", "Foco Vertical (Y):", 110, CharacterCutInSettings.MinFocus, CharacterCutInSettings.MaxFocus, 0.01, draft.FocusY);
        var cropSpin = MakeCutInSpin("CECutInCropWidth", "Zoom / Proporção do rosto:", 164, CharacterCutInSettings.MinCrop, CharacterCutInSettings.MaxCrop, 0.02, draft.CropWidth);

        var presetRow = Place(new HBoxContainer(), rightCtrl, 20, 222, 608, 42);
        presetRow.AddThemeConstantOverride("separation", 8);
        Button QuickPreset(string title, float crop, float fy)
        {
            var b = new Button { Text = title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
            b.Pressed += () =>
            {
                draft = draft with { CropWidth = crop, FocusY = current.AutoFocus ? livePreview.Settings.FocusY : fy };
                RefreshAllCutIn();
            };
            presetRow.AddChild(b);
            return b;
        }
        QuickPreset("Close Olhos", 0.28f, 0.36f);
        QuickPreset("Rosto Médio", 0.50f, 0.38f);
        QuickPreset("Busto Amplo", 0.78f, 0.44f);

        void RefreshAllCutIn(bool syncSpins = true)
        {
            syncLock = true;
            draft = draft with
            {
                FocusX = Math.Clamp(draft.FocusX, CharacterCutInSettings.MinFocus, CharacterCutInSettings.MaxFocus),
                FocusY = Math.Clamp(draft.FocusY, CharacterCutInSettings.MinFocus, CharacterCutInSettings.MaxFocus),
                CropWidth = Math.Clamp(draft.CropWidth, CharacterCutInSettings.MinCrop, CharacterCutInSettings.MaxCrop)
            };
            livePreview.Settings = draft.AutoFocus ? draft with { LooksLeft = !previewAsPlayer } : draft;
            livePreview.Accent = CutInBandRenderer.AccentFor(charId, CharacterThemeColor.Read(doc, previewAsPlayer ? "player" : "enemy"));
            livePreview.PreviewAsPlayer = previewAsPlayer;
            livePreview.Portrait = ResolvePreviewTex(draft.ImagePath);
            livePreview.QueueRedraw();

            sideBtn.Text = previewAsPlayer ? "Lado: Aliado (Esq)" : "Lado: Rival (Dir)";
            sourceLbl.Text = string.IsNullOrWhiteSpace(draft.ImagePath)
                ? "Fonte atual: Foto de perfil do personagem (Automático)"
                : $"Fonte atual: Imagem exclusiva ({System.IO.Path.GetFileName(draft.ImagePath)})";

            if (syncSpins)
            {
                enabledCheck.ButtonPressed = draft.Enabled;
                looksLeftCheck.ButtonPressed = draft.LooksLeft;
                focusXSpin.Value = draft.FocusX;
                focusYSpin.Value = draft.FocusY;
                cropSpin.Value = draft.CropWidth;
            }
            syncLock = false;
        }

        livePreview.DragFocusChanged = (fx, fy) =>
        {
            draft = draft with { FocusX = fx, FocusY = fy };
            RefreshAllCutIn();
        };

        sideBtn.Pressed += () =>
        {
            previewAsPlayer = !previewAsPlayer;
            RefreshAllCutIn(syncSpins: false);
        };
        enabledCheck.Toggled += on =>
        {
            if (syncLock) return;
            draft = draft with { Enabled = on };
            RefreshAllCutIn(syncSpins: false);
        };
        looksLeftCheck.Toggled += on =>
        {
            if (syncLock) return;
            draft = draft with { LooksLeft = on, AutoFocus = false };
            RefreshAllCutIn(syncSpins: false);
        };
        focusXSpin.ValueChanged += v =>
        {
            if (syncLock) return;
            draft = draft with { FocusX = (float)v };
            RefreshAllCutIn(syncSpins: false);
        };
        focusYSpin.ValueChanged += v =>
        {
            if (syncLock) return;
            draft = draft with { FocusY = (float)v };
            RefreshAllCutIn(syncSpins: false);
        };
        cropSpin.ValueChanged += v =>
        {
            if (syncLock) return;
            draft = draft with { CropWidth = (float)v };
            RefreshAllCutIn(syncSpins: false);
        };

        importBtn.Pressed += () => ChoosePngs("Escolher imagem exclusiva de Cut-in (PNG)", files =>
        {
            if (files.Length == 0) return;
            string path = CopySprite(files[0]);
            draft = CutInBandRenderer.FramePortrait(draft with { ImagePath = path }, ResolvePreviewTex(path));
            RefreshAllCutIn();
        }, multiple: false);

        usePortraitBtn.Pressed += () =>
        {
            draft = CutInBandRenderer.FramePortrait(draft with { ImagePath = "" }, ResolvePreviewTex(""));
            RefreshAllCutIn();
        };

        var resetBtn = Btn(rightCtrl, "Restaurar automático", 20, 290, 240, 46, () =>
        {
            CharacterCutInSettings.Clear(doc);
            Changed();
            RefreshSheetSummary();
            CloseModal(modal);
            Report("Cut-in restaurado para o enquadramento automático.");
        });
        resetBtn.Name = "CECutInReset";

        var cancelBtn = Btn(rightCtrl, "Cancelar", 296, 290, 136, 46, () => CloseModal(modal));
        cancelBtn.Name = "CECutInCancel";

        var applyBtn = Btn(rightCtrl, "Aplicar na ficha", 444, 290, 184, 46, () =>
        {
            CharacterCutInSettings.Write(doc, draft with { IsExplicit = true });
            Changed();
            RefreshSheetSummary();
            CloseModal(modal);
            Report("Cut-in de Clash aplicado. Salve a ficha para manter.");
        });
        applyBtn.Name = "CECutInApply";
        IAPunkWorkshopTheme.Emphasize(applyBtn, IAPunkTile.Player);

        RefreshAllCutIn();
        AuthoringUiStyle.Apply(modal);
    }
}
