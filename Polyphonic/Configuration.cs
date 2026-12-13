using Dalamud.Configuration;
using Dalamud.Game.ClientState.Keys;
using Polyphonic.Core;

namespace Polyphonic;

[Serializable]
public sealed class KeybindConfig
{
    // Left-hand chord designation
    public VirtualKey ChordSlot1 { get; set; } = VirtualKey.KEY_1;
    public VirtualKey ChordSlot2 { get; set; } = VirtualKey.KEY_2;
    public VirtualKey ChordSlot3 { get; set; } = VirtualKey.KEY_3;
    public VirtualKey ChordSlot4 { get; set; } = VirtualKey.KEY_4;
    public VirtualKey ChordSlot5 { get; set; } = VirtualKey.KEY_5;
    public VirtualKey ChordSlot6 { get; set; } = VirtualKey.KEY_6;
    public VirtualKey PagePrev { get; set; } = VirtualKey.Z;
    public VirtualKey PageNext { get; set; } = VirtualKey.X;

    // Live quality modifiers
    public VirtualKey ModMinor { get; set; } = VirtualKey.Q;
    public VirtualKey ModDom7 { get; set; } = VirtualKey.W;
    public VirtualKey ModMaj7 { get; set; } = VirtualKey.E;
    public VirtualKey ModSus4 { get; set; } = VirtualKey.R;
    public VirtualKey ModAdd9 { get; set; } = VirtualKey.T;
    public VirtualKey ModPower5 { get; set; } = VirtualKey.Y;

    // Capo adjustments
    public VirtualKey CapoDown { get; set; } = VirtualKey.OEM_MINUS;
    public VirtualKey CapoUp { get; set; } = VirtualKey.OEM_PLUS;

    // 6K home-row string plucks (S6 = Low E .. S1 = High E)
    public VirtualKey String6 { get; set; } = VirtualKey.S;
    public VirtualKey String5 { get; set; } = VirtualKey.D;
    public VirtualKey String4 { get; set; } = VirtualKey.F;
    public VirtualKey String3 { get; set; } = VirtualKey.J;
    public VirtualKey String2 { get; set; } = VirtualKey.K;
    public VirtualKey String1 { get; set; } = VirtualKey.L;

    // Strumming & articulations
    public VirtualKey DownStrum { get; set; } = VirtualKey.SPACE;
    public VirtualKey UpStrum { get; set; } = VirtualKey.H;
    public VirtualKey HammerOn1 { get; set; } = VirtualKey.U;
    public VirtualKey HammerOn2 { get; set; } = VirtualKey.I;
    public VirtualKey PalmMute { get; set; } = VirtualKey.A;
    public VirtualKey ArmToggle { get; set; } = VirtualKey.SCROLL;
    public VirtualKey ModeToggle { get; set; } = VirtualKey.OEM_3;

    public VirtualKey GetChordSlotKey(int index) => index switch
    {
        0 => ChordSlot1,
        1 => ChordSlot2,
        2 => ChordSlot3,
        3 => ChordSlot4,
        4 => ChordSlot5,
        5 => ChordSlot6,
        _ => VirtualKey.NO_KEY,
    };

    public void SetChordSlotKey(int index, VirtualKey key)
    {
        switch (index)
        {
            case 0: ChordSlot1 = key; break;
            case 1: ChordSlot2 = key; break;
            case 2: ChordSlot3 = key; break;
            case 3: ChordSlot4 = key; break;
            case 4: ChordSlot5 = key; break;
            case 5: ChordSlot6 = key; break;
        }
    }

    public VirtualKey GetStringKey(int stringIndex) => stringIndex switch
    {
        0 => String6,
        1 => String5,
        2 => String4,
        3 => String3,
        4 => String2,
        5 => String1,
        _ => VirtualKey.NO_KEY,
    };

    public void SetStringKey(int stringIndex, VirtualKey key)
    {
        switch (stringIndex)
        {
            case 0: String6 = key; break;
            case 1: String5 = key; break;
            case 2: String4 = key; break;
            case 3: String3 = key; break;
            case 4: String2 = key; break;
            case 5: String1 = key; break;
        }
    }

    public void ResetDefaults()
    {
        var fresh = new KeybindConfig();
        ChordSlot1 = fresh.ChordSlot1;
        ChordSlot2 = fresh.ChordSlot2;
        ChordSlot3 = fresh.ChordSlot3;
        ChordSlot4 = fresh.ChordSlot4;
        ChordSlot5 = fresh.ChordSlot5;
        ChordSlot6 = fresh.ChordSlot6;
        PagePrev = fresh.PagePrev;
        PageNext = fresh.PageNext;
        ModMinor = fresh.ModMinor;
        ModDom7 = fresh.ModDom7;
        ModMaj7 = fresh.ModMaj7;
        ModSus4 = fresh.ModSus4;
        ModAdd9 = fresh.ModAdd9;
        ModPower5 = fresh.ModPower5;
        CapoDown = fresh.CapoDown;
        CapoUp = fresh.CapoUp;
        String6 = fresh.String6;
        String5 = fresh.String5;
        String4 = fresh.String4;
        String3 = fresh.String3;
        String2 = fresh.String2;
        String1 = fresh.String1;
        DownStrum = fresh.DownStrum;
        UpStrum = fresh.UpStrum;
        HammerOn1 = fresh.HammerOn1;
        HammerOn2 = fresh.HammerOn2;
        PalmMute = fresh.PalmMute;
        ArmToggle = fresh.ArmToggle;
        ModeToggle = fresh.ModeToggle;
    }

    public void Sanitize()
    {
        if (ArmToggle == VirtualKey.NO_KEY)
            ArmToggle = VirtualKey.SCROLL;
    }
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public const int MaxRecentMidiFiles = 30;

    public int Version { get; set; } = 1;

    public UiLanguage Language { get; set; } = UiLanguage.Auto;

    public UiAccentPreset AccentPreset { get; set; } = UiAccentPreset.Rose;

    public DispatchMode DispatchMode { get; set; } = DispatchMode.LocalPolyphonicHybrid;

    public LocalAudioBackend LocalAudioBackend { get; set; } = LocalAudioBackend.CustomScdMixer;

    public bool SyncCustomAudioWithGameVolume { get; set; } = true;

    public bool UnlockExtendedLocalRange { get; set; } = true;

    public bool AllowLocalPlayOutsidePerform { get; set; } = true;

    public bool FretSendToNetwork { get; set; } = true;

    public KeyboardSpan KeyboardSpan { get; set; } = KeyboardSpan.Keys61;

    public PlayMode PlayMode { get; set; } = PlayMode.Fret;

    public int Capo { get; set; } = 0;

    public int KeyboardOctaveShift { get; set; }

    public int MaxPolyphonyVoices { get; set; } = 128;

    public bool HideVanillaPerformanceUiWhenArmed { get; set; } = true;

    public bool KeyboardSendToNetwork { get; set; } = true;

    public bool MidiSendMainTrackToNetwork { get; set; }

    public string DefaultMidiDirectory { get; set; } = string.Empty;

    public string LastMidiFilePath { get; set; } = string.Empty;

    public List<string> FavoriteMidiFiles { get; set; } = [];

    public List<string> RecentMidiFiles { get; set; } = [];

    public List<string> PinnedMidiFolders { get; set; } = [];

    public float MidiExplorerHeight { get; set; } = 260f;

    public float MidiSidebarWidth { get; set; } = 165f;

    public RegisterMode RegisterMode { get; set; } = RegisterMode.WrittenPlus12;

    public OutOfRangePolicy OutOfRangePolicy { get; set; } = OutOfRangePolicy.FoldOctave;

    public int NetworkStrumIntervalMs { get; set; } = 50;

    public int LocalStrumDelayMs { get; set; } = 22;

    public int ChordThinningMaxStrings { get; set; } = 6;

    public int UpStrumStringCount { get; set; } = 6;

    public int AutoReleaseGateMs { get; set; } = 450;

    public SustainMode SustainMode { get; set; } = SustainMode.LetRing;

    public ChordTransitionMode ChordTransition { get; set; } = ChordTransitionMode.Seamless;

    public bool DampOnChordChange { get; set; } = false;

    public int LetRingDecayMs { get; set; } = 3000;

    public int MaxSustainMs { get; set; } = 0;

    public int ReleaseFadeMs { get; set; } = 180;

    public float LocalVolume { get; set; } = 1.0f;

    public bool LatchChords { get; set; } = true;

    public bool CaptureMouseStrums { get; set; }

    public bool AutoOpenHudOnPerform { get; set; } = true;

    public bool CompactHudMode { get; set; }

    public bool FlipStringOrder { get; set; }

    public bool DampOnPickSwipeRelease { get; set; }

    public bool SuppressNativeLocalAudioInHybrid { get; set; } = true;

    public bool BlockNativePerfKeybindsWhenArmed { get; set; } = true;

    public bool ConsumePluginKeybindsWhenArmed { get; set; } = true;

    public uint SelectedInstrumentRowId { get; set; } = 24;

    public string SelectedPresetName { get; set; } = "Pop Diatonic I-VI (Capo 0)";

    public List<SongPreset> Presets { get; set; } = [];

    public KeybindConfig Keybinds { get; set; } = new();

    public void Sanitize()
    {
        if (!Enum.IsDefined(Language))
            Language = UiLanguage.Auto;
        if (!Enum.IsDefined(AccentPreset))
            AccentPreset = UiAccentPreset.Rose;
        Capo = Math.Clamp(Capo, -12, 24);
        if (!Enum.IsDefined(LocalAudioBackend))
            LocalAudioBackend = LocalAudioBackend.CustomScdMixer;
        if (!Enum.IsDefined(PlayMode))
            PlayMode = PlayMode.Fret;
        if (!Enum.IsDefined(KeyboardSpan))
            KeyboardSpan = KeyboardSpan.Keys61;
        if (!Enum.IsDefined(RegisterMode))
            RegisterMode = RegisterMode.WrittenPlus12;
        if (!Enum.IsDefined(OutOfRangePolicy))
            OutOfRangePolicy = OutOfRangePolicy.FoldOctave;
        KeyboardOctaveShift = UnlockExtendedLocalRange
            ? Math.Clamp(KeyboardOctaveShift, -3, 3)
            : Math.Clamp(KeyboardOctaveShift, -1, 1);
        MaxPolyphonyVoices = Math.Clamp(MaxPolyphonyVoices, 8, 256);
        DefaultMidiDirectory = (DefaultMidiDirectory ?? string.Empty).Trim();
        LastMidiFilePath ??= string.Empty;
        FavoriteMidiFiles = SanitizeDistinctPaths(FavoriteMidiFiles);
        RecentMidiFiles = SanitizeDistinctPaths(RecentMidiFiles, MaxRecentMidiFiles);
        PinnedMidiFolders = SanitizeDistinctFolderPaths(PinnedMidiFolders);
        MidiExplorerHeight = float.IsFinite(MidiExplorerHeight) && MidiExplorerHeight > 0f
            ? Math.Clamp(MidiExplorerHeight, 130f, 620f)
            : 260f;
        MidiSidebarWidth = float.IsFinite(MidiSidebarWidth) && MidiSidebarWidth > 0f
            ? Math.Clamp(MidiSidebarWidth, 130f, 280f)
            : 165f;
        NetworkStrumIntervalMs = Math.Clamp(NetworkStrumIntervalMs, 50, 250);
        LocalStrumDelayMs = Math.Clamp(LocalStrumDelayMs, 0, 150);
        ChordThinningMaxStrings = Math.Clamp(ChordThinningMaxStrings, 3, 6);
        UpStrumStringCount = Math.Clamp(UpStrumStringCount, 3, 6);
        AutoReleaseGateMs = Math.Clamp(AutoReleaseGateMs, 50, 10000);
        if (!Enum.IsDefined(SustainMode))
            SustainMode = SustainMode.LetRing;
        if (!Enum.IsDefined(ChordTransition))
            ChordTransition = ChordTransitionMode.Seamless;
        LetRingDecayMs = LetRingDecayMs <= 0 ? 3000 : Math.Clamp(LetRingDecayMs, 400, 15000);
        MaxSustainMs = MaxSustainMs <= 0 ? 0 : Math.Clamp(MaxSustainMs, 500, 60000);
        ReleaseFadeMs = Math.Clamp(ReleaseFadeMs, 10, 3000);
        LocalVolume = Math.Clamp(LocalVolume, 0.0f, 2.0f);

        if (SelectedInstrumentRowId == 0)
            SelectedInstrumentRowId = 24;

        Presets ??= [];
        if (Presets.Count == 0)
            Presets = PresetSerializer.CreateBuiltInPresets();

        foreach (var preset in Presets)
            preset.Sanitize();

        if (string.IsNullOrWhiteSpace(SelectedPresetName) ||
            Presets.All(p => !string.Equals(p.Title, SelectedPresetName, StringComparison.OrdinalIgnoreCase)))
        {
            SelectedPresetName = Presets[0].Title;
        }

        Keybinds ??= new KeybindConfig();
        Keybinds.Sanitize();
    }

    public bool IsFavoriteMidi(string? fullPath)
    {
        var normalized = (fullPath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalized))
            return false;

        FavoriteMidiFiles ??= [];
        return FavoriteMidiFiles.Any(p => string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public bool ToggleFavoriteMidi(string? fullPath)
    {
        var normalized = (fullPath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalized))
            return false;

        FavoriteMidiFiles ??= [];
        var idx = FavoriteMidiFiles.FindIndex(p => string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            FavoriteMidiFiles.RemoveAt(idx);
            return false;
        }

        FavoriteMidiFiles.Add(normalized);
        return true;
    }

    public void RecordRecentMidi(string? fullPath)
    {
        var normalized = (fullPath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalized))
            return;

        RecentMidiFiles ??= [];
        RecentMidiFiles.RemoveAll(p => string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase));
        RecentMidiFiles.Insert(0, normalized);
        if (RecentMidiFiles.Count > MaxRecentMidiFiles)
            RecentMidiFiles.RemoveRange(MaxRecentMidiFiles, RecentMidiFiles.Count - MaxRecentMidiFiles);
    }

    public bool RemoveRecentMidi(string? fullPath)
    {
        var normalized = (fullPath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalized) || RecentMidiFiles is null)
            return false;

        return RecentMidiFiles.RemoveAll(p => string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    public bool IsPinnedMidiFolder(string? directoryPath)
    {
        var normalized = NormalizeFolderPath(directoryPath);
        if (string.IsNullOrEmpty(normalized))
            return false;

        PinnedMidiFolders ??= [];
        return PinnedMidiFolders.Any(p => string.Equals(NormalizeFolderPath(p), normalized, StringComparison.OrdinalIgnoreCase));
    }

    public bool TogglePinnedMidiFolder(string? directoryPath)
    {
        var normalized = NormalizeFolderPath(directoryPath);
        if (string.IsNullOrEmpty(normalized))
            return false;

        PinnedMidiFolders ??= [];
        var idx = PinnedMidiFolders.FindIndex(p => string.Equals(NormalizeFolderPath(p), normalized, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            PinnedMidiFolders.RemoveAt(idx);
            return false;
        }

        PinnedMidiFolders.Add(normalized);
        return true;
    }

    public void Save()
    {
        Sanitize();
        PluginServices.PluginInterface?.SavePluginConfig(this);
    }

    private static List<string> SanitizeDistinctPaths(List<string>? source, int? maxCount = null)
    {
        var result = new List<string>();
        if (source is null)
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < source.Count; i++)
        {
            var item = (source[i] ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(item) || !seen.Add(item))
                continue;

            result.Add(item);
            if (maxCount.HasValue && result.Count >= maxCount.Value)
                break;
        }

        return result;
    }

    private static List<string> SanitizeDistinctFolderPaths(List<string>? source)
    {
        var result = new List<string>();
        if (source is null)
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < source.Count; i++)
        {
            var normalized = NormalizeFolderPath(source[i]);
            if (string.IsNullOrEmpty(normalized) || !seen.Add(normalized))
                continue;

            result.Add(normalized);
        }

        return result;
    }

    private static string NormalizeFolderPath(string? directoryPath)
    {
        var trimmed = (directoryPath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
            return string.Empty;

        var root = Path.GetPathRoot(trimmed);
        if (!string.IsNullOrEmpty(root) && string.Equals(trimmed, root, StringComparison.OrdinalIgnoreCase))
            return trimmed;

        var withoutTrailing = trimmed.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (withoutTrailing.Length == 2 && withoutTrailing[1] == ':')
            return withoutTrailing + Path.DirectorySeparatorChar;

        return string.IsNullOrEmpty(withoutTrailing) ? trimmed : withoutTrailing;
    }
}
