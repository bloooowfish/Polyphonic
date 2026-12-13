namespace Polyphonic.Core;

public sealed record PerformInstrumentInfo(
    uint RowId,
    string Name,
    string ScdPath,
    byte PerformGroup,
    int ToneIndex,
    bool IsSustained);

public sealed record SignatureStatusEntry(
    string Name,
    bool Resolved,
    string AddressHex,
    string Notes);

public sealed record DiagnosticsSnapshot(
    int SignaturesResolved,
    int TotalSignatures,
    IReadOnlyList<SignatureStatusEntry> Signatures,
    PerformInstrumentInfo? ActiveInstrument,
    bool IsPerforming,
    bool IsArmed,
    int FifoDepth,
    int FifoCapacity,
    int ActiveLocalVoices,
    string LastNetworkNote,
    byte LastNetworkWire,
    string LastError,
    long TotalNotesDispatched,
    long TotalFifoDropsPrevented,
    int ActivePolyVoices = 0,
    int MaxPolyVoices = 64,
    bool VanillaUiHidden = false,
    LocalAudioBackend ActiveAudioBackend = LocalAudioBackend.CustomScdMixer,
    string AudioBackendDetail = "");
