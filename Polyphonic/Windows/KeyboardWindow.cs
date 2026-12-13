using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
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
        : base("Polyphonic — Keyboard###PolyphonicKeyboard", ImGuiWindowFlags.None, forceMainWindow: true)
    {
        this.configuration = configuration;
        this.controller = controller;
        this.openConfigAction = openConfigAction;
        this.openMidiTabAction = openMidiTabAction;

        this.Size = new Vector2(1140f, 285f);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(580f, 205f),
            MaximumSize = new Vector2(2400f, 540f),
        };
    }

    public override void PreDraw()
    {
        this.WindowName = $"{Loc.T("win.keyboard")}###PolyphonicKeyboard";
        PolyTheme.PushForWindow();
    }

    public override void PostDraw() => PolyTheme.PopForWindow();

    public void Dispose() => this.ReleaseMousePianoKey();

    public override void OnClose() => this.ReleaseMousePianoKey();

    public override void Draw()
    {
        PolyTheme.TitleBarAccent();
        using var content = PolyTheme.WindowContent();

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
        // Row 1: Input ON/OFF LED pill, Guitar/Keys segment, 37/61/88 span segment, Octave stepper, Stop, Config gear.
        var armKeyText = HudWindow.FormatVirtualKeyShort(this.configuration.Keybinds.ArmToggle);
        var armLabel = state.IsArmed
            ? Loc.Tf("common.input_on_short", armKeyText)
            : Loc.Tf("common.input_off_short", armKeyText);
        var perfText = state.IsPerforming ? Loc.T("common.perf_active") : Loc.T("common.perf_inactive");
        if (PolyWidgets.StatusDotButton(
                "##KbArm",
                armLabel,
                state.IsArmed,
                PolyTheme.Success,
                0f,
                Loc.Tf("common.input_tip", perfText)))
        {
            this.controller.ToggleArmed();
        }

        ImGui.SameLine(0f, PolyTheme.Px(6f));
        string[] playModeLabels = [Loc.T("mode.fret_short"), Loc.T("mode.keys_short")];
        var playModeIdx = this.configuration.PlayMode == PlayMode.Keyboard ? 1 : 0;
        if (PolyWidgets.SegmentedControl("##KbPlayModeSeg", playModeLabels, ref playModeIdx, PolyTheme.Px(124f)))
        {
            if (playModeIdx == 0)
            {
                this.ReleaseMousePianoKey();
                this.controller.SetPlayMode(PlayMode.Fret);
                this.configuration.Save();
            }
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Tf("kb.tip.open_fret", HudWindow.FormatVirtualKeyShort(this.configuration.Keybinds.ModeToggle)));

        ImGui.SameLine(0f, PolyTheme.Px(8f));
        string[] spanLabels = [Loc.T("kb.span.37"), Loc.T("kb.span.61"), Loc.T("kb.span.88")];
        var spanIdx = (int)this.configuration.KeyboardSpan;
        if (PolyWidgets.SegmentedControl("##KbSpanSeg", spanLabels, ref spanIdx, PolyTheme.Px(120f)))
        {
            this.ReleaseMousePianoKey();
            this.configuration.KeyboardSpan = (KeyboardSpan)spanIdx;
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("kb.tip.span"));

        var minOct = this.configuration.UnlockExtendedLocalRange ? -3 : -1;
        var maxOct = this.configuration.UnlockExtendedLocalRange ? 3 : 1;

        ImGui.SameLine(0f, PolyTheme.Px(8f));
        var octSign = this.configuration.KeyboardOctaveShift > 0 ? "+" : string.Empty;
        var octDelta = PolyWidgets.Stepper(
            "##KbOctStepper",
            Loc.Tf("kb.oct_lbl", octSign, this.configuration.KeyboardOctaveShift));
        if (octDelta != 0)
        {
            this.configuration.KeyboardOctaveShift = Math.Clamp(this.configuration.KeyboardOctaveShift + octDelta, minOct, maxOct);
            this.configuration.Save();
        }

        var iconBtnSize = new Vector2(ImGui.GetFrameHeight());
        var stopText = Loc.T("kb.btn.stop");
        var stopW = ImGui.CalcTextSize(stopText).X + (ImGui.GetStyle().FramePadding.X * 2f);
        var rightTotalW = stopW + iconBtnSize.X + PolyTheme.Px(6f);
        if (ImGui.GetContentRegionAvail().X > rightTotalW)
            ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - rightTotalW);
        else
            ImGui.SameLine(0f, PolyTheme.Px(8f));

        if (ImGui.Button($"{stopText}##KbPanic"))
            this.controller.TriggerPalmMute();

        ImGui.SameLine(0f, PolyTheme.Px(4f));
        if (ImGuiComponents.IconButton("KbOpenConfig", FontAwesomeIcon.Cog, iconBtnSize))
            this.openConfigAction();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("common.open_config"));

        // Row 2: Categorized Instrument picker, Poly/Vanilla, Sustain selector with tooltip, inline voice meter, glissando hint.
        var preset = this.controller.ActivePreset;
        var instruments = this.controller.NativeBridge.Instruments;
        if (instruments.Count > 0)
        {
            if (PolyWidgets.InstrumentPicker("##KbInstPicker", instruments, this.configuration.SelectedInstrumentRowId, out var nextRowId, PolyTheme.Px(210f)))
            {
                this.controller.SetSelectedInstrument(nextRowId);
                this.configuration.Save();
            }
        }
        else
        {
            var instInfo = this.controller.NativeBridge.GetInstrument(this.configuration.SelectedInstrumentRowId);
            var instName = instInfo?.Name ?? $"{preset.Instrument} (#{this.configuration.SelectedInstrumentRowId})";
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(UiPalette.Muted, instName);
        }

        ImGui.SameLine(0f, PolyTheme.Px(8f));
        var isHybrid = this.configuration.DispatchMode == DispatchMode.LocalPolyphonicHybrid;
        var modeLabel = isHybrid ? Loc.T("mode.poly_short") : Loc.T("mode.vanilla_short");
        ImGui.PushStyleColor(ImGuiCol.Button, isHybrid ? UiPalette.ModeHybridBg : UiPalette.ModeNativeBg);
        if (ImGui.Button($"{modeLabel}##KbDispatchMode"))
        {
            var next = isHybrid ? DispatchMode.VanillaNetwork : DispatchMode.LocalPolyphonicHybrid;
            this.controller.SetDispatchMode(next);
            this.configuration.Save();
        }
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("hud.tip.dispatch_toggle"));

        ImGui.SameLine(0f, PolyTheme.Px(6f));
        string[] sustainLabels =
        [
            Loc.T("mode.sustain.let_ring"),
            Loc.T("mode.sustain.hold"),
            Loc.T("mode.sustain.gate"),
        ];
        var sustainIdx = (int)this.configuration.SustainMode;
        var sustainTip = this.configuration.SustainMode switch
        {
            SustainMode.LetRing => Loc.T("kb.tip.sustain_let_ring"),
            SustainMode.HoldToSustain => Loc.T("kb.tip.sustain_hold"),
            _ => Loc.Tf("kb.tip.sustain_gate", this.configuration.AutoReleaseGateMs),
        };
        if (ImGui.GetContentRegionAvail().X >= PolyTheme.Px(390f))
        {
            if (PolyWidgets.SegmentedControl("##KbSustainSeg", sustainLabels, ref sustainIdx, PolyTheme.Px(190f)))
            {
                this.controller.SetSustainMode((SustainMode)sustainIdx);
                this.configuration.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(sustainTip);
        }
        else
        {
            if (ImGui.Button($"{sustainLabels[sustainIdx]}##KbSustain"))
            {
                var nextSustain = (SustainMode)(((int)this.configuration.SustainMode + 1) % 3);
                this.controller.SetSustainMode(nextSustain);
                this.configuration.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(sustainTip);
        }

        ImGui.SameLine(0f, PolyTheme.Px(8f));
        var backendTag = this.configuration.LocalAudioBackend == LocalAudioBackend.CustomScdMixer ? "SCD" : "Native";
        PolyWidgets.InlineVoiceMeter(
            Loc.T("nav.voices"),
            this.controller.LocalAudio.ActivePolyVoiceCount,
            this.controller.LocalAudio.MaxPolyphonyVoices,
            PolyTheme.Px(156f));
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"{Loc.T("midi.lbl.sound_engine")}: {backendTag}");

        var hintText = Loc.T("kb.hint.glissando");
        if (ImGui.GetContentRegionAvail().X >= ImGui.CalcTextSize(hintText).X + PolyTheme.Px(12f))
        {
            ImGui.SameLine(0f, PolyTheme.Px(10f));
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(PolyTheme.TextFaint, hintText);
        }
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

        drawList.AddRectFilled(
            new Vector2(origin.X - 2f, origin.Y - 2f),
            new Vector2(origin.X + availW + 2f, origin.Y + pianoHeight + 2f),
            PolyTheme.U32(PolyTheme.Sidebar),
            5f);
        drawList.AddRect(
            new Vector2(origin.X - 2f, origin.Y - 2f),
            new Vector2(origin.X + availW + 2f, origin.Y + pianoHeight + 2f),
            PolyTheme.U32(PolyTheme.BorderStrong),
            5f);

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
        var pcRangeBarColor = ImGui.GetColorU32(PolyTheme.AccentTo with { W = 0.90f });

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
                    fillVec = PolyTheme.Accent;
                else if (midiCount > 0)
                    fillVec = UiPalette.GetMidiTrackColor(state.GetLastMidiPianoKeyTrack(midi));
                else if (isHover)
                    fillVec = drawBlack ? new Vector4(0.24f, 0.28f, 0.36f, 1.0f) : new Vector4(0.84f, 0.90f, 0.98f, 1.0f);
                else
                    fillVec = drawBlack ? new Vector4(0.10f, 0.11f, 0.15f, 1.0f) : new Vector4(0.93f, 0.94f, 0.97f, 1.0f);

                var borderCol = ImGui.GetColorU32(isHover
                    ? UiPalette.CyanHover
                    : (drawBlack ? new Vector4(0.32f, 0.34f, 0.42f, 1.0f) : new Vector4(0.20f, 0.22f, 0.26f, 1.0f)));

                drawList.AddRectFilled(r.Min, r.Max, ImGui.GetColorU32(fillVec), 3f);
                if (!drawBlack && !userLit && midiCount == 0 && r.Max.Y - r.Min.Y > 20f)
                {
                    drawList.AddRectFilled(
                        new Vector2(r.Min.X + 1f, r.Max.Y - 4f),
                        new Vector2(r.Max.X - 1f, r.Max.Y),
                        ImGui.GetColorU32(new Vector4(0.76f, 0.78f, 0.84f, 0.90f)),
                        2f);
                }
                else if (drawBlack && !userLit && midiCount == 0 && r.Max.X - r.Min.X > 6f)
                {
                    drawList.AddLine(
                        new Vector2(r.Min.X + 2f, r.Min.Y + 2f),
                        new Vector2(r.Max.X - 2f, r.Min.Y + 2f),
                        ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.14f)));
                }
                drawList.AddRect(r.Min, r.Max, borderCol, 3f, ImDrawFlags.None, isHover ? 1.8f : 1.0f);

                var pcOffset = midi - pcStartMidi;
                var inPcWindow = pcOffset is >= 0 and < PitchConstants.NoteCount;
                if (this.configuration.KeyboardSpan != KeyboardSpan.Keys37 && inPcWindow)
                    drawList.AddRectFilled(r.Min, new Vector2(r.Max.X, r.Min.Y + 3f), pcRangeBarColor);

                var activeTextCol = userLit
                    ? PolyTheme.ContrastText(PolyTheme.Accent)
                    : (midiCount > 0 ? Vector4.One : new Vector4(0.12f, 0.14f, 0.18f, 0.90f));
                var ts = Vector2.Zero;
                if (showKeyLabel && inPcWindow)
                {
                    var keyLabel = KeyboardKeyMap.GetShortLabel(pcOffset);
                    var keyTextCol = ImGui.GetColorU32(userLit || midiCount > 0
                        ? activeTextCol
                        : (drawBlack ? new Vector4(1f, 1f, 1f, 0.92f) : new Vector4(0.12f, 0.14f, 0.18f, 0.90f)));
                    ts = ImGui.CalcTextSize(keyLabel);
                    var labelPos = new Vector2((r.Min.X + r.Max.X - ts.X) * 0.5f, r.Max.Y - ts.Y - 4f);
                    drawList.AddText(labelPos, keyTextCol, keyLabel);
                }

                if (!drawBlack && (showAllWhiteNotes || (midi % 12 == 0)))
                {
                    var noteText = PitchConstants.FormatNoteName(midi);
                    var ns = ImGui.CalcTextSize(noteText);
                    var noteColor = userLit || midiCount > 0
                        ? activeTextCol
                        : (midi % 12 == 0 ? PolyTheme.AccentHover : new Vector4(0.36f, 0.40f, 0.48f, 0.90f));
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
}
