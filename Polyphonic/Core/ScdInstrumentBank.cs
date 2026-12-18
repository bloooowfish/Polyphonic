using System.Buffers.Binary;

namespace Polyphonic.Core;

public sealed class ScdWaveSample
{
    public ScdWaveSample(float[] samples, int sampleRate, int loopStart, int loopEnd)
    {
        this.Samples = samples;
        this.SampleRate = sampleRate;
        this.LoopStart = loopStart;
        this.LoopEnd = loopEnd;
        (this.AttackStartSample, this.FastAttackSample) = ComputeAttackOffsets(samples, sampleRate, loopStart);
    }

    public float[] Samples { get; }
    public int SampleRate { get; }
    public int LoopStart { get; }
    public int LoopEnd { get; }
    public int AttackStartSample { get; }
    public int FastAttackSample { get; }

    private static (int AttackStart, int FastAttack) ComputeAttackOffsets(float[] samples, int sampleRate, int loopStart)
    {
        if (samples.Length < 32)
            return (0, 0);

        var peak = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            var abs = MathF.Abs(samples[i]);
            if (abs > peak)
                peak = abs;
        }

        if (peak < 0.001f)
            return (0, 0);

        var scanLimit = (loopStart > 16 && loopStart < samples.Length)
            ? loopStart
            : Math.Min(samples.Length / 2, Math.Max(64, sampleRate / 2));

        var silenceThresh = MathF.Max(0.003f, peak * 0.02f);
        var attackStart = 0;
        for (var i = 0; i < scanLimit; i++)
        {
            if (MathF.Abs(samples[i]) >= silenceThresh)
            {
                attackStart = SnapToPreviousZeroCrossing(samples, i, minIndex: 0, maxBacktrack: 64);
                break;
            }
        }

        var fastThresh = MathF.Max(0.015f, peak * 0.12f);
        var fastAttack = attackStart;
        for (var i = attackStart; i < scanLimit; i++)
        {
            if (MathF.Abs(samples[i]) >= fastThresh)
            {
                fastAttack = SnapToPreviousZeroCrossing(samples, i, minIndex: attackStart, maxBacktrack: 64);
                break;
            }
        }

        return (attackStart, fastAttack);
    }

    private static int SnapToPreviousZeroCrossing(float[] samples, int hitIndex, int minIndex, int maxBacktrack)
    {
        var floor = Math.Max(minIndex, hitIndex - maxBacktrack);
        for (var j = hitIndex; j > floor; j--)
        {
            if ((samples[j] >= 0f && samples[j - 1] <= 0f) ||
                (samples[j] <= 0f && samples[j - 1] >= 0f))
            {
                return j;
            }
        }

        return Math.Max(minIndex, hitIndex - 16);
    }
}

public sealed record ScdKeyZone(
    int WaveIndex,
    int RootNote,
    int MinNote,
    int MaxNote,
    bool LoopEnabled,
    float Volume);

/// <summary>
/// Pure C# parser and 4-bit MS-ADPCM decoder for FFXIV instrument .scd sample banks (SEDBSSCF).
/// Decodes all instrument waves into normalized [-1, +1] PCM floats along with loop bounds and MIDI key zones.
/// </summary>
public sealed class ScdInstrumentBank
{
    private static readonly int[] AdaptationTable =
    [
        230, 230, 230, 230, 307, 409, 512, 614,
        768, 614, 512, 409, 307, 230, 230, 230,
    ];

    public ScdInstrumentBank(
        string scdPath,
        float masterVolume,
        int releaseHintMs,
        IReadOnlyList<ScdWaveSample> waves,
        IReadOnlyList<ScdKeyZone> zones)
    {
        this.ScdPath = scdPath;
        this.MasterVolume = masterVolume;
        this.ReleaseHintMs = releaseHintMs;
        this.Waves = waves;
        this.Zones = zones;
    }

    public string ScdPath { get; }
    public float MasterVolume { get; }
    public int ReleaseHintMs { get; }
    public IReadOnlyList<ScdWaveSample> Waves { get; }
    public IReadOnlyList<ScdKeyZone> Zones { get; }

    public (ScdKeyZone Zone, ScdWaveSample Sample)? ResolveZone(int wireNote)
    {
        if (this.Waves.Count == 0 || this.Zones.Count == 0)
            return null;

        // Prefer the last matching valid zone when ranges overlap (matches FFXIV violin/cello layout).
        for (var i = this.Zones.Count - 1; i >= 0; i--)
        {
            var z = this.Zones[i];
            if (wireNote >= z.MinNote && wireNote <= z.MaxNote &&
                z.WaveIndex >= 0 && z.WaveIndex < this.Waves.Count)
            {
                return (z, this.Waves[z.WaveIndex]);
            }
        }

        // Closest valid center fallback if wireNote lies outside declared zones.
        ScdKeyZone? best = null;
        var bestDist = int.MaxValue;
        for (var i = 0; i < this.Zones.Count; i++)
        {
            var z = this.Zones[i];
            if (z.WaveIndex < 0 || z.WaveIndex >= this.Waves.Count)
                continue;

            var center = (z.MinNote + z.MaxNote) / 2;
            var dist = Math.Abs(wireNote - center);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = z;
            }
        }

        return best != null ? (best, this.Waves[best.WaveIndex]) : null;
    }

    public static ScdInstrumentBank? TryParse(ReadOnlySpan<byte> data, string scdPath)
    {
        if (data.Length < 0x60)
            return null;

        // "SEDBSSCF" ASCII magic
        if (data[0] != (byte)'S' || data[1] != (byte)'E' || data[2] != (byte)'D' || data[3] != (byte)'B' ||
            data[4] != (byte)'S' || data[5] != (byte)'S' || data[6] != (byte)'C' || data[7] != (byte)'F')
        {
            return null;
        }

        var hdrSize = (int)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(0x0E, 2));
        if (hdrSize < 0x20 || hdrSize + 0x18 > data.Length)
            return null;

        var wavCount = (int)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(hdrSize + 0x04, 2));
        var trkTbl = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(hdrSize + 0x08, 4));
        var wavTbl = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(hdrSize + 0x0C, 4));
        var sndTbl = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(hdrSize + 0x10, 4));

        if (wavCount <= 0 || wavTbl <= 0 || wavTbl + (wavCount * 4) > data.Length)
            return null;

        var masterVolume = 0.60f;
        if (sndTbl > 0 && sndTbl + 4 <= data.Length)
        {
            var snd0 = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(sndTbl, 4));
            if (snd0 > 0 && snd0 + 0x8C <= data.Length)
            {
                var v = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(snd0 + 0x88, 4));
                if (float.IsFinite(v) && v >= 0.05f && v <= 2.0f)
                    masterVolume = v;
            }
        }

        var waves = new List<ScdWaveSample>(wavCount);
        var minWaveOffset = data.Length;
        for (var i = 0; i < wavCount; i++)
        {
            var p = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(wavTbl + (i * 4), 4));
            if (p <= 0 || p + 0x20 > data.Length)
                return null;

            if (p < minWaveOffset)
                minWaveOffset = p;

            var wave = DecodeWaveEntry(data, p);
            if (wave == null)
                return null;

            waves.Add(wave);
        }

        var zones = new List<ScdKeyZone>();
        var releaseHintMs = 0;
        if (trkTbl > 0 && trkTbl + 4 <= data.Length)
        {
            var trk0 = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(trkTbl, 4));
            if (trk0 > 0 && trk0 < minWaveOffset)
                ParseKeyZones(data, trk0, minWaveOffset, waves.Count, zones, out releaseHintMs);
        }

        if (zones.Count == 0 && waves.Count > 0)
        {
            var first = waves[0];
            zones.Add(new ScdKeyZone(0, 36, 24, 60, first.LoopEnd > first.LoopStart, 1.0f));
        }

        return new ScdInstrumentBank(scdPath, masterVolume, releaseHintMs, waves, zones);
    }

    private static ScdWaveSample? DecodeWaveEntry(ReadOnlySpan<byte> data, int p)
    {
        var dataSize = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(p + 0x00, 4));
        var channels = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(p + 0x04, 4));
        var sampleRate = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(p + 0x08, 4));
        var codec = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(p + 0x0C, 4));
        var loopStart = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(p + 0x10, 4));
        var loopEnd = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(p + 0x14, 4));
        var subSize = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(p + 0x18, 4));

        if (channels is < 1 or > 2 || sampleRate < 4000 || sampleRate > 192000 || subSize < 0)
            return null;

        var wf = p + 0x20;
        var audioStart = wf + subSize;
        if (audioStart > data.Length || dataSize <= 0)
            return null;

        var availableBytes = Math.Min(dataSize, data.Length - audioStart);
        float[]? pcm = codec switch
        {
            0x0C => DecodeMsAdpcm(data, wf, subSize, audioStart, availableBytes, channels),
            0x01 => DecodePcm16(data.Slice(audioStart, availableBytes), channels),
            _ => null,
        };

        if (pcm == null || pcm.Length == 0)
            return null;

        if (loopStart < 0 || loopEnd <= loopStart || loopEnd >= pcm.Length)
        {
            loopStart = 0;
            loopEnd = 0;
        }

        return new ScdWaveSample(pcm, sampleRate, loopStart, loopEnd);
    }

    private static float[]? DecodeMsAdpcm(
        ReadOnlySpan<byte> data,
        int wf,
        int subSize,
        int audioStart,
        int availableBytes,
        int channels)
    {
        if (subSize < 22 || wf + subSize > data.Length)
            return null;

        var blockAlign = (int)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(wf + 12, 2));
        var samplesPerBlock = (int)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(wf + 18, 2));
        var numCoef = (int)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(wf + 20, 2));

        var headerBytes = 7 * channels;
        if (blockAlign <= headerBytes || samplesPerBlock < 2 || numCoef <= 0 || wf + 22 + (numCoef * 4) > wf + subSize)
            return null;

        Span<int> coef1 = stackalloc int[Math.Min(numCoef, 16)];
        Span<int> coef2 = stackalloc int[Math.Min(numCoef, 16)];
        for (var i = 0; i < coef1.Length; i++)
        {
            coef1[i] = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(wf + 22 + (i * 4), 2));
            coef2[i] = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(wf + 24 + (i * 4), 2));
        }

        var blocks = availableBytes / blockAlign;
        if (blocks <= 0)
            return null;

        var samples = new float[blocks * samplesPerBlock];
        var outIdx = 0;

        if (channels == 1)
        {
            for (var b = 0; b < blocks; b++)
            {
                var bp = audioStart + (b * blockAlign);
                var predIdx = Math.Clamp((int)data[bp], 0, coef1.Length - 1);
                var c1 = coef1[predIdx];
                var c2 = coef2[predIdx];
                var delta = Math.Max(16, (int)BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 1, 2)));
                int s1 = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 3, 2));
                int s2 = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 5, 2));

                if (outIdx < samples.Length)
                    samples[outIdx++] = s2 / 32768f;
                if (outIdx < samples.Length)
                    samples[outIdx++] = s1 / 32768f;

                var blockLimit = Math.Min(samples.Length, (b + 1) * samplesPerBlock);
                for (var k = 7; k < blockAlign && outIdx < blockLimit; k++)
                {
                    var byteVal = data[bp + k];

                    for (var shift = 4; shift >= 0 && outIdx < blockLimit; shift -= 4)
                    {
                        var nib = (byteVal >> shift) & 0xF;
                        var signedNib = nib >= 8 ? nib - 16 : nib;
                        var pred = ((s1 * c1) + (s2 * c2)) >> 8;
                        var ns = Math.Clamp(pred + (signedNib * delta), -32768, 32767);
                        s2 = s1;
                        s1 = ns;
                        delta = Math.Max(16, (AdaptationTable[nib] * delta) >> 8);
                        samples[outIdx++] = ns / 32768f;
                    }
                }
            }
        }
        else
        {
            // Stereo MS-ADPCM downmixed cleanly to mono.
            for (var b = 0; b < blocks; b++)
            {
                var bp = audioStart + (b * blockAlign);
                var pL = Math.Clamp((int)data[bp + 0], 0, coef1.Length - 1);
                var pR = Math.Clamp((int)data[bp + 1], 0, coef1.Length - 1);
                var c1L = coef1[pL];
                var c2L = coef2[pL];
                var c1R = coef1[pR];
                var c2R = coef2[pR];
                var dL = Math.Max(16, (int)BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 2, 2)));
                var dR = Math.Max(16, (int)BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 4, 2)));
                int s1L = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 6, 2));
                int s1R = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 8, 2));
                int s2L = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 10, 2));
                int s2R = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(bp + 12, 2));

                if (outIdx < samples.Length)
                    samples[outIdx++] = (s2L + s2R) * 0.5f / 32768f;
                if (outIdx < samples.Length)
                    samples[outIdx++] = (s1L + s1R) * 0.5f / 32768f;

                var blockLimit = Math.Min(samples.Length, (b + 1) * samplesPerBlock);
                for (var k = 14; k < blockAlign && outIdx < blockLimit; k++)
                {
                    var byteVal = data[bp + k];
                    var nibL = (byteVal >> 4) & 0xF;
                    var nibR = byteVal & 0xF;

                    var snL = nibL >= 8 ? nibL - 16 : nibL;
                    var nsL = Math.Clamp((((s1L * c1L) + (s2L * c2L)) >> 8) + (snL * dL), -32768, 32767);
                    s2L = s1L;
                    s1L = nsL;
                    dL = Math.Max(16, (AdaptationTable[nibL] * dL) >> 8);

                    var snR = nibR >= 8 ? nibR - 16 : nibR;
                    var nsR = Math.Clamp((((s1R * c1R) + (s2R * c2R)) >> 8) + (snR * dR), -32768, 32767);
                    s2R = s1R;
                    s1R = nsR;
                    dR = Math.Max(16, (AdaptationTable[nibR] * dR) >> 8);

                    samples[outIdx++] = (nsL + nsR) * 0.5f / 32768f;
                }
            }
        }

        return samples;
    }

    private static float[]? DecodePcm16(ReadOnlySpan<byte> audioBytes, int channels)
    {
        var frameBytes = channels * 2;
        var frameCount = audioBytes.Length / frameBytes;
        if (frameCount <= 0)
            return null;

        var samples = new float[frameCount];
        if (channels == 1)
        {
            for (var i = 0; i < frameCount; i++)
                samples[i] = BinaryPrimitives.ReadInt16LittleEndian(audioBytes.Slice(i * 2, 2)) / 32768f;
        }
        else
        {
            for (var i = 0; i < frameCount; i++)
            {
                var l = BinaryPrimitives.ReadInt16LittleEndian(audioBytes.Slice(i * 4, 2));
                var r = BinaryPrimitives.ReadInt16LittleEndian(audioBytes.Slice((i * 4) + 2, 2));
                samples[i] = (l + r) * 0.5f / 32768f;
            }
        }

        return samples;
    }

    private static void ParseKeyZones(
        ReadOnlySpan<byte> data,
        int trk0,
        int minWaveOffset,
        int wavCount,
        List<ScdKeyZone> zones,
        out int releaseHintMs)
    {
        releaseHintMs = 0;
        var scanLimit = Math.Min(minWaveOffset, data.Length) - 18;
        for (var q = trk0; q <= scanLimit; q++)
        {
            if (data[q] != 0x40 || data[q + 1] != 0x00 || data[q + 2] != 0x00 ||
                data[q + 6] != 0x0B || data[q + 7] != 0x27)
            {
                continue;
            }

            var zcnt = (int)data[q + 3];
            releaseHintMs = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(q + 4, 2));
            for (var z = 0; z < zcnt; z++)
            {
                var zp = q + 6 + (z * 12);
                if (zp + 12 > minWaveOffset || zp + 12 > data.Length)
                    break;

                if (BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(zp, 2)) != 0x270B)
                    continue;

                var wIdx = (int)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(zp + 2, 2));
                var root = (int)data[zp + 4];
                var minNote = (int)data[zp + 5];
                var maxNote = (int)data[zp + 6];
                var loopEnabled = data[zp + 7] != 0;
                var zVol = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(zp + 8, 4));
                if (!float.IsFinite(zVol) || zVol <= 0.01f || zVol > 2.5f)
                    zVol = 1.0f;

                if (minNote > maxNote || wIdx < 0 || wIdx >= wavCount)
                    continue;

                zones.Add(new ScdKeyZone(wIdx, root, minNote, maxNote, loopEnabled, zVol));
            }

            if (zones.Count > 0)
                return;
        }
    }
}
