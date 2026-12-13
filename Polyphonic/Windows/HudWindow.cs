using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.Windowing;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed partial class HudWindow : Window, IDisposable
{
    private readonly Configuration configuration;
    private readonly IDispatchController controller;
    private readonly Action openConfigAction;
    private readonly Action openMidiTabAction;
    private readonly Stopwatch animWatch = Stopwatch.StartNew();
    private readonly PickSwipeEngine pickSwipe = new();
    private readonly float[] stringWaveSign = [1f, 1f, 1f, 1f, 1f, 1f];
    private double lastDrawMs;
    private bool swipingOnCompact;

    public HudWindow(
        Configuration configuration,
        IDispatchController controller,
        Action openConfigAction,
        Action openMidiTabAction)
        : base("Polyphonic###PolyphonicHud", ImGuiWindowFlags.None, forceMainWindow: true)
    {
        this.configuration = configuration;
        this.controller = controller;
        this.openConfigAction = openConfigAction;
        this.openMidiTabAction = openMidiTabAction;

        this.Size = new Vector2(520f, 650f);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(360f, 170f),
            MaximumSize = new Vector2(1200f, 1200f),
        };
    }

    public void Dispose()
    {
        this.pickSwipe.Reset();
    }

    public override void OnClose()
    {
        this.pickSwipe.Reset();
    }

    public override void Draw()
    {
        var state = this.controller.RuntimeState;
        var preset = this.controller.ActivePreset;
        var resolved = state.LastResolvedChord;
        var nowMs = this.animWatch.Elapsed.TotalMilliseconds;
        var frameDtMs = this.lastDrawMs > 0 ? Math.Max(0.0, nowMs - this.lastDrawMs) : 16.0;
        this.lastDrawMs = nowMs;

        this.DrawQuickToolbar(state, preset);
        ImGui.Separator();

        this.DrawPageBar(state, preset, resolved);
        ImGui.Spacing();

        if (this.configuration.CompactHudMode)
        {
            this.DrawCompactStrip(state, preset, resolved, nowMs, frameDtMs);
        }
        else
        {
            this.DrawRadialWheelWithInnerStrings(state, preset, resolved, nowMs, frameDtMs);
        }

        ImGui.Spacing();
        this.DrawStrumActionBar(state, resolved);

        if (!this.configuration.CompactHudMode)
        {
            ImGui.Spacing();
            this.DrawCollapsibleFretboard(resolved);
        }

        if (this.controller.MidiSequencer.LoadedSong != null)
        {
            ImGui.Spacing();
            ImGui.Separator();
            MidiMiniTransportBar.Draw(
                this.controller,
                this.openMidiTabAction,
                "HudMidi",
                showWhenNoSong: false,
                seekWidth: 130f,
                showSpeedSlider: false);
        }

        if (!string.IsNullOrWhiteSpace(state.LastError))
        {
            ImGui.Spacing();
            ImGui.TextColored(UiPalette.Error, state.LastError);
        }
    }

    private void DrawQuickToolbar(PerformanceRuntimeState state, SongPreset preset)
    {
        var armKeyText = FormatVirtualKeyShort(this.configuration.Keybinds.ArmToggle);
        var armLabel = state.IsArmed
            ? $"ARMED [{armKeyText}]##HudArm"
            : $"DISARMED [{armKeyText}]##HudArm";

        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 10f);
        ImGui.PushStyleColor(ImGuiCol.Button, state.IsArmed ? UiPalette.ArmedBg : UiPalette.DisarmedBg);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, state.IsArmed ? UiPalette.ArmedHover : UiPalette.DisarmedHover);
        if (ImGui.Button(armLabel))
            this.controller.ToggleArmed();
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar();

        if (ImGui.IsItemHovered())
        {
            var perfText = state.IsPerforming ? "Perform mode active" : "Not in Perform mode";
            ImGui.SetTooltip($"Toggle input capture ({perfText}).");
        }

        ImGui.SameLine();
        var playModeKey = FormatVirtualKeyShort(this.configuration.Keybinds.ModeToggle);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.16f, 0.44f, 0.52f, 0.96f));
        if (ImGui.Button($"Keys [{playModeKey}]##HudPlayMode"))
        {
            this.controller.SetPlayMode(PlayMode.Keyboard);
            this.configuration.Save();
        }
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Open dedicated Wide Keyboard Mode window (37 / 61 / 88 keys).");

        ImGui.SameLine();
        var isHybrid = this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid;
        var modeLabel = isHybrid ? "Mode B: Hybrid##HudMode" : "Mode A: Native##HudMode";
        ImGui.PushStyleColor(ImGuiCol.Button, isHybrid ? UiPalette.ModeHybridBg : UiPalette.ModeNativeBg);
        if (ImGui.Button(modeLabel))
        {
            var next = isHybrid ? DispatchMode.VanillaNetwork : DispatchMode.LocalPolyphonicHybrid;
            this.controller.SetDispatchMode(next);
            this.configuration.Save();
        }
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(isHybrid
                ? "Mode B: 6-voice local polyphonic SoundManager audio + >=50ms network pacing."
                : "Mode A: 100% native PerfMgr local + network audio (>=50ms strum pacing).");
        }

        ImGui.SameLine();
        if (ImGui.Button("-##HudCapoDown"))
        {
            this.controller.AdjustCapo(-1);
            this.configuration.Save();
        }
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var capoSign = this.configuration.Capo > 0 ? "+" : string.Empty;
        ImGui.TextUnformatted($"Capo {capoSign}{this.configuration.Capo}");
        ImGui.SameLine();
        if (ImGui.Button("+##HudCapoUp"))
        {
            this.controller.AdjustCapo(1);
            this.configuration.Save();
        }

        ImGui.SameLine();
        var sustainLabel = this.configuration.SustainMode switch
        {
            SustainMode.LetRing => "LetRing##HudSustain",
            SustainMode.HoldToSustain => "Hold##HudSustain",
            _ => "Gate##HudSustain",
        };
        if (ImGui.Button(sustainLabel))
        {
            var nextSustain = (SustainMode)(((int)this.configuration.SustainMode + 1) % 3);
            this.controller.SetSustainMode(nextSustain);
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(this.configuration.SustainMode switch
            {
                SustainMode.LetRing => "Sustain A (Let Ring): Plucks hold while pressed; strums ring until next strum, damp, or chord change.",
                SustainMode.HoldToSustain => "Sustain B (Hold-to-Sustain): Both plucks and strums sustain only while held.",
                _ => $"Sustain C (Fixed Gate): Fixed {this.configuration.AutoReleaseGateMs} ms gate.",
            });
        }

        ImGui.SameLine();
        var viewLabel = this.configuration.CompactHudMode ? "Wheel##HudView" : "Compact##HudView";
        if (ImGui.Button(viewLabel))
        {
            this.configuration.CompactHudMode = !this.configuration.CompactHudMode;
            this.pickSwipe.Reset();
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Switch between radial chord wheel and compact strip mode.");

        ImGui.SameLine();
        var orderLabel = this.configuration.FlipStringOrder ? "6->1##HudOrder" : "1->6##HudOrder";
        if (ImGui.Button(orderLabel))
        {
            this.configuration.FlipStringOrder = !this.configuration.FlipStringOrder;
            this.pickSwipe.Reset();
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(this.configuration.FlipStringOrder
                ? "String Order: 6 (Top) to 1 (Bottom) — dragging down plays low-to-high downstroke."
                : "String Order: 1 (Top) to 6 (Bottom, TAB) — dragging up plays low-to-high downstroke.");

        ImGui.SameLine();
        if (ImGui.Button("Config##HudOpenConfig"))
            this.openConfigAction();

        // Second toolbar line: active instrument, sustain badge, and live modifiers.
        var instrumentInfo = this.controller.NativeBridge.GetInstrument(this.configuration.SelectedInstrumentRowId);
        var instName = instrumentInfo?.Name ?? $"{preset.Instrument} (#{this.configuration.SelectedInstrumentRowId})";
        var isSustained = instrumentInfo?.IsSustained ?? (this.configuration.SelectedInstrumentRowId is 24 or 25 or 27);

        ImGui.TextColored(UiPalette.Muted, instName);
        ImGui.SameLine();
        ImGui.TextColored(isSustained ? UiPalette.SustainBadge : UiPalette.PluckBadge, isSustained ? "[SUSTAIN]" : "[PLUCK]");
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(isSustained
                ? "Sustained tone (Perform +0x24 & 1): native PerfMgr steals voices on new notes; Mode B enables 6-voice polyphony."
                : "Plucked/non-sustained tone: notes naturally decay without voice-stealing.");
        }

        if (state.ActiveModifiers != ChordQualityModifier.None || state.HammerOnSemitones > 0)
        {
            ImGui.SameLine();
            var modText = string.Empty;
            if (state.ActiveModifiers != ChordQualityModifier.None)
                modText += $"[{state.ActiveModifiers}] ";
            if (state.HammerOnSemitones > 0)
                modText += $"[HO+{state.HammerOnSemitones}]";
            ImGui.TextColored(UiPalette.HammerOn, modText.Trim());
        }

        ImGui.SameLine();
        var statusColor = state.IsPerforming
            ? UiPalette.PluckBadge
            : (this.configuration.AllowLocalPlayOutsidePerform ? UiPalette.CyanHover : UiPalette.Muted);
        var statusText = state.IsPerforming
            ? "· Performing"
            : (this.configuration.AllowLocalPlayOutsidePerform ? "· Local Ready" : "· Idle");
        ImGui.TextColored(statusColor, statusText);
    }

    private void DrawPageBar(PerformanceRuntimeState state, SongPreset preset, ResolvedChord? resolved)
    {
        var pageCount = Math.Clamp(preset.Pages.Count, 1, PitchConstants.MaxPageCount);
        var activePage = Math.Clamp(state.ActivePageIndex, 0, pageCount - 1);

        if (ImGui.SmallButton("< Prev##HudPagePrev"))
        {
            var prev = (activePage - 1 + pageCount) % pageCount;
            this.controller.SelectPage(prev);
        }

        ImGui.SameLine();
        for (var i = 0; i < pageCount; i++)
        {
            if (i > 0)
                ImGui.SameLine();

            var isCurrent = i == activePage;
            ImGui.PushStyleColor(
                ImGuiCol.Text,
                isCurrent ? MagentaActiveBorder : UiPalette.Muted);
            if (ImGui.SmallButton($"{(isCurrent ? "●" : "○")}##HudPageDot_{i}"))
                this.controller.SelectPage(i);
            ImGui.PopStyleColor();

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"Page {i + 1}: {preset.Pages[i].Name}");
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Next >##HudPageNext"))
        {
            var next = (activePage + 1) % pageCount;
            this.controller.SelectPage(next);
        }

        ImGui.SameLine();
        var chordName = resolved?.Label ?? "-";
        ImGui.TextUnformatted($"P{activePage + 1}/{pageCount}: {preset.Pages[activePage].Name}  |  {chordName}");
    }

    private void DrawStrumActionBar(PerformanceRuntimeState state, ResolvedChord? resolved)
    {
        var downKey = FormatVirtualKeyShort(this.configuration.Keybinds.DownStrum);
        var upKey = FormatVirtualKeyShort(this.configuration.Keybinds.UpStrum);
        var muteKey = FormatVirtualKeyShort(this.configuration.Keybinds.PalmMute);

        if (ImGui.Button($"Down Strum [{downKey}]##HudDownStrum"))
            this.controller.TriggerStrum(StrumDirection.Down);

        ImGui.SameLine();
        if (ImGui.Button($"Up Strum [{upKey}]##HudUpStrum"))
            this.controller.TriggerStrum(StrumDirection.Up);

        ImGui.SameLine();
        if (ImGui.Button($"Palm Mute [{muteKey}]##HudPalmMute"))
            this.controller.TriggerPalmMute();

        ImGui.SameLine();
        ImGui.TextColored(UiPalette.Muted, $"Net: {state.LastNetworkNote}");
        if (resolved is { HasFoldedStrings: true })
        {
            ImGui.SameLine();
            ImGui.TextColored(UiPalette.Warn, "· ^8/v8 Folded");
        }
    }

    internal static string FormatVirtualKeyShort(VirtualKey key)
    {
        if (key == VirtualKey.NO_KEY)
            return "-";

        var name = key.ToString();
        if (name.StartsWith("KEY_", StringComparison.Ordinal))
            return name[4..];
        return name switch
        {
            "SCROLL" => "ScrLk",
            "SPACE" => "Space",
            "BACK" => "Bksp",
            "OEM_MINUS" => "-",
            "OEM_PLUS" => "=",
            "OEM_4" => "[",
            "OEM_6" => "]",
            "OEM_3" => "`",
            _ => name,
        };
    }
}
