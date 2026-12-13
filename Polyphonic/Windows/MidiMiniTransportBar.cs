using Dalamud.Bindings.ImGui;
using Polyphonic.Core;

namespace Polyphonic.Windows;

internal static class MidiMiniTransportBar
{
    public static void Draw(
        IDispatchController controller,
        Action openMidiTabAction,
        string idPrefix,
        bool showWhenNoSong = false,
        float seekWidth = 130f,
        bool showSpeedSlider = false)
    {
        var seq = controller.MidiSequencer;
        var song = seq.LoadedSong;

        if (song == null)
        {
            if (!showWhenNoSong)
                return;

            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(UiPalette.Muted, Loc.T("midi.lbl.no_song"));
            ImGui.SameLine();
            if (ImGui.Button($"{Loc.T("midi.btn.midi_studio")}##{idPrefix}OpenMidiCfg"))
                openMidiTabAction?.Invoke();
            return;
        }

        if (ImGui.Button(seq.IsPlaying ? $"{Loc.T("midi.btn.pause")}##{idPrefix}MidiPlay" : $"{Loc.T("midi.btn.play")}##{idPrefix}MidiPlay"))
        {
            if (seq.IsPlaying)
                controller.PauseMidi();
            else
                controller.PlayMidi();
        }

        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("midi.btn.stop")}##{idPrefix}MidiStop"))
            controller.StopMidiAndVoices();

        ImGui.SameLine();
        var posSec = (float)(seq.PositionMs / 1000.0);
        var durSec = MathF.Max(0.1f, (float)(seq.DurationMs / 1000.0));
        ImGui.SetNextItemWidth(seekWidth);
        var timeDisplay = $"{Loc.FormatTime(posSec)} / {Loc.FormatTime(durSec)}";
        if (ImGui.SliderFloat($"##{idPrefix}MidiSeek", ref posSec, 0f, durSec, timeDisplay))
            controller.SeekMidi(posSec * 1000.0);

        if (showSpeedSlider)
        {
            ImGui.SameLine();
            var speed = (float)seq.PlaybackSpeed;
            ImGui.SetNextItemWidth(PolyTheme.Px(85f));
            if (ImGui.SliderFloat($"##{idPrefix}MidiSpeed", ref speed, 0.25f, 4.0f, $"{speed:F2}x"))
                seq.PlaybackSpeed = speed;
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(UiPalette.Muted, song.Title);

        ImGui.SameLine();
        if (ImGui.Button($"{Loc.T("midi.btn.midi_studio")}##{idPrefix}MidiMixer"))
            openMidiTabAction?.Invoke();
    }
}
