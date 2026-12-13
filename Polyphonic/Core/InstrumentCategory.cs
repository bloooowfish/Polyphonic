namespace Polyphonic.Core;

public enum InstrumentCategory
{
    ElectricGuitar = 0,
    KeysAndPlucked = 1,
    Strings = 2,
    Woodwinds = 3,
    Brass = 4,
    Percussion = 5,
    Other = 6,
}

public static class InstrumentClassifier
{
    public static InstrumentCategory Classify(PerformInstrumentInfo instrument)
    {
        ArgumentNullException.ThrowIfNull(instrument);

        if (instrument.PerformGroup == 1 || instrument.RowId is >= 24 and <= 28)
            return InstrumentCategory.ElectricGuitar;

        switch (instrument.RowId)
        {
            case 1 or 2 or 3 or 4:
                return InstrumentCategory.KeysAndPlucked;
            case >= 5 and <= 9:
            case 19:
                return InstrumentCategory.Woodwinds;
            case >= 10 and <= 14:
                return InstrumentCategory.Percussion;
            case >= 15 and <= 18:
                return InstrumentCategory.Brass;
            case >= 20 and <= 23:
                return InstrumentCategory.Strings;
        }

        return ClassifyByKeywords(instrument.Name, instrument.ScdPath);
    }

    public static string GetCategoryLocKey(InstrumentCategory category) => category switch
    {
        InstrumentCategory.ElectricGuitar => "inst.cat.guitar",
        InstrumentCategory.KeysAndPlucked => "inst.cat.keys_plucked",
        InstrumentCategory.Strings => "inst.cat.strings",
        InstrumentCategory.Woodwinds => "inst.cat.woodwinds",
        InstrumentCategory.Brass => "inst.cat.brass",
        InstrumentCategory.Percussion => "inst.cat.percussion",
        _ => "inst.cat.other",
    };

    private static InstrumentCategory ClassifyByKeywords(string? name, string? scdPath)
    {
        var combined = $"{name ?? string.Empty} {scdPath ?? string.Empty}".ToLowerInvariant();

        if (ContainsAny(combined, "electric guitar", "driveguitar", "cleanguitar", "muteguitar", "powerguitar", "fxguitar", "ギター", "기타"))
            return InstrumentCategory.ElectricGuitar;

        if (ContainsAny(combined, "piano", "harp", "lute", "fiddle", "organ", "harpsichord", "celesta", "steelguitar", "pizzicato", "ピアノ", "ハープ", "リュート", "피아노", "하프", "류트"))
            return InstrumentCategory.KeysAndPlucked;

        if (ContainsAny(combined, "violin", "viola", "cello", "contrabass", "double bass", "string", "ヴァイオリン", "ヴィオラ", "チェロ", "コントラバス", "바이올린", "비올라", "첼로", "베이스"))
            return InstrumentCategory.Strings;

        if (ContainsAny(combined, "flute", "oboe", "clarinet", "fife", "piccolo", "panpipe", "pan flute", "saxophone", "sax", "bassoon", "フルート", "オーボエ", "クラリネット", "サクソフォン", "サックス", "플루트", "오보에", "클라리넷", "색소폰"))
            return InstrumentCategory.Woodwinds;

        if (ContainsAny(combined, "trumpet", "trombone", "tuba", "horn", "flugel", "トランペット", "トロンボーン", "チューバ", "ホルン", "트럼펫", "트롬본", "튜바", "호른"))
            return InstrumentCategory.Brass;

        if (ContainsAny(combined, "drum", "cymbal", "timpani", "bongo", "snare", "perc", "taiko", "ドラム", "シンバル", "ティンパニ", "ボンゴ", "드럼", "심벌", "팀파니", "봉고"))
            return InstrumentCategory.Percussion;

        return InstrumentCategory.Other;
    }

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        for (var i = 0; i < needles.Length; i++)
        {
            if (haystack.Contains(needles[i], StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
