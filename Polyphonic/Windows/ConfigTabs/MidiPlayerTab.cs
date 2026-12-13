using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.ImGuiFileDialog;
using Polyphonic.Core;

namespace Polyphonic.Windows.ConfigTabs;

/// <summary>
/// Renders the MIDI &amp; Multi-Instrument tab, hosting <see cref="MidiExplorerPanel"/>,
/// transport controls, and the per-track mixer table.
/// </summary>
internal sealed class MidiPlayerTab : IDisposable
{
    private static readonly string[] MidiAudioBackendNames =
    [
        "Custom SCD Mixer (8-256v · Full Range)",
        "Native SoundManager (14v Smart LRU · BUS 16)",
    ];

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

        ImGui.TextColored(UiPalette.Section, "Multi-Track MIDI Player & Local Band Ensemble");
        ImGui.TextWrapped("Plays MIDI tracks simultaneously using FFXIV's native .scd instrument voices locally (up to Max Local Polyphony Voices). Network output is OFF by default for safe practice/backing tracks.");

        if (ImGui.Button("Load .mid File...##MidiLoadBtn"))
            this.OpenLoadMidiDialog();

        if (song == null &&
            !string.IsNullOrWhiteSpace(this.configuration.LastMidiFilePath) &&
            File.Exists(this.configuration.LastMidiFilePath))
        {
            ImGui.SameLine();
            if (ImGui.Button("Reload Last MIDI##MidiReloadLast"))
                this.LoadMidiFromExplorer(this.configuration.LastMidiFilePath, autoPlay: false);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(this.configuration.LastMidiFilePath);
        }

        if (song == null && this.controller.LocalAudio.ActivePolyVoiceCount > 0)
        {
            ImGui.SameLine();
            if (ImGui.Button("Stop All Voices##MidiEmptyPanicBtn"))
                this.controller.StopMidiAndVoices();
        }

        if (!string.IsNullOrEmpty(this.midiStatusMessage))
            ImGui.TextColored(this.midiStatusIsError ? UiPalette.Error : UiPalette.Ok, this.midiStatusMessage);

        ImGui.Spacing();
        this.midiExplorer.Draw(song);

        if (song == null)
            return;

        this.DrawTransportAndSettings(seq, song);
        ImGui.Spacing();
        this.DrawTrackMixerTable(seq);
    }

    private void DrawTransportAndSettings(MidiSequencer seq, MidiSong song)
    {
        ImGui.Spacing();
        ImGui.TextColored(
            seq.IsPlaying ? UiPalette.Ok : UiPalette.Section,
            seq.IsPlaying ? $"Playing: {song.Title}" : $"Loaded: {song.Title}");
        ImGui.SameLine();
        ImGui.TextColored(
            UiPalette.Muted,
            $"({song.Tracks.Count} tracks · {song.Notes.Count} notes · Voices {this.controller.LocalAudio.ActivePolyVoiceCount}/{this.controller.LocalAudio.MaxPolyphonyVoices})");

        var playBg = seq.IsPlaying ? UiPalette.PauseBg : UiPalette.PlayBg;
        var playHover = seq.IsPlaying ? UiPalette.PauseHover : UiPalette.PlayHover;
        var playActive = seq.IsPlaying ? UiPalette.PauseActive : UiPalette.PlayActive;

        ImGui.PushID("MidiPlayBtn");
        if (ImGuiComponents.IconButtonWithText(
                seq.IsPlaying ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play,
                seq.IsPlaying ? "Pause" : "Play",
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
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Stop, "Stop", Vector2.Zero))
            this.controller.StopMidiAndVoices();
        ImGui.PopID();

        ImGui.SameLine();
        var posSec = (float)(seq.PositionMs / 1000.0);
        var durSec = MathF.Max(0.1f, (float)(seq.DurationMs / 1000.0));
        var seekWidth = MathF.Max(140f, ImGui.GetContentRegionAvail().X - 68f);
        ImGui.SetNextItemWidth(seekWidth);
        if (ImGui.SliderFloat("##MidiSeek", ref posSec, 0f, durSec, $"{posSec:F1}s / {durSec:F1}s"))
            this.controller.SeekMidi(posSec * 1000.0);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Seek playback position");

        ImGui.SameLine();
        var loop = seq.Loop;
        if (ImGui.Checkbox("Loop##MidiLoop", ref loop))
            seq.Loop = loop;

        var speed = (float)seq.PlaybackSpeed;
        ImGui.SetNextItemWidth(140f);
        if (ImGui.SliderFloat("Speed##MidiSpeed", ref speed, 0.25f, 4.0f, "%.2fx"))
            seq.PlaybackSpeed = speed;

        ImGui.SameLine();
        var midiFullRange = this.configuration.UnlockExtendedLocalRange;
        if (ImGui.Checkbox("Full Pitch Range (No C3-C6 Folding)##MidiFullRangeToggle", ref midiFullRange))
        {
            this.configuration.UnlockExtendedLocalRange = midiFullRange;
            seq.UnlockExtendedRange = midiFullRange;
            this.controller.LocalAudio.StopAllPolyVoices(60);
            this.controller.RuntimeState.ClearAllPianoKeys();
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Play original MIDI notes across A0-C8 / MIDI 0-127 locally instead of folding everything into C3-C6.");

        ImGui.SameLine();
        if (ImGui.Button("Prewarm SCDs##MidiPrewarmBtn"))
        {
            this.controller.PrewarmMidiInstruments();
            this.SetMidiStatus("Prewarmed track instruments.", isError: false);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Pre-decode all track .scd instrument banks into memory for zero-hitch playback.");

        ImGui.SameLine();
        if (ImGui.Button("Panic Stop All##MidiPanicBtn"))
            this.controller.StopMidiAndVoices();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Stop MIDI playback and immediately silence all active voices.");

        var sendMainNet = this.configuration.MidiSendMainTrackToNetwork;
        if (ImGui.Checkbox("Send Selected Main Track to Network (50ms grid)##MidiNetToggle", ref sendMainNet))
        {
            this.configuration.MidiSendMainTrackToNetwork = sendMainNet;
            this.configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Default OFF (Local Only). When ON, only the single track marked 'Net' emits monophonic 50 ms notes in Perform mode; all other tracks remain local.");

        var diag = this.controller.GetDiagnosticsSnapshot();
        var midiBackendIdx = this.configuration.LocalAudioBackend == LocalAudioBackend.NativeSoundManager ? 1 : 0;
        ImGui.SetNextItemWidth(280f);
        if (ImGui.Combo("Audio Engine##MidiAudioBackend", ref midiBackendIdx, MidiAudioBackendNames, MidiAudioBackendNames.Length))
        {
            this.controller.SetLocalAudioBackend(midiBackendIdx == 1 ? LocalAudioBackend.NativeSoundManager : LocalAudioBackend.CustomScdMixer);
            this.configuration.Save();
        }
        ImGui.SameLine();
        ImGui.TextColored(UiPalette.Muted, diag.AudioBackendDetail);
    }

    private void DrawTrackMixerTable(MidiSequencer seq)
    {
        var instruments = this.controller.NativeBridge.Instruments;
        var instNames = instruments.Select(i => $"#{i.RowId} {i.Name}").ToArray();

        if (!ImGui.BeginTable("MidiTrackMixerTable", 9, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;

        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28f);
        ImGui.TableSetupColumn("Track Name", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Notes", ImGuiTableColumnFlags.WidthFixed, 48f);
        ImGui.TableSetupColumn("Solo", ImGuiTableColumnFlags.WidthFixed, 42f);
        ImGui.TableSetupColumn("Mute", ImGuiTableColumnFlags.WidthFixed, 44f);
        ImGui.TableSetupColumn("FFXIV Instrument", ImGuiTableColumnFlags.WidthFixed, 200f);
        ImGui.TableSetupColumn("Oct", ImGuiTableColumnFlags.WidthFixed, 64f);
        ImGui.TableSetupColumn("Volume", ImGuiTableColumnFlags.WidthFixed, 92f);
        ImGui.TableSetupColumn("Net", ImGuiTableColumnFlags.WidthFixed, 38f);
        ImGui.TableHeadersRow();

        foreach (var trk in seq.Tracks)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted((trk.TrackIndex + 1).ToString(CultureInfo.InvariantCulture));

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(trk.IsPercussion ? $"{trk.Name} [Perc]" : trk.Name);

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(trk.NoteCount.ToString(CultureInfo.InvariantCulture));

            ImGui.TableNextColumn();
            var solo = trk.Solo;
            if (ImGui.Checkbox($"##MidiSolo_{trk.TrackIndex}", ref solo))
                trk.Solo = solo;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Solo (독주): 체크한 트랙만 재생합니다 (여러 트랙 동시 체크 가능).");

            ImGui.TableNextColumn();
            var muted = trk.Muted;
            if (ImGui.Checkbox($"##MidiMute_{trk.TrackIndex}", ref muted))
                trk.Muted = muted;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Mute (음소거): 이 트랙의 소리를 끕니다.");

            ImGui.TableNextColumn();
            if (instruments.Count > 0)
            {
                var curIdx = 0;
                for (var idx = 0; idx < instruments.Count; idx++)
                {
                    if (instruments[idx].RowId == trk.PerformRowId)
                    {
                        curIdx = idx;
                        break;
                    }
                }

                ImGui.SetNextItemWidth(-1f);
                if (ImGui.Combo($"##MidiInst_{trk.TrackIndex}", ref curIdx, instNames, instNames.Length))
                {
                    trk.PerformRowId = instruments[curIdx].RowId;
                    this.controller.LocalAudio.StopPolyVoicesByChannel(trk.TrackIndex + 10, 60);
                    this.controller.LocalAudio.PrewarmScd(instruments[curIdx].ScdPath);
                }
            }
            else
            {
                ImGui.TextUnformatted($"#{trk.PerformRowId}");
            }

            ImGui.TableNextColumn();
            var oct = trk.OctaveShift;
            ImGui.SetNextItemWidth(-1f);
            if (ImGui.SliderInt($"##MidiOct_{trk.TrackIndex}", ref oct, -3, 3))
            {
                trk.OctaveShift = oct;
                this.controller.LocalAudio.StopPolyVoicesByChannel(trk.TrackIndex + 10, 60);
            }

            ImGui.TableNextColumn();
            var vol = trk.Volume;
            ImGui.SetNextItemWidth(-1f);
            if (ImGui.SliderFloat($"##MidiVol_{trk.TrackIndex}", ref vol, 0f, 1f, "%.2f"))
                trk.Volume = vol;

            ImGui.TableNextColumn();
            var isNet = trk.SendToNetwork;
            if (ImGui.RadioButton($"##MidiNet_{trk.TrackIndex}", isNet))
                seq.SetMainNetworkTrack(trk.TrackIndex);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Net (네트워크 송신 메인 트랙): 위 'Send Selected Main Track to Network'가 켜져 있을 때,\n타 유저(서버)로 송출할 단음 1개 트랙을 선택합니다.\n기본 OFF 상태에서는 로컬 합주에만 쓰이며 이 선택은 영향이 없습니다.");
        }

        ImGui.EndTable();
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
            "Load MIDI File",
            "MIDI Files{.mid,.midi}",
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
