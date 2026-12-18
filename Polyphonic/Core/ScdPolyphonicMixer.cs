namespace Polyphonic.Core;

/// <summary>
/// Pure C# 48 kHz stereo polyphonic synthesizer and soft-limiter for FFXIV instrument .scd sample banks.
/// Bypasses FFXIV's native 16-voice BUS Instruments limit cleanly (supporting 8..256 simultaneous voices across MIDI 0..127).
/// </summary>
public sealed class ScdPolyphonicMixer
{
    public const int OutputSampleRate = 48000;
    public const int OutputChannels = 2;

    private sealed class Voice
    {
        public int VoiceKey { get; init; }
        public int ChannelId { get; init; }
        public bool IsSustained { get; init; }
        public double StartedMs { get; init; }
        public required ScdWaveSample Sample { get; init; }
        public double Phase { get; set; }
        public double PhaseStep { get; init; }
        public bool LoopSustain { get; init; }
        public float GainL { get; init; }
        public float GainR { get; init; }
        public float Envelope { get; set; }
        public float AttackStep { get; init; }
        public bool IsReleasing { get; private set; }
        public float ReleaseStep { get; private set; }
        public int TailFadeStartSample { get; init; }

        public void BeginRelease(uint fadeOutMs)
        {
            var effectiveMs = Math.Max(4u, fadeOutMs);
            var releaseSamples = Math.Max(64f, effectiveMs * (OutputSampleRate / 1000f));
            var step = 1.0f / releaseSamples;
            if (!this.IsReleasing || step > this.ReleaseStep)
            {
                this.IsReleasing = true;
                this.ReleaseStep = step;
            }
        }
    }

    private readonly object voiceLock = new();
    private readonly List<Voice> voices = [];
    private int maxPolyphonyVoices = 128;
    private float masterGain = 1.0f;

    public int MaxPolyphonyVoices
    {
        get => Volatile.Read(ref this.maxPolyphonyVoices);
        set => Volatile.Write(ref this.maxPolyphonyVoices, Math.Clamp(value, 8, 256));
    }

    public float MasterGain
    {
        get => Volatile.Read(ref this.masterGain);
        set => Volatile.Write(ref this.masterGain, Math.Clamp(value, 0.0f, 2.0f));
    }

    public int ActiveStringVoiceCount
    {
        get
        {
            lock (this.voiceLock)
            {
                var count = 0;
                for (var i = 0; i < this.voices.Count; i++)
                {
                    var v = this.voices[i];
                    if (!v.IsReleasing && v.VoiceKey < 0)
                        count++;
                }

                return count;
            }
        }
    }

    public int ActivePolyVoiceCount
    {
        get
        {
            lock (this.voiceLock)
            {
                var count = 0;
                for (var i = 0; i < this.voices.Count; i++)
                {
                    var v = this.voices[i];
                    if (!v.IsReleasing && v.VoiceKey >= 0)
                        count++;
                }

                return count;
            }
        }
    }

    public int TotalActiveVoices
    {
        get
        {
            lock (this.voiceLock)
                return this.voices.Count;
        }
    }

    public void PlayVoice(
        int voiceKey,
        ScdInstrumentBank bank,
        int wireNote,
        float volume,
        bool isSustained,
        double nowMs)
    {
        ArgumentNullException.ThrowIfNull(bank);
        if (volume <= 0.0001f ||
            wireNote < PitchConstants.ExtendedMinWire ||
            wireNote > PitchConstants.ExtendedMaxWire)
        {
            return;
        }

        var resolved = bank.ResolveZone(wireNote);
        if (resolved == null)
            return;

        var (zone, sample) = resolved.Value;
        if (sample.Samples.Length == 0)
            return;

        var phaseStep = ((double)sample.SampleRate / OutputSampleRate) * Math.Pow(2.0, (wireNote - zone.RootNote) / 12.0);
        if (!double.IsFinite(phaseStep) || phaseStep <= 0.001 || phaseStep > 32.0)
            return;

        var pan = Math.Clamp(((wireNote - 42) / 30.0f) * 0.28f, -0.30f, 0.30f);
        var g = Math.Clamp(volume * bank.MasterVolume * zone.Volume, 0f, 2.5f);
        if (g <= 0.0001f)
            return;

        var angle = (pan + 1f) * (MathF.PI * 0.25f);
        var gainL = g * MathF.Cos(angle) * 1.4142135f;
        var gainR = g * MathF.Sin(angle) * 1.4142135f;

        var loopSustain = isSustained &&
                          zone.LoopEnabled &&
                          sample.LoopEnd > sample.LoopStart &&
                          sample.LoopEnd < sample.Samples.Length;

        var attackSamples = (isSustained && bank.ReleaseHintMs >= 60) ? 384f : 48f;
        var tailFadeLen = (!loopSustain && sample.LoopEnd > sample.LoopStart)
            ? Math.Min(19200, sample.Samples.Length / 3)
            : Math.Min(960, Math.Max(64, sample.Samples.Length / 6));

        var startPhase = (double)sample.AttackStartSample;
        if (!isSustained && phaseStep < 0.85 && sample.FastAttackSample > sample.AttackStartSample)
        {
            var t = Math.Clamp((0.85 - phaseStep) / 0.50, 0.0, 1.0);
            startPhase = sample.AttackStartSample + ((sample.FastAttackSample - sample.AttackStartSample) * t);
        }

        var maxStartSample = loopSustain
            ? Math.Max(0, sample.LoopStart - 1)
            : Math.Max(0, sample.Samples.Length - 2);
        startPhase = Math.Clamp(startPhase, 0.0, maxStartSample);

        var voice = new Voice
        {
            VoiceKey = voiceKey,
            ChannelId = voiceKey >= 0 ? (voiceKey >> 8) : -1,
            IsSustained = isSustained,
            StartedMs = nowMs,
            Sample = sample,
            Phase = startPhase,
            PhaseStep = phaseStep,
            LoopSustain = loopSustain,
            GainL = gainL,
            GainR = gainR,
            Envelope = 0f,
            AttackStep = 1.0f / attackSamples,
            TailFadeStartSample = Math.Max(0, sample.Samples.Length - tailFadeLen),
        };

        var limit = this.MaxPolyphonyVoices;

        lock (this.voiceLock)
        {
            // Smoothly replace any active voice occupying the same voiceKey.
            for (var i = 0; i < this.voices.Count; i++)
            {
                var existing = this.voices[i];
                if (!existing.IsReleasing && existing.VoiceKey == voiceKey)
                    existing.BeginRelease(35);
            }

            // Enforce active non-releasing polyphony ceiling by evicting non-sustained decaying tails first.
            var activeNonReleasing = 0;
            for (var i = 0; i < this.voices.Count; i++)
            {
                if (!this.voices[i].IsReleasing)
                    activeNonReleasing++;
            }

            while (activeNonReleasing >= limit)
            {
                var victimIdx = -1;
                var oldestTime = double.MaxValue;
                var preferNonSustained = false;

                for (var i = 0; i < this.voices.Count; i++)
                {
                    var v = this.voices[i];
                    if (v.IsReleasing)
                        continue;

                    if (!v.IsSustained)
                    {
                        if (!preferNonSustained || v.StartedMs < oldestTime)
                        {
                            preferNonSustained = true;
                            oldestTime = v.StartedMs;
                            victimIdx = i;
                        }
                    }
                    else if (!preferNonSustained && v.StartedMs < oldestTime)
                    {
                        oldestTime = v.StartedMs;
                        victimIdx = i;
                    }
                }

                if (victimIdx < 0)
                    break;

                this.voices[victimIdx].BeginRelease(25);
                activeNonReleasing--;
            }

            // Keep total releasing-tail count bounded cleanly (+16 headroom).
            while (this.voices.Count >= limit + 16)
            {
                var dropIdx = -1;
                var lowestEnv = float.MaxValue;
                for (var i = 0; i < this.voices.Count; i++)
                {
                    var v = this.voices[i];
                    if (v.IsReleasing && v.Envelope < lowestEnv)
                    {
                        lowestEnv = v.Envelope;
                        dropIdx = i;
                    }
                }

                if (dropIdx < 0)
                    dropIdx = 0;

                this.voices.RemoveAt(dropIdx);
            }

            this.voices.Add(voice);
        }
    }

    public void StopVoice(int voiceKey, uint fadeOutMs = 150)
    {
        lock (this.voiceLock)
        {
            for (var i = 0; i < this.voices.Count; i++)
            {
                var v = this.voices[i];
                if (!v.IsReleasing && v.VoiceKey == voiceKey)
                    v.BeginRelease(fadeOutMs);
            }
        }
    }

    public void StopChannel(int channelId, uint fadeOutMs = 150)
    {
        lock (this.voiceLock)
        {
            for (var i = 0; i < this.voices.Count; i++)
            {
                var v = this.voices[i];
                if (!v.IsReleasing && v.ChannelId == channelId)
                    v.BeginRelease(fadeOutMs);
            }
        }
    }

    public void StopAllPoly(uint fadeOutMs = 150)
    {
        lock (this.voiceLock)
        {
            if (fadeOutMs == 0)
            {
                for (var i = this.voices.Count - 1; i >= 0; i--)
                {
                    if (this.voices[i].VoiceKey >= 0)
                        this.voices.RemoveAt(i);
                }

                return;
            }

            for (var i = 0; i < this.voices.Count; i++)
            {
                var v = this.voices[i];
                if (v.VoiceKey >= 0)
                    v.BeginRelease(fadeOutMs);
            }
        }
    }

    public void StopAll(uint fadeOutMs = 150)
    {
        lock (this.voiceLock)
        {
            if (fadeOutMs == 0)
            {
                this.voices.Clear();
                return;
            }

            for (var i = 0; i < this.voices.Count; i++)
                this.voices[i].BeginRelease(fadeOutMs);
        }
    }

    public void PruneExpired(double nowMs, double maxAgeMs = 6000.0)
    {
        if (nowMs <= 0 || maxAgeMs <= 0)
            return;

        lock (this.voiceLock)
        {
            for (var i = 0; i < this.voices.Count; i++)
            {
                var v = this.voices[i];
                if (!v.IsReleasing && v.StartedMs > 0 && nowMs - v.StartedMs > maxAgeMs)
                    v.BeginRelease(150);
            }
        }
    }

    public void RenderInterleavedInt16(Span<short> dstInterleavedStereo)
    {
        var frameCount = dstInterleavedStereo.Length / OutputChannels;
        if (frameCount <= 0)
            return;

        var gain = this.MasterGain;

        lock (this.voiceLock)
        {
            if (this.voices.Count == 0)
            {
                dstInterleavedStereo.Clear();
                return;
            }

            // Even when muted (MasterGain == 0, e.g. inactive window), keep advancing phases/envelopes
            // so voices finish on schedule instead of freezing and bursting on unmute.
            if (gain <= 0.0001f)
            {
                dstInterleavedStereo.Clear();
                AdvanceVoicesMutedLocked(frameCount);
                return;
            }

            for (var f = 0; f < frameCount; f++)
            {
                var mixL = 0f;
                var mixR = 0f;

                for (var i = this.voices.Count - 1; i >= 0; i--)
                {
                    var v = this.voices[i];
                    var samples = v.Sample.Samples;
                    var sampleLen = samples.Length;
                    var phase = v.Phase;

                    if (v.LoopSustain)
                    {
                        var loopStart = v.Sample.LoopStart;
                        var loopEnd = v.Sample.LoopEnd;
                        var loopLen = loopEnd - loopStart;
                        if (loopLen > 0)
                        {
                            while (phase >= loopEnd)
                                phase -= loopLen;
                        }
                    }
                    else if (phase >= sampleLen - 1)
                    {
                        this.voices.RemoveAt(i);
                        continue;
                    }

                    if (v.IsReleasing)
                    {
                        v.Envelope -= v.ReleaseStep;
                        if (v.Envelope <= 0.0001f)
                        {
                            this.voices.RemoveAt(i);
                            continue;
                        }
                    }
                    else if (v.Envelope < 1.0f)
                    {
                        v.Envelope = MathF.Min(1.0f, v.Envelope + v.AttackStep);
                    }

                    var raw = ReadSampleLinear(samples, phase);

                    if (v.LoopSustain)
                    {
                        var loopStart = v.Sample.LoopStart;
                        var loopEnd = v.Sample.LoopEnd;
                        var loopLen = loopEnd - loopStart;
                        var xfade = Math.Min(128, loopLen / 4);
                        if (xfade > 4 && loopStart >= xfade && phase >= loopEnd - xfade)
                        {
                            var t = (float)((phase - (loopEnd - xfade)) / xfade);
                            var wrapPhase = phase - loopLen;
                            if (wrapPhase >= 0 && wrapPhase < sampleLen - 1)
                            {
                                var wrapSample = ReadSampleLinear(samples, wrapPhase);
                                raw = (raw * (1.0f - t)) + (wrapSample * t);
                            }
                        }
                    }
                    else if (phase >= v.TailFadeStartSample && sampleLen > v.TailFadeStartSample + 1)
                    {
                        var denom = (double)(sampleLen - 1 - v.TailFadeStartSample);
                        var tailFactor = (float)Math.Clamp(1.0 - ((phase - v.TailFadeStartSample) / denom), 0.0, 1.0);
                        raw *= tailFactor;
                    }

                    var amp = raw * v.Envelope;
                    mixL += amp * v.GainL;
                    mixR += amp * v.GainR;

                    v.Phase = phase + v.PhaseStep;
                }

                mixL = FastSoftClip(mixL * gain);
                mixR = FastSoftClip(mixR * gain);

                var dstIdx = f * OutputChannels;
                dstInterleavedStereo[dstIdx] = (short)Math.Clamp((int)MathF.Round(mixL * 32767f), short.MinValue, short.MaxValue);
                dstInterleavedStereo[dstIdx + 1] = (short)Math.Clamp((int)MathF.Round(mixR * 32767f), short.MinValue, short.MaxValue);
            }
        }
    }

    private void AdvanceVoicesMutedLocked(int frameCount)
    {
        for (var i = this.voices.Count - 1; i >= 0; i--)
        {
            var v = this.voices[i];
            var phase = v.Phase + (v.PhaseStep * frameCount);

            if (v.LoopSustain)
            {
                var loopStart = v.Sample.LoopStart;
                var loopEnd = v.Sample.LoopEnd;
                var loopLen = loopEnd - loopStart;
                if (loopLen > 0)
                {
                    while (phase >= loopEnd)
                        phase -= loopLen;
                }
            }
            else if (phase >= v.Sample.Samples.Length - 1)
            {
                this.voices.RemoveAt(i);
                continue;
            }

            if (v.IsReleasing)
            {
                v.Envelope -= v.ReleaseStep * frameCount;
                if (v.Envelope <= 0.0001f)
                {
                    this.voices.RemoveAt(i);
                    continue;
                }
            }
            else if (v.Envelope < 1.0f)
            {
                v.Envelope = MathF.Min(1.0f, v.Envelope + (v.AttackStep * frameCount));
            }

            v.Phase = phase;
        }
    }

    private static float ReadSampleLinear(float[] samples, double phase)
    {
        var idx = (int)phase;
        if (idx < 0)
            return samples[0];
        if (idx >= samples.Length - 1)
            return samples[^1];

        var frac = (float)(phase - idx);
        var s0 = samples[idx];
        var s1 = samples[idx + 1];
        return s0 + ((s1 - s0) * frac);
    }

    private static float FastSoftClip(float x)
    {
        var abs = MathF.Abs(x);
        if (abs <= 0.75f)
            return x;

        var sign = x < 0f ? -1f : 1f;
        var over = abs - 0.75f;
        return sign * (0.75f + (0.24f * MathF.Tanh(over / 0.24f)));
    }
}
