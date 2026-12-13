namespace Polyphonic.Core;

public sealed class PerformanceRuntimeState
{
    private readonly double[] stringEnergy = new double[PitchConstants.StringCount];
    private readonly double[] stringLastPluckMs = new double[PitchConstants.StringCount];

    public bool[] ActiveUserPianoKeys { get; } = new bool[PitchConstants.MidiNoteCount];
    public int[] ActiveMidiPianoKeyCounts { get; } = new int[PitchConstants.MidiNoteCount];
    public int[] LastMidiPianoKeyTrack { get; } = new int[PitchConstants.MidiNoteCount];

    public void SetUserPianoKey(int midi, bool active)
    {
        if (midi is >= 0 and < PitchConstants.MidiNoteCount)
            ActiveUserPianoKeys[midi] = active;
    }

    public void IncrementMidiPianoKey(int midi, int trackIndex)
    {
        if (midi is < 0 or >= PitchConstants.MidiNoteCount)
            return;

        ActiveMidiPianoKeyCounts[midi]++;
        LastMidiPianoKeyTrack[midi] = trackIndex;
    }

    public void DecrementMidiPianoKey(int midi)
    {
        if (midi is < 0 or >= PitchConstants.MidiNoteCount)
            return;

        if (ActiveMidiPianoKeyCounts[midi] > 0)
            ActiveMidiPianoKeyCounts[midi]--;
    }

    public bool IsUserPianoKeyActive(int midi)
        => midi is >= 0 and < PitchConstants.MidiNoteCount && ActiveUserPianoKeys[midi];

    public int GetMidiPianoKeyCount(int midi)
        => midi is >= 0 and < PitchConstants.MidiNoteCount ? ActiveMidiPianoKeyCounts[midi] : 0;

    public int GetLastMidiPianoKeyTrack(int midi)
        => midi is >= 0 and < PitchConstants.MidiNoteCount ? LastMidiPianoKeyTrack[midi] : 0;

    public void ClearUserPianoKeys()
        => Array.Clear(ActiveUserPianoKeys);

    public void ClearAllPianoKeys()
    {
        Array.Clear(ActiveUserPianoKeys);
        Array.Clear(ActiveMidiPianoKeyCounts);
        Array.Clear(LastMidiPianoKeyTrack);
    }

    public bool IsArmed { get; set; }
    public bool IsPerforming { get; set; }
    public int ActivePageIndex { get; set; }
    public int ActiveSlotIndex { get; set; }
    public ChordQualityModifier ActiveModifiers { get; set; }
    public int HammerOnSemitones { get; set; }
    public ResolvedChord? LastResolvedChord { get; set; }
    public string LastNetworkNote { get; set; } = "-";
    public byte LastNetworkWire { get; set; }
    public string LastError { get; set; } = string.Empty;
    public long TotalNotesDispatched { get; set; }

    public void NotifyStringPlucked(int stringIndex, double nowMs)
    {
        if (stringIndex is < 0 or >= PitchConstants.StringCount)
            return;

        stringEnergy[stringIndex] = 1.0;
        stringLastPluckMs[stringIndex] = nowMs;
    }

    public void NotifyAllDamped()
    {
        for (var i = 0; i < PitchConstants.StringCount; i++)
            stringEnergy[i] = 0.0;
    }

    public void DecayEnergies(double deltaSeconds)
    {
        if (deltaSeconds <= 0)
            return;

        var decay = Math.Exp(-deltaSeconds * 3.8);
        for (var i = 0; i < PitchConstants.StringCount; i++)
        {
            stringEnergy[i] *= decay;
            if (stringEnergy[i] < 0.01)
                stringEnergy[i] = 0.0;
        }
    }

    public double GetStringEnergy(int stringIndex)
        => stringIndex is >= 0 and < PitchConstants.StringCount ? stringEnergy[stringIndex] : 0.0;

    public double GetStringLastPluckMs(int stringIndex)
        => stringIndex is >= 0 and < PitchConstants.StringCount ? stringLastPluckMs[stringIndex] : 0.0;
}
