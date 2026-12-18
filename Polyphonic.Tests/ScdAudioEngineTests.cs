using System.Buffers.Binary;
using Polyphonic.Core;
using Xunit;

namespace Polyphonic.Tests;

public sealed class ScdAudioEngineTests
{
    private static readonly (short C1, short C2)[] MsAdpcmCoefs =
    [
        (256, 0),
        (512, -256),
        (0, 0),
        (192, 64),
        (240, 0),
        (460, -208),
        (392, -232),
    ];

    [Fact]
    public void ScdInstrumentBank_TryParse_DecodesMsAdpcmAndKeyZones()
    {
        var scdBytes = BuildSyntheticScd(masterVol: 0.8f);
        var bank = ScdInstrumentBank.TryParse(scdBytes, "sound/instruments/030driveguitar.scd");

        Assert.NotNull(bank);
        Assert.Equal(0.8f, bank!.MasterVolume, 3);
        Assert.Equal(15, bank.ReleaseHintMs);
        Assert.Equal(2, bank.Waves.Count);
        Assert.Equal(2, bank.Zones.Count);

        for (var w = 0; w < 2; w++)
        {
            var wave = bank.Waves[w];
            Assert.Equal(48000, wave.SampleRate);
            Assert.Equal(384, wave.Samples.Length);
            Assert.Equal(64, wave.LoopStart);
            Assert.Equal(320, wave.LoopEnd);
            Assert.True(wave.Samples.Max(MathF.Abs) > 0.05f);
            Assert.All(wave.Samples, static s => Assert.False(float.IsNaN(s) || float.IsInfinity(s)));
        }

        // Every native wire note 24..60 resolves cleanly without missing zones.
        for (var note = 24; note <= 60; note++)
        {
            var resolved = bank.ResolveZone(note);
            Assert.NotNull(resolved);
            var expectedWave = note <= 42 ? 0 : 1;
            Assert.Equal(expectedWave, resolved!.Value.Zone.WaveIndex);
        }

        Assert.Null(ScdInstrumentBank.TryParse(new byte[16], "invalid.scd"));
    }

    [Fact]
    public void ScdPolyphonicMixer_64SimultaneousVoices_MixesCleanlyWithoutClippingOrNaN()
    {
        var bank = ScdInstrumentBank.TryParse(BuildSyntheticScd(0.75f), "sound/instruments/001grandpiano.scd")!;
        var mixer = new ScdPolyphonicMixer { MaxPolyphonyVoices = 64, MasterGain = 1.0f };

        for (var i = 0; i < 64; i++)
        {
            var track = i / 16;
            var wireNote = 24 + (i % 37);
            var voiceKey = ((track + 10) << 8) | wireNote;
            mixer.PlayVoice(voiceKey, bank, wireNote, 0.85f, isSustained: true, nowMs: 100.0 + i);
        }

        Assert.Equal(64, mixer.ActivePolyVoiceCount);

        var buf = new short[384 * 2];
        mixer.RenderInterleavedInt16(buf);

        var peak = 0;
        long energy = 0;
        for (var i = 0; i < buf.Length; i++)
        {
            var abs = Math.Abs((int)buf[i]);
            if (abs > peak)
                peak = abs;
            energy += abs;
        }

        Assert.True(energy > 0);
        Assert.InRange(peak, 1000, short.MaxValue);

        mixer.StopAll(0);
        Assert.Equal(0, mixer.ActivePolyVoiceCount);
        Assert.Equal(0, mixer.TotalActiveVoices);

        mixer.RenderInterleavedInt16(buf);
        Assert.All(buf, static sample => Assert.Equal((short)0, sample));
    }

    [Fact]
    public void ScdPolyphonicMixer_SustainedLoop_ContinuesPastSampleEnd_AndFadesToZeroOnStop()
    {
        var bank = ScdInstrumentBank.TryParse(BuildSyntheticScd(0.8f), "sound/instruments/041violin.scd")!;
        var mixer = new ScdPolyphonicMixer { MaxPolyphonyVoices = 32 };

        mixer.PlayVoice(10 << 8 | 36, bank, 36, 1.0f, isSustained: true, nowMs: 100.0);

        // Render > 1000 frames (> sample length of 384) — sustain loop must keep emitting audio.
        var buf = new short[512 * 2];
        for (var b = 0; b < 4; b++)
            mixer.RenderInterleavedInt16(buf);

        Assert.Equal(1, mixer.ActivePolyVoiceCount);
        Assert.Contains(buf, static s => s != 0);

        // Release over 25 ms (1200 frames @ 48 kHz), then render 2048 frames -> must decay cleanly to silence.
        mixer.StopVoice(10 << 8 | 36, 25);
        for (var b = 0; b < 4; b++)
            mixer.RenderInterleavedInt16(buf);

        Assert.Equal(0, mixer.ActivePolyVoiceCount);
        Assert.Equal(0, mixer.TotalActiveVoices);
        Assert.All(buf, static s => Assert.Equal((short)0, s));
    }

    [Fact]
    public void ScdPolyphonicMixer_SmartLruEviction_EvictsNonSustainedBeforeSustained()
    {
        var bank = ScdInstrumentBank.TryParse(BuildSyntheticScd(0.8f), "sound/instruments/028cleanguitar.scd")!;
        var mixer = new ScdPolyphonicMixer { MaxPolyphonyVoices = 8 };

        // Start 4 sustained melody voices first (oldest).
        for (var i = 0; i < 4; i++)
            mixer.PlayVoice(10 << 8 | (36 + i), bank, 36 + i, 0.9f, isSustained: true, nowMs: 100.0 + i);

        // Start 4 newer non-sustained decaying voices.
        for (var i = 0; i < 4; i++)
            mixer.PlayVoice(11 << 8 | (48 + i), bank, 48 + i, 0.9f, isSustained: false, nowMs: 200.0 + i);

        Assert.Equal(8, mixer.ActivePolyVoiceCount);

        // Add 9th voice -> must evict one of the newer non-sustained voices (ch 11), NOT any older sustained voice (ch 10).
        mixer.PlayVoice(12 << 8 | 40, bank, 40, 0.9f, isSustained: true, nowMs: 300.0);
        Assert.Equal(8, mixer.ActivePolyVoiceCount);
        Assert.Equal(9, mixer.TotalActiveVoices);

        // Stopping channel 11 must only remove the 3 remaining non-sustained voices, leaving all 5 sustained voices untouched.
        mixer.StopChannel(11, 25);
        Assert.Equal(5, mixer.ActivePolyVoiceCount);

        // Render past 25 ms release so evicted/stopped tails finish cleanly and only the 5 sustained voices remain.
        var buf = new short[512 * 2];
        for (var i = 0; i < 4; i++)
            mixer.RenderInterleavedInt16(buf);

        Assert.Equal(5, mixer.ActivePolyVoiceCount);
        Assert.Equal(5, mixer.TotalActiveVoices);
    }

    [Fact]
    public void ScdPolyphonicMixer_StopChannel_OnlyStopsTargetChannel()
    {
        var bank = ScdInstrumentBank.TryParse(BuildSyntheticScd(0.8f), "sound/instruments/030driveguitar.scd")!;
        var mixer = new ScdPolyphonicMixer();

        mixer.PlayVoice(-1, bank, 36, 0.9f, isSustained: true, nowMs: 100.0);         // Guitar string 0
        mixer.PlayVoice(10 << 8 | 40, bank, 40, 0.9f, isSustained: true, nowMs: 100.0); // MIDI track 0
        mixer.PlayVoice(11 << 8 | 44, bank, 44, 0.9f, isSustained: true, nowMs: 100.0); // MIDI track 1

        Assert.Equal(1, mixer.ActiveStringVoiceCount);
        Assert.Equal(2, mixer.ActivePolyVoiceCount);

        mixer.StopChannel(10, 150);

        Assert.Equal(1, mixer.ActiveStringVoiceCount);
        Assert.Equal(1, mixer.ActivePolyVoiceCount);
    }

    [Fact]
    public void ScdPolyphonicMixer_MutedMasterGain_StillAdvancesAndDrainsVoicesWithoutBurst()
    {
        var bank = ScdInstrumentBank.TryParse(BuildSyntheticScd(0.8f), "sound/instruments/001grandpiano.scd")!;
        var mixer = new ScdPolyphonicMixer { MaxPolyphonyVoices = 32, MasterGain = 0.0f };

        // Start a one-shot non-sustained note (384 samples = 8 ms @ 48 kHz) and a releasing sustained note while muted.
        mixer.PlayVoice(10 << 8 | 36, bank, 36, 1.0f, isSustained: false, nowMs: 100.0);
        mixer.PlayVoice(10 << 8 | 40, bank, 40, 1.0f, isSustained: true, nowMs: 100.0);
        mixer.StopVoice(10 << 8 | 40, 20);
        Assert.Equal(2, mixer.TotalActiveVoices);

        var buf = new short[512 * 2];
        for (var i = 0; i < 4; i++)
            mixer.RenderInterleavedInt16(buf);

        // Even while muted, finished one-shots and faded releases must be cleaned up (zero burst when unmuting).
        Assert.Equal(0, mixer.TotalActiveVoices);
        mixer.MasterGain = 1.0f;
        mixer.RenderInterleavedInt16(buf);
        Assert.All(buf, static s => Assert.Equal((short)0, s));
    }

    [Fact]
    public void ScdPolyphonicMixer_ExtendedPitchRange_A0ThroughC8_And256Voices_RenderCleanly()
    {
        var bank = ScdInstrumentBank.TryParse(BuildSyntheticScd(0.75f), "sound/instruments/001grandpiano.scd")!;
        var mixer = new ScdPolyphonicMixer { MaxPolyphonyVoices = 256, MasterGain = 1.0f };

        for (var i = 0; i < 256; i++)
        {
            var track = i / 88;
            var midi = PitchConstants.ExtendedMinMidi + (i % 88); // A0 (21) .. C8 (108)
            var wireNote = PitchConstants.MidiToExtendedWire(midi); // -3 .. 84
            var voiceKey = ((track + 10) << 12) | midi;
            mixer.PlayVoice(voiceKey, bank, wireNote, 0.90f, isSustained: true, nowMs: 100.0 + i);
        }

        Assert.Equal(256, mixer.ActivePolyVoiceCount);

        var buf = new short[384 * 2];
        mixer.RenderInterleavedInt16(buf);

        var peak = 0;
        long energy = 0;
        for (var i = 0; i < buf.Length; i++)
        {
            var abs = Math.Abs((int)buf[i]);
            if (abs > peak)
                peak = abs;
            energy += abs;
        }

        Assert.True(energy > 0);
        Assert.InRange(peak, 1000, short.MaxValue);

        mixer.StopAll(0);
        Assert.Equal(0, mixer.ActivePolyVoiceCount);
    }

    [Fact]
    public void ScdPolyphonicMixer_PruneExpired_ZeroMaxAge_DoesNotKillSustainedVoices()
    {
        var bank = ScdInstrumentBank.TryParse(BuildSyntheticScd(0.8f), "sound/instruments/001grandpiano.scd")!;
        var mixer = new ScdPolyphonicMixer { MaxPolyphonyVoices = 64 };

        mixer.PlayVoice(10 << 8 | 40, bank, 16, 0.9f, isSustained: true, nowMs: 100.0); // E2 (MIDI 40)
        mixer.PruneExpired(nowMs: 120000.0, maxAgeMs: 0.0);

        Assert.Equal(1, mixer.ActivePolyVoiceCount);
    }

    [Fact]
    public void ScdPolyphonicMixer_LowPitchWithLeadingSilence_ProducesImmediateAudioInFirstBuffer()
    {
        // Build a 48 kHz sample with 2400 samples (50 ms) of leading silence before the transient.
        var samples = new float[9600];
        for (var i = 2400; i < samples.Length; i++)
            samples[i] = 0.7f * MathF.Sin((i - 2400) * 0.08f);

        var wave = new ScdWaveSample(samples, 48000, loopStart: 0, loopEnd: 0);
        Assert.True(wave.AttackStartSample >= 2336);
        Assert.True(wave.FastAttackSample >= wave.AttackStartSample);

        var zone = new ScdKeyZone(WaveIndex: 0, RootNote: 24, MinNote: 0, MaxNote: 60, LoopEnabled: false, Volume: 1.0f);
        var bank = new ScdInstrumentBank("sound/instruments/001grandpiano.scd", 1.0f, 0, [wave], [zone]);
        var mixer = new ScdPolyphonicMixer { MaxPolyphonyVoices = 32, MasterGain = 1.0f };

        // Play A0 (wireNote = -3, phaseStep ~ 0.21x). Without attack offset skipping, 50 ms * ~4.76 = ~238 ms of silence!
        mixer.PlayVoice(1 << 8 | 21, bank, wireNote: -3, volume: 1.0f, isSustained: false, nowMs: 100.0);

        var firstBuffer = new short[384 * 2]; // First 8 ms buffer
        mixer.RenderInterleavedInt16(firstBuffer);

        var peak = firstBuffer.Max(s => Math.Abs((int)s));
        Assert.True(peak > 500, $"Expected audible attack within first 8 ms at A0, got peak={peak}");
    }

    [Fact]
    public void Configuration_Sanitize_ValidatesLocalAudioBackendAndPolyphonyBounds()
    {
        var cfg = new Configuration
        {
            LocalAudioBackend = (LocalAudioBackend)99,
            MaxPolyphonyVoices = 512,
        };
        cfg.Sanitize();

        Assert.Equal(LocalAudioBackend.CustomScdMixer, cfg.LocalAudioBackend);
        Assert.Equal(256, cfg.MaxPolyphonyVoices);

        cfg.LocalAudioBackend = LocalAudioBackend.NativeSoundManager;
        cfg.MaxPolyphonyVoices = 2;
        cfg.Sanitize();

        Assert.Equal(LocalAudioBackend.NativeSoundManager, cfg.LocalAudioBackend);
        Assert.Equal(8, cfg.MaxPolyphonyVoices);
    }

    private static byte[] BuildSyntheticScd(float masterVol)
    {
        const int blocks = 3;
        const int blockAlign = 70;
        const int waveDataSize = blocks * blockAlign; // 210 bytes -> 384 samples
        const int subSize = 50;
        const int wav0Off = 0x200;
        const int wav1Off = 0x380;
        const int totalSize = 0x520;

        var buf = new byte[totalSize];
        "SEDBSSCF"u8.CopyTo(buf);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0x0E, 2), 0x30);

        // Counts & tables at +0x30
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0x30, 2), 1); // sounds
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0x32, 2), 1); // tracks
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0x34, 2), 2); // waves
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x38, 4), 0x60); // track table
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x3C, 4), 0x70); // wave table
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x40, 4), 0x80); // sound table

        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x60, 4), 0x160);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x70, 4), wav0Off);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x74, 4), wav1Off);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x80, 4), 0xB0);

        // Sound[0] master volume float at snd0 + 0x88
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(0xB0 + 0x88, 4), masterVol);

        // Track[0] key-zone table at 0x160
        buf[0x160] = 0x40;
        buf[0x161] = 0x00;
        buf[0x162] = 0x00;
        buf[0x163] = 2; // 2 zones
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0x164, 2), 15); // release hint 15ms

        WriteZone(buf.AsSpan(0x166, 12), wavIdx: 0, root: 36, min: 24, max: 42, loop: 1, vol: 1.0f);
        WriteZone(buf.AsSpan(0x172, 12), wavIdx: 1, root: 48, min: 43, max: 60, loop: 1, vol: 1.0f);

        WriteMsAdpcmWave(buf.AsSpan(wav0Off), blocks, blockAlign, waveDataSize, subSize);
        WriteMsAdpcmWave(buf.AsSpan(wav1Off), blocks, blockAlign, waveDataSize, subSize);

        return buf;
    }

    private static void WriteZone(Span<byte> dst, ushort wavIdx, byte root, byte min, byte max, byte loop, float vol)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(dst[0..2], 0x270B);
        BinaryPrimitives.WriteUInt16LittleEndian(dst[2..4], wavIdx);
        dst[4] = root;
        dst[5] = min;
        dst[6] = max;
        dst[7] = loop;
        BinaryPrimitives.WriteSingleLittleEndian(dst[8..12], vol);
    }

    private static void WriteMsAdpcmWave(Span<byte> dst, int blocks, int blockAlign, int waveDataSize, int subSize)
    {
        BinaryPrimitives.WriteInt32LittleEndian(dst[0x00..0x04], waveDataSize);
        BinaryPrimitives.WriteInt32LittleEndian(dst[0x04..0x08], 1); // mono
        BinaryPrimitives.WriteInt32LittleEndian(dst[0x08..0x0C], 48000);
        BinaryPrimitives.WriteInt32LittleEndian(dst[0x0C..0x10], 0x0C); // MS-ADPCM
        BinaryPrimitives.WriteInt32LittleEndian(dst[0x10..0x14], 64); // loopStart
        BinaryPrimitives.WriteInt32LittleEndian(dst[0x14..0x18], 320); // loopEnd
        BinaryPrimitives.WriteInt32LittleEndian(dst[0x18..0x1C], subSize);

        var wf = dst[0x20..];
        BinaryPrimitives.WriteUInt16LittleEndian(wf[0..2], 2); // WAVE_FORMAT_ADPCM
        BinaryPrimitives.WriteUInt16LittleEndian(wf[2..4], 1);
        BinaryPrimitives.WriteInt32LittleEndian(wf[4..8], 48000);
        BinaryPrimitives.WriteInt32LittleEndian(wf[8..12], 24000);
        BinaryPrimitives.WriteUInt16LittleEndian(wf[12..14], (ushort)blockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(wf[14..16], 4);
        BinaryPrimitives.WriteUInt16LittleEndian(wf[16..18], 32);
        BinaryPrimitives.WriteUInt16LittleEndian(wf[18..20], 128);
        BinaryPrimitives.WriteUInt16LittleEndian(wf[20..22], (ushort)MsAdpcmCoefs.Length);

        for (var i = 0; i < MsAdpcmCoefs.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(wf[(22 + (i * 4))..], MsAdpcmCoefs[i].C1);
            BinaryPrimitives.WriteInt16LittleEndian(wf[(24 + (i * 4))..], MsAdpcmCoefs[i].C2);
        }

        var audio = dst[(0x20 + subSize)..];
        for (var b = 0; b < blocks; b++)
        {
            var blk = audio.Slice(b * blockAlign, blockAlign);
            blk[0] = 0; // coef index 0 -> (256, 0)
            BinaryPrimitives.WriteInt16LittleEndian(blk[1..3], 320);
            BinaryPrimitives.WriteInt16LittleEndian(blk[3..5], 4000);
            BinaryPrimitives.WriteInt16LittleEndian(blk[5..7], 2000);
            for (var k = 7; k < blockAlign; k++)
                blk[k] = (k % 2 == 0) ? (byte)0x3D : (byte)0xC4;
        }
    }
}
