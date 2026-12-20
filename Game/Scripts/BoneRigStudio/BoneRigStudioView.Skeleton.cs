using Godot;

namespace Threadbound.BoneRigStudio;

/// <summary>
/// Skeletons without sprites: the "Novo esqueleto" dialog (humanoid template or empty), adding/removing bones,
/// renaming a bone's id and editing the capsule drawn in place of a missing sprite.
/// </summary>
internal sealed partial class BoneRigStudioView
{
    private LineEdit boneIdEdit = null!;
    private Label shapeHeader = null!, shapeHint = null!;
    private GridContainer shapeGrid = null!;
    private SpinBox shapeAxSpin = null!, shapeAySpin = null!, shapeBxSpin = null!, shapeBySpin = null!, shapeRadiusSpin = null!;
    private Button removeBoneButton = null!;

    // ---------------------------------------------------------------- new skeleton

    private void ShowNewSkeletonDialog() => ConfirmUnsaved(OpenNewSkeletonDialog);

    private void OpenNewSkeletonDialog()
    {
        var dialog = new ConfirmationDialog { Title = "Novo esqueleto", OkButtonText = "Criar", CancelButtonText = "Cancelar", MinSize = new Vector2I(520, 0), DialogHideOnOk = false };
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        dialog.AddChild(column);

        column.AddChild(Caption("Nome do personagem (vira a pasta em CharacterLibrary/Parts)"));
        var nameEdit = new LineEdit { PlaceholderText = "ex.: ninja", CustomMinimumSize = new Vector2(0, 34) };
        column.AddChild(nameEdit);

        column.AddChild(Caption("Começar com"));
        var templateOption = new OptionButton { FocusMode = FocusModeEnum.None };
        templateOption.AddItem($"Humanoide ({BoneRigTemplates.HumanoidBoneCount} partes, mesmos ossos do cyborg)");
        templateOption.AddItem("Vazio (só um osso raiz)");
        column.AddChild(templateOption);

        var copyAnimations = new CheckBox { Text = "Trazer as animações do cyborg", ButtonPressed = true, FocusMode = FocusModeEnum.None };
        column.AddChild(copyAnimations);

        var explain = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(480, 0) };
        explain.AddThemeFontSizeOverride("font_size", 13);
        explain.AddThemeColorOverride("font_color", IAPunkTheme.Muted);
        column.AddChild(explain);

        var error = new Label();
        error.AddThemeColorOverride("font_color", IAPunkTheme.Coral);
        column.AddChild(error);

        void Explain()
        {
            bool humanoid = templateOption.Selected == 0;
            copyAnimations.Disabled = !humanoid;
            explain.Text = humanoid
                ? "Quadril, tórax, cabeça, braços, pernas e rosto com as mesmas juntas e nomes do cyborg. "
                  + "As animações do cyborg funcionam nele sem mudar nada. Cada osso aparece como uma forma de manequim "
                  + "até existir um PNG com o nome dele (ex.: 10-torso.png veste o osso \"torso\")."
                : "Começa com um único osso. Use \"+ Osso filho\" para montar a estrutura (cauda, asas, quatro patas...). "
                  + "Os nomes dos ossos são seus, então as animações do cyborg não se aplicam.";
        }
        templateOption.ItemSelected += _ => Explain();
        Explain();

        AddChild(dialog);
        dialog.Confirmed += () =>
        {
            string? character = BoneRigTemplates.Slug(nameEdit.Text);
            if (character is null)
            {
                error.Text = "Nome inválido: use letras, números, - ou _.";
                return;
            }
            var template = templateOption.Selected == 0 ? SkeletonTemplate.Humanoid : SkeletonTemplate.Empty;
            try
            {
                BoneRigTemplates.CreateOnDisk(character, template, copyAnimations.ButtonPressed, partsRootOverride);
            }
            catch (Exception ex)
            {
                error.Text = ex.Message;
                return;
            }
            dialog.Hide();
            dialog.QueueFree();
            doc = null;
            RefreshCharacterList();
            LoadCharacter(character);
            skeletonCheck.ButtonPressed = true;
            SetStatus($"Esqueleto \"{character}\" criado. Modo esqueleto: arraste juntas; Shift move a forma, Ctrl estica a ponta.");
        };
        dialog.Canceled += () => dialog.QueueFree();
        dialog.PopupCentered();
        nameEdit.GrabFocus();
    }

    // ---------------------------------------------------------------- bones

    private void AddChildBone()
    {
        if (doc is null) return;
        PushUndo("add-bone");
        var bone = BoneRigTemplates.NewChild(doc, SelectedBone);
        doc.Bones.Add(bone);
        selected = bone.Id;
        dirty = true;
        RefreshBoneTree();
        RefreshView();
        RefreshInspector();
        canvas.FitIfAuto();
        SetStatus($"Osso \"{bone.Id}\" criado{(bone.Parent is null ? "" : " como filho de " + Label(doc.Bone(bone.Parent)!))}.");
    }

    private void RemoveBone()
    {
        if (doc is null || SelectedBone is not { } bone) return;
        if (doc.Bones.Count <= 1) { SetStatus("O esqueleto precisa de pelo menos um osso.", true); return; }
        PushUndo("remove-bone");
        foreach (var child in doc.Bones.Where(b => b.Parent == bone.Id)) child.Parent = bone.Parent;
        doc.Bones.Remove(bone);
        foreach (var animation in doc.Animations) animation.Tracks.RemoveAll(t => t.Bone == bone.Id);
        selected = bone.Parent ?? doc.Bones.FirstOrDefault()?.Id;
        dirty = true;
        RefreshBoneTree();
        RefreshView();
        RefreshInspector();
        SetStatus(canvas.HasSprite(bone)
            ? $"Osso \"{Label(bone)}\" removido. O PNG continua na pasta e volta como osso novo ao reabrir (Ctrl+Z desfaz)."
            : $"Osso \"{Label(bone)}\" removido; os filhos passaram para o pai dele (Ctrl+Z desfaz).");
    }

    /// <summary>Renames a bone id everywhere (children, animation tracks). Ids are what animations and PNG names match on.</summary>
    private void RenameBoneId(string text)
    {
        if (updatingUi || doc is null || SelectedBone is not { } bone) return;
        string? id = BoneRigTemplates.Slug(text);
        if (id is null || id == bone.Id)
        {
            if (id is null) SetStatus("ID inválido: use letras minúsculas, números, - ou _.", true);
            RefreshInspector();
            return;
        }
        if (doc.Bone(id) is not null) { SetStatus($"Já existe um osso \"{id}\".", true); RefreshInspector(); return; }
        PushUndo("rename-id");
        string old = bone.Id;
        bone.Id = id;
        foreach (var child in doc.Bones.Where(b => b.Parent == old)) child.Parent = id;
        foreach (var track in doc.Animations.SelectMany(a => a.Tracks).Where(t => t.Bone == old)) track.Bone = id;
        selected = id;
        dirty = true;
        RefreshBoneTree();
        RefreshView();
        RefreshInspector();
        SetStatus($"ID \"{old}\" → \"{id}\". Um PNG chamado NN-{id}.png veste este osso.");
    }

    private void EditShape(string tag, Action<RigShape> apply)
    {
        if (updatingUi || SelectedBone is not { } bone) return;
        PushUndo(tag);
        bone.Shape ??= new RigShape(bone.PivotX, bone.PivotY, bone.PivotX, bone.PivotY, 10f);
        apply(bone.Shape);
        MarkDirty();
    }

    // ---------------------------------------------------------------- ui

    private void BuildBoneButtons(VBoxContainer column)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        column.AddChild(row);
        SmallButton(row, "+ Osso filho", AddChildBone, "Cria um osso pendurado no selecionado (sem sprite)").SizeFlagsHorizontal = SizeFlags.ExpandFill;
        removeBoneButton = SmallButton(row, "Remover", RemoveBone, "Remove o osso selecionado; os filhos passam para o pai dele");
        removeBoneButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    private void BuildIdRow(GridContainer grid)
    {
        grid.AddChild(Caption("ID"));
        boneIdEdit = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "Nome interno: as animações e os PNGs (NN-id.png) usam este nome" };
        boneIdEdit.TextSubmitted += text => { RenameBoneId(text); boneIdEdit.ReleaseFocus(); };
        boneIdEdit.FocusExited += () => RenameBoneId(boneIdEdit.Text);
        grid.AddChild(boneIdEdit);
    }

    private void BuildShapeSection(VBoxContainer column)
    {
        shapeHeader = Header("FORMA (osso sem sprite)");
        column.AddChild(shapeHeader);
        shapeGrid = Grid(column);
        shapeGrid.AddChild(Caption("Início X"));
        shapeAxSpin = Spin(shapeGrid, -4000, 4000, 1);
        shapeAxSpin.ValueChanged += v => EditShape("shape", s => s.AX = (float)v);
        shapeGrid.AddChild(Caption("Início Y"));
        shapeAySpin = Spin(shapeGrid, -4000, 4000, 1);
        shapeAySpin.ValueChanged += v => EditShape("shape", s => s.AY = (float)v);
        shapeGrid.AddChild(Caption("Ponta X"));
        shapeBxSpin = Spin(shapeGrid, -4000, 4000, 1);
        shapeBxSpin.ValueChanged += v => EditShape("shape", s => s.BX = (float)v);
        shapeGrid.AddChild(Caption("Ponta Y"));
        shapeBySpin = Spin(shapeGrid, -4000, 4000, 1);
        shapeBySpin.ValueChanged += v => EditShape("shape", s => s.BY = (float)v);
        shapeGrid.AddChild(Caption("Espessura"));
        shapeRadiusSpin = Spin(shapeGrid, 1, 500, 1);
        shapeRadiusSpin.TooltipText = "Raio da cápsula";
        shapeRadiusSpin.ValueChanged += v => EditShape("shape-r", s => s.Radius = (float)v);
        shapeHint = new Label { Text = "Modo esqueleto: Shift+arrastar move a forma,\nCtrl+arrastar estica a ponta.", AutowrapMode = TextServer.AutowrapMode.Off };
        shapeHint.AddThemeFontSizeOverride("font_size", 12);
        shapeHint.AddThemeColorOverride("font_color", IAPunkTheme.Muted);
        column.AddChild(shapeHint);
    }

    /// <summary>Called by <see cref="RefreshInspector"/> while <c>updatingUi</c> is set.</summary>
    private void RefreshSkeletonFields(RigBone? bone)
    {
        SetEnabled(boneIdEdit, bone is not null);
        SetEnabled(removeBoneButton, bone is not null && doc is { Bones.Count: > 1 });
        if (!boneIdEdit.HasFocus()) boneIdEdit.Text = bone?.Id ?? "";
        bool bare = bone is not null && !canvas.HasSprite(bone);
        shapeHeader.Visible = shapeGrid.Visible = shapeHint.Visible = bare;
        if (!bare) return;
        var shape = bone!.Shape ?? new RigShape(bone.PivotX, bone.PivotY, bone.PivotX, bone.PivotY, 10f);
        shapeAxSpin.Value = shape.AX;
        shapeAySpin.Value = shape.AY;
        shapeBxSpin.Value = shape.BX;
        shapeBySpin.Value = shape.BY;
        shapeRadiusSpin.Value = shape.Radius;
    }
}
