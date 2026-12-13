namespace Polyphonic.Core;

public interface INativePerformanceBridge : IDisposable
{
    bool IsReady { get; }
    bool IsPerforming { get; }
    bool IsTextInputActive { get; }
    bool IsVanillaUiHidden { get; }
    IReadOnlyList<PerformInstrumentInfo> Instruments { get; }

    PerformInstrumentInfo? GetInstrument(uint rowId);
    bool EnqueueNativeNote(byte wireNote);
    bool SetNativeTone(int toneIndex);
    void SetSuppressLocalNativeAudio(bool suppress);
    void SetBlockNativePerformanceInput(bool block);
    void SetHideVanillaPerformanceUi(bool hide);
    IReadOnlyList<SignatureStatusEntry> GetSignatureStatuses();
    void RefreshInstruments();
}
