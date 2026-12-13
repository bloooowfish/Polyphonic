using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders the Play &amp; Audio configuration tab using structured setting cards.
/// </summary>
internal sealed class GeneralAudioTab
{
    private readonly Configuration configuration;
    private readonly IDispatchController controller;

    public GeneralAudioTab(Configuration configuration, IDispatchController controller)
    {
        this.configuration = configuration;
        this.controller = controller;
    }

    public void Draw()
    {
        var changed = false;

        changed |= this.DrawAppearanceCard();
        ImGui.Spacing();
        changed |= this.DrawInstrumentAndEngineCard();
        ImGui.Spacing();
        changed |= this.DrawGuitarAndHudCard();
        ImGui.Spacing();
        changed |= this.DrawNetworkBroadcastCard();

        if (changed)
            this.configuration.Save();
    }

    private bool DrawAppearanceCard()
    {
        var changed = false;
        using var card = PolyWidgets.Card("AudioAppearance");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.Palette,
            Loc.T("audio.card.appearance"),
            Loc.T("audio.card.appearance_sub"));

        string[] languageNames =
        [
            Loc.T("lang.auto"),
            Loc.T("lang.en"),
            Loc.T("lang.ko"),
            Loc.T("lang.ja"),
        ];
        var langIdx = (int)this.configuration.Language;
        PolyWidgets.SettingRowControl(
            "AudioLanguage",
            Loc.T("audio.lang.title"),
            Loc.T("audio.lang.sub"),
            260f,
            _ =>
            {
                if (ImGui.Combo("##AudioLangCombo", ref langIdx, languageNames, languageNames.Length))
                {
                    this.configuration.Language = (UiLanguage)langIdx;
                    Loc.Apply(
                        this.configuration.Language,
                        PluginServices.PluginInterface?.UiLanguage,
                        PluginServices.ClientState?.ClientLanguage.ToString());
                    PolyWidgets.InvalidateCardHeights();
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();

        PolyWidgets.SettingRowControl(
            "AudioAccent",
            Loc.T("audio.accent.title"),
            Loc.T("audio.accent.sub"),
            220f,
            _ =>
            {
                if (PolyWidgets.AccentSwatchPicker("##AudioAccentPick", this.configuration.AccentPreset, out var nextAccent))
                {
                    this.configuration.AccentPreset = nextAccent;
                    PolyTheme.SetAccent(nextAccent);
                    changed = true;
                }
            });

        return changed;
    }

    private bool DrawInstrumentAndEngineCard()
    {
        var changed = false;
        using var card = PolyWidgets.Card("AudioEngine");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.VolumeUp,
            Loc.T("audio.card.engine"),
            Loc.T("audio.card.engine_sub"));

        var instruments = this.controller.NativeBridge.Instruments;
        if (instruments.Count > 0)
        {
            PolyWidgets.SettingRowControl(
                "AudioInst",
                Loc.T("audio.inst.title"),
                Loc.T("audio.inst.sub"),
                290f,
                w =>
                {
                    if (PolyWidgets.InstrumentPicker("##AudioInstPicker", instruments, this.configuration.SelectedInstrumentRowId, out var nextRowId, w, showRowIdInPreview: true))
                    {
                        this.controller.SetSelectedInstrument(nextRowId);
                        changed = true;
                    }
                });
        }
        else
        {
            var rowIdInt = (int)this.configuration.SelectedInstrumentRowId;
            PolyWidgets.SettingRowControl(
                "AudioInstId",
                Loc.T("audio.inst.row_id"),
                Loc.T("audio.inst.offline"),
                180f,
                _ =>
                {
                    if (ImGui.InputInt("##AudioInstRowId", ref rowIdInt))
                    {
                        this.controller.SetSelectedInstrument((uint)Math.Max(1, rowIdInt));
                        changed = true;
                    }
                });
        }

        PolyTheme.SubtleDivider();

        string[] dispatchLabels = [Loc.T("mode.poly_short"), Loc.T("mode.vanilla_short")];
        var dispatchIdx = this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid ? 0 : 1;
        PolyWidgets.SettingRowControl(
            "AudioDispatch",
            Loc.T("audio.dispatch.title"),
            Loc.T("audio.dispatch.sub"),
            240f,
            w =>
            {
                if (PolyWidgets.SegmentedControl("##AudioDispatchSeg", dispatchLabels, ref dispatchIdx, w))
                {
                    var nextMode = dispatchIdx == 0 ? DispatchMode.LocalPolyphonicHybrid : DispatchMode.VanillaNetwork;
                    this.controller.SetDispatchMode(nextMode);
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();

        string[] backendLabels =
        [
            Loc.T("audio.backend.opt_scd"),
            Loc.T("audio.backend.opt_native"),
        ];
        var backendIdx = this.configuration.LocalAudioBackend == LocalAudioBackend.NativeSoundManager ? 1 : 0;
        PolyWidgets.SettingRowControl(
            "AudioBackend",
            Loc.T("audio.backend.title"),
            Loc.T("audio.backend.sub"),
            290f,
            _ =>
            {
                if (ImGui.Combo("##AudioBackendCombo", ref backendIdx, backendLabels, backendLabels.Length))
                {
                    var nextBackend = backendIdx == 1 ? LocalAudioBackend.NativeSoundManager : LocalAudioBackend.CustomScdMixer;
                    this.controller.SetLocalAudioBackend(nextBackend);
                    changed = true;
                }
            },
            Loc.T("audio.backend.tip"));

        PolyTheme.SubtleDivider();

        var localVol = this.configuration.LocalVolume;
        PolyWidgets.SettingRowControl(
            "AudioVolume",
            Loc.T("audio.volume.title"),
            Loc.T("audio.volume.sub"),
            220f,
            _ =>
            {
                if (ImGui.SliderFloat("##AudioLocalVol", ref localVol, 0.0f, 2.0f, "%.2fx"))
                {
                    this.configuration.LocalVolume = localVol;
                    changed = true;
                }
            });

        if (this.configuration.LocalAudioBackend == LocalAudioBackend.CustomScdMixer)
        {
            PolyTheme.SubtleDivider();
            var syncVol = this.configuration.SyncCustomAudioWithGameVolume;
            if (PolyWidgets.SettingRowToggle(
                    "AudioSyncVol",
                    Loc.T("audio.sync_vol.title"),
                    Loc.T("audio.sync_vol.sub"),
                    ref syncVol))
            {
                this.configuration.SyncCustomAudioWithGameVolume = syncVol;
                changed = true;
            }
        }

        PolyTheme.SubtleDivider();
        var unlockRange = this.configuration.UnlockExtendedLocalRange;
        if (PolyWidgets.SettingRowToggle(
                "AudioFullRange",
                Loc.T("audio.full_range.title"),
                Loc.T("audio.full_range.sub"),
                ref unlockRange))
        {
            this.configuration.UnlockExtendedLocalRange = unlockRange;
            this.controller.MidiSequencer.UnlockExtendedRange = unlockRange;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var outsidePerform = this.configuration.AllowLocalPlayOutsidePerform;
        if (PolyWidgets.SettingRowToggle(
                "AudioOutsidePerf",
                Loc.T("audio.outside_perf.title"),
                Loc.T("audio.outside_perf.sub"),
                ref outsidePerform))
        {
            this.configuration.AllowLocalPlayOutsidePerform = outsidePerform;
            changed = true;
        }

        return changed;
    }

    private bool DrawGuitarAndHudCard()
    {
        var changed = false;
        using var card = PolyWidgets.Card("AudioGuitar");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.Guitar,
            Loc.T("audio.card.guitar"),
            Loc.T("audio.card.guitar_sub"));

        var capo = this.configuration.Capo;
        PolyWidgets.SettingRowControl(
            "GuitarCapo",
            Loc.T("audio.capo.title"),
            Loc.T("audio.capo.sub"),
            220f,
            _ =>
            {
                if (ImGui.SliderInt("##AudioCapoSlider", ref capo, -12, 24))
                {
                    this.configuration.Capo = capo;
                    changed = true;
                    this.controller.RefreshVoicing();
                }
            });

        PolyTheme.SubtleDivider();

        string[] sustainLabels =
        [
            Loc.T("mode.sustain.let_ring"),
            Loc.T("mode.sustain.hold"),
            Loc.T("mode.sustain.gate"),
        ];
        var sustainIdx = (int)this.configuration.SustainMode;
        PolyWidgets.SettingRowControl(
            "GuitarSustain",
            Loc.T("audio.sustain.title"),
            Loc.T("audio.sustain.sub"),
            260f,
            w =>
            {
                if (PolyWidgets.SegmentedControl("##AudioSustainSeg", sustainLabels, ref sustainIdx, w))
                {
                    this.controller.SetSustainMode((SustainMode)sustainIdx);
                    changed = true;
                }
            });

        if (this.configuration.SustainMode == SustainMode.LetRing)
        {
            PolyTheme.SubtleDivider();
            var letRingMs = this.configuration.LetRingDecayMs;
            PolyWidgets.SettingRowControl(
                "GuitarLetRingMs",
                Loc.T("audio.letring_decay.title"),
                Loc.T("audio.letring_decay.sub"),
                220f,
                _ =>
                {
                    if (ImGui.SliderInt("##AudioLetRingMs", ref letRingMs, 400, 15000))
                    {
                        this.configuration.LetRingDecayMs = letRingMs;
                        changed = true;
                    }
                });
        }
        else if (this.configuration.SustainMode == SustainMode.FixedGate)
        {
            PolyTheme.SubtleDivider();
            var gateMs = this.configuration.AutoReleaseGateMs;
            PolyWidgets.SettingRowControl(
                "GuitarGateMs",
                Loc.T("audio.gate_ms.title"),
                Loc.T("audio.gate_ms.sub"),
                220f,
                _ =>
                {
                    if (ImGui.SliderInt("##AudioGateMs", ref gateMs, 50, 10000))
                    {
                        this.configuration.AutoReleaseGateMs = gateMs;
                        changed = true;
                    }
                });
        }

        PolyTheme.SubtleDivider();
        var fadeMs = this.configuration.ReleaseFadeMs;
        PolyWidgets.SettingRowControl(
            "GuitarFadeMs",
            Loc.T("audio.fade_ms.title"),
            Loc.T("audio.fade_ms.sub"),
            220f,
            _ =>
            {
                if (ImGui.SliderInt("##AudioFadeMs", ref fadeMs, 10, 3000))
                {
                    this.configuration.ReleaseFadeMs = fadeMs;
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();
        string[] transitionLabels =
        [
            Loc.T("audio.chord_trans.seamless"),
            Loc.T("audio.chord_trans.soft"),
            Loc.T("audio.chord_trans.damp"),
        ];
        var transitionIdx = (int)this.configuration.ChordTransition;
        PolyWidgets.SettingRowControl(
            "GuitarChordTrans",
            Loc.T("audio.chord_trans.title"),
            Loc.T("audio.chord_trans.sub"),
            290f,
            w =>
            {
                if (PolyWidgets.SegmentedControl("##AudioChordTransSeg", transitionLabels, ref transitionIdx, w))
                {
                    this.configuration.ChordTransition = (ChordTransitionMode)transitionIdx;
                    this.configuration.DampOnChordChange = this.configuration.ChordTransition == ChordTransitionMode.ImmediateDamp;
                    changed = true;
                }
            });

        PolyTheme.SubtleDivider();
        var compactHud = this.configuration.CompactHudMode;
        if (PolyWidgets.SettingRowToggle(
                "GuitarCompactHud",
                Loc.T("audio.compact_hud.title"),
                Loc.T("audio.compact_hud.sub"),
                ref compactHud))
        {
            this.configuration.CompactHudMode = compactHud;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var flipStrings = this.configuration.FlipStringOrder;
        if (PolyWidgets.SettingRowToggle(
                "GuitarFlipStrings",
                Loc.T("audio.flip_strings.title"),
                Loc.T("audio.flip_strings.sub"),
                ref flipStrings))
        {
            this.configuration.FlipStringOrder = flipStrings;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var autoOpen = this.configuration.AutoOpenHudOnPerform;
        if (PolyWidgets.SettingRowToggle(
                "GuitarAutoOpen",
                Loc.T("audio.auto_open.title"),
                Loc.T("audio.auto_open.sub"),
                ref autoOpen))
        {
            this.configuration.AutoOpenHudOnPerform = autoOpen;
            changed = true;
        }

        return changed;
    }

    private bool DrawNetworkBroadcastCard()
    {
        var changed = false;
        using var card = PolyWidgets.Card("AudioNetwork");
        PolyWidgets.CardHeader(
            FontAwesomeIcon.BroadcastTower,
            Loc.T("audio.card.network"),
            Loc.T("audio.card.network_sub"));

        var fretNet = this.configuration.FretSendToNetwork;
        if (PolyWidgets.SettingRowToggle(
                "NetFret",
                Loc.T("audio.net_fret.title"),
                Loc.T("audio.net_fret.sub"),
                ref fretNet))
        {
            this.configuration.FretSendToNetwork = fretNet;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var kbNet = this.configuration.KeyboardSendToNetwork;
        if (PolyWidgets.SettingRowToggle(
                "NetKb",
                Loc.T("audio.net_kb.title"),
                Loc.T("audio.net_kb.sub"),
                ref kbNet))
        {
            this.configuration.KeyboardSendToNetwork = kbNet;
            changed = true;
        }

        PolyTheme.SubtleDivider();
        var midiNet = this.configuration.MidiSendMainTrackToNetwork;
        if (PolyWidgets.SettingRowToggle(
                "NetMidi",
                Loc.T("audio.net_midi.title"),
                Loc.T("audio.net_midi.sub"),
                ref midiNet))
        {
            this.configuration.MidiSendMainTrackToNetwork = midiNet;
            changed = true;
        }

        return changed;
    }
}
