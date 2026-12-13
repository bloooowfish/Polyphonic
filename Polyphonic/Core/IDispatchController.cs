namespace Polyphonic.Core;

public interface IDispatchController : IDisposable
{
    PerformanceRuntimeState RuntimeState { get; }
    INativePerformanceBridge NativeBridge { get; }
    ILocalAudioEngine LocalAudio { get; }
    SongPreset ActivePreset { get; }
    MidiSequencer MidiSequencer { get; }

    void SelectPreset(string title);
    void SelectPage(int pageIndex);
    void SelectChordSlot(int slotIndex, bool triggerOnly = false);
    void SetModifiers(ChordQualityModifier modifiers);
    void SetHammerOn(int semitones);
    void TriggerPluck(int stringIndex, bool holdControlled = false, double localDelayOffsetMs = 0.0);
    void ReleasePluck(int stringIndex);
    void TriggerStrum(StrumDirection direction, bool holdControlled = false);
    void ReleaseStrum();
    void TriggerKeyboardNote(int midi, bool holdControlled = false);
    void ReleaseKeyboardNote(int midi);
    void SetPlayMode(PlayMode mode);
    void TogglePlayMode();
    bool TryLoadMidiFile(string path, out string message);
    void PrewarmMidiInstruments();
    void PlayMidi();
    void PauseMidi();
    void SeekMidi(double targetMs);
    void StopMidiAndVoices();
    void TriggerSoftDamp();
    void TriggerPalmMute();
    void SetArmed(bool armed);
    void ToggleArmed();
    void AdjustCapo(int delta);
    void SetDispatchMode(DispatchMode mode);
    void SetLocalAudioBackend(LocalAudioBackend backend);
    void SetSustainMode(SustainMode mode);
    void SetSelectedInstrument(uint rowId);
    void RefreshVoicing();
    void Update(double nowMs);
    DiagnosticsSnapshot GetDiagnosticsSnapshot();
}
