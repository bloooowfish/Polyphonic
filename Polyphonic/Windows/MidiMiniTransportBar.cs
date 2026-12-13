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

            ImGui.TextColored(UiPalette.Muted, "No MIDI loaded.");
            ImGui.SameLine();
            if (ImGui.SmallButton($"MIDI Mixer...##{idPrefix}OpenMidiCfg"))
                openMidiTabAction?.Invoke();
            return;
        }

        if (ImGui.SmallButton(seq.IsPlaying ? $"Pause##{idPrefix}MidiPlay" : $"Play##{idPrefix}MidiPlay"))
        {
            if (seq.IsPlaying)
                controller.PauseMidi();
            else
                controller.PlayMidi();
        }

        ImGui.SameLine();
        if (ImGui.SmallButton($"Stop##{idPrefix}MidiStop"))
            controller.StopMidiAndVoices();

        ImGui.SameLine();
        var posSec = (float)(seq.PositionMs / 1000.0);
        var durSec = MathF.Max(0.1f, (float)(seq.DurationMs / 1000.0));
        ImGui.SetNextItemWidth(seekWidth);
        if (ImGui.SliderFloat($"##{idPrefix}MidiSeek", ref posSec, 0f, durSec, $"{posSec:F1}s / {durSec:F1}s"))
            controller.SeekMidi(posSec * 1000.0);

        if (showSpeedSlider)
        {
            ImGui.SameLine();
            var speed = (float)seq.PlaybackSpeed;
            ImGui.SetNextItemWidth(90f);
            if (ImGui.SliderFloat($"##{idPrefix}MidiSpeed", ref speed, 0.25f, 4.0f, $"{speed:F2}x"))
                seq.PlaybackSpeed = speed;
        }

        ImGui.SameLine();
        ImGui.TextColored(UiPalette.Muted, song.Title);

        ImGui.SameLine();
        if (ImGui.SmallButton($"MIDI Mixer...##{idPrefix}MidiMixer"))
            openMidiTabAction?.Invoke();
    }
}
