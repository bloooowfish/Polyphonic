namespace Polyphonic.Core;

[Flags]
public enum ChordQualityModifier
{
    None = 0,
    Minor = 1 << 0,
    Dom7 = 1 << 1,
    Maj7 = 1 << 2,
    Sus4 = 1 << 3,
    Add9 = 1 << 4,
    Power5 = 1 << 5,
}

public enum RegisterMode
{
    WrittenPlus12 = 0,
    SongConsistentLow = 1,
    TrueGuitarNatural = 2,
}

public enum OutOfRangePolicy
{
    FoldOctave = 0,
    MuteOOR = 1,
    UnlockedLocal = 2,
}

public enum KeyboardSpan
{
    Keys37 = 0,
    Keys61 = 1,
    Keys88 = 2,
}

public enum DispatchMode
{
    /// <summary>Mode A: 100% native PerfMgr network + local audio (>= 50 ms strum pacing).</summary>
    VanillaNetwork = 0,

    /// <summary>Mode B: 6-voice local SoundManager.PlaySound polyphony + >= 50 ms native network pacing.</summary>
    LocalPolyphonicHybrid = 1,
}

public enum PlayMode
{
    Fret = 0,
    Keyboard = 1,
}

public enum SustainMode
{
    /// <summary>Option A: Strings hold while pressed (plucks) and strums let ring until next strum/damp/chord change (up to MaxSustainMs).</summary>
    LetRing = 0,

    /// <summary>Option B: Vanilla keyboard hold semantics — both plucks and strums sustain only while held, damping immediately on release.</summary>
    HoldToSustain = 1,

    /// <summary>Option C: Fixed AutoReleaseGateMs cutoff for every note.</summary>
    FixedGate = 2,
}

public enum StrumDirection
{
    Down = 0,
    Up = 1,
}

public enum LocalAudioBackend
{
    CustomScdMixer = 0,
    NativeSoundManager = 1,
}

public enum UiLanguage
{
    Auto = 0,
    English = 1,
    Korean = 2,
    Japanese = 3,
}

public enum UiAccentPreset
{
    Rose = 0,
    Blue = 1,
    Mint = 2,
    Violet = 3,
    Amber = 4,
}

public enum ChordTransitionMode
{
    Seamless = 0,
    SoftCrossfade = 1,
    ImmediateDamp = 2,
}
