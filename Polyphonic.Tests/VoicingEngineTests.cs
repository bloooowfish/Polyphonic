using Polyphonic.Core;

namespace Polyphonic.Tests;

public class VoicingEngineTests
{
    private readonly VoicingEngine engine = new();

    private static ChordSlot MakeSlot(string label, params int[] frets) => new()
    {
        Roman = "I",
        Label = label,
        Frets = frets,
        StrumMask = "111111",
    };

    [Theory]
    [InlineData("Em7", new[] { 0, 2, 2, 0, 3, 3 }, new[] { 52, 59, 64, 67, 74, 79 }, new[] { 4, 11, 16, 19, 26, 31 }, 12)]
    [InlineData("Cadd9", new[] { -1, 3, 2, 0, 3, 3 }, new[] { -1, 60, 64, 67, 74, 79 }, new[] { -1, 12, 16, 19, 26, 31 }, 12)]
    [InlineData("D", new[] { -1, -1, 0, 2, 3, 2 }, new[] { -1, -1, 62, 69, 74, 78 }, new[] { -1, -1, 14, 21, 26, 30 }, 12)]
    [InlineData("G", new[] { 3, 2, 0, 0, 3, 3 }, new[] { 55, 59, 62, 67, 74, 79 }, new[] { 7, 11, 14, 19, 26, 31 }, 12)]
    [InlineData("Am", new[] { -1, 0, 2, 2, 1, 0 }, new[] { -1, 57, 64, 69, 72, 76 }, new[] { -1, 9, 16, 21, 24, 28 }, 12)]
    [InlineData("F (barre)", new[] { 1, 3, 3, 2, 1, 1 }, new[] { 53, 60, 65, 69, 72, 77 }, new[] { 5, 12, 17, 21, 24, 29 }, 12)]
    [InlineData("Bm (barre)", new[] { -1, 2, 4, 4, 3, 2 }, new[] { -1, 59, 66, 71, 74, 78 }, new[] { -1, 11, 18, 23, 26, 30 }, 12)]
    [InlineData("D (barre @10)", new[] { 10, 12, 12, 11, 10, 10 }, new[] { 50, 57, 62, 66, 69, 74 }, new[] { 2, 9, 14, 18, 21, 26 }, 0)]
    [InlineData("E5 (power)", new[] { 0, 2, 2, -1, -1, -1 }, new[] { 52, 59, 64, -1, -1, -1 }, new[] { 4, 11, 16, -1, -1, -1 }, 12)]
    public void TableA_Capo0_WrittenPlus12_MatchesExpectedVoicings(
        string name,
        int[] frets,
        int[] expectedMidi,
        int[] expectedOffsets,
        int expectedShift)
    {
        var resolved = engine.Resolve(MakeSlot(name, frets), PitchConstants.StandardTuning, capo: 0, RegisterMode.WrittenPlus12, OutOfRangePolicy.FoldOctave);

        Assert.Equal(expectedShift, resolved.EffectiveShift);
        Assert.False(resolved.HasFoldedStrings);
        Assert.Equal(expectedMidi, resolved.Strings.Select(s => s.MappedMidi).ToArray());
        Assert.Equal(expectedOffsets, resolved.Strings.Select(s => s.FfxivOffset).ToArray());
    }

    [Theory]
    [InlineData("Em7", new[] { 0, 2, 2, 0, 3, 3 }, new[] { 53, 60, 65, 68, 75, 80 }, new[] { 5, 12, 17, 20, 27, 32 })]
    [InlineData("Cadd9", new[] { -1, 3, 2, 0, 3, 3 }, new[] { -1, 61, 65, 68, 75, 80 }, new[] { -1, 13, 17, 20, 27, 32 })]
    [InlineData("D", new[] { -1, -1, 0, 2, 3, 2 }, new[] { -1, -1, 63, 70, 75, 79 }, new[] { -1, -1, 15, 22, 27, 31 })]
    [InlineData("G", new[] { 3, 2, 0, 0, 3, 3 }, new[] { 56, 60, 63, 68, 75, 80 }, new[] { 8, 12, 15, 20, 27, 32 })]
    [InlineData("Am", new[] { -1, 0, 2, 2, 1, 0 }, new[] { -1, 58, 65, 70, 73, 77 }, new[] { -1, 10, 17, 22, 25, 29 })]
    [InlineData("F (barre)", new[] { 1, 3, 3, 2, 1, 1 }, new[] { 54, 61, 66, 70, 73, 78 }, new[] { 6, 13, 18, 22, 25, 30 })]
    public void TableB_Capo1_WrittenPlus12_MatchesExpectedVoicings(
        string name,
        int[] frets,
        int[] expectedMidi,
        int[] expectedOffsets)
    {
        var resolved = engine.Resolve(MakeSlot(name, frets), PitchConstants.StandardTuning, capo: 1, RegisterMode.WrittenPlus12, OutOfRangePolicy.FoldOctave);

        Assert.Equal(12, resolved.EffectiveShift);
        Assert.Equal(expectedMidi, resolved.Strings.Select(s => s.MappedMidi).ToArray());
        Assert.Equal(expectedOffsets, resolved.Strings.Select(s => s.FfxivOffset).ToArray());
    }

    [Theory]
    [InlineData("Em7", new[] { 0, 2, 2, 0, 3, 3 }, new[] { 59, 54, 59, 62, 69, 74 }, new[] { 11, 6, 11, 14, 21, 26 }, true, 1)]
    [InlineData("Cadd9", new[] { -1, 3, 2, 0, 3, 3 }, new[] { -1, 55, 59, 62, 69, 74 }, new[] { -1, 7, 11, 14, 21, 26 }, false, 0)]
    [InlineData("D", new[] { -1, -1, 0, 2, 3, 2 }, new[] { -1, -1, 57, 64, 69, 73 }, new[] { -1, -1, 9, 16, 21, 25 }, false, 0)]
    [InlineData("G", new[] { 3, 2, 0, 0, 3, 3 }, new[] { 50, 54, 57, 62, 69, 74 }, new[] { 2, 6, 9, 14, 21, 26 }, false, 0)]
    [InlineData("Am", new[] { -1, 0, 2, 2, 1, 0 }, new[] { -1, 52, 59, 64, 67, 71 }, new[] { -1, 4, 11, 16, 19, 23 }, false, 0)]
    [InlineData("F (barre)", new[] { 1, 3, 3, 2, 1, 1 }, new[] { 48, 55, 60, 64, 67, 72 }, new[] { 0, 7, 12, 16, 19, 24 }, false, 0)]
    public void TableC_Capo7_SongConsistentLow_FoldOctave_MatchesExpectedVoicings(
        string name,
        int[] frets,
        int[] expectedMidi,
        int[] expectedOffsets,
        bool expectedFolded,
        int expectedS6FoldDir)
    {
        var resolved = engine.Resolve(MakeSlot(name, frets), PitchConstants.StandardTuning, capo: 7, RegisterMode.SongConsistentLow, OutOfRangePolicy.FoldOctave);

        Assert.Equal(0, resolved.EffectiveShift);
        Assert.Equal(expectedFolded, resolved.HasFoldedStrings);
        Assert.Equal(expectedS6FoldDir, resolved.Strings[0].FoldDirection);
        Assert.Equal(expectedMidi, resolved.Strings.Select(s => s.MappedMidi).ToArray());
        Assert.Equal(expectedOffsets, resolved.Strings.Select(s => s.FfxivOffset).ToArray());
    }

    [Fact]
    public void MuteOOR_MutesSubC3BassStringOnCapo7Em7()
    {
        var em7 = MakeSlot("Em7", 0, 2, 2, 0, 3, 3);
        var resolved = engine.Resolve(em7, PitchConstants.StandardTuning, capo: 7, RegisterMode.SongConsistentLow, OutOfRangePolicy.MuteOOR);

        Assert.True(resolved.Strings[0].IsMuted);
        Assert.Equal("x", resolved.Strings[0].NoteName);
        Assert.False(resolved.HasFoldedStrings);
        Assert.Equal(54, resolved.Strings[1].MappedMidi);
    }

    [Fact]
    public void ExhaustiveCombinations_AllUnmutedNotesStayWithinFfxivRange()
    {
        var chords = new[]
        {
            MakeSlot("Em7", 0, 2, 2, 0, 3, 3),
            MakeSlot("Cadd9", -1, 3, 2, 0, 3, 3),
            MakeSlot("D", -1, -1, 0, 2, 3, 2),
            MakeSlot("G", 3, 2, 0, 0, 3, 3),
            MakeSlot("Am", -1, 0, 2, 2, 1, 0),
            MakeSlot("F", 1, 3, 3, 2, 1, 1),
            MakeSlot("Bm", -1, 2, 4, 4, 3, 2),
            MakeSlot("D10", 10, 12, 12, 11, 10, 10),
            MakeSlot("E5", 0, 2, 2, -1, -1, -1),
            MakeSlot("C", -1, 3, 2, 0, 1, 0),
            MakeSlot("E", 0, 2, 2, 1, 0, 0),
            MakeSlot("A", -1, 0, 2, 2, 2, 0),
        };

        var registerModes = new[] { RegisterMode.WrittenPlus12, RegisterMode.SongConsistentLow };
        var policies = new[] { OutOfRangePolicy.FoldOctave, OutOfRangePolicy.MuteOOR };
        var count = 0;

        foreach (var chord in chords)
        {
            for (var capo = -5; capo <= 12; capo++)
            {
                for (var hammer = 0; hammer <= 3; hammer++)
                {
                    foreach (var reg in registerModes)
                    {
                        foreach (var policy in policies)
                        {
                            var resolved = engine.Resolve(chord, PitchConstants.StandardTuning, capo, reg, policy, ChordQualityModifier.None, hammer);
                            count++;

                            foreach (var str in resolved.Strings)
                            {
                                if (str.IsMuted)
                                {
                                    Assert.Equal(-1, str.MappedMidi);
                                    Assert.Equal(-1, str.FfxivOffset);
                                    Assert.Equal(0, str.WireNote);
                                    continue;
                                }

                                Assert.InRange(str.MappedMidi, PitchConstants.MinMidi, PitchConstants.MaxMidi);
                                Assert.InRange(str.FfxivOffset, 0, PitchConstants.NoteCount - 1);
                                Assert.InRange(str.WireNote, PitchConstants.WireBase, PitchConstants.WireBase + PitchConstants.NoteCount - 1);
                                Assert.Equal(PitchConstants.MidiToWire(str.MappedMidi), str.WireNote);
                                Assert.False(string.IsNullOrWhiteSpace(str.NoteName));
                            }
                        }
                    }
                }
            }
        }

        // 12 * 18 * 4 * 2 * 2 = 3,456 combinations verified
        Assert.Equal(3456, count);
    }

    [Fact]
    public void QualityModifiers_And_HammerOn_ModifyExpectedStrings()
    {
        var eMajor = MakeSlot("E", 0, 2, 2, 1, 0, 0);

        var eMinor = engine.Resolve(eMajor, modifiers: ChordQualityModifier.Minor);
        Assert.Equal(0, eMinor.Strings[3].Fret); // G# (fret 1) lowered to G (fret 0)
        Assert.Equal("Em", eMinor.Label);

        var ePower = engine.Resolve(eMajor, modifiers: ChordQualityModifier.Power5);
        Assert.False(ePower.Strings[0].IsMuted);
        Assert.False(ePower.Strings[1].IsMuted);
        Assert.False(ePower.Strings[2].IsMuted);
        Assert.True(ePower.Strings[3].IsMuted);
        Assert.True(ePower.Strings[4].IsMuted);
        Assert.True(ePower.Strings[5].IsMuted);

        var dChord = MakeSlot("D", -1, -1, 0, 2, 3, 2);
        var dSus4 = engine.Resolve(dChord, modifiers: ChordQualityModifier.Sus4);
        Assert.Equal(3, dSus4.Strings[5].Fret); // F# (fret 2) -> G (fret 3)

        var dHammer = engine.Resolve(dChord, hammerOnSemitones: 2);
        Assert.True(dHammer.Strings[5].IsHammerOn);
        Assert.Equal(4, dHammer.Strings[5].Fret);
    }

    [Fact]
    public void TrueGuitarNatural_ResolvesPhysicalE2ToE4WithoutOctaveShiftOrFolding()
    {
        var em7 = MakeSlot("Em7", 0, 2, 2, 0, 3, 3);
        var resolved = engine.Resolve(
            em7,
            PitchConstants.StandardTuning,
            capo: 0,
            RegisterMode.TrueGuitarNatural,
            OutOfRangePolicy.FoldOctave);

        Assert.Equal(0, resolved.EffectiveShift);
        Assert.False(resolved.HasFoldedStrings);
        Assert.Equal([40, 47, 52, 55, 62, 67], resolved.Strings.Select(s => s.MappedMidi).ToArray());
        Assert.All(resolved.Strings, static s =>
        {
            Assert.False(s.IsMuted);
            Assert.Equal(0, s.FoldDirection);
            Assert.InRange(s.WireNote, PitchConstants.WireBase, PitchConstants.WireBase + PitchConstants.NoteCount - 1);
        });
    }

    [Fact]
    public void UnlockedLocalPolicy_AllowsLowCapoAndHighFretsWithoutFolding()
    {
        var em7 = MakeSlot("Em7", 0, 2, 2, 0, 3, 3);
        var low = engine.Resolve(em7, PitchConstants.StandardTuning, capo: -7, RegisterMode.SongConsistentLow, OutOfRangePolicy.UnlockedLocal);
        Assert.False(low.HasFoldedStrings);
        Assert.Equal([33, 40, 45, 48, 55, 60], low.Strings.Select(s => s.MappedMidi).ToArray());

        var high = engine.Resolve(MakeSlot("High20", 20, 22, 22, 21, 20, 20), PitchConstants.StandardTuning, capo: 5, RegisterMode.WrittenPlus12, OutOfRangePolicy.UnlockedLocal);
        Assert.Equal(12, high.EffectiveShift);
        Assert.False(high.HasFoldedStrings);
        Assert.Equal([77, 84, 89, 93, 96, 101], high.Strings.Select(s => s.MappedMidi).ToArray());
        Assert.All(high.Strings, static s =>
        {
            Assert.Equal(0, s.FoldDirection);
            Assert.InRange(s.WireNote, PitchConstants.WireBase, PitchConstants.WireBase + PitchConstants.NoteCount - 1);
        });
    }
}
