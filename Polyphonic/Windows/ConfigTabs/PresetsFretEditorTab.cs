using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders the Presets &amp; Fret Editor tab, including JSON import/export dialogs.
/// </summary>
internal sealed class PresetsFretEditorTab
{
    private static readonly (string Name, int[] Tuning)[] TuningPresets =
    [
        ("Standard (EADGBE)", PitchConstants.StandardTuning),
        ("Drop D (DADGBE)", PitchConstants.DropDTuning),
        ("DADGAD", PitchConstants.DadgadTuning),
        ("Open G (DGDGBD)", PitchConstants.OpenGTuning),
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

        var presetTitles = presets.Select(p => p.Title).ToArray();
        ImGui.SetNextItemWidth(280f);
        if (ImGui.Combo("Active Preset", ref selectedIdx, presetTitles, presetTitles.Length))
        {
            this.controller.SelectPreset(presets[selectedIdx].Title);
            this.editorPageIndex = Math.Clamp(this.editorPageIndex, 0, presets[selectedIdx].Pages.Count - 1);
            this.configuration.Save();
        }

        ImGui.SameLine();
        if (ImGui.Button("New##PresetNew"))
        {
            var copy = new SongPreset
            {
                Title = $"Custom Preset {presets.Count + 1}",
                Author = "Player",
                Capo = this.configuration.Capo,
            };
            copy.Sanitize();
            presets.Add(copy);
            this.controller.SelectPreset(copy.Title);
            this.configuration.Save();
        }

        ImGui.SameLine();
        if (ImGui.Button("Duplicate##PresetDup"))
        {
            var clone = presets[selectedIdx].Clone();
            clone.Title = $"{clone.Title} (Copy)";
            clone.Sanitize();
            presets.Add(clone);
            this.controller.SelectPreset(clone.Title);
            this.configuration.Save();
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(presets.Count <= 1);
        if (ImGui.Button("Delete##PresetDel"))
        {
            presets.RemoveAt(selectedIdx);
            this.configuration.Sanitize();
            this.controller.SelectPreset(this.configuration.Presets[0].Title);
            this.editorPageIndex = 0;
            this.configuration.Save();
        }
        ImGui.EndDisabled();

        var active = this.controller.ActivePreset;

        // Import / Export toolbar.
        if (ImGui.Button("Export Preset JSON##ExportPreset"))
            this.OpenExportPresetDialog(active);
        ImGui.SameLine();
        if (ImGui.Button("Import Preset JSON##ImportPreset"))
            this.OpenImportPresetDialog();
        ImGui.SameLine();
        if (ImGui.Button("Copy JSON##CopyPresetJson"))
        {
            ImGui.SetClipboardText(PresetSerializer.Serialize(active));
            this.SetPresetStatus("Copied active preset JSON to clipboard.", isError: false);
        }
        ImGui.SameLine();
        if (ImGui.Button("Paste JSON##PastePresetJson"))
            this.TryImportFromClipboard();

        if (!string.IsNullOrEmpty(this.presetStatusMessage))
            ImGui.TextColored(this.presetStatusIsError ? UiPalette.Error : UiPalette.Ok, this.presetStatusMessage);

        ImGui.Separator();

        // Preset metadata & tuning.
        var title = active.Title;
        ImGui.SetNextItemWidth(250f);
        if (ImGui.InputText("Preset Title", ref title, 80, ImGuiInputTextFlags.EnterReturnsTrue) || ImGui.IsItemDeactivatedAfterEdit())
        {
            if (!string.IsNullOrWhiteSpace(title))
            {
                active.Title = title.Trim();
                this.configuration.SelectedPresetName = active.Title;
                this.configuration.Save();
            }
        }

        ImGui.SameLine();
        var tuningIdx = FindTuningIndex(active.Tuning);
        string[] tuningNames = [.. TuningPresets.Select(t => t.Name), "Custom"];
        ImGui.SetNextItemWidth(190f);
        if (ImGui.Combo("Tuning", ref tuningIdx, tuningNames, tuningNames.Length) && tuningIdx < TuningPresets.Length)
        {
            active.Tuning = (int[])TuningPresets[tuningIdx].Tuning.Clone();
            this.controller.RefreshVoicing();
            this.configuration.Save();
        }

        // Page tabs (1..5).
        while (active.Pages.Count < PitchConstants.MaxPageCount)
        {
            var newPage = new ChordBankPage { Name = $"Page {active.Pages.Count + 1}" };
            newPage.Sanitize(active.Pages.Count);
            active.Pages.Add(newPage);
        }

        this.editorPageIndex = Math.Clamp(this.editorPageIndex, 0, active.Pages.Count - 1);
        for (var p = 0; p < active.Pages.Count; p++)
        {
            if (p > 0)
                ImGui.SameLine();

            var isSel = p == this.editorPageIndex;
            if (isSel)
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.68f, 0.16f, 0.46f, 0.95f));
            if (ImGui.SmallButton($"Page {p + 1}##EdPage_{p}"))
            {
                this.editorPageIndex = p;
                this.controller.SelectPage(p);
            }
            if (isSel)
                ImGui.PopStyleColor();
        }

        var page = active.Pages[this.editorPageIndex];
        ImGui.SameLine();
        var pageName = page.Name;
        ImGui.SetNextItemWidth(200f);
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

        ImGui.TableSetupColumn("Slot");
        ImGui.TableSetupColumn("Label");
        ImGui.TableSetupColumn("S6");
        ImGui.TableSetupColumn("S5");
        ImGui.TableSetupColumn("S4");
        ImGui.TableSetupColumn("S3");
        ImGui.TableSetupColumn("S2");
        ImGui.TableSetupColumn("S1");
        ImGui.TableSetupColumn("Mask (6..1)");
        ImGui.TableSetupColumn("Resolved Notes");
        ImGui.TableSetupColumn("Test");
        ImGui.TableHeadersRow();

        var editorChanged = false;
        for (var s = 0; s < page.Slots.Count; s++)
        {
            var slot = page.Slots[s];
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(slot.Roman);

            ImGui.TableNextColumn();
            var label = slot.Label;
            ImGui.SetNextItemWidth(76f);
            if (ImGui.InputText($"##SlotLbl_{this.editorPageIndex}_{s}", ref label, 24))
            {
                slot.Label = label;
                editorChanged = true;
            }

            for (var str = 0; str < PitchConstants.StringCount; str++)
            {
                ImGui.TableNextColumn();
                var fretText = slot.Frets[str] < 0 ? "x" : slot.Frets[str].ToString(CultureInfo.InvariantCulture);
                ImGui.SetNextItemWidth(28f);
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
            ImGui.TextColored(resolved.HasFoldedStrings ? UiPalette.Warn : UiPalette.Muted, previewText);

            ImGui.TableNextColumn();
            if (ImGui.SmallButton($"Strum##Audition_{this.editorPageIndex}_{s}"))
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
            "Export Preset JSON",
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
                    this.SetPresetStatus($"Exported preset to {path}", isError: false);
                }
                catch (Exception ex)
                {
                    this.SetPresetStatus($"Export failed: {ex.Message}", isError: true);
                }
            },
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            isModal: true);
    }

    private void OpenImportPresetDialog()
    {
        this.fileDialogManager.OpenFileDialog(
            "Import Preset JSON",
            "Preset JSON{.poly.json,.json}",
            (ok, paths) =>
            {
                if (!ok || paths.Count == 0)
                    return;

                try
                {
                    var json = File.ReadAllText(paths[0]);
                    var imported = PresetSerializer.Deserialize(json);
                    this.AddOrReplaceImportedPreset(imported);
                    this.SetPresetStatus($"Imported preset '{imported.Title}'.", isError: false);
                }
                catch (Exception ex)
                {
                    this.SetPresetStatus($"Import failed: {ex.Message}", isError: true);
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
                this.SetPresetStatus("Clipboard is empty.", isError: true);
                return;
            }

            var imported = PresetSerializer.Deserialize(text);
            this.AddOrReplaceImportedPreset(imported);
            this.SetPresetStatus($"Imported '{imported.Title}' from clipboard.", isError: false);
        }
        catch (Exception ex)
        {
            this.SetPresetStatus($"Clipboard import failed: {ex.Message}", isError: true);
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
