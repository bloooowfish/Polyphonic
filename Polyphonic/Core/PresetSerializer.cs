using System.Text.Json;
using System.Text.Json.Serialization;

namespace Polyphonic.Core;

public static class PresetSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize(SongPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        var copy = preset.Clone();
        copy.Sanitize();
        return JsonSerializer.Serialize(copy, JsonOptions);
    }

    public static SongPreset Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Preset JSON cannot be empty.", nameof(json));

        var preset = JsonSerializer.Deserialize<SongPreset>(json, JsonOptions)
                     ?? throw new InvalidDataException("Failed to deserialize SongPreset JSON.");
        preset.Sanitize();
        return preset;
    }

    public static List<SongPreset> CreateBuiltInPresets()
    {
        var pop = new SongPreset
        {
            Title = "Pop Diatonic I-VI (Capo 0)",
            Author = "Polyphonic",
            InstrumentRowId = 3,
            Instrument = "Lute (Steel Guitar)",
            Tuning = (int[])PitchConstants.StandardTuning.Clone(),
            Capo = 0,
            RegisterMode = RegisterMode.WrittenPlus12,
            OutOfRangePolicy = OutOfRangePolicy.FoldOctave,
            NetworkStrumIntervalMs = 50,
            LocalStrumDelayMs = 24,
            UpStrumStringCount = 6,
            Pages =
            [
                new ChordBankPage
                {
                    Name = "C Major Diatonic",
                    Slots =
                    [
                        Slot("I", "C", [-1, 3, 2, 0, 1, 0], "011111"),
                        Slot("II", "Dm", [-1, -1, 0, 2, 3, 1], "001111"),
                        Slot("III", "Em", [0, 2, 2, 0, 0, 0], "111111"),
                        Slot("IV", "F", [1, 3, 3, 2, 1, 1], "111111"),
                        Slot("V", "G", [3, 2, 0, 0, 0, 3], "111111"),
                        Slot("VI", "Am", [-1, 0, 2, 2, 1, 0], "011111"),
                    ],
                },
                new ChordBankPage
                {
                    Name = "G Major Diatonic",
                    Slots =
                    [
                        Slot("I", "G", [3, 2, 0, 0, 3, 3], "111111"),
                        Slot("II", "Am7", [-1, 0, 2, 0, 1, 0], "011111"),
                        Slot("III", "Bm", [-1, 2, 4, 4, 3, 2], "011111"),
                        Slot("IV", "Cadd9", [-1, 3, 2, 0, 3, 3], "011111"),
                        Slot("V", "D", [-1, -1, 0, 2, 3, 2], "001111"),
                        Slot("VI", "Em7", [0, 2, 2, 0, 3, 3], "111111"),
                    ],
                },
                CreateDefaultOpenPage("Extensions"),
                CreateDefaultOpenPage("Sus & Slash"),
                CreateDefaultOpenPage("Custom Bank"),
            ],
        };

        var rock = new SongPreset
        {
            Title = "Rock Power Chords (Low)",
            Author = "Polyphonic",
            InstrumentRowId = 24,
            Instrument = "Electric Guitar: Overdriven",
            Tuning = (int[])PitchConstants.StandardTuning.Clone(),
            Capo = 0,
            RegisterMode = RegisterMode.SongConsistentLow,
            OutOfRangePolicy = OutOfRangePolicy.FoldOctave,
            NetworkStrumIntervalMs = 50,
            LocalStrumDelayMs = 15,
            UpStrumStringCount = 6,
            Pages =
            [
                new ChordBankPage
                {
                    Name = "Power Chords",
                    Slots =
                    [
                        Slot("I", "E5", [0, 2, 2, -1, -1, -1], "111000"),
                        Slot("II", "G5", [3, 5, 5, -1, -1, -1], "111000"),
                        Slot("III", "A5", [-1, 0, 2, 2, -1, -1], "011100"),
                        Slot("IV", "B5", [-1, 2, 4, 4, -1, -1], "011100"),
                        Slot("V", "C5", [-1, 3, 5, 5, -1, -1], "011100"),
                        Slot("VI", "D5", [-1, 5, 7, 7, -1, -1], "011100"),
                    ],
                },
                new ChordBankPage
                {
                    Name = "High Barre",
                    Slots =
                    [
                        Slot("I", "F#5", [2, 4, 4, -1, -1, -1], "111000"),
                        Slot("II", "A5 (5th)", [5, 7, 7, -1, -1, -1], "111000"),
                        Slot("III", "B5 (7th)", [7, 9, 9, -1, -1, -1], "111000"),
                        Slot("IV", "C#5", [-1, 4, 6, 6, -1, -1], "011100"),
                        Slot("V", "D5 (10th)", [10, 12, 12, -1, -1, -1], "111000"),
                        Slot("VI", "E5 (12th)", [12, 14, 14, -1, -1, -1], "111000"),
                    ],
                },
                CreateDefaultOpenPage("Riff Bank"),
                CreateDefaultOpenPage("Lead Accents"),
                CreateDefaultOpenPage("Custom Bank"),
            ],
        };

        var presets = new List<SongPreset> { pop, rock };
        foreach (var preset in presets)
            preset.Sanitize();
        return presets;
    }

    private static ChordSlot Slot(string roman, string label, int[] frets, string mask) => new()
    {
        Roman = roman,
        Label = label,
        Frets = frets,
        StrumMask = mask,
    };

    private static ChordBankPage CreateDefaultOpenPage(string name) => new()
    {
        Name = name,
        Slots =
        [
            Slot("I", "Em7", [0, 2, 2, 0, 3, 3], "111111"),
            Slot("II", "Cadd9", [-1, 3, 2, 0, 3, 3], "011111"),
            Slot("III", "G", [3, 2, 0, 0, 3, 3], "111111"),
            Slot("IV", "D", [-1, -1, 0, 2, 3, 2], "001111"),
            Slot("V", "Am", [-1, 0, 2, 2, 1, 0], "011111"),
            Slot("VI", "F", [1, 3, 3, 2, 1, 1], "111111"),
        ],
    };
}
