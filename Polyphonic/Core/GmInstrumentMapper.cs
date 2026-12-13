namespace Polyphonic.Core;

/// <summary>
/// Maps General MIDI (GM) program numbers and Channel 10 percussion notes to FFXIV Perform EXD RowIds (1..28),
/// and folds MIDI pitches cleanly into FFXIV's 37-note C3..C6 (48..84) range.
/// </summary>
public static class GmInstrumentMapper
{
    public static uint MapProgramToPerformRowId(int gmProgram, bool isPercussion)
    {
        if (isPercussion)
            return 10; // Timpani / default percussion

        return gmProgram switch
        {
            >= 0 and <= 7 => 2,      // Piano
            >= 8 and <= 15 => 1,     // Chromatic percussion -> Harp
            >= 16 and <= 23 => 2,    // Organ -> Piano
            24 or 25 => 3,           // Acoustic Guitar -> Lute (026steelguitar)
            26 or 27 => 25,          // Electric Jazz/Clean -> Electric Guitar: Clean
            28 => 26,                // Muted Guitar -> Electric Guitar: Muted
            >= 29 and <= 31 => 24,   // Overdrive/Distortion -> Electric Guitar: Overdriven
            >= 32 and <= 39 => 23,   // Bass -> Double Bass
            40 => 20,                // Violin
            41 => 21,                // Viola
            42 => 22,                // Cello
            43 => 23,                // Contrabass -> Double Bass
            44 or (>= 48 and <= 55) => 20, // Tremolo/Ensemble Strings -> Violin
            45 => 4,                 // Pizzicato -> Fiddle (046pizzicato)
            46 => 1,                 // Orchestral Harp -> Harp
            47 => 10,                // Timpani
            56 => 15,                // Trumpet
            57 => 16,                // Trombone
            58 => 17,                // Tuba
            59 => 15,                // Muted Trumpet -> Trumpet
            >= 60 and <= 63 => 18,   // French Horn / Brass -> Horn
            >= 64 and <= 67 => 19,   // Saxophone -> Saxophone
            >= 68 and <= 70 => 6,    // Oboe / Bassoon -> Oboe
            71 => 7,                 // Clarinet
            72 => 8,                 // Piccolo -> Fife
            73 or 74 => 5,           // Flute / Recorder -> Flute
            >= 75 and <= 79 => 9,    // Pan Flute / Shakuhachi / Whistle -> Panpipes
            80 or 81 => 24,          // Synth Lead -> Overdriven Guitar
            _ => 2,                  // Fallback -> Piano
        };
    }

    public static uint MapPercussionNoteToPerformRowId(int gmNote) => gmNote switch
    {
        35 or 36 => 12, // Bass Drum
        38 or 40 => 13, // Snare Drum
        42 or 44 or 46 or 49 or 51 or 52 or 55 or 57 or 59 => 14, // Cymbal / Hi-Hat
        41 or 43 or 45 or 47 or 48 or 50 or (>= 60 and <= 64) => 11, // Bongo / Toms / Conga
        _ => 10, // Timpani
    };

    /// <summary>
    /// Returns the MIDI pitch matching each FFXIV percussion .scd sample bank's native root note
    /// (verified from sqpack: Cymbal root = wire 48 = MIDI 72; Snare zone 1 root = wire 43 = MIDI 67).
    /// </summary>
    public static int GetPercussionCenterMidi(uint performRowId) => performRowId switch
    {
        14 => 72, // Cymbal (100cymbal root = C5 / wire 48)
        13 => 67, // Snare Drum (099snare zone 1 root = G4 / wire 43)
        _ => 60,  // Timpani / Bongo / Bass Drum (root = C4 / wire 36)
    };

    public static int FoldMidiToFfxiv(int midi, int octaveShift = 0)
    {
        var shifted = midi + (Math.Clamp(octaveShift, -3, 3) * 12);
        while (shifted < PitchConstants.MinMidi)
            shifted += 12;
        while (shifted > PitchConstants.MaxMidi)
            shifted -= 12;
        return Math.Clamp(shifted, PitchConstants.MinMidi, PitchConstants.MaxMidi);
    }
}
