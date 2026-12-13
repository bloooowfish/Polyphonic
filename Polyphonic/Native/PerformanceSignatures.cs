using System.Buffers.Binary;
using System.Collections.Generic;

namespace Polyphonic.Native;

/// <summary>
/// Verified memory signatures and native constants for FFXIV Performance Mode
/// (verified against ffxiv_dx11.exe 2026.11.25.0000.0000 and FFXIVClientStructs 7.58.1.9564).
/// </summary>
public static class PerformanceSignatures
{
    public const string PerfMgrStaticName = "PerfMgr.Instance";
    public const string PerfMgrEnqueueNoteName = "PerfMgr.EnqueueNote";
    public const string PerfMgrSetToneName = "PerfMgr.SetTone";
    public const string PerfMgrPlayNoteName = "PerfMgr.PlayNote";
    public const string InputIdPressedName = "InputData.IsInputIdPressed";
    public const string InputIdDownName = "InputData.IsInputIdDown";
    public const string InputIdHeldName = "InputData.IsInputIdHeld";
    public const string PerfMgrFifoCountOffsetName = "PerfMgr.FifoCountOffset";

    /// <summary>Static singleton pointer for PerfMgr (0x142AAD388), resolved via ISigScanner.TryGetStaticAddressFromSig.</summary>
    public const string PerfMgrStaticSig =
        "48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B 4B 48 48 85 C9 74 07 33 D2 E8 ?? ?? ?? ?? 40 84 F6";

    /// <summary>byte (nint perfMgr, int note) — note 24..60 = NoteOn, 0 = NoteOff.</summary>
    public const string PerfMgrEnqueueNoteSig =
        "48 89 5C 24 08 57 48 83 EC 20 41 B0 01 8B FA 41 0F B6 D0 48 8B D9 E8 ?? ?? ?? ?? 84 C0 74 ?? 0F B6 83 ?? ?? ?? ?? A8 04";

    /// <summary>void (nint perfMgr, int toneIdx) — toneIdx 0..4 within PerformGroup 1.</summary>
    public const string PerfMgrSetToneSig =
        "48 89 5C 24 08 57 48 83 EC 20 48 8B F9 8B DA 48 8B 0D ?? ?? ?? ?? 48 85 C9 74 ?? E8 ?? ?? ?? ?? 85 C0 78 ?? 48 98 4C 8D 04 40";

    /// <summary>void (nint perfMgr, nint chara, nint* handlePtr, int note, uint toneIdx, byte isLocal).</summary>
    public const string PerfMgrPlayNoteSig =
        "40 56 57 41 54 41 55 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 41 8B F1 4D 8B E0 48 8B FA 4C 8B E9 45 85 C9 74";

    /// <summary>FFXIVClientStructs InputData.IsInputIdPressed [MemberFunction] signature.</summary>
    public const string InputIdPressedSig = "E9 ?? ?? ?? ?? 83 7F 44 02";

    /// <summary>FFXIVClientStructs InputData.IsInputIdDown [MemberFunction] signature.</summary>
    public const string InputIdDownSig = "E8 ?? ?? ?? ?? 4C 8D 76 06";

    /// <summary>FFXIVClientStructs InputData.IsInputIdHeld [MemberFunction] signature.</summary>
    public const string InputIdHeldSig = "E8 ?? ?? ?? ?? 84 C0 74 37 EB 06";

    public const string AddonPerformanceMode = "PerformanceMode";
    public const string AddonPerformanceModeWide = "PerformanceModeWide";

    public const string SoundInstrumentPrefix = "sound/instruments/";
    public const string SoundInstrumentSuffix = ".scd";
    public const string DefaultElectricGuitarScdPath = "sound/instruments/030driveguitar.scd";

    /// <summary>
    /// AOB inside PerfMgr_EnqueueNote matching:
    /// movzx eax, byte ptr [rbx + disp32] (0F B6 83 ?? ?? ?? ??); cmp al, 8 (3C 08); jae rel8 (73 ??).
    /// Extracts the FIFO count struct offset dynamically across game patches.
    /// </summary>
    public const string PerfMgrFifoCountAobSig =
        "0F B6 83 ?? ?? ?? ?? 3C 08 73 ?? 0F B6 8B ?? ?? ?? ?? 48 03 C8";

    public const int MinWireNote = 24;
    public const int MaxWireNote = 60;

    public static IReadOnlyDictionary<string, string> AllSignatures { get; } = new Dictionary<string, string>
    {
        [PerfMgrStaticName] = PerfMgrStaticSig,
        [PerfMgrEnqueueNoteName] = PerfMgrEnqueueNoteSig,
        [PerfMgrSetToneName] = PerfMgrSetToneSig,
        [PerfMgrPlayNoteName] = PerfMgrPlayNoteSig,
        [InputIdPressedName] = InputIdPressedSig,
        [InputIdDownName] = InputIdDownSig,
        [InputIdHeldName] = InputIdHeldSig,
    };

    public static bool TryExtractFifoCountOffset(ReadOnlySpan<byte> codeBytes, out int offset)
    {
        offset = -1;
        for (var i = 0; i <= codeBytes.Length - 10; i++)
        {
            if (codeBytes[i] == 0x0F && codeBytes[i + 1] == 0xB6 && codeBytes[i + 2] == 0x83 &&
                codeBytes[i + 7] == 0x3C && codeBytes[i + 8] == 0x08 && codeBytes[i + 9] == 0x73)
            {
                var candidate = BinaryPrimitives.ReadInt32LittleEndian(codeBytes.Slice(i + 3, 4));
                if (candidate is > 0 and < 0x100000)
                {
                    offset = candidate;
                    return true;
                }
            }
        }

        return false;
    }

    public static bool IsValidWireNote(int wireNote)
        => wireNote is >= MinWireNote and <= MaxWireNote;

    public static string BuildScdPath(string? internalName)
    {
        if (string.IsNullOrWhiteSpace(internalName))
            return DefaultElectricGuitarScdPath;

        var trimmed = internalName.Trim();
        if (trimmed.StartsWith(SoundInstrumentPrefix, System.StringComparison.OrdinalIgnoreCase))
            return trimmed.EndsWith(SoundInstrumentSuffix, System.StringComparison.OrdinalIgnoreCase)
                ? trimmed
                : $"{trimmed}{SoundInstrumentSuffix}";

        return $"{SoundInstrumentPrefix}{trimmed}{SoundInstrumentSuffix}";
    }
}
