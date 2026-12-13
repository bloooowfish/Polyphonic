using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal sealed class KeyboardWindow : Window, IDisposable
{
    private readonly Configuration configuration;
    private readonly IDispatchController controller;
    private readonly Action openConfigAction;
    private readonly Action openMidiTabAction;
    private int mouseHeldPianoMidi = -1;

    public KeyboardWindow(
        Configuration configuration,
        IDispatchController controller,
        Action openConfigAction,
        Action openMidiTabAction)
        : base("Polyphonic — Wide Keyboard###PolyphonicKeyboard", ImGuiWindowFlags.None, forceMainWindow: true)
    {
        this.configuration = configuration;
        this.controller = controller;
        this.openConfigAction = openConfigAction;
        this.openMidiTabAction = openMidiTabAction;

        this.Size = new Vector2(1140f, 265f);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(560f, 180f),
            MaximumSize = new Vector2(2400f, 520f),
        };
    }

    public void Dispose() => this.ReleaseMousePianoKey();

    public override void OnClose() => this.ReleaseMousePianoKey();

    public override void Draw()
    {
        var state = this.controller.RuntimeState;
        this.DrawToolbar(state);
        ImGui.Separator();

        this.DrawPiano(state);
        ImGui.Separator();
        this.DrawMidiTransportBar();

        if (!string.IsNullOrWhiteSpace(state.LastError))
        {
            ImGui.Spacing();
            ImGui.TextColored(UiPalette.Error, state.LastError);
        }
    }

    private void DrawToolbar(PerformanceRuntimeState state)
    {
        var armKeyText = HudWindow.FormatVirtualKeyShort(this.configuration.Keybinds.ArmToggle);
        var armLabel = state.IsArmed
            ? $"ARMED [{armKeyText}]##KbArm"
            : $"DISARMED [{armKeyText}]##KbArm";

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
        var modeKeyText = HudWindow.FormatVirtualKeyShort(this.configuration.Keybinds.ModeToggle);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.32f, 0.24f, 0.46f, 0.96f));
        if (ImGui.Button($"Fret [{modeKeyText}]##KbToFret"))
        {
            this.ReleaseMousePianoKey();
            this.controller.SetPlayMode(PlayMode.Fret);
            this.configuration.Save();
        }
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Switch back to Fret Mode (6-slot chord wheel + 6 strings).");

        ImGui.SameLine();
        var isHybrid = this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid;
        var modeLabel = isHybrid ? "Mode B: Hybrid##KbDispatchMode" : "Mode A: Native##KbDispatchMode";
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
                ? "Mode B: Local polyphonic SoundManager audio + >=50ms network pacing."
                : "Mode A: 100% native PerfMgr local + network audio.");
        }

        ImGui.SameLine();
        var sustainLabel = this.configuration.SustainMode switch
        {
            SustainMode.LetRing => "LetRing##KbSustain",
            SustainMode.HoldToSustain => "Hold##KbSustain",
            _ => "Gate##KbSustain",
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
                SustainMode.LetRing => "Sustain A (Let Ring): Notes hold while pressed.",
                SustainMode.HoldToSustain => "Sustain B (Hold-to-Sustain): Notes sustain while held.",
                _ => $"Sustain C (Fixed Gate): Fixed {this.configuration.AutoReleaseGateMs} ms gate.",
            });
        }

        var minOct = this.configuration.UnlockExtendedLocalRange ? -3 : -1;
        var maxOct = this.configuration.UnlockExtendedLocalRange ? 3 : 1;

        ImGui.SameLine();
        if (ImGui.Button("Oct -1##KbOctDown"))
        {
            this.configuration.KeyboardOctaveShift = Math.Clamp(this.configuration.KeyboardOctaveShift - 1, minOct, maxOct);
            this.configuration.Save();
        }
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var octSign = this.configuration.KeyboardOctaveShift > 0 ? "+" : string.Empty;
        ImGui.TextUnformatted($"Oct {octSign}{this.configuration.KeyboardOctaveShift}");
        ImGui.SameLine();
        if (ImGui.Button("Oct +1##KbOctUp"))
        {
            this.configuration.KeyboardOctaveShift = Math.Clamp(this.configuration.KeyboardOctaveShift + 1, minOct, maxOct);
            this.configuration.Save();
        }

        ImGui.SameLine();
        var spanLabel = this.configuration.KeyboardSpan switch
        {
            KeyboardSpan.Keys37 => "37 Keys (C3-C6)##KbSpan",
            KeyboardSpan.Keys61 => "61 Keys (C2-C7)##KbSpan",
            _ => "88 Keys (A0-C8)##KbSpan",
        };
        if (ImGui.Button(spanLabel))
        {
            this.ReleaseMousePianoKey();
            this.configuration.KeyboardSpan = (KeyboardSpan)(((int)this.configuration.KeyboardSpan + 1) % 3);
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Cycle piano width: 37 Keys (C3-C6) / 61 Keys (C2-C7) / 88 Keys (A0-C8).");

        ImGui.SameLine();
        if (ImGui.Button("Stop All##KbPanic"))
            this.controller.TriggerPalmMute();

        ImGui.SameLine();
        if (ImGui.Button("Config##KbOpenConfig"))
            this.openConfigAction();

        // Second info line: active instrument badge, voice count, perform state, and glissando hint.
        var preset = this.controller.ActivePreset;
        var instrumentInfo = this.controller.NativeBridge.GetInstrument(this.configuration.SelectedInstrumentRowId);
        var instName = instrumentInfo?.Name ?? $"{preset.Instrument} (#{this.configuration.SelectedInstrumentRowId})";
        var isSustained = instrumentInfo?.IsSustained ?? (this.configuration.SelectedInstrumentRowId is 24 or 25 or 27);

        ImGui.TextColored(UiPalette.Muted, instName);
        ImGui.SameLine();
        ImGui.TextColored(isSustained ? UiPalette.SustainBadge : UiPalette.PluckBadge, isSustained ? "[SUSTAIN]" : "[PLUCK]");
        if (this.configuration.UnlockExtendedLocalRange)
        {
            ImGui.SameLine();
            ImGui.TextColored(UiPalette.CyanHover, "[FULL]");
        }
        ImGui.SameLine();
        var backendTag = this.configuration.LocalAudioBackend == LocalAudioBackend.CustomScdMixer ? "SCD" : "Native";
        ImGui.TextColored(
            UiPalette.Muted,
            $"· Voices {this.controller.LocalAudio.ActivePolyVoiceCount}/{this.controller.LocalAudio.MaxPolyphonyVoices} [{backendTag}]");
        ImGui.SameLine();
        var statusColor = state.IsPerforming
            ? UiPalette.PluckBadge
            : (this.configuration.AllowLocalPlayOutsidePerform ? UiPalette.CyanHover : UiPalette.Muted);
        var statusText = state.IsPerforming
            ? "· Performing"
            : (this.configuration.AllowLocalPlayOutsidePerform ? "· Local Ready" : "· Idle");
        ImGui.TextColored(statusColor, statusText);
        ImGui.SameLine();
        ImGui.TextColored(UiPalette.Muted, "  |  Click or drag across keys for glissando");
    }

    private void DrawPiano(PerformanceRuntimeState state)
    {
        var (baseMidi, keyCount, whiteKeyCount) = this.configuration.KeyboardSpan switch
        {
            KeyboardSpan.Keys37 => (PitchConstants.MinMidi, PitchConstants.NoteCount, 22),
            KeyboardSpan.Keys61 => (36, 61, 36),
            _ => (PitchConstants.ExtendedMinMidi, 88, 52),
        };

        var avail = ImGui.GetContentRegionAvail();
        var availW = MathF.Max(420f, avail.X);
        var reserveBottom = ImGui.GetFrameHeightWithSpacing() + (string.IsNullOrWhiteSpace(state.LastError) ? 8f : 28f);
        var pianoHeight = Math.Clamp(avail.Y - reserveBottom, 110f, 320f);

        var origin = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();

        ImGui.InvisibleButton("##PolyWidePianoCanvas", new Vector2(availW, pianoHeight));
        var isHovered = ImGui.IsItemHovered();
        var mousePos = ImGui.GetMousePos();

        var whiteW = availW / whiteKeyCount;
        var blackW = whiteW * 0.60f;
        var blackH = pianoHeight * 0.60f;

        var minRangeMidi = this.configuration.UnlockExtendedLocalRange ? 0 : PitchConstants.MinMidi;
        var maxRangeMidi = this.configuration.UnlockExtendedLocalRange ? PitchConstants.MidiNoteCount - 1 : PitchConstants.MaxMidi;

        Span<(int Midi, Vector2 Min, Vector2 Max, bool IsBlack)> rects = stackalloc (int, Vector2, Vector2, bool)[keyCount];
        var whiteIndex = 0;
        for (var i = 0; i < keyCount; i++)
        {
            var midi = this.configuration.KeyboardSpan == KeyboardSpan.Keys37
                ? Math.Clamp(PitchConstants.MinMidi + i + (this.configuration.KeyboardOctaveShift * 12), minRangeMidi, maxRangeMidi)
                : baseMidi + i;
            var isBlack = PitchConstants.IsBlackKeyMidi(midi);
            if (!isBlack)
            {
                var x0 = origin.X + (whiteIndex * whiteW);
                var min = new Vector2(x0, origin.Y);
                var max = new Vector2(x0 + MathF.Max(2f, whiteW - 1.2f), origin.Y + pianoHeight);
                rects[i] = (midi, min, max, false);
                whiteIndex++;
            }
            else
            {
                var cx = origin.X + (whiteIndex * whiteW);
                var min = new Vector2(cx - (blackW * 0.5f), origin.Y);
                var max = new Vector2(cx + (blackW * 0.5f), origin.Y + blackH);
                rects[i] = (midi, min, max, true);
            }
        }

        // Hit-test black keys first (layered above white keys), then white keys.
        var hoveredIdx = -1;
        if (isHovered)
        {
            for (var i = 0; i < rects.Length; i++)
            {
                if (rects[i].IsBlack &&
                    mousePos.X >= rects[i].Min.X && mousePos.X <= rects[i].Max.X &&
                    mousePos.Y >= rects[i].Min.Y && mousePos.Y <= rects[i].Max.Y)
                {
                    hoveredIdx = i;
                    break;
                }
            }

            if (hoveredIdx < 0)
            {
                for (var i = 0; i < rects.Length; i++)
                {
                    if (!rects[i].IsBlack &&
                        mousePos.X >= rects[i].Min.X && mousePos.X <= rects[i].Max.X &&
                        mousePos.Y >= rects[i].Min.Y && mousePos.Y <= rects[i].Max.Y)
                    {
                        hoveredIdx = i;
                        break;
                    }
                }
            }
        }

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (hoveredIdx >= 0 && (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || this.mouseHeldPianoMidi >= 0))
            {
                var targetMidi = rects[hoveredIdx].Midi;
                if (this.mouseHeldPianoMidi != targetMidi)
                {
                    this.ReleaseMousePianoKey();
                    this.mouseHeldPianoMidi = targetMidi;
                    this.controller.TriggerKeyboardNote(targetMidi, holdControlled: true);
                }
            }
        }
        else
        {
            this.ReleaseMousePianoKey();
        }

        var pcStartMidi = PitchConstants.MinMidi + (this.configuration.KeyboardOctaveShift * 12);
        var showKeyLabel = whiteW >= 18f;
        var showAllWhiteNotes = whiteW >= 34f;
        var pcRangeBarColor = ImGui.GetColorU32(new Vector4(0.18f, 0.88f, 0.96f, 0.90f));

        // Draw white keys first, then black keys on top.
        for (var pass = 0; pass < 2; pass++)
        {
            var drawBlack = pass == 1;
            for (var i = 0; i < rects.Length; i++)
            {
                var r = rects[i];
                if (r.IsBlack != drawBlack)
                    continue;

                var midi = r.Midi;
                var userLit = state.IsUserPianoKeyActive(midi);
                var midiCount = state.GetMidiPianoKeyCount(midi);
                var isHover = i == hoveredIdx;

                Vector4 fillVec;
                if (userLit)
                    fillVec = new Vector4(0.95f, 0.24f, 0.62f, 1.0f);
                else if (midiCount > 0)
                    fillVec = GetMidiTrackHighlightColor(state.GetLastMidiPianoKeyTrack(midi));
                else if (isHover)
                    fillVec = drawBlack ? new Vector4(0.24f, 0.28f, 0.36f, 1.0f) : new Vector4(0.84f, 0.90f, 0.98f, 1.0f);
                else
                    fillVec = drawBlack ? new Vector4(0.10f, 0.11f, 0.15f, 1.0f) : new Vector4(0.93f, 0.94f, 0.97f, 1.0f);

                var borderCol = ImGui.GetColorU32(isHover
                    ? UiPalette.CyanHover
                    : (drawBlack ? new Vector4(0.32f, 0.34f, 0.42f, 1.0f) : new Vector4(0.20f, 0.22f, 0.26f, 1.0f)));

                drawList.AddRectFilled(r.Min, r.Max, ImGui.GetColorU32(fillVec), 3f);
                drawList.AddRect(r.Min, r.Max, borderCol, 3f, ImDrawFlags.None, isHover ? 1.8f : 1.0f);

                var pcOffset = midi - pcStartMidi;
                var inPcWindow = pcOffset is >= 0 and < PitchConstants.NoteCount;
                if (this.configuration.KeyboardSpan != KeyboardSpan.Keys37 && inPcWindow)
                    drawList.AddRectFilled(r.Min, new Vector2(r.Max.X, r.Min.Y + 3f), pcRangeBarColor);

                var ts = Vector2.Zero;
                if (showKeyLabel && inPcWindow)
                {
                    var keyLabel = KeyboardKeyMap.GetShortLabel(pcOffset);
                    var keyTextCol = ImGui.GetColorU32(userLit || midiCount > 0 || drawBlack
                        ? new Vector4(1f, 1f, 1f, 0.95f)
                        : new Vector4(0.12f, 0.14f, 0.18f, 0.90f));
                    ts = ImGui.CalcTextSize(keyLabel);
                    var labelPos = new Vector2((r.Min.X + r.Max.X - ts.X) * 0.5f, r.Max.Y - ts.Y - 4f);
                    drawList.AddText(labelPos, keyTextCol, keyLabel);
                }

                if (!drawBlack && (showAllWhiteNotes || (midi % 12 == 0)))
                {
                    var noteText = PitchConstants.FormatNoteName(midi);
                    var ns = ImGui.CalcTextSize(noteText);
                    var noteColor = userLit || midiCount > 0
                        ? new Vector4(1f, 1f, 1f, 1f)
                        : (midi % 12 == 0 ? new Vector4(0.55f, 0.24f, 0.44f, 1f) : new Vector4(0.36f, 0.40f, 0.48f, 0.90f));
                    var yOffset = ts.Y > 0f ? ts.Y + ns.Y + 6f : ns.Y + 4f;
                    drawList.AddText(
                        new Vector2((r.Min.X + r.Max.X - ns.X) * 0.5f, r.Max.Y - yOffset),
                        ImGui.GetColorU32(noteColor),
                        noteText);
                }
            }
        }
    }

    private void DrawMidiTransportBar()
        => MidiMiniTransportBar.Draw(
            this.controller,
            this.openMidiTabAction,
            "KbMidi",
            showWhenNoSong: true,
            seekWidth: 170f,
            showSpeedSlider: true);

    private void ReleaseMousePianoKey()
    {
        if (this.mouseHeldPianoMidi >= 0)
        {
            var prev = this.mouseHeldPianoMidi;
            this.mouseHeldPianoMidi = -1;
            this.controller.ReleaseKeyboardNote(prev);
        }
    }

    private static Vector4 GetMidiTrackHighlightColor(int trackIndex) => (trackIndex % 5) switch
    {
        0 => new Vector4(0.16f, 0.78f, 0.96f, 1.0f),
        1 => new Vector4(0.24f, 0.88f, 0.56f, 1.0f),
        2 => new Vector4(0.98f, 0.72f, 0.22f, 1.0f),
        3 => new Vector4(0.64f, 0.48f, 0.98f, 1.0f),
        _ => new Vector4(0.96f, 0.44f, 0.34f, 1.0f),
    };
}
