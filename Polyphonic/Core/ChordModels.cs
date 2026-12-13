namespace Polyphonic.Core;

public sealed class ChordSlot
{
    public string Roman { get; set; } = "I";

    public string Label { get; set; } = "Open";

    /// <summary>
    /// Fret per string in [S6, S5, S4, S3, S2, S1] order. -1 = muted, 0..24 = open/fretted.
    /// </summary>
    public int[] Frets { get; set; } = [0, 0, 0, 0, 0, 0];

    /// <summary>
    /// 6-character bitmask in [S6..S1] order ("111111" = all strings strummed, "0" = skip string on strum).
    /// </summary>
    public string StrumMask { get; set; } = "111111";

    public bool IsStringInStrumMask(int stringIndex)
    {
        if (stringIndex < 0 || stringIndex >= PitchConstants.StringCount)
            return false;

        if (string.IsNullOrEmpty(StrumMask) || stringIndex >= StrumMask.Length)
            return true;

        return StrumMask[stringIndex] != '0';
    }

    public ChordSlot Clone() => new()
    {
        Roman = Roman,
        Label = Label,
        Frets = Frets.Length == PitchConstants.StringCount ? (int[])Frets.Clone() : [0, 0, 0, 0, 0, 0],
        StrumMask = StrumMask,
    };

    public void Sanitize(int slotIndex)
    {
        string[] defaultRomans = ["I", "II", "III", "IV", "V", "VI"];
        if (string.IsNullOrWhiteSpace(Roman))
            Roman = defaultRomans[Math.Clamp(slotIndex, 0, 5)];
        if (string.IsNullOrWhiteSpace(Label))
            Label = Roman;

        if (Frets == null || Frets.Length != PitchConstants.StringCount)
        {
            var fixedFrets = new int[PitchConstants.StringCount];
            Array.Fill(fixedFrets, -1);
            if (Frets != null)
            {
                for (var i = 0; i < Math.Min(Frets.Length, PitchConstants.StringCount); i++)
                    fixedFrets[i] = Frets[i];
            }

            Frets = fixedFrets;
        }

        for (var i = 0; i < PitchConstants.StringCount; i++)
            Frets[i] = Frets[i] < 0 ? -1 : Math.Clamp(Frets[i], 0, 24);

        if (string.IsNullOrWhiteSpace(StrumMask))
        {
            StrumMask = "111111";
        }
        else
        {
            Span<char> normalized = stackalloc char[PitchConstants.StringCount];
            for (var i = 0; i < PitchConstants.StringCount; i++)
                normalized[i] = i < StrumMask.Length && StrumMask[i] == '0' ? '0' : '1';
            StrumMask = new string(normalized);
        }
    }
}

public sealed class ChordBankPage
{
    public string Name { get; set; } = "Page 1";

    public List<ChordSlot> Slots { get; set; } = [];

    public ChordBankPage Clone() => new()
    {
        Name = Name,
        Slots = Slots.Select(s => s.Clone()).ToList(),
    };

    public void Sanitize(int pageIndex)
    {
        if (string.IsNullOrWhiteSpace(Name))
            Name = $"Page {pageIndex + 1}";

        Slots ??= [];
        while (Slots.Count < PitchConstants.SlotsPerPage)
        {
            string[] romans = ["I", "II", "III", "IV", "V", "VI"];
            Slots.Add(new ChordSlot
            {
                Roman = romans[Slots.Count],
                Label = "Open",
                Frets = [0, 0, 0, 0, 0, 0],
                StrumMask = "111111",
            });
        }

        if (Slots.Count > PitchConstants.SlotsPerPage)
            Slots = Slots.Take(PitchConstants.SlotsPerPage).ToList();

        for (var i = 0; i < Slots.Count; i++)
            Slots[i].Sanitize(i);
    }
}

public sealed class SongPreset
{
    public int SchemaVersion { get; set; } = 1;

    public string Title { get; set; } = "Untitled Preset";

    public string Author { get; set; } = "Player";

    public uint InstrumentRowId { get; set; } = 24;

    public string Instrument { get; set; } = "Electric Guitar: Overdriven";

    public int[] Tuning { get; set; } = (int[])PitchConstants.StandardTuning.Clone();

    public int Capo { get; set; }

    public RegisterMode RegisterMode { get; set; } = RegisterMode.WrittenPlus12;

    public OutOfRangePolicy OutOfRangePolicy { get; set; } = OutOfRangePolicy.FoldOctave;

    public int NetworkStrumIntervalMs { get; set; } = 50;

    public int LocalStrumDelayMs { get; set; } = 22;

    public int UpStrumStringCount { get; set; } = 6;

    public List<ChordBankPage> Pages { get; set; } = [];

    public SongPreset Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        Title = Title,
        Author = Author,
        InstrumentRowId = InstrumentRowId,
        Instrument = Instrument,
        Tuning = Tuning.Length == PitchConstants.StringCount ? (int[])Tuning.Clone() : (int[])PitchConstants.StandardTuning.Clone(),
        Capo = Capo,
        RegisterMode = RegisterMode,
        OutOfRangePolicy = OutOfRangePolicy,
        NetworkStrumIntervalMs = NetworkStrumIntervalMs,
        LocalStrumDelayMs = LocalStrumDelayMs,
        UpStrumStringCount = UpStrumStringCount,
        Pages = Pages.Select(p => p.Clone()).ToList(),
    };

    public void Sanitize()
    {
        SchemaVersion = Math.Max(1, SchemaVersion);
        if (string.IsNullOrWhiteSpace(Title))
            Title = "Untitled Preset";
        if (string.IsNullOrWhiteSpace(Author))
            Author = "Player";
        if (string.IsNullOrWhiteSpace(Instrument))
            Instrument = "Electric Guitar: Overdriven";
        if (InstrumentRowId == 0)
            InstrumentRowId = 24;

        if (Tuning == null || Tuning.Length != PitchConstants.StringCount)
            Tuning = (int[])PitchConstants.StandardTuning.Clone();
        else
        {
            for (var i = 0; i < PitchConstants.StringCount; i++)
                Tuning[i] = Math.Clamp(Tuning[i], 12, 96);
        }

        Capo = Math.Clamp(Capo, -12, 24);
        if (!Enum.IsDefined(RegisterMode))
            RegisterMode = RegisterMode.WrittenPlus12;
        if (!Enum.IsDefined(OutOfRangePolicy))
            OutOfRangePolicy = OutOfRangePolicy.FoldOctave;
        NetworkStrumIntervalMs = Math.Clamp(NetworkStrumIntervalMs, 50, 250);
        LocalStrumDelayMs = Math.Clamp(LocalStrumDelayMs, 0, 150);
        UpStrumStringCount = Math.Clamp(UpStrumStringCount, 3, 6);

        Pages ??= [];
        if (Pages.Count == 0)
            Pages.Add(new ChordBankPage { Name = "Main" });
        if (Pages.Count > PitchConstants.MaxPageCount)
            Pages = Pages.Take(PitchConstants.MaxPageCount).ToList();

        for (var i = 0; i < Pages.Count; i++)
            Pages[i].Sanitize(i);
    }
}

public readonly record struct ResolvedString(
    int StringIndex,
    int StringNumber,
    int Fret,
    int RawMidi,
    int MappedMidi,
    int FfxivOffset,
    byte WireNote,
    string NoteName,
    bool IsMuted,
    int FoldDirection,
    bool IsHammerOn);

public sealed record ResolvedChord(
    string Label,
    int EffectiveCapo,
    int EffectiveShift,
    ChordQualityModifier AppliedModifiers,
    int HammerOnSemitones,
    ResolvedString[] Strings,
    bool HasFoldedStrings);
