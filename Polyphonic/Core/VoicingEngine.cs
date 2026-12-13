namespace Polyphonic.Core;

/// <summary>
/// Deterministic 2-stage Capo-aware Guitar-to-FFXIV pitch voicing solver.
/// Guarantees every unmuted output note lies within [C3 (48), C6 (84)].
/// </summary>
public sealed class VoicingEngine
{
    public ResolvedChord Resolve(
        ChordSlot slot,
        int[]? tuning = null,
        int capo = 0,
        RegisterMode registerMode = RegisterMode.WrittenPlus12,
        OutOfRangePolicy oorPolicy = OutOfRangePolicy.FoldOctave,
        ChordQualityModifier modifiers = ChordQualityModifier.None,
        int hammerOnSemitones = 0,
        int hammerOnTargetStringIndex = 5)
    {
        ArgumentNullException.ThrowIfNull(slot);

        var activeTuning = tuning is { Length: PitchConstants.StringCount }
            ? tuning
            : PitchConstants.StandardTuning;

        var clampedCapo = Math.Clamp(capo, -12, 24);
        var clampedHammer = Math.Clamp(hammerOnSemitones, 0, 3);

        var workingFrets = new int[PitchConstants.StringCount];
        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            var f = i < slot.Frets.Length ? slot.Frets[i] : -1;
            workingFrets[i] = f < 0 ? -1 : Math.Clamp(f, 0, 24);
        }

        if (modifiers != ChordQualityModifier.None)
            ApplyQualityModifiers(workingFrets, activeTuning, modifiers);

        var hammerTarget = -1;
        if (clampedHammer > 0)
        {
            if (hammerOnTargetStringIndex is >= 0 and < PitchConstants.StringCount &&
                workingFrets[hammerOnTargetStringIndex] >= 0)
            {
                hammerTarget = hammerOnTargetStringIndex;
            }
            else
            {
                for (var i = PitchConstants.StringCount - 1; i >= 0; i--)
                {
                    if (workingFrets[i] >= 0)
                    {
                        hammerTarget = i;
                        break;
                    }
                }
            }

            if (hammerTarget >= 0)
                workingFrets[hammerTarget] = Math.Clamp(workingFrets[hammerTarget] + clampedHammer, 0, 24);
        }

        // Stage 1: Song-level base shift.
        var unlockedRange = registerMode == RegisterMode.TrueGuitarNatural || oorPolicy == OutOfRangePolicy.UnlockedLocal;
        var songShift = registerMode == RegisterMode.WrittenPlus12 ? 12 : 0;

        var rawMidis = new int[PitchConstants.StringCount];
        var minShifted = int.MaxValue;
        var maxShifted = int.MinValue;
        var hasSounding = false;

        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            if (workingFrets[i] < 0)
            {
                rawMidis[i] = -1;
                continue;
            }

            hasSounding = true;
            var raw = activeTuning[i] + workingFrets[i] + clampedCapo;
            rawMidis[i] = raw;

            var shifted = raw + songShift;
            if (shifted < minShifted) minShifted = shifted;
            if (shifted > maxShifted) maxShifted = shifted;
        }

        // Stage 2: Whole-chord barre drop when high shapes overflow C6 while keeping C3 floor intact.
        var effectiveShift = songShift;
        if (!unlockedRange && hasSounding && maxShifted > PitchConstants.MaxMidi && (minShifted - 12) >= PitchConstants.MinMidi)
            effectiveShift -= 12;

        var resolvedStrings = new ResolvedString[PitchConstants.StringCount];
        var hasFolded = false;

        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            var stringNumber = PitchConstants.StringCount - i;
            var fret = workingFrets[i];
            var isHammer = i == hammerTarget;

            if (fret < 0)
            {
                resolvedStrings[i] = new ResolvedString(
                    StringIndex: i,
                    StringNumber: stringNumber,
                    Fret: -1,
                    RawMidi: -1,
                    MappedMidi: -1,
                    FfxivOffset: -1,
                    WireNote: 0,
                    NoteName: "x",
                    IsMuted: true,
                    FoldDirection: 0,
                    IsHammerOn: false);
                continue;
            }

            var raw = rawMidis[i];
            var midi = raw + effectiveShift;
            var foldDir = 0;
            int offset;
            byte wire;

            if (unlockedRange)
            {
                midi = Math.Clamp(midi, 0, PitchConstants.MidiNoteCount - 1);
                offset = midi - PitchConstants.MinMidi;
                wire = PitchConstants.MidiToWire(GmInstrumentMapper.FoldMidiToFfxiv(midi));
            }
            else
            {
                if (midi < PitchConstants.MinMidi)
                {
                    if (oorPolicy == OutOfRangePolicy.MuteOOR)
                    {
                        resolvedStrings[i] = new ResolvedString(
                            StringIndex: i,
                            StringNumber: stringNumber,
                            Fret: fret,
                            RawMidi: raw,
                            MappedMidi: -1,
                            FfxivOffset: -1,
                            WireNote: 0,
                            NoteName: "x",
                            IsMuted: true,
                            FoldDirection: 0,
                            IsHammerOn: isHammer);
                        continue;
                    }

                    while (midi < PitchConstants.MinMidi)
                    {
                        midi += 12;
                        foldDir++;
                    }
                }
                else if (midi > PitchConstants.MaxMidi)
                {
                    if (oorPolicy == OutOfRangePolicy.MuteOOR)
                    {
                        resolvedStrings[i] = new ResolvedString(
                            StringIndex: i,
                            StringNumber: stringNumber,
                            Fret: fret,
                            RawMidi: raw,
                            MappedMidi: -1,
                            FfxivOffset: -1,
                            WireNote: 0,
                            NoteName: "x",
                            IsMuted: true,
                            FoldDirection: 0,
                            IsHammerOn: isHammer);
                        continue;
                    }

                    while (midi > PitchConstants.MaxMidi)
                    {
                        midi -= 12;
                        foldDir--;
                    }
                }

                if (foldDir != 0)
                    hasFolded = true;

                offset = PitchConstants.MidiToOffset(midi);
                wire = PitchConstants.MidiToWire(midi);
            }

            var name = PitchConstants.FormatNoteName(midi);

            resolvedStrings[i] = new ResolvedString(
                StringIndex: i,
                StringNumber: stringNumber,
                Fret: fret,
                RawMidi: raw,
                MappedMidi: midi,
                FfxivOffset: offset,
                WireNote: wire,
                NoteName: name,
                IsMuted: false,
                FoldDirection: foldDir,
                IsHammerOn: isHammer);
        }

        var label = BuildModifiedLabel(slot.Label, modifiers, clampedHammer);
        return new ResolvedChord(
            Label: label,
            EffectiveCapo: clampedCapo,
            EffectiveShift: effectiveShift,
            AppliedModifiers: modifiers,
            HammerOnSemitones: clampedHammer,
            Strings: resolvedStrings,
            HasFoldedStrings: hasFolded);
    }

    private static void ApplyQualityModifiers(int[] frets, int[] tuning, ChordQualityModifier modifiers)
    {
        var rootIdx = -1;
        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            if (frets[i] >= 0)
            {
                rootIdx = i;
                break;
            }
        }

        if (rootIdx < 0)
            return;

        var rootPitch = tuning[rootIdx] + frets[rootIdx];

        if (modifiers.HasFlag(ChordQualityModifier.Power5))
        {
            for (var i = rootIdx + 1; i < PitchConstants.StringCount; i++)
            {
                if (i == rootIdx + 1)
                {
                    var fifthFret = (rootPitch + 7) - tuning[i];
                    frets[i] = fifthFret is >= 0 and <= 24 ? fifthFret : -1;
                }
                else if (i == rootIdx + 2)
                {
                    var octaveFret = (rootPitch + 12) - tuning[i];
                    frets[i] = octaveFret is >= 0 and <= 24 ? octaveFret : -1;
                }
                else
                {
                    frets[i] = -1;
                }
            }

            return;
        }

        if (modifiers.HasFlag(ChordQualityModifier.Minor))
        {
            for (var i = rootIdx + 1; i < PitchConstants.StringCount; i++)
            {
                if (frets[i] < 0) continue;
                var iv = (((tuning[i] + frets[i]) - rootPitch) % 12 + 12) % 12;
                if (iv == 4 && frets[i] >= 1)
                    frets[i] -= 1;
            }
        }

        if (modifiers.HasFlag(ChordQualityModifier.Sus4))
        {
            for (var i = rootIdx + 1; i < PitchConstants.StringCount; i++)
            {
                if (frets[i] < 0) continue;
                var iv = (((tuning[i] + frets[i]) - rootPitch) % 12 + 12) % 12;
                if (iv == 4 && frets[i] < 24)
                    frets[i] += 1;
                else if (iv == 3 && frets[i] <= 22)
                    frets[i] += 2;
            }
        }

        if (modifiers.HasFlag(ChordQualityModifier.Dom7))
        {
            for (var i = PitchConstants.StringCount - 1; i > rootIdx; i--)
            {
                if (frets[i] < 0) continue;
                var iv = (((tuning[i] + frets[i]) - rootPitch) % 12 + 12) % 12;
                if (iv == 0 && frets[i] >= 2)
                {
                    frets[i] -= 2;
                    break;
                }
            }
        }
        else if (modifiers.HasFlag(ChordQualityModifier.Maj7))
        {
            for (var i = PitchConstants.StringCount - 1; i > rootIdx; i--)
            {
                if (frets[i] < 0) continue;
                var iv = (((tuning[i] + frets[i]) - rootPitch) % 12 + 12) % 12;
                if (iv == 0 && frets[i] >= 1)
                {
                    frets[i] -= 1;
                    break;
                }
            }
        }

        if (modifiers.HasFlag(ChordQualityModifier.Add9))
        {
            for (var i = PitchConstants.StringCount - 1; i > rootIdx; i--)
            {
                if (frets[i] < 0) continue;
                var iv = (((tuning[i] + frets[i]) - rootPitch) % 12 + 12) % 12;
                if (iv == 0 && frets[i] <= 22)
                {
                    frets[i] += 2;
                    break;
                }
            }
        }
    }

    private static string BuildModifiedLabel(string baseLabel, ChordQualityModifier modifiers, int hammerOnSemitones)
    {
        var label = baseLabel;
        if (modifiers.HasFlag(ChordQualityModifier.Power5))
            label += "+5";
        else
        {
            if (modifiers.HasFlag(ChordQualityModifier.Minor)) label += "m";
            if (modifiers.HasFlag(ChordQualityModifier.Sus4)) label += "sus4";
            if (modifiers.HasFlag(ChordQualityModifier.Dom7)) label += "7";
            if (modifiers.HasFlag(ChordQualityModifier.Maj7)) label += "maj7";
            if (modifiers.HasFlag(ChordQualityModifier.Add9)) label += "add9";
        }

        if (hammerOnSemitones > 0)
            label += $" [+{hammerOnSemitones}]";

        return label;
    }
}
