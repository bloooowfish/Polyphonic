using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders advanced voicing/input settings, live telemetry, signature resolution, and quick audio tests.
/// </summary>
internal sealed class DiagnosticsTab
{
    private readonly Configuration configuration;
    private readonly IDispatchController controller;

    public DiagnosticsTab(Configuration configuration, IDispatchController controller)
    {
        this.configuration = configuration;
        this.controller = controller;
    }

    public void Draw()
    {
        if (this.DrawAdvancedEngineCard())
            this.configuration.Save();

        ImGui.Spacing();
        var snap = this.controller.GetDiagnosticsSnapshot();
        this.DrawLiveTelemetryCard(snap);

        ImGui.Spacing();
        this.DrawInstrumentExdCard(snap);

        ImGui.Spacing();
        this.DrawSignaturesAndTestCard(snap);
    }

    private bool DrawAdvancedEngineCard()
    {
        var changed = false;
        using var card = PolyWidgets.Card("AdvEngineCard");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.SlidersH,
            Loc.T("adv.card.engine"),
            Loc.T("adv.card.engine_sub"));

        string[] registerLabels =
        [
            Loc.T("adv.reg.written12"),
            Loc.T("adv.reg.low"),
            Loc.T("adv.reg.true_guitar"),
        ];
        var regIndex = (int)this.configuration.RegisterMode;
        PolyWidgets.SettingRowControl(
            "AdvRegMode",
            Loc.T("adv.reg.title"),
            Loc.T("adv.reg.sub"),
            260f,
            _ =>
            {
                if (ImGui.Combo("##AdvRegCombo", ref regIndex, registerLabels, registerLabels.Length))
                {
                    this.configuration.RegisterMode = (RegisterMode)regIndex;
                    changed = true;
                    this.controller.RefreshVoicing();
                }
            });

        PolyTheme.SubtleDivider();

        string[] oorLabels =
        [
            Loc.T("adv.oor.fold"),
            Loc.T("adv.oor.mute"),
            Loc.T("adv.oor.unlocked"),
        ];
        var oorIndex = (int)this.configuration.OutOfRangePolicy;
        PolyWidgets.SettingRowControl(
            "AdvOor",
            Loc.T("adv.oor.title"),
            Loc.T("adv.oor.sub"),
            260f,
            _ =>
            {
                if (ImGui.Combo("##AdvOorCombo", ref oorIndex, oorLabels, oorLabels.Length))
                {
                    this.configuration.OutOfRangePolicy = (OutOfRangePolicy)oorIndex;
                    changed = true;
                    this.controller.RefreshVoicing();
                }
            });

        PolyTheme.SubtleDivider();
        var maxVoices = this.configuration.MaxPolyphonyVoices;
        PolyWidgets.SettingRowControl(
            "AdvMaxVoices",
            Loc.T("adv.voices.title"),
            Loc.T("adv.voices.sub"),
            210f,
            _ =>
            {
                if (ImGui.SliderInt("##AdvMaxVoicesSlider", ref maxVoices, 8, 256))
                {
                    this.configuration.MaxPolyphonyVoices = maxVoices;
                    this.controller.LocalAudio.MaxPolyphonyVoices = maxVoices;
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();
        var unlimitedSustain = this.configuration.MaxSustainMs <= 0;
        if (PolyWidgets.SettingRowToggle(
                "AdvUnlimitedSustain",
                Loc.T("adv.unlimited_sustain.title"),
                Loc.T("adv.unlimited_sustain.sub"),
                ref unlimitedSustain))
        {
            this.configuration.MaxSustainMs = unlimitedSustain ? 0 : 8000;
            changed = true;
        }

        if (!unlimitedSustain)
        {
            PolyTheme.SubtleDivider();
            var maxSustainMs = this.configuration.MaxSustainMs > 0 ? this.configuration.MaxSustainMs : 8000;
            PolyWidgets.SettingRowControl(
                "AdvMaxSustain",
                Loc.T("adv.max_sustain.title"),
                Loc.T("adv.max_sustain.sub"),
                210f,
                _ =>
                {
                    if (ImGui.SliderInt("##AdvMaxSustainSlider", ref maxSustainMs, 500, 60000))
                    {
                        this.configuration.MaxSustainMs = maxSustainMs;
                        changed = true;
                    }
                });
        }

        PolyTheme.SubtleDivider();
        var localDelay = this.configuration.LocalStrumDelayMs;
        PolyWidgets.SettingRowControl(
            "AdvLocalDelay",
            Loc.T("adv.local_delay.title"),
            Loc.T("adv.local_delay.sub"),
            210f,
            _ =>
            {
                if (ImGui.SliderInt("##AdvLocalDelaySlider", ref localDelay, 0, 150))
                {
                    this.configuration.LocalStrumDelayMs = localDelay;
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();
        var netInterval = this.configuration.NetworkStrumIntervalMs;
        PolyWidgets.SettingRowControl(
            "AdvNetInterval",
            Loc.T("adv.net_interval.title"),
            Loc.T("adv.net_interval.sub"),
            210f,
            _ =>
            {
                if (ImGui.SliderInt("##AdvNetIntervalSlider", ref netInterval, 50, 250))
                {
                    this.configuration.NetworkStrumIntervalMs = Math.Max(50, netInterval);
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();
        var thinning = this.configuration.ChordThinningMaxStrings;
        PolyWidgets.SettingRowControl(
            "AdvThinning",
            Loc.T("adv.thinning.title"),
            Loc.T("adv.thinning.sub"),
            210f,
            _ =>
            {
                if (ImGui.SliderInt("##AdvThinningSlider", ref thinning, 3, 6))
                {
                    this.configuration.ChordThinningMaxStrings = thinning;
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();
        var upCount = this.configuration.UpStrumStringCount;
        PolyWidgets.SettingRowControl(
            "AdvUpCount",
            Loc.T("adv.up_count.title"),
            Loc.T("adv.up_count.sub"),
            210f,
            _ =>
            {
                if (ImGui.SliderInt("##AdvUpCountSlider", ref upCount, 3, 6))
                {
                    this.configuration.UpStrumStringCount = upCount;
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();
        var latch = this.configuration.LatchChords;
        if (PolyWidgets.SettingRowToggle("AdvLatch", Loc.T("adv.latch.title"), Loc.T("adv.latch.sub"), ref latch))
        {
            this.configuration.LatchChords = latch;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var mouseStrums = this.configuration.CaptureMouseStrums;
        if (PolyWidgets.SettingRowToggle("AdvMouseStrum", Loc.T("adv.mouse_strum.title"), Loc.T("adv.mouse_strum.sub"), ref mouseStrums))
        {
            this.configuration.CaptureMouseStrums = mouseStrums;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var dampSwipe = this.configuration.DampOnPickSwipeRelease;
        if (PolyWidgets.SettingRowToggle("AdvDampSwipe", Loc.T("adv.damp_swipe.title"), Loc.T("adv.damp_swipe.sub"), ref dampSwipe))
        {
            this.configuration.DampOnPickSwipeRelease = dampSwipe;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var suppressLocal = this.configuration.SuppressNativeLocalAudioInHybrid;
        if (PolyWidgets.SettingRowToggle("AdvSuppressNative", Loc.T("adv.suppress_native.title"), Loc.T("adv.suppress_native.sub"), ref suppressLocal))
        {
            this.configuration.SuppressNativeLocalAudioInHybrid = suppressLocal;
            this.controller.NativeBridge.SetSuppressLocalNativeAudio(
                suppressLocal && this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid);
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var blockNative = this.configuration.BlockNativePerfKeybindsWhenArmed;
        if (PolyWidgets.SettingRowToggle("AdvBlockNative", Loc.T("adv.block_native.title"), Loc.T("adv.block_native.sub"), ref blockNative))
        {
            this.configuration.BlockNativePerfKeybindsWhenArmed = blockNative;
            this.controller.NativeBridge.SetBlockNativePerformanceInput(blockNative && this.controller.RuntimeState.IsArmed);
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var consumeKeys = this.configuration.ConsumePluginKeybindsWhenArmed;
        if (PolyWidgets.SettingRowToggle("AdvConsumeKeys", Loc.T("adv.consume_keys.title"), Loc.T("adv.consume_keys.sub"), ref consumeKeys))
        {
            this.configuration.ConsumePluginKeybindsWhenArmed = consumeKeys;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var hideVanilla = this.configuration.HideVanillaPerformanceUiWhenArmed;
        if (PolyWidgets.SettingRowToggle("AdvHideVanilla", Loc.T("adv.hide_vanilla.title"), Loc.T("adv.hide_vanilla.sub"), ref hideVanilla))
        {
            this.configuration.HideVanillaPerformanceUiWhenArmed = hideVanilla;
            this.controller.NativeBridge.SetHideVanillaPerformanceUi(
                hideVanilla && this.controller.RuntimeState.IsArmed && this.controller.RuntimeState.IsPerforming);
            changed = true;
        }

        return changed;
    }

    private void DrawLiveTelemetryCard(DiagnosticsSnapshot snap)
    {
        using var card = PolyWidgets.Card("DiagLiveCard");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.WaveSquare,
            Loc.T("diag.card.live"),
            Loc.T("diag.card.live_sub"));

        PolyWidgets.VoiceMeterBar(
            Loc.T("nav.voices"),
            snap.ActivePolyVoices,
            snap.MaxPolyVoices,
            MathF.Min(PolyTheme.Px(320f), MathF.Max(PolyTheme.Px(140f), ImGui.GetContentRegionAvail().X)));

        ImGui.Spacing();
        ImGui.TextUnformatted(Loc.Tf("diag.line.state", snap.IsPerforming, snap.IsArmed, snap.VanillaUiHidden));
        ImGui.TextUnformatted(Loc.Tf("diag.line.backend", snap.AudioBackendDetail));
        ImGui.TextUnformatted(Loc.Tf("diag.line.voices", snap.ActiveLocalVoices, snap.ActivePolyVoices, snap.MaxPolyVoices));
        ImGui.TextUnformatted(Loc.Tf("diag.line.fifo", snap.FifoDepth, snap.FifoCapacity, snap.TotalNotesDispatched, snap.TotalFifoDropsPrevented));
        ImGui.TextUnformatted(Loc.Tf("diag.line.net", snap.LastNetworkNote, snap.LastNetworkWire));
        if (!string.IsNullOrWhiteSpace(snap.LastError))
            ImGui.TextColored(UiPalette.Error, Loc.Tf("diag.line.err", snap.LastError));
    }

    private void DrawInstrumentExdCard(DiagnosticsSnapshot snap)
    {
        using var card = PolyWidgets.Card("DiagInstCard");
        PolyWidgets.CardHeader(FontAwesomeIcon.Music, Loc.T("diag.card.inst"));

        if (snap.ActiveInstrument is { } inst)
        {
            ImGui.TextUnformatted(Loc.Tf("diag.inst.info", inst.RowId, inst.Name, inst.PerformGroup, inst.ToneIndex));
            ImGui.TextUnformatted(Loc.Tf("diag.inst.scd", inst.ScdPath));
            ImGui.TextColored(inst.IsSustained ? UiPalette.Warn : UiPalette.Ok, Loc.Tf("diag.inst.sustain", inst.IsSustained));
        }
        else
        {
            ImGui.TextColored(UiPalette.Warn, Loc.T("diag.inst.none"));
        }

        if (ImGui.Button($"{Loc.T("diag.btn.refresh_exd")}##DiagRefreshInst"))
            this.controller.NativeBridge.RefreshInstruments();
    }

    private void DrawSignaturesAndTestCard(DiagnosticsSnapshot snap)
    {
        using var card = PolyWidgets.Card("DiagSigsCard");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.Wrench,
            Loc.Tf("diag.card.sigs", snap.SignaturesResolved, snap.TotalSignatures));

        if (ImGui.BeginTable("DiagSignaturesTable", 4, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn($"{Loc.T("diag.col.sig")}###DSigName");
            ImGui.TableSetupColumn($"{Loc.T("diag.col.status")}###DSigStatus", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(74f));
            ImGui.TableSetupColumn($"{Loc.T("diag.col.addr")}###DSigAddr", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(130f));
            ImGui.TableSetupColumn($"{Loc.T("diag.col.notes")}###DSigNotes");
            ImGui.TableHeadersRow();

            foreach (var sig in snap.Signatures)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(sig.Name);

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(sig.Resolved ? UiPalette.Ok : UiPalette.Error, sig.Resolved ? Loc.T("diag.sig.ok") : Loc.T("diag.sig.missing"));

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(sig.AddressHex);

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(UiPalette.Muted, sig.Notes);
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        PolyWidgets.SectionHeader(Loc.T("diag.card.test"));
        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            if (i > 0)
                ImGui.SameLine();
            var stringNum = PitchConstants.StringCount - i;
            if (ImGui.Button($"{Loc.Tf("diag.btn.pluck", stringNum)}##DiagPluck_{stringNum}"))
                this.controller.TriggerPluck(i);
        }

        if (ImGui.Button($"{Loc.T("diag.btn.strum_down")}##DiagStrumDown"))
            this.controller.TriggerStrum(StrumDirection.Down);
        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("diag.btn.strum_up")}##DiagStrumUp"))
            this.controller.TriggerStrum(StrumDirection.Up);
        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("diag.btn.stop_all")}##DiagStopAll"))
            this.controller.TriggerPalmMute();
    }
}
