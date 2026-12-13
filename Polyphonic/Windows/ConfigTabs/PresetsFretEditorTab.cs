using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders the Chords &amp; Presets tab with card-based preset management and live fret editor.
/// </summary>
internal sealed class PresetsFretEditorTab
{
    private static readonly (string Key, int[] Tuning)[] TuningPresets =
    [
        ("presets.tuning.standard", PitchConstants.StandardTuning),
        ("presets.tuning.dropd", PitchConstants.DropDTuning),
        ("presets.tuning.dadgad", PitchConstants.DadgadTuning),
        ("presets.tuning.openg", PitchConstants.OpenGTuning),
    ];

    private readonly Configuration configuration;
    private readonly IDispatchController controller;
    private readonly FileDialogManager fileDialogManager;
    private readonly VoicingEngine previewVoicing = new();

    private int editorPageIndex;
    private string? presetStatusMessage;
    private bool presetStatusIsError;

    public PresetsFretEditorTab(
        Configuration configuration,
        IDispatchController controller,
        FileDialogManager fileDialogManager)
    {
        this.configuration = configuration;
        this.controller = controller;
        this.fileDialogManager = fileDialogManager;
    }

    public void Draw()
    {
        var presets = this.configuration.Presets;
        if (presets.Count == 0)
        {
            this.configuration.Sanitize();
            presets = this.configuration.Presets;
        }

        var selectedIdx = presets.FindIndex(p => string.Equals(p.Title, this.configuration.SelectedPresetName, StringComparison.OrdinalIgnoreCase));
        if (selectedIdx < 0)
            selectedIdx = 0;

        this.DrawManagerCard(presets, ref selectedIdx);
        ImGui.Spacing();

        var active = this.controller.ActivePreset;
        this.DrawEditorCard(active);
    }

    private void DrawManagerCard(List<SongPreset> presets, ref int selectedIdx)
    {
        using var card = PolyWidgets.Card("PresetsManagerCard");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.FolderOpen,
            Loc.T("presets.card.manager"),
            Loc.T("presets.card.manager_sub"));

        var presetTitles = presets.Select(p => p.Title).ToArray();
        var comboW = MathF.Min(PolyTheme.Px(260f), MathF.Max(PolyTheme.Px(140f), ImGui.GetContentRegionAvail().X * 0.42f));
        ImGui.SetNextItemWidth(comboW);
        if (ImGui.Combo($"{Loc.T("presets.active")}##ActivePresetCombo", ref selectedIdx, presetTitles, presetTitles.Length))
        {
            this.controller.SelectPreset(presets[selectedIdx].Title);
            this.editorPageIndex = Math.Clamp(this.editorPageIndex, 0, presets[selectedIdx].Pages.Count - 1);
            this.configuration.Save();
        }

        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("presets.btn.new")}##PresetNew"))
        {
            var copy = new SongPreset
            {
                Title = Loc.Tf("presets.new_name", presets.Count + 1),
                Author = "Player",
                Capo = this.configuration.Capo,
            };
            copy.Sanitize();
            presets.Add(copy);
            this.controller.SelectPreset(copy.Title);
            this.configuration.Save();
        }

        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("presets.btn.duplicate")}##PresetDup"))
        {
            var clone = presets[selectedIdx].Clone();
            clone.Title = Loc.Tf("presets.copy_suffix", clone.Title);
            clone.Sanitize();
            presets.Add(clone);
            this.controller.SelectPreset(clone.Title);
            this.configuration.Save();
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(presets.Count <= 1);
        if (ImGui.Button($"{Loc.T("presets.btn.delete")}##PresetDel"))
        {
            presets.RemoveAt(selectedIdx);
            this.configuration.Sanitize();
            this.controller.SelectPreset(this.configuration.Presets[0].Title);
            this.editorPageIndex = 0;
            this.configuration.Save();
        }
        ImGui.EndDisabled();

        var active = this.controller.ActivePreset;
        if (ImGui.Button($"{Loc.T("presets.btn.export")}##ExportPreset"))
            this.OpenExportPresetDialog(active);
        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("presets.btn.import")}##ImportPreset"))
            this.OpenImportPresetDialog();
        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("presets.btn.copy")}##CopyPresetJson"))
        {
            ImGui.SetClipboardText(PresetSerializer.Serialize(active));
            this.SetPresetStatus(Loc.T("presets.status.copied"), isError: false);
        }
        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("presets.btn.paste")}##PastePresetJson"))
            this.TryImportFromClipboard();

        if (!string.IsNullOrEmpty(this.presetStatusMessage))
        {
            ImGui.Spacing();
            ImGui.TextColored(this.presetStatusIsError ? UiPalette.Error : UiPalette.Ok, this.presetStatusMessage);
        }

        PolyTheme.SubtleDivider();

        var availW = ImGui.GetContentRegionAvail().X;
        var halfInputW = MathF.Min(PolyTheme.Px(220f), MathF.Max(PolyTheme.Px(120f), availW * 0.32f));
        var title = active.Title;
        ImGui.SetNextItemWidth(halfInputW);
        if (ImGui.InputText($"{Loc.T("presets.title")}##PresetTitleInput", ref title, 80, ImGuiInputTextFlags.EnterReturnsTrue) ||
            ImGui.IsItemDeactivatedAfterEdit())
        {
            if (!string.IsNullOrWhiteSpace(title))
            {
                active.Title = title.Trim();
                this.configuration.SelectedPresetName = active.Title;
                this.configuration.Save();
            }
        }

        ImGui.SameLine(0f, PolyTheme.Px(14f));
        var tuningIdx = FindTuningIndex(active.Tuning);
        string[] tuningNames = [.. TuningPresets.Select(t => Loc.T(t.Key)), Loc.T("presets.tuning.custom")];
        ImGui.SetNextItemWidth(MathF.Min(PolyTheme.Px(190f), MathF.Max(PolyTheme.Px(120f), availW * 0.28f)));
        if (ImGui.Combo($"{Loc.T("presets.tuning")}##PresetTuningCombo", ref tuningIdx, tuningNames, tuningNames.Length) &&
            tuningIdx < TuningPresets.Length)
        {
            active.Tuning = (int[])TuningPresets[tuningIdx].Tuning.Clone();
            this.controller.RefreshVoicing();
            this.configuration.Save();
        }
    }

    private void DrawEditorCard(SongPreset active)
    {
        using var card = PolyWidgets.Card("PresetsFretEditorCard");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.Guitar,
            Loc.T("presets.card.editor"),
            Loc.T("presets.card.editor_sub"));

        while (active.Pages.Count < PitchConstants.MaxPageCount)
        {
            var newPage = new ChordBankPage { Name = $"Page {active.Pages.Count + 1}" };
            newPage.Sanitize(active.Pages.Count);
            active.Pages.Add(newPage);
        }

        this.editorPageIndex = Math.Clamp(this.editorPageIndex, 0, active.Pages.Count - 1);
        var pageLabels = new string[active.Pages.Count];
        for (var p = 0; p < active.Pages.Count; p++)
            pageLabels[p] = Loc.Tf("presets.page_btn", p + 1);

        var pageSegW = Math.Clamp(ImGui.GetContentRegionAvail().X - PolyTheme.Px(140f), PolyTheme.Px(260f), PolyTheme.Px(400f));
        if (PolyWidgets.SegmentedControl("##EdPageSeg", pageLabels, ref this.editorPageIndex, pageSegW))
            this.controller.SelectPage(this.editorPageIndex);

        var page = active.Pages[this.editorPageIndex];
        ImGui.SameLine(0f, PolyTheme.Px(10f));
        var pageName = page.Name;
        ImGui.SetNextItemWidth(MathF.Max(PolyTheme.Px(110f), ImGui.GetContentRegionAvail().X));
        if (ImGui.InputText("##EdPageName", ref pageName, 48, ImGuiInputTextFlags.EnterReturnsTrue) || ImGui.IsItemDeactivatedAfterEdit())
        {
            if (!string.IsNullOrWhiteSpace(pageName))
            {
                page.Name = pageName.Trim();
                this.configuration.Save();
            }
        }

        ImGui.Spacing();
        this.DrawFretEditorTable(active, page);
    }

    private void DrawFretEditorTable(SongPreset active, ChordBankPage page)
    {
        if (!ImGui.BeginTable("FretEditorTable", 11, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit))
            return;

        ImGui.TableSetupColumn($"{Loc.T("presets.col.slot")}###PColSlot");
        ImGui.TableSetupColumn($"{Loc.T("presets.col.label")}###PColLabel");
        ImGui.TableSetupColumn("S6");
        ImGui.TableSetupColumn("S5");
        ImGui.TableSetupColumn("S4");
        ImGui.TableSetupColumn("S3");
        ImGui.TableSetupColumn("S2");
        ImGui.TableSetupColumn("S1");
        ImGui.TableSetupColumn($"{Loc.T("presets.col.mask")}###PColMask");
        ImGui.TableSetupColumn($"{Loc.T("presets.col.resolved")}###PColResolved");
        ImGui.TableSetupColumn($"{Loc.T("presets.col.test")}###PColTest");
        ImGui.TableHeadersRow();

        var editorChanged = false;
        for (var s = 0; s < page.Slots.Count; s++)
        {
            var slot = page.Slots[s];
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            var slotAvailW = ImGui.GetContentRegionAvail().X;
            var romanSize = ImGui.CalcTextSize(slot.Roman);
            ImGui.AlignTextToFramePadding();
            if (slotAvailW > romanSize.X)
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((slotAvailW - romanSize.X) * 0.5f));
            ImGui.TextUnformatted(slot.Roman);

            ImGui.TableNextColumn();
            var label = slot.Label;
            ImGui.SetNextItemWidth(PolyTheme.Px(72f));
            if (ImGui.InputText($"##SlotLbl_{this.editorPageIndex}_{s}", ref label, 24))
            {
                slot.Label = label;
                editorChanged = true;
            }

            for (var str = 0; str < PitchConstants.StringCount; str++)
            {
                ImGui.TableNextColumn();
                var fretText = slot.Frets[str] < 0 ? "x" : slot.Frets[str].ToString(CultureInfo.InvariantCulture);
                ImGui.SetNextItemWidth(PolyTheme.Px(28f));
                if (ImGui.InputText($"##Fret_{this.editorPageIndex}_{s}_{str}", ref fretText, 4))
                {
                    if (TryParseFretInput(fretText, out var parsedFret))
                    {
                        slot.Frets[str] = parsedFret;
                        editorChanged = true;
                    }
                }
            }

            ImGui.TableNextColumn();
            var maskChars = (slot.StrumMask ?? "111111").PadRight(6, '1').ToCharArray();
            for (var str = 0; str < PitchConstants.StringCount; str++)
            {
                if (str > 0)
                    ImGui.SameLine(0f, 1f);
                var bit = maskChars[str] != '0';
                if (ImGui.Checkbox($"##Mask_{this.editorPageIndex}_{s}_{str}", ref bit))
                {
                    maskChars[str] = bit ? '1' : '0';
                    slot.StrumMask = new string(maskChars, 0, PitchConstants.StringCount);
                    editorChanged = true;
                }
            }

            ImGui.TableNextColumn();
            var resolved = this.previewVoicing.Resolve(
                slot,
                active.Tuning,
                this.configuration.Capo,
                this.configuration.RegisterMode,
                this.configuration.OutOfRangePolicy);
            var previewText = string.Join(" ", resolved.Strings.Select(rs => rs.IsMuted ? "x" : rs.NoteName));
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(resolved.HasFoldedStrings ? UiPalette.Warn : UiPalette.Muted, previewText);

            ImGui.TableNextColumn();
            if (ImGui.Button($"{Loc.T("presets.btn.strum")}##Audition_{this.editorPageIndex}_{s}"))
            {
                this.controller.SelectPage(this.editorPageIndex);
                this.controller.SelectChordSlot(s);
                this.controller.TriggerStrum(StrumDirection.Down);
            }
        }

        ImGui.EndTable();

        if (editorChanged)
        {
            this.controller.RefreshVoicing();
            this.configuration.Save();
        }
    }

    private void OpenExportPresetDialog(SongPreset preset)
    {
        var safeName = string.Concat(preset.Title.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        this.fileDialogManager.SaveFileDialog(
            Loc.T("presets.dialog.export"),
            ".poly.json,.json",
            $"{safeName}.poly.json",
            ".json",
            (ok, path) =>
            {
                if (!ok || string.IsNullOrWhiteSpace(path))
                    return;

                try
                {
                    File.WriteAllText(path, PresetSerializer.Serialize(preset));
                    this.SetPresetStatus(Loc.Tf("presets.status.exported", path), isError: false);
                }
                catch (Exception ex)
                {
                    this.SetPresetStatus(Loc.Tf("presets.status.export_failed", ex.Message), isError: true);
                }
            },
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            isModal: true);
    }

    private void OpenImportPresetDialog()
    {
        this.fileDialogManager.OpenFileDialog(
            Loc.T("presets.dialog.import"),
            Loc.T("presets.dialog.filter"),
            (ok, paths) =>
            {
                if (!ok || paths.Count == 0)
                    return;

                try
                {
                    var json = File.ReadAllText(paths[0]);
                    var imported = PresetSerializer.Deserialize(json);
                    this.AddOrReplaceImportedPreset(imported);
                    this.SetPresetStatus(Loc.Tf("presets.status.imported", imported.Title), isError: false);
                }
                catch (Exception ex)
                {
                    this.SetPresetStatus(Loc.Tf("presets.status.import_failed", ex.Message), isError: true);
                }
            },
            1,
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            isModal: true);
    }

    private void TryImportFromClipboard()
    {
        try
        {
            var text = ImGui.GetClipboardText();
            if (string.IsNullOrWhiteSpace(text))
            {
                this.SetPresetStatus(Loc.T("presets.status.clipboard_empty"), isError: true);
                return;
            }

            var imported = PresetSerializer.Deserialize(text);
            this.AddOrReplaceImportedPreset(imported);
            this.SetPresetStatus(Loc.Tf("presets.status.clipboard_ok", imported.Title), isError: false);
        }
        catch (Exception ex)
        {
            this.SetPresetStatus(Loc.Tf("presets.status.clipboard_failed", ex.Message), isError: true);
        }
    }

    private void AddOrReplaceImportedPreset(SongPreset imported)
    {
        var idx = this.configuration.Presets.FindIndex(
            p => string.Equals(p.Title, imported.Title, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
            this.configuration.Presets[idx] = imported;
        else
            this.configuration.Presets.Add(imported);

        this.controller.SelectPreset(imported.Title);
        this.editorPageIndex = 0;
        this.configuration.Save();
    }

    private void SetPresetStatus(string message, bool isError)
    {
        this.presetStatusMessage = message;
        this.presetStatusIsError = isError;
    }

    private static bool TryParseFretInput(string raw, out int fret)
    {
        var trimmed = raw.Trim();
        if (string.Equals(trimmed, "x", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "-1", StringComparison.Ordinal))
        {
            fret = -1;
            return true;
        }

        if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) &&
            parsed is >= 0 and <= 24)
        {
            fret = parsed;
            return true;
        }

        fret = 0;
        return false;
    }

    private static int FindTuningIndex(int[] tuning)
    {
        for (var i = 0; i < TuningPresets.Length; i++)
        {
            if (tuning.SequenceEqual(TuningPresets[i].Tuning))
                return i;
        }

        return TuningPresets.Length;
    }
}
