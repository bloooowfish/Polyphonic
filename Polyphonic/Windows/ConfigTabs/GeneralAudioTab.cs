using Dalamud.Bindings.ImGui;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders the General &amp; Audio configuration tab.
/// </summary>
internal sealed class GeneralAudioTab
{
    private static readonly string[] DispatchModeNames =
    [
        "Mode A: Vanilla Network (100% Native PerfMgr)",
        "Mode B: Local Polyphonic Hybrid (6-Voice SoundManager + Native Net)",
    ];

    private static readonly string[] LocalAudioBackendNames =
    [
        "Custom SCD Mixer (8-256 Voices · Full Range · Bypasses BUS 16)",
        "Native FFXIV SoundManager (14-Voice Smart LRU · 3D In-Game)",
    ];

    private static readonly string[] RegisterModeLabels =
    [
        "WrittenPlus12 (Standard Guitar +12, C3-C6)",
        "SongConsistentLow (+0 Low Register)",
        "TrueGuitarNatural (+0 Real Guitar E2-E4, Full Local Range)",
    ];

    private static readonly string[] OutOfRangePolicyLabels =
    [
        "FoldOctave (^8 / v8 within C3-C6)",
        "MuteOOR (Skip out-of-range strings)",
        "UnlockedLocal (Full MIDI 0-127 Locally, Auto-Fold Network)",
    ];

    private static readonly string[] SustainModeNames =
    [
        "A: Let Ring (Plucks Hold + Strums Ring)",
        "B: Hold-to-Sustain (Vanilla Key Hold)",
        "C: Fixed Gate (Auto-Release Cutoff)",
    ];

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

        changed |= this.DrawDispatchAndEngine();
        changed |= this.DrawLocalLimitsAndInstrument();
        changed |= this.DrawVoicingAndCapo();
        changed |= this.DrawStrumTimingAndAudio();
        changed |= this.DrawBehaviorAndProtection();

        if (changed)
            this.configuration.Save();
    }

    private bool DrawDispatchAndEngine()
    {
        var changed = false;
        ImGui.TextColored(UiPalette.Section, "Dispatch & Instrument");

        var modeIndex = this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid ? 1 : 0;
        ImGui.SetNextItemWidth(420f);
        if (ImGui.Combo("Dispatch Mode", ref modeIndex, DispatchModeNames, DispatchModeNames.Length))
        {
            var nextMode = modeIndex == 1 ? DispatchMode.LocalPolyphonicHybrid : DispatchMode.VanillaNetwork;
            this.controller.SetDispatchMode(nextMode);
            changed = true;
        }

        var backendIdx = this.configuration.LocalAudioBackend == LocalAudioBackend.NativeSoundManager ? 1 : 0;
        ImGui.SetNextItemWidth(440f);
        if (ImGui.Combo("Local Audio Engine", ref backendIdx, LocalAudioBackendNames, LocalAudioBackendNames.Length))
        {
            var nextBackend = backendIdx == 1 ? LocalAudioBackend.NativeSoundManager : LocalAudioBackend.CustomScdMixer;
            this.controller.SetLocalAudioBackend(nextBackend);
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Custom SCD Mixer decodes FFXIV's own .scd banks via waveOut to bypass BUS Instruments 16.\nNative SoundManager caps cleanly at 14 voices with smart LRU eviction inside the 16-voice bus.");

        return changed;
    }

    private bool DrawLocalLimitsAndInstrument()
    {
        var changed = false;
        ImGui.Spacing();
        ImGui.TextColored(UiPalette.Section, "Local Limits Unlocked");

        var unlockRange = this.configuration.UnlockExtendedLocalRange;
        if (ImGui.Checkbox("Unlock Extended Local Pitch Range (Full MIDI 0-127 / A0-C8, No Octave Folding)", ref unlockRange))
        {
            this.configuration.UnlockExtendedLocalRange = unlockRange;
            this.controller.MidiSequencer.UnlockExtendedRange = unlockRange;
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Removes FFXIV's 37-note C3-C6 clamp for MIDI playback, keyboard mode, and octave shifts on Custom SCD Mixer.\nIf Network Send is enabled, the network leg still folds safely into C3-C6.");

        var outsidePerform = this.configuration.AllowLocalPlayOutsidePerform;
        if (ImGui.Checkbox("Allow Local Play Outside Perform Mode (Practice Anywhere)", ref outsidePerform))
        {
            this.configuration.AllowLocalPlayOutsidePerform = outsidePerform;
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Allows Arming and playing live Fret/Keyboard locally anywhere in-game without entering Bard Perform mode.\nChat and text-input fields remain strictly protected.");

        var fretNet = this.configuration.FretSendToNetwork;
        if (ImGui.Checkbox("Send Fret Mode Notes to Network (when in Perform Mode)", ref fretNet))
        {
            this.configuration.FretSendToNetwork = fretNet;
            changed = true;
        }

        var instruments = this.controller.NativeBridge.Instruments;
        if (instruments.Count > 0)
        {
            var currentIdx = -1;
            var labels = new string[instruments.Count];
            for (var i = 0; i < instruments.Count; i++)
            {
                var inst = instruments[i];
                var tag = inst.IsSustained ? "SUSTAIN" : "PLUCK";
                labels[i] = $"#{inst.RowId}: {inst.Name} [{tag}]";
                if (inst.RowId == this.configuration.SelectedInstrumentRowId)
                    currentIdx = i;
            }

            if (currentIdx < 0)
                currentIdx = 0;

            ImGui.SetNextItemWidth(420f);
            if (ImGui.Combo("Instrument (Perform EXD)", ref currentIdx, labels, labels.Length))
            {
                this.controller.SetSelectedInstrument(instruments[currentIdx].RowId);
                changed = true;
            }
        }
        else
        {
            var rowIdInt = (int)this.configuration.SelectedInstrumentRowId;
            ImGui.SetNextItemWidth(160f);
            if (ImGui.InputInt("Instrument RowId", ref rowIdInt))
            {
                this.controller.SetSelectedInstrument((uint)Math.Max(1, rowIdInt));
                changed = true;
            }

            ImGui.SameLine();
            ImGui.TextColored(UiPalette.Warn, "(EXD list unavailable offline; default #24 Overdriven)");
        }

        return changed;
    }

    private bool DrawVoicingAndCapo()
    {
        var changed = false;
        ImGui.Spacing();
        ImGui.TextColored(UiPalette.Section, "Voicing & Capo");

        var regIndex = (int)this.configuration.RegisterMode;
        ImGui.SetNextItemWidth(380f);
        if (ImGui.Combo("Register Mode", ref regIndex, RegisterModeLabels, RegisterModeLabels.Length))
        {
            this.configuration.RegisterMode = (RegisterMode)regIndex;
            changed = true;
            this.controller.RefreshVoicing();
        }

        var oorIndex = (int)this.configuration.OutOfRangePolicy;
        ImGui.SetNextItemWidth(380f);
        if (ImGui.Combo("Out-of-Range Policy", ref oorIndex, OutOfRangePolicyLabels, OutOfRangePolicyLabels.Length))
        {
            this.configuration.OutOfRangePolicy = (OutOfRangePolicy)oorIndex;
            changed = true;
            this.controller.RefreshVoicing();
        }

        var capo = this.configuration.Capo;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderInt("Capo (-12 to +24)", ref capo, -12, 24))
        {
            this.configuration.Capo = capo;
            changed = true;
            this.controller.RefreshVoicing();
        }

        return changed;
    }

    private bool DrawStrumTimingAndAudio()
    {
        var changed = false;
        ImGui.Spacing();
        ImGui.TextColored(UiPalette.Section, "Strum Timing & Audio");

        var netInterval = this.configuration.NetworkStrumIntervalMs;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderInt("Network Strum Interval (ms)", ref netInterval, 50, 250))
        {
            this.configuration.NetworkStrumIntervalMs = Math.Max(50, netInterval);
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Hard >= 50 ms floor matching FFXIV's 50 ms Performance IPC slot grid & 8-entry FIFO.");

        var localDelay = this.configuration.LocalStrumDelayMs;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderInt("Local Strum Delay (Mode B, ms)", ref localDelay, 0, 150))
        {
            this.configuration.LocalStrumDelayMs = localDelay;
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Independent Mode B local audio micro-arpeggio delay (0 = simultaneous, 15-35 ms = natural sweep).");

        var thinning = this.configuration.ChordThinningMaxStrings;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderInt("Network Chord Thinning (Max Strings)", ref thinning, 3, 6))
        {
            this.configuration.ChordThinningMaxStrings = thinning;
            changed = true;
        }

        var upStrings = this.configuration.UpStrumStringCount;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderInt("Up-Strum String Count", ref upStrings, 3, 6))
        {
            this.configuration.UpStrumStringCount = upStrings;
            changed = true;
        }

        var gateMs = this.configuration.AutoReleaseGateMs;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderInt("Auto-Release Gate (ms)", ref gateMs, 50, 10000))
        {
            this.configuration.AutoReleaseGateMs = gateMs;
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Cutoff duration used in Fixed Gate mode and when clicking HUD test buttons.");

        var sustainIndex = (int)this.configuration.SustainMode;
        ImGui.SetNextItemWidth(320f);
        if (ImGui.Combo("Sustain Mode", ref sustainIndex, SustainModeNames, SustainModeNames.Length))
        {
            this.controller.SetSustainMode((SustainMode)sustainIndex);
            changed = true;
        }

        var unlimitedSustain = this.configuration.MaxSustainMs <= 0;
        if (ImGui.Checkbox("Unlimited Sustain (Ring Until Release / Damp)", ref unlimitedSustain))
        {
            this.configuration.MaxSustainMs = unlimitedSustain ? 0 : 8000;
            changed = true;
        }

        if (!unlimitedSustain)
        {
            var maxSustainMs = this.configuration.MaxSustainMs > 0 ? this.configuration.MaxSustainMs : 8000;
            ImGui.SetNextItemWidth(220f);
            if (ImGui.SliderInt("Max Sustain Cap (ms)", ref maxSustainMs, 500, 60000))
            {
                this.configuration.MaxSustainMs = maxSustainMs;
                changed = true;
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Auto-cutoff ceiling for held/ringing notes when Unlimited Sustain is unchecked.");
        }

        var releaseFadeMs = this.configuration.ReleaseFadeMs;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderInt("Release Fade-Out (ms)", ref releaseFadeMs, 10, 3000))
        {
            this.configuration.ReleaseFadeMs = releaseFadeMs;
            changed = true;
        }

        var dampOnChord = this.configuration.DampOnChordChange;
        if (ImGui.Checkbox("Damp Ringing Notes on Chord Change / Grip Release", ref dampOnChord))
        {
            this.configuration.DampOnChordChange = dampOnChord;
            changed = true;
        }

        var dampOnSwipeRelease = this.configuration.DampOnPickSwipeRelease;
        if (ImGui.Checkbox("Damp on HUD Pick-Swipe Release (also in LetRing mode)", ref dampOnSwipeRelease))
        {
            this.configuration.DampOnPickSwipeRelease = dampOnSwipeRelease;
            changed = true;
        }

        var flipStringOrder = this.configuration.FlipStringOrder;
        if (ImGui.Checkbox("Flip HUD String Order (6 Top -> 1 Bottom for Downward Swipe)", ref flipStringOrder))
        {
            this.configuration.FlipStringOrder = flipStringOrder;
            changed = true;
        }

        var localVol = this.configuration.LocalVolume;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderFloat("Local Audio Volume", ref localVol, 0.0f, 2.0f, "%.2fx"))
        {
            this.configuration.LocalVolume = localVol;
            changed = true;
        }

        return changed;
    }

    private bool DrawBehaviorAndProtection()
    {
        var changed = false;
        ImGui.Spacing();
        ImGui.TextColored(UiPalette.Section, "Behavior & Protection");

        var latch = this.configuration.LatchChords;
        if (ImGui.Checkbox("Latch Chords (uncheck for Hold-to-Grip)", ref latch))
        {
            this.configuration.LatchChords = latch;
            changed = true;
        }

        var mouseStrums = this.configuration.CaptureMouseStrums;
        if (ImGui.Checkbox("Capture Mouse Strums (LMB Down / RMB Up when Armed)", ref mouseStrums))
        {
            this.configuration.CaptureMouseStrums = mouseStrums;
            changed = true;
        }

        var autoOpen = this.configuration.AutoOpenHudOnPerform;
        if (ImGui.Checkbox("Auto-Open HUD when entering Perform Mode", ref autoOpen))
        {
            this.configuration.AutoOpenHudOnPerform = autoOpen;
            changed = true;
        }

        var compactHud = this.configuration.CompactHudMode;
        if (ImGui.Checkbox("Compact Strip HUD Mode", ref compactHud))
        {
            this.configuration.CompactHudMode = compactHud;
            changed = true;
        }

        var suppressLocal = this.configuration.SuppressNativeLocalAudioInHybrid;
        if (ImGui.Checkbox("Suppress Native Local Audio in Hybrid Mode (avoid double-trigger)", ref suppressLocal))
        {
            this.configuration.SuppressNativeLocalAudioInHybrid = suppressLocal;
            this.controller.NativeBridge.SetSuppressLocalNativeAudio(
                suppressLocal && this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid);
            changed = true;
        }

        var blockNative = this.configuration.BlockNativePerfKeybindsWhenArmed;
        if (ImGui.Checkbox("Block Native Performance Keybinds When Armed", ref blockNative))
        {
            this.configuration.BlockNativePerfKeybindsWhenArmed = blockNative;
            this.controller.NativeBridge.SetBlockNativePerformanceInput(blockNative && this.controller.RuntimeState.IsArmed);
            changed = true;
        }

        var consumeKeys = this.configuration.ConsumePluginKeybindsWhenArmed;
        if (ImGui.Checkbox("Consume Plugin Keys When Armed (prevent jump/UI popups)", ref consumeKeys))
        {
            this.configuration.ConsumePluginKeybindsWhenArmed = consumeKeys;
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Clears consumed guitar/keyboard keys from FFXIV's input buffer while ARMED so Space (jump) or U/I/O/J/K/L do not open game menus.");

        var hideVanilla = this.configuration.HideVanillaPerformanceUiWhenArmed;
        if (ImGui.Checkbox("Hide Vanilla Performance UI When Armed", ref hideVanilla))
        {
            this.configuration.HideVanillaPerformanceUiWhenArmed = hideVanilla;
            this.controller.NativeBridge.SetHideVanillaPerformanceUi(
                hideVanilla && this.controller.RuntimeState.IsArmed && this.controller.RuntimeState.IsPerforming);
            changed = true;
        }

        var kbToNet = this.configuration.KeyboardSendToNetwork;
        if (ImGui.Checkbox("Send Live Keyboard Mode Notes to Network (50ms grid)", ref kbToNet))
        {
            this.configuration.KeyboardSendToNetwork = kbToNet;
            changed = true;
        }

        var maxVoices = this.configuration.MaxPolyphonyVoices;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderInt("Max Local Polyphony Voices", ref maxVoices, 8, 256))
        {
            this.configuration.MaxPolyphonyVoices = maxVoices;
            this.controller.LocalAudio.MaxPolyphonyVoices = maxVoices;
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Custom SCD Mixer uses 8..256 voices directly; Native SoundManager safely caps at 14 to stay below FFXIV's BUS Instruments 16 limit.");

        if (this.configuration.LocalAudioBackend == LocalAudioBackend.CustomScdMixer)
        {
            var syncVol = this.configuration.SyncCustomAudioWithGameVolume;
            if (ImGui.Checkbox("Sync Custom Audio Engine with FFXIV Perform Volume", ref syncVol))
            {
                this.configuration.SyncCustomAudioWithGameVolume = syncVol;
                changed = true;
            }
        }

        return changed;
    }
}
