using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.ImGuiFileDialog;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders the MIDI Studio tab: Now Playing hero deck, library explorer, and per-track mixer.
/// </summary>
internal sealed class MidiPlayerTab : IDisposable
{
    private readonly Configuration configuration;
    private readonly IDispatchController controller;
    private readonly FileDialogManager fileDialogManager;
    private readonly MidiExplorerPanel midiExplorer;

    private string? midiStatusMessage;
    private bool midiStatusIsError;

    public MidiPlayerTab(
        Configuration configuration,
        IDispatchController controller,
        FileDialogManager fileDialogManager)
    {
        this.configuration = configuration;
        this.controller = controller;
        this.fileDialogManager = fileDialogManager;
        this.midiExplorer = new MidiExplorerPanel(
            configuration,
            fileDialogManager,
            this.LoadMidiFromExplorer,
            this.SetMidiStatus,
            () => this.configuration.LastMidiFilePath,
            () => this.controller.MidiSequencer.IsPlaying,
            this.controller.PauseMidi);
    }

    public void Dispose()
        => this.midiExplorer.Dispose();

    public void Draw()
    {
        var seq = this.controller.MidiSequencer;
        var song = seq.LoadedSong;

        this.midiExplorer.Draw(song);
        ImGui.Spacing();
        this.DrawNowPlayingDeck(seq, song);

        if (song == null)
            return;

        ImGui.Spacing();
        this.DrawTrackMixerCard(seq);
    }

    private void DrawNowPlayingDeck(MidiSequencer seq, MidiSong? song)
    {
        Vector4? borderOverride = seq.IsPlaying ? PolyTheme.Accent with { W = 0.65f } : null;
        using var card = PolyWidgets.Card("MidiNowPlayingDeck", padding: 12f, borderOverride: borderOverride);

        if (song == null)
        {
            PolyWidgets.CardHeader(
                FontAwesomeIcon.CompactDisc,
                Loc.T("midi.deck.title"),
                Loc.T("midi.deck.empty_hint"));

            if (PolyWidgets.PrimaryButton($"{Loc.T("midi.btn.load_file")}##MidiLoadBtn"))
                this.OpenLoadMidiDialog();

            if (!string.IsNullOrWhiteSpace(this.configuration.LastMidiFilePath) &&
                File.Exists(this.configuration.LastMidiFilePath))
            {
                ImGui.SameLine();
                if (ImGui.Button($"{Loc.T("midi.btn.reload_last")}##MidiReloadLast"))
                    this.LoadMidiFromExplorer(this.configuration.LastMidiFilePath, autoPlay: false);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(this.configuration.LastMidiFilePath);
            }

            if (this.controller.LocalAudio.ActivePolyVoiceCount > 0)
            {
                ImGui.SameLine();
                if (ImGui.Button($"{Loc.T("midi.btn.stop_voices")}##MidiEmptyPanicBtn"))
                    this.controller.StopMidiAndVoices();
            }

            if (!string.IsNullOrEmpty(this.midiStatusMessage))
            {
                ImGui.Spacing();
                ImGui.TextColored(this.midiStatusIsError ? UiPalette.Error : UiPalette.Ok, this.midiStatusMessage);
            }

            return;
        }

        // Top deck header: song title + meta on left, voice meter + load button on right.
        var availW = ImGui.GetContentRegionAvail().X;
        var meterW = PolyTheme.Px(140f);
        var loadLabel = $"{Loc.T("midi.btn.load_file")}##MidiLoadBtn";
        var loadW = ImGui.CalcTextSize(Loc.T("midi.btn.load_file")).X + (ImGui.GetStyle().FramePadding.X * 2f);
        var rightW = meterW + loadW + PolyTheme.Px(16f);

        if (ImGui.BeginTable("##MidiDeckHeaderTbl", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings))
        {
            ImGui.TableSetupColumn("Title", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Meters", ImGuiTableColumnFlags.WidthFixed, MathF.Min(rightW, MathF.Max(PolyTheme.Px(180f), availW * 0.45f)));
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.TextColored(seq.IsPlaying ? PolyTheme.Success : PolyTheme.AccentHover, FontAwesomeIcon.CompactDisc.ToIconString());
            ImGui.PopFont();
            ImGui.SameLine(0f, PolyTheme.Px(8f));
            ImGui.TextColored(PolyTheme.TextStrong, song.Title);

            ImGui.TextColored(
                PolyTheme.TextMuted,
                Loc.Tf("midi.deck.meta", song.Tracks.Count, song.Notes.Count));

            ImGui.TableNextColumn();
            var rightColW = ImGui.GetContentRegionAvail().X;
            var actualMeterW = MathF.Max(PolyTheme.Px(90f), rightColW - loadW - PolyTheme.Px(8f));
            PolyWidgets.VoiceMeterBar(
                Loc.T("nav.voices"),
                this.controller.LocalAudio.ActivePolyVoiceCount,
                this.controller.LocalAudio.MaxPolyphonyVoices,
                actualMeterW);
            ImGui.SameLine(0f, PolyTheme.Px(8f));
            if (ImGui.Button(loadLabel))
                this.OpenLoadMidiDialog();

            ImGui.EndTable();
        }

        ImGui.Spacing();

        // Transport row: Play/Pause, Stop, Seek bar, Loop toggle.
        var playBg = seq.IsPlaying ? UiPalette.PauseBg : UiPalette.PlayBg;
        var playHover = seq.IsPlaying ? UiPalette.PauseHover : UiPalette.PlayHover;
        var playActive = seq.IsPlaying ? UiPalette.PauseActive : UiPalette.PlayActive;

        ImGui.PushID("MidiPlayBtn");
        if (ImGuiComponents.IconButtonWithText(
                seq.IsPlaying ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play,
                seq.IsPlaying ? Loc.T("midi.btn.pause") : Loc.T("midi.btn.play"),
                playBg,
                playActive,
                playHover,
                Vector2.Zero))
        {
            if (seq.IsPlaying)
                this.controller.PauseMidi();
            else
                this.controller.PlayMidi();
        }
        ImGui.PopID();

        ImGui.SameLine();
        ImGui.PushID("MidiStopBtn");
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Stop, Loc.T("midi.btn.stop"), Vector2.Zero))
            this.controller.StopMidiAndVoices();
        ImGui.PopID();

        ImGui.SameLine();
        var loopText = Loc.T("midi.lbl.loop");
        var loopW = ImGui.CalcTextSize(loopText).X + ImGui.GetFrameHeight() + PolyTheme.Px(16f);
        var posSec = (float)(seq.PositionMs / 1000.0);
        var durSec = MathF.Max(0.1f, (float)(seq.DurationMs / 1000.0));
        var seekWidth = MathF.Max(PolyTheme.Px(110f), ImGui.GetContentRegionAvail().X - loopW);
        var timeDisplay = $"{Loc.FormatTime(posSec)} / {Loc.FormatTime(durSec)}";
        ImGui.SetNextItemWidth(seekWidth);
        if (ImGui.SliderFloat("##MidiSeek", ref posSec, 0f, durSec, timeDisplay))
            this.controller.SeekMidi(posSec * 1000.0);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("midi.tip.seek"));

        ImGui.SameLine();
        var loop = seq.Loop;
        if (ImGui.Checkbox($"{loopText}##MidiLoop", ref loop))
            seq.Loop = loop;

        PolyTheme.SubtleDivider();

        // Compact options row 1: Speed, Full Pitch Range, Broadcast Main Track.
        var speed = (float)seq.PlaybackSpeed;
        ImGui.SetNextItemWidth(PolyTheme.Px(120f));
        if (ImGui.SliderFloat($"{Loc.T("midi.lbl.speed")}##MidiSpeed", ref speed, 0.25f, 4.0f, "%.2fx"))
            seq.PlaybackSpeed = speed;

        ImGui.SameLine(0f, PolyTheme.Px(14f));
        var midiFullRange = this.configuration.UnlockExtendedLocalRange;
        if (PolyWidgets.ToggleSwitch($"{Loc.T("midi.lbl.full_range")}##MidiFullRangeToggle", ref midiFullRange))
        {
            this.configuration.UnlockExtendedLocalRange = midiFullRange;
            seq.UnlockExtendedRange = midiFullRange;
            this.controller.LocalAudio.StopAllPolyVoices(60);
            this.controller.RuntimeState.ClearAllPianoKeys();
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("midi.tip.full_range"));

        ImGui.SameLine(0f, PolyTheme.Px(14f));
        var sendMainNet = this.configuration.MidiSendMainTrackToNetwork;
        if (PolyWidgets.ToggleSwitch($"{Loc.T("midi.lbl.broadcast_main")}##MidiNetToggle", ref sendMainNet))
        {
            this.configuration.MidiSendMainTrackToNetwork = sendMainNet;
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("midi.tip.broadcast_main"));

        // Compact options row 2: Sound Engine selector + Preload + Panic Stop.
        string[] midiBackendNames =
        [
            Loc.T("audio.backend.opt_scd"),
            Loc.T("audio.backend.opt_native"),
        ];
        var midiBackendIdx = this.configuration.LocalAudioBackend == LocalAudioBackend.NativeSoundManager ? 1 : 0;
        var backendComboW = MathF.Min(PolyTheme.Px(260f), MathF.Max(PolyTheme.Px(150f), ImGui.GetContentRegionAvail().X * 0.42f));
        ImGui.SetNextItemWidth(backendComboW);
        if (ImGui.Combo($"{Loc.T("midi.lbl.sound_engine")}##MidiAudioBackend", ref midiBackendIdx, midiBackendNames, midiBackendNames.Length))
        {
            this.controller.SetLocalAudioBackend(midiBackendIdx == 1 ? LocalAudioBackend.NativeSoundManager : LocalAudioBackend.CustomScdMixer);
            this.configuration.Save();
        }

        ImGui.SameLine(0f, PolyTheme.Px(10f));
        if (ImGui.Button($"{Loc.T("midi.btn.preload")}##MidiPrewarmBtn"))
        {
            this.controller.PrewarmMidiInstruments();
            this.SetMidiStatus(Loc.T("midi.status.prewarmed"), isError: false);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("midi.tip.preload"));

        ImGui.SameLine(0f, PolyTheme.Px(6f));
        if (ImGui.Button($"{Loc.T("midi.btn.panic")}##MidiPanicBtn"))
            this.controller.StopMidiAndVoices();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.T("midi.tip.panic"));

        if (!string.IsNullOrEmpty(this.midiStatusMessage))
        {
            ImGui.Spacing();
            ImGui.TextColored(this.midiStatusIsError ? UiPalette.Error : UiPalette.Ok, this.midiStatusMessage);
        }
    }

    private void DrawTrackMixerCard(MidiSequencer seq)
    {
        var hasSoloOrMute = seq.Tracks.Any(t => t.Solo || t.Muted);

        var resetText = Loc.T("midi.btn.clear_solo_mute");
        var resetBtnW = ImGui.CalcTextSize(resetText).X + (ImGui.GetStyle().FramePadding.X * 2f);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PolyTheme.Info, Loc.T("midi.mixer.title"));
        if (ImGui.GetContentRegionAvail().X > resetBtnW + PolyTheme.Px(12f))
            ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - resetBtnW);
        else
            ImGui.SameLine();

        ImGui.BeginDisabled(!hasSoloOrMute);
        if (ImGui.Button($"{resetText}##MidiClearSoloMute"))
        {
            foreach (var t in seq.Tracks)
            {
                t.Solo = false;
                t.Muted = false;
            }
        }
        ImGui.EndDisabled();
        PolyTheme.GradientDivider();

        var instruments = this.controller.NativeBridge.Instruments;

        if (!ImGui.BeginTable("MidiTrackMixerTable", 9, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;

        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.num")}###MColNum", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(34f));
        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.name")}###MColName", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.notes")}###MColNotes", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(48f));
        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.solo")}###MColSolo", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(44f));
        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.mute")}###MColMute", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(46f));
        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.inst")}###MColInst", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(190f));
        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.oct")}###MColOct", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(74f));
        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.vol")}###MColVol", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(104f));
        ImGui.TableSetupColumn($"{Loc.T("midi.mixer.col.net")}###MColNet", ImGuiTableColumnFlags.WidthFixed, PolyTheme.Px(42f));
        ImGui.TableHeadersRow();

        var anySolo = seq.Tracks.Any(t => t.Solo);
        var frameH = ImGui.GetFrameHeight();
        var draw = ImGui.GetWindowDrawList();

        foreach (var trk in seq.Tracks)
        {
            var trackCol = UiPalette.GetMidiTrackColor(trk.TrackIndex);
            var isAudible = !trk.Muted && (!anySolo || trk.Solo);
            var activeCol = isAudible ? trackCol : (trackCol with { W = 0.34f });

            ImGui.TableNextRow();
            ImGui.TableSetBgColor(
                ImGuiTableBgTarget.RowBg0,
                PolyTheme.U32(trackCol with { W = isAudible ? 0.045f : 0.015f }));

            // Column 0: DAW vertical color bar + centered track index
            ImGui.TableNextColumn();
            var col0Pos = ImGui.GetCursorScreenPos();
            var col0W = ImGui.GetContentRegionAvail().X;
            draw.AddRectFilled(
                new Vector2(col0Pos.X - PolyTheme.Px(2f), col0Pos.Y + PolyTheme.Px(2f)),
                new Vector2(col0Pos.X + PolyTheme.Px(1.5f), col0Pos.Y + frameH - PolyTheme.Px(2f)),
                PolyTheme.U32(activeCol),
                PolyTheme.Px(1.5f));

            var numStr = (trk.TrackIndex + 1).ToString(CultureInfo.InvariantCulture);
            var numSize = ImGui.CalcTextSize(numStr);
            ImGui.AlignTextToFramePadding();
            if (col0W > numSize.X + PolyTheme.Px(4f))
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((col0W - numSize.X) * 0.5f) + PolyTheme.Px(1f));
            ImGui.TextColored(activeCol, numStr);

            // Column 1: Track color dot + track name (vertically centered)
            ImGui.TableNextColumn();
            var dotOrigin = ImGui.GetCursorScreenPos();
            var dotR = PolyTheme.Px(3.5f);
            draw.AddCircleFilled(
                new Vector2(dotOrigin.X + dotR, dotOrigin.Y + (frameH * 0.5f)),
                dotR,
                PolyTheme.U32(activeCol),
                12);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (dotR * 2f) + PolyTheme.Px(6f));
            ImGui.AlignTextToFramePadding();
            var percSuffix = Loc.T("midi.mixer.perc_tag");
            var displayName = trk.IsPercussion ? $"{trk.Name} {percSuffix}" : trk.Name;
            ImGui.TextColored(isAudible ? PolyTheme.Text : PolyTheme.TextFaint, displayName);

            // Column 2: Centered note count
            ImGui.TableNextColumn();
            var notesStr = trk.NoteCount.ToString(CultureInfo.InvariantCulture);
            var notesSize = ImGui.CalcTextSize(notesStr);
            var col2W = ImGui.GetContentRegionAvail().X;
            ImGui.AlignTextToFramePadding();
            if (col2W > notesSize.X)
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((col2W - notesSize.X) * 0.5f));
            ImGui.TextColored(isAudible ? PolyTheme.Text : PolyTheme.TextFaint, notesStr);

            // Column 3: Centered Solo checkbox
            ImGui.TableNextColumn();
            CenterNextItemHorizontally(frameH);
            var solo = trk.Solo;
            if (ImGui.Checkbox($"##MidiSolo_{trk.TrackIndex}", ref solo))
                trk.Solo = solo;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Loc.T("midi.mixer.tip.solo"));

            // Column 4: Centered Mute checkbox
            ImGui.TableNextColumn();
            CenterNextItemHorizontally(frameH);
            var muted = trk.Muted;
            if (ImGui.Checkbox($"##MidiMute_{trk.TrackIndex}", ref muted))
                trk.Muted = muted;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Loc.T("midi.mixer.tip.mute"));

            // Column 5: Categorized FFXIV Instrument picker
            ImGui.TableNextColumn();
            if (instruments.Count > 0)
            {
                if (PolyWidgets.InstrumentPicker($"##MidiInst_{trk.TrackIndex}", instruments, trk.PerformRowId, out var nextRowId))
                {
                    trk.PerformRowId = nextRowId;
                    this.controller.LocalAudio.StopPolyVoicesByChannel(trk.TrackIndex + 10, 60);
                    var nextInst = this.controller.NativeBridge.GetInstrument(nextRowId);
                    if (nextInst != null)
                        this.controller.LocalAudio.PrewarmScd(nextInst.ScdPath);
                }
            }
            else
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted($"#{trk.PerformRowId}");
            }

            // Column 6: Dead-center CompactStepper for Octave (-3..+3)
            ImGui.TableNextColumn();
            var oct = trk.OctaveShift;
            if (PolyWidgets.CompactStepper($"##MidiOct_{trk.TrackIndex}", ref oct, -3, 3, activeCol, tooltip: Loc.T("midi.mixer.tip.oct")))
            {
                trk.OctaveShift = oct;
                this.controller.LocalAudio.StopPolyVoicesByChannel(trk.TrackIndex + 10, 60);
            }

            // Column 7: Dead-center 0.00..2.00 CenteredGainFader (unity 1.00 exact center)
            ImGui.TableNextColumn();
            var vol = trk.Volume;
            if (PolyWidgets.CenteredGainFader($"##MidiVol_{trk.TrackIndex}", ref vol, 0f, 2f, 1f, activeCol, tooltip: Loc.T("midi.mixer.tip.vol")))
                trk.Volume = vol;

            // Column 8: Centered Net radio button
            ImGui.TableNextColumn();
            CenterNextItemHorizontally(frameH);
            var isNet = trk.SendToNetwork;
            if (ImGui.RadioButton($"##MidiNet_{trk.TrackIndex}", isNet))
                seq.SetMainNetworkTrack(trk.TrackIndex);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Loc.T("midi.mixer.tip.net"));
        }

        ImGui.EndTable();
    }

    private static void CenterNextItemHorizontally(float itemWidth)
    {
        var avail = ImGui.GetContentRegionAvail().X;
        if (avail > itemWidth)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((avail - itemWidth) * 0.5f));
    }

    private void SetMidiStatus(string message, bool isError)
    {
        this.midiStatusMessage = string.IsNullOrWhiteSpace(message) ? null : message;
        this.midiStatusIsError = isError;
    }

    private void LoadMidiFromExplorer(string filePath, bool autoPlay)
    {
        this.midiStatusIsError = !this.controller.TryLoadMidiFile(filePath, out var msg);
        this.midiStatusMessage = msg;
        if (!this.midiStatusIsError)
        {
            this.configuration.Save();
            if (autoPlay)
                this.controller.PlayMidi();
        }
    }

    private void OpenLoadMidiDialog()
    {
        var startPath = this.midiExplorer.HasValidDirectory
            ? this.midiExplorer.CurrentDirectory
            : (!string.IsNullOrWhiteSpace(this.configuration.DefaultMidiDirectory) && Directory.Exists(this.configuration.DefaultMidiDirectory)
                ? this.configuration.DefaultMidiDirectory
                : (!string.IsNullOrWhiteSpace(this.configuration.LastMidiFilePath)
                    ? (Path.GetDirectoryName(this.configuration.LastMidiFilePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));

        this.fileDialogManager.OpenFileDialog(
            Loc.T("midi.dialog.load_title"),
            Loc.T("midi.dialog.filter"),
            (ok, paths) =>
            {
                if (!ok || paths.Count == 0)
                    return;

                this.midiStatusIsError = !this.controller.TryLoadMidiFile(paths[0], out var msg);
                this.midiStatusMessage = msg;
                if (!this.midiStatusIsError)
                    this.configuration.Save();
            },
            1,
            startPath,
            isModal: true);
    }
}
