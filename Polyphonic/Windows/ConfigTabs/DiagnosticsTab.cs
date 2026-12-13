using Dalamud.Bindings.ImGui;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders live performance, signature, and pluck/strum test diagnostics.
/// </summary>
internal sealed class DiagnosticsTab
{
    private readonly IDispatchController controller;

    public DiagnosticsTab(IDispatchController controller)
    {
        this.controller = controller;
    }

    public void Draw()
    {
        var snap = this.controller.GetDiagnosticsSnapshot();

        ImGui.TextColored(UiPalette.Section, "Live Performance & Dispatch State");
        ImGui.TextUnformatted($"Performing: {snap.IsPerforming}   |   Armed: {snap.IsArmed}   |   Vanilla UI Hidden: {snap.VanillaUiHidden}");
        ImGui.TextUnformatted($"Local Audio Engine: {snap.AudioBackendDetail}");
        ImGui.TextUnformatted($"Guitar Voices: {snap.ActiveLocalVoices}/6   |   Dynamic Poly Pool: {snap.ActivePolyVoices}/{snap.MaxPolyVoices}");
        ImGui.TextUnformatted($"PerfMgr FIFO Depth: {snap.FifoDepth}/{snap.FifoCapacity}   |   Total Dispatched: {snap.TotalNotesDispatched}   |   FIFO Drops Prevented: {snap.TotalFifoDropsPrevented}");
        ImGui.TextUnformatted($"Last Network Note: {snap.LastNetworkNote} (wire {snap.LastNetworkWire})");
        if (!string.IsNullOrWhiteSpace(snap.LastError))
            ImGui.TextColored(UiPalette.Error, $"Last Error: {snap.LastError}");

        ImGui.Spacing();
        ImGui.TextColored(UiPalette.Section, "Active Instrument (Perform EXD)");
        if (snap.ActiveInstrument is { } inst)
        {
            ImGui.TextUnformatted($"RowId #{inst.RowId}: {inst.Name}   |   Group: {inst.PerformGroup}   |   ToneIndex: {inst.ToneIndex}");
            ImGui.TextUnformatted($"SCD Path: {inst.ScdPath}");
            ImGui.TextColored(inst.IsSustained ? UiPalette.Warn : UiPalette.Ok, $"Sustain Flag (Perform +0x24 & 1): {inst.IsSustained}");
        }
        else
        {
            ImGui.TextColored(UiPalette.Warn, "No active Perform EXD instrument resolved.");
        }

        if (ImGui.Button("Refresh Instruments EXD##DiagRefreshInst"))
            this.controller.NativeBridge.RefreshInstruments();

        ImGui.Spacing();
        ImGui.TextColored(UiPalette.Section, $"Signature Resolution ({snap.SignaturesResolved}/{snap.TotalSignatures})");

        if (ImGui.BeginTable("DiagSignaturesTable", 4, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Signature");
            ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, 70f);
            ImGui.TableSetupColumn("Address", ImGuiTableColumnFlags.WidthFixed, 130f);
            ImGui.TableSetupColumn("Notes");
            ImGui.TableHeadersRow();

            foreach (var sig in snap.Signatures)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(sig.Name);

                ImGui.TableNextColumn();
                ImGui.TextColored(sig.Resolved ? UiPalette.Ok : UiPalette.Error, sig.Resolved ? "OK" : "MISSING");

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(sig.AddressHex);

                ImGui.TableNextColumn();
                ImGui.TextColored(UiPalette.Muted, sig.Notes);
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextColored(UiPalette.Section, "Test Pluck & Strum");
        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            if (i > 0)
                ImGui.SameLine();
            var stringNum = PitchConstants.StringCount - i;
            if (ImGui.Button($"Test Pluck S{stringNum}##DiagPluck_{stringNum}"))
                this.controller.TriggerPluck(i);
        }

        if (ImGui.Button("Test Strum Down##DiagStrumDown"))
            this.controller.TriggerStrum(StrumDirection.Down);
        ImGui.SameLine();
        if (ImGui.Button("Test Strum Up##DiagStrumUp"))
            this.controller.TriggerStrum(StrumDirection.Up);
        ImGui.SameLine();
        if (ImGui.Button("Stop All / Palm Mute##DiagStopAll"))
            this.controller.TriggerPalmMute();
    }
}
