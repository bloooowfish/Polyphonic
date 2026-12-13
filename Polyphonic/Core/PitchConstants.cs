namespace Polyphonic.Core;

/// <summary>
/// Musical pitch, guitar tuning, and FFXIV Performance protocol constants.
/// String array convention throughout Polyphonic is index 0..5 = String 6 (Low E) .. String 1 (High E).
/// </summary>
public static class PitchConstants
{
    public const int StringCount = 6;
    public const int MaxPageCount = 5;
    public const int SlotsPerPage = 6;

    /// <summary>Lowest playable FFXIV Performance note: C3 (MIDI 48).</summary>
    public const int MinMidi = 48;

    /// <summary>Highest playable FFXIV Performance note: C6 (MIDI 84).</summary>
    public const int MaxMidi = 84;

    /// <summary>Total chromatic notes in FFXIV Performance mode (C3..C6 inclusive).</summary>
    public const int NoteCount = 37;

    /// <summary>Full MIDI pitch table size (0..127).</summary>
    public const int MidiNoteCount = 128;

    /// <summary>Lowest note on a standard 88-key piano (A0).</summary>
    public const int ExtendedMinMidi = 21;

    /// <summary>Highest note on a standard 88-key piano (C8).</summary>
    public const int ExtendedMaxMidi = 108;

    /// <summary>Lowest signed wire note representing MIDI 0 relative to WireBase (-24).</summary>
    public const int ExtendedMinWire = -24;

    /// <summary>Highest signed wire note representing MIDI 127 relative to WireBase (103).</summary>
    public const int ExtendedMaxWire = 103;

    /// <summary>Base wire byte in PerfMgr outgoing/incoming IPC packets (24 = C3, 60 = C6).</summary>
    public const int WireBase = 24;

    /// <summary>Wire byte representing NoteOff in Performance IPC packets.</summary>
    public const byte WireNoteOff = 254;

    /// <summary>Wire byte representing Hold/Rest in Performance IPC packets.</summary>
    public const byte WireRest = 255;

    /// <summary>Extended keyboard mode base InputId (PERFORMANCE_MODE_EX_C3 = 596 .. C6 = 632).</summary>
    public const int InputIdExBase = 596;

    /// <summary>Minimum native Performance InputId (PERFORMANCE_MODE_OCTAVE_HIGHER = 568).</summary>
    public const int MinNativeInputId = 568;

    /// <summary>Maximum native Performance InputId (PERFORMANCE_MODE_EX_TONE4 = 639).</summary>
    public const int MaxNativeInputId = 639;

    /// <summary>Standard 6-string guitar tuning (EADGBE): S6=E2(40), S5=A2(45), S4=D3(50), S3=G3(55), S2=B3(59), S1=E4(64).</summary>
    public static readonly int[] StandardTuning = [40, 45, 50, 55, 59, 64];

    /// <summary>Drop D tuning (DADGBE).</summary>
    public static readonly int[] DropDTuning = [38, 45, 50, 55, 59, 64];

    /// <summary>DADGAD tuning.</summary>
    public static readonly int[] DadgadTuning = [38, 45, 50, 55, 57, 62];

    /// <summary>Open G tuning (DGDGBD).</summary>
    public static readonly int[] OpenGTuning = [38, 43, 50, 55, 59, 62];

    private static readonly string[] NoteNames =
    [
        "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"
    ];

    /// <summary>Converts a MIDI note [48..84] to FFXIV 0-based note offset [0..36].</summary>
    public static int MidiToOffset(int midi)
        => Math.Clamp(midi, MinMidi, MaxMidi) - MinMidi;

    /// <summary>Converts a MIDI note [48..84] to the PerfMgr wire byte [24..60].</summary>
    public static byte MidiToWire(int midi)
        => (byte)(MidiToOffset(midi) + WireBase);

    /// <summary>Converts any MIDI note [0..127] to a signed local wire note [-24..103] without folding.</summary>
    public static int MidiToExtendedWire(int midi)
        => Math.Clamp(midi, 0, MidiNoteCount - 1) - WireBase;

    /// <summary>Returns true if the given MIDI note number corresponds to a piano black key.</summary>
    public static bool IsBlackKeyMidi(int midi)
        => (((midi % 12) + 12) % 12) is 1 or 3 or 6 or 8 or 10;

    /// <summary>Converts an FFXIV 0-based note offset [0..36] to the PerfMgr wire byte [24..60].</summary>
    public static byte OffsetToWire(int offset)
        => (byte)(Math.Clamp(offset, 0, NoteCount - 1) + WireBase);

    /// <summary>Converts a MIDI note [48..84] to extended InputId [596..632].</summary>
    public static int MidiToInputId(int midi)
        => MidiToOffset(midi) + InputIdExBase;

    /// <summary>Formats a MIDI note number using sharp note names and scientific pitch octave (e.g., 48 -> "C3").</summary>
    public static string FormatNoteName(int midi)
    {
        var pc = ((midi % 12) + 12) % 12;
        var octave = (midi / 12) - 1;
        return $"{NoteNames[pc]}{octave}";
    }
}
