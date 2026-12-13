using System.Buffers.Binary;
using System.Text;
using Polyphonic.Core;

namespace Polyphonic.Tests;

public class MidiParserAndSequencerTests
{
    [Fact]
    public void KeyboardKeyMap_Has37UniqueKeysMatchingExpectedBlackKeyPattern()
    {
        Assert.Equal(PitchConstants.NoteCount, KeyboardKeyMap.Keys.Length);

        var unique = new HashSet<Dalamud.Game.ClientState.Keys.VirtualKey>();
        for (var i = 0; i < KeyboardKeyMap.Keys.Length; i++)
        {
            Assert.True(unique.Add(KeyboardKeyMap.Keys[i]));
            Assert.True(KeyboardKeyMap.TryGetOffset(KeyboardKeyMap.Keys[i], out var offset));
            Assert.Equal(i, offset);
            Assert.False(string.IsNullOrEmpty(KeyboardKeyMap.GetShortLabel(i)));
        }

        // C3=white, C#3=black, D3=white, E3=white, F3=white, C6=white
        Assert.False(KeyboardKeyMap.IsBlackKey(0));
        Assert.True(KeyboardKeyMap.IsBlackKey(1));
        Assert.False(KeyboardKeyMap.IsBlackKey(4));
        Assert.False(KeyboardKeyMap.IsBlackKey(5));
        Assert.False(KeyboardKeyMap.IsBlackKey(36));
    }

    [Fact]
    public void GmInstrumentMapper_MapsExpectedInstrumentsAndFoldsOutOfRangeNotes()
    {
        Assert.Equal(2u, GmInstrumentMapper.MapProgramToPerformRowId(0, false));   // Piano
        Assert.Equal(3u, GmInstrumentMapper.MapProgramToPerformRowId(24, false));  // Acoustic Guitar -> Lute
        Assert.Equal(24u, GmInstrumentMapper.MapProgramToPerformRowId(30, false)); // Distortion -> Overdriven
        Assert.Equal(20u, GmInstrumentMapper.MapProgramToPerformRowId(40, false)); // Violin
        Assert.Equal(10u, GmInstrumentMapper.MapProgramToPerformRowId(0, true));   // Percussion
        Assert.Equal(12u, GmInstrumentMapper.MapPercussionNoteToPerformRowId(36)); // Bass drum

        for (var m = 0; m <= 127; m++)
        {
            var folded = GmInstrumentMapper.FoldMidiToFfxiv(m);
            Assert.InRange(folded, PitchConstants.MinMidi, PitchConstants.MaxMidi);
        }
    }

    [Fact]
    public void MidiParser_ParsesFormat1MultiTrackTempoAndSimultaneousChords()
    {
        var smf = BuildSampleFormat1Midi();
        var song = MidiParser.Parse(smf, "Test Song");

        Assert.Equal(1, song.Format);
        Assert.Equal(480, song.TicksPerQuarterNote);
        Assert.Equal(3, song.Tracks.Count);

        // Track 0: Piano with 3-note simultaneous chord (C4, E4, G4)
        Assert.Equal("Piano Lead", song.Tracks[0].Name);
        Assert.Equal(2u, song.Tracks[0].DefaultPerformRowId);
        Assert.Equal(3, song.Tracks[0].NoteCount);

        // Track 1: Overdriven Guitar (GM 30 -> Perform #24)
        Assert.Equal("Overdrive Guitar", song.Tracks[1].Name);
        Assert.Equal(24u, song.Tracks[1].DefaultPerformRowId);

        // Track 2: Channel 10 Percussion
        Assert.True(song.Tracks[2].IsPercussion);

        // 480 ticks at 120 BPM (500_000 us/quarter) = 500 ms; second beat 480 ticks at 60 BPM (1_000_000 us/quarter) = +1000 ms
        var pianoNotes = song.Notes.Where(n => n.TrackIndex == 0).ToList();
        Assert.All(pianoNotes, n =>
        {
            Assert.Equal(0.0, n.StartMs, 0.01);
            Assert.Equal(500.0, n.EndMs, 0.01);
        });

        var guitarNote = song.Notes.Single(n => n.TrackIndex == 1);
        Assert.Equal(500.0, guitarNote.StartMs, 0.01);
        Assert.Equal(1500.0, guitarNote.EndMs, 0.01);
    }

    [Fact]
    public void MidiSequencer_EmitsHeterogeneousMultiInstrumentVoices_And_ZeroStuckNotesOnStop()
    {
        var song = MidiParser.Parse(BuildSampleFormat1Midi(), "Band Test");
        var seq = new MidiSequencer();
        seq.LoadSong(song);
        seq.Play();

        // Tick 100 ms: 3 simultaneous Piano notes + 1 Percussion note must all trigger together across distinct PerformRowIds.
        var cmds1 = seq.Tick(100.0);
        var noteOns1 = cmds1.Where(c => c.IsNoteOn).ToList();
        Assert.Equal(4, noteOns1.Count);
        Assert.Equal(3, noteOns1.Count(c => c.PerformRowId == 2));
        Assert.Single(noteOns1, c => c.PerformRowId == 12); // Kick drum 36 -> Bass Drum #12
        Assert.Equal(3, noteOns1.Count(c => c.SendToNetwork)); // Track 0 is default main net track
        Assert.Equal(0, noteOns1.Count(c => c.TrackIndex == 2 && c.SendToNetwork));

        // Stop mid-playback must emit NoteOff for all 4 active voices.
        var stopCmds = seq.Stop();
        Assert.Equal(4, stopCmds.Count(c => !c.IsNoteOn));
        Assert.False(seq.IsPlaying);

        // Solo track 1 (Overdrive Guitar) and advance across tempo boundary.
        seq.Tracks[1].Solo = true;
        seq.Play();
        var atStart = seq.Tick(100.0);
        Assert.Empty(atStart); // Track 0 & 2 suppressed by Track 1 Solo

        var atGuitar = seq.Tick(450.0); // 550 ms total -> Track 1 starts at 500 ms
        Assert.Single(atGuitar, c => c.IsNoteOn && c.TrackIndex == 1 && c.PerformRowId == 24);
    }

    [Fact]
    public void MidiParser_SustainPedalCC64_ExtendsNotesUntilPedalRelease()
    {
        var ms = new MemoryStream();
        WriteChunk(ms, "MThd", buf => { WriteU16(buf, 1); WriteU16(buf, 1); WriteU16(buf, 480); });
        WriteChunk(ms, "MTrk", buf =>
        {
            WriteMetaText(buf, 0, 0x03, "Piano Pedal");
            WriteVlq(buf, 0); buf.Write([0xB0, 64, 127]);   // CC 64 Pedal Down at tick 0
            WriteVlq(buf, 0); buf.Write([0x90, 60, 100]);   // C4 On at tick 0
            WriteVlq(buf, 120); buf.Write([0x80, 60, 0]);   // C4 Key Off at tick 120 (held by pedal!)
            WriteVlq(buf, 840); buf.Write([0xB0, 64, 0]);   // CC 64 Pedal Up at tick 960 (1000 ms @ 120 BPM)
            WriteVlq(buf, 0); buf.Write([0xFF, 0x2F, 0x00]);
        });

        var song = MidiParser.Parse(ms.ToArray(), "Pedal Test");
        var note = Assert.Single(song.Notes);
        Assert.Equal(0.0, note.StartMs, 0.01);
        Assert.Equal(1000.0, note.EndMs, 0.01);
    }

    [Fact]
    public void MidiParser_Format0MultiChannel_SplitsIntoSeparateTracksWithGmInstruments()
    {
        var ms = new MemoryStream();
        WriteChunk(ms, "MThd", buf => { WriteU16(buf, 0); WriteU16(buf, 1); WriteU16(buf, 480); });
        WriteChunk(ms, "MTrk", buf =>
        {
            WriteVlq(buf, 0); buf.Write([0xC0, 0]);         // Ch 0: Acoustic Grand Piano -> #2
            WriteVlq(buf, 0); buf.Write([0xC1, 30]);        // Ch 1: Distortion Guitar -> #24
            WriteVlq(buf, 0); buf.Write([0x90, 60, 100]);   // Ch 0 Note On
            WriteVlq(buf, 0); buf.Write([0x91, 52, 100]);   // Ch 1 Note On
            WriteVlq(buf, 0); buf.Write([0x99, 49, 110]);   // Ch 9 Percussion (Crash Cymbal)
            WriteVlq(buf, 480); buf.Write([0x80, 60, 0]);
            WriteVlq(buf, 0); buf.Write([0x81, 52, 0]);
            WriteVlq(buf, 0); buf.Write([0x89, 49, 0]);
            WriteVlq(buf, 0); buf.Write([0xFF, 0x2F, 0x00]);
        });

        var song = MidiParser.Parse(ms.ToArray(), "Format0 Test");
        Assert.Equal(3, song.Tracks.Count);
        Assert.Equal(2u, song.Tracks[0].DefaultPerformRowId);
        Assert.Equal(24u, song.Tracks[1].DefaultPerformRowId);
        Assert.True(song.Tracks[2].IsPercussion);
        Assert.Equal(3, song.Notes.Count);
    }

    [Fact]
    public void GmInstrumentMapper_PercussionCenterMidi_MatchesNativeRootPitches()
    {
        Assert.Equal(72, GmInstrumentMapper.GetPercussionCenterMidi(14)); // Cymbal -> C5 (wire 48)
        Assert.Equal(67, GmInstrumentMapper.GetPercussionCenterMidi(13)); // Snare -> G4 (wire 43)
        Assert.Equal(60, GmInstrumentMapper.GetPercussionCenterMidi(12)); // Bass Drum -> C4 (wire 36)
        Assert.Equal(60, GmInstrumentMapper.GetPercussionCenterMidi(10)); // Timpani -> C4 (wire 36)
    }

    [Fact]
    public void MidiParser_LongNote_PreservesDurationUpTo60Seconds()
    {
        var ms = new MemoryStream();
        WriteChunk(ms, "MThd", buf => { WriteU16(buf, 1); WriteU16(buf, 1); WriteU16(buf, 480); });
        WriteChunk(ms, "MTrk", buf =>
        {
            WriteVlq(buf, 0); buf.Write([0x90, 60, 100]);   // C4 On at tick 0
            WriteVlq(buf, 14400); buf.Write([0x80, 60, 0]); // 30 beats @ 120 BPM = 15,000 ms
            WriteVlq(buf, 0); buf.Write([0xFF, 0x2F, 0x00]);
        });

        var song = MidiParser.Parse(ms.ToArray(), "Long Pad");
        var note = Assert.Single(song.Notes);
        Assert.Equal(15000.0, note.EndMs, 0.01);
    }

    [Fact]
    public void MidiSequencer_UnlockExtendedRange_PreservesFullBassAndTreblePitches()
    {
        var ms = new MemoryStream();
        WriteChunk(ms, "MThd", buf => { WriteU16(buf, 1); WriteU16(buf, 1); WriteU16(buf, 480); });
        WriteChunk(ms, "MTrk", buf =>
        {
            WriteVlq(buf, 0); buf.Write([0x90, 28, 100]);   // E1 (MIDI 28 -> wire 4)
            WriteVlq(buf, 0); buf.Write([0x90, 96, 100]);   // C7 (MIDI 96 -> wire 72)
            WriteVlq(buf, 480); buf.Write([0x80, 28, 0]);
            WriteVlq(buf, 0); buf.Write([0x80, 96, 0]);
            WriteVlq(buf, 0); buf.Write([0xFF, 0x2F, 0x00]);
        });

        var song = MidiParser.Parse(ms.ToArray(), "Wide Range");
        var seq = new MidiSequencer { UnlockExtendedRange = true };
        seq.LoadSong(song);
        seq.Play();

        var unlocked = seq.Tick(100.0).Where(c => c.IsNoteOn).ToList();
        Assert.Contains(unlocked, c => c.MappedMidi == 28 && c.WireNote == 4);
        Assert.Contains(unlocked, c => c.MappedMidi == 96 && c.WireNote == 72);

        seq.Stop();
        seq.UnlockExtendedRange = false;
        seq.Play();
        var folded = seq.Tick(100.0).Where(c => c.IsNoteOn).ToList();
        Assert.All(folded, c =>
        {
            Assert.InRange(c.MappedMidi, PitchConstants.MinMidi, PitchConstants.MaxMidi);
            Assert.InRange(c.WireNote, PitchConstants.WireBase, PitchConstants.WireBase + PitchConstants.NoteCount - 1);
        });
    }

    [Fact]
    public void PerformanceRuntimeState_TracksFull128MidiKeys()
    {
        var state = new PerformanceRuntimeState();
        state.SetUserPianoKey(21, true);   // A0
        state.SetUserPianoKey(108, true);  // C8
        state.IncrementMidiPianoKey(28, 3);
        state.IncrementMidiPianoKey(96, 5);

        Assert.True(state.IsUserPianoKeyActive(21));
        Assert.True(state.IsUserPianoKeyActive(108));
        Assert.Equal(1, state.GetMidiPianoKeyCount(28));
        Assert.Equal(3, state.GetLastMidiPianoKeyTrack(28));
        Assert.Equal(1, state.GetMidiPianoKeyCount(96));
        Assert.Equal(5, state.GetLastMidiPianoKeyTrack(96));

        state.DecrementMidiPianoKey(28);
        Assert.Equal(0, state.GetMidiPianoKeyCount(28));

        state.ClearUserPianoKeys();
        Assert.False(state.IsUserPianoKeyActive(21));
        Assert.Equal(1, state.GetMidiPianoKeyCount(96));
    }

    private static byte[] BuildSampleFormat1Midi()
    {
        var ms = new MemoryStream();

        // MThd: format=1, tracks=4 (tempo track + 3 instrument tracks), tpqn=480
        WriteChunk(ms, "MThd", buf =>
        {
            WriteU16(buf, 1);
            WriteU16(buf, 4);
            WriteU16(buf, 480);
        });

        // Track 0 (Tempo map only): 0 -> 120 BPM (500_000), tick 480 -> 60 BPM (1_000_000)
        WriteChunk(ms, "MTrk", buf =>
        {
            WriteVlq(buf, 0);
            buf.Write([0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20]); // 500_000
            WriteVlq(buf, 480);
            buf.Write([0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40]); // 1_000_000
            WriteVlq(buf, 0);
            buf.Write([0xFF, 0x2F, 0x00]);
        });

        // Track 1 (Piano Lead): C4+E4+G4 simultaneous chord for 480 ticks
        WriteChunk(ms, "MTrk", buf =>
        {
            WriteMetaText(buf, 0, 0x03, "Piano Lead");
            WriteVlq(buf, 0); buf.Write([0xC0, 0x00]); // Program 0 Piano
            WriteVlq(buf, 0); buf.Write([0x90, 60, 100]);
            WriteVlq(buf, 0); buf.Write([0x90, 64, 100]);
            WriteVlq(buf, 0); buf.Write([0x90, 67, 100]);
            WriteVlq(buf, 480); buf.Write([0x80, 60, 0]);
            WriteVlq(buf, 0); buf.Write([0x80, 64, 0]);
            WriteVlq(buf, 0); buf.Write([0x80, 67, 0]);
            WriteVlq(buf, 0); buf.Write([0xFF, 0x2F, 0x00]);
        });

        // Track 2 (Overdrive Guitar): Program 30, E3 at tick 480..960
        WriteChunk(ms, "MTrk", buf =>
        {
            WriteMetaText(buf, 0, 0x03, "Overdrive Guitar");
            WriteVlq(buf, 0); buf.Write([0xC1, 30]); // Program 30 Distortion Guitar
            WriteVlq(buf, 480); buf.Write([0x91, 52, 110]);
            WriteVlq(buf, 480); buf.Write([0x81, 52, 0]);
            WriteVlq(buf, 0); buf.Write([0xFF, 0x2F, 0x00]);
        });

        // Track 3 (Channel 10 Percussion): Kick (36) at tick 0..240
        WriteChunk(ms, "MTrk", buf =>
        {
            WriteMetaText(buf, 0, 0x03, "Drums");
            WriteVlq(buf, 0); buf.Write([0x99, 36, 120]);
            WriteVlq(buf, 240); buf.Write([0x89, 36, 0]);
            WriteVlq(buf, 0); buf.Write([0xFF, 0x2F, 0x00]);
        });

        return ms.ToArray();
    }

    private static void WriteChunk(Stream target, string id, Action<MemoryStream> writeBody)
    {
        var body = new MemoryStream();
        writeBody(body);
        var bytes = body.ToArray();

        target.Write(Encoding.ASCII.GetBytes(id));
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)bytes.Length);
        target.Write(len);
        target.Write(bytes);
    }

    private static void WriteU16(Stream target, ushort v)
    {
        Span<byte> buf = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(buf, v);
        target.Write(buf);
    }

    private static void WriteMetaText(Stream target, int delta, byte metaType, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        WriteVlq(target, delta);
        target.WriteByte(0xFF);
        target.WriteByte(metaType);
        WriteVlq(target, bytes.Length);
        target.Write(bytes);
    }

    private static void WriteVlq(Stream target, int value)
    {
        Span<byte> stack = stackalloc byte[4];
        var count = 0;
        var v = value;
        do
        {
            stack[count++] = (byte)(v & 0x7F);
            v >>= 7;
        } while (v > 0);

        for (var i = count - 1; i >= 0; i--)
        {
            var b = stack[i];
            if (i > 0)
                b |= 0x80;
            target.WriteByte(b);
        }
    }
}
