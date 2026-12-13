using System.Text.RegularExpressions;
using Polyphonic.Core;
using Polyphonic.Windows;

namespace Polyphonic.Tests;

public partial class LocalizationTests
{
    [GeneratedRegex(@"\{(\d+)(?::[^}]*)?\}", RegexOptions.Compiled)]
    private static partial Regex PlaceholderRegex();

    [Fact]
    public void LocaleTables_LoadAllThreeAndHaveFullKeyParity()
    {
        var en = Loc.GetTable("en");
        var ko = Loc.GetTable("ko");
        var ja = Loc.GetTable("ja");

        Assert.True(en.Count > 100, $"Expected > 100 keys in en.json, found {en.Count}");
        Assert.Equal(en.Count, ko.Count);
        Assert.Equal(en.Count, ja.Count);

        var enKeys = en.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var koKeys = ko.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var jaKeys = ja.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();

        Assert.Equal(enKeys, koKeys);
        Assert.Equal(enKeys, jaKeys);

        foreach (var key in enKeys)
        {
            Assert.False(string.IsNullOrWhiteSpace(en[key]), $"Blank value in en.json for '{key}'");
            Assert.False(string.IsNullOrWhiteSpace(ko[key]), $"Blank value in ko.json for '{key}'");
            Assert.False(string.IsNullOrWhiteSpace(ja[key]), $"Blank value in ja.json for '{key}'");

            var expectedPlaceholders = ExtractPlaceholderIndices(en[key]);
            Assert.Equal(expectedPlaceholders, ExtractPlaceholderIndices(ko[key]));
            Assert.Equal(expectedPlaceholders, ExtractPlaceholderIndices(ja[key]));
        }
    }

    [Theory]
    [InlineData("ko", "English", "ko")]
    [InlineData("ko-KR", "Japanese", "ko")]
    [InlineData("ja", "English", "ja")]
    [InlineData("ja_JP", "English", "ja")]
    [InlineData("en", "Japanese", "en")]
    [InlineData("de", "Japanese", "ja")]
    [InlineData(null, "Japanese", "ja")]
    [InlineData("", "Korean", "ko")]
    [InlineData(null, "English", "en")]
    [InlineData("fr", "French", "en")]
    public void Loc_ResolveAutoLanguageCode_HandlesDalamudAndClientFallbacks(
        string? dalamudUiLang,
        string? clientLangName,
        string expected)
    {
        Assert.Equal(expected, Loc.ResolveAutoLanguageCode(dalamudUiLang, clientLangName));
    }

    [Fact]
    public void Loc_Apply_SwitchesActiveLanguageAndFormatsSafely()
    {
        try
        {
            Loc.Apply(UiLanguage.Korean);
            Assert.Equal("ko", Loc.ActiveCode);
            Assert.Equal("MIDI 스튜디오", Loc.T("nav.midi_studio"));

            Loc.Apply(UiLanguage.Japanese);
            Assert.Equal("ja", Loc.ActiveCode);
            Assert.Equal("MIDI スタジオ", Loc.T("nav.midi_studio"));

            Loc.Apply(UiLanguage.English);
            Assert.Equal("en", Loc.ActiveCode);
            Assert.Equal("MIDI Studio", Loc.T("nav.midi_studio"));

            Assert.Equal("missing.sample.key", Loc.T("missing.sample.key"));
            Assert.Equal("02:05", Loc.FormatTime(125.9));
            Assert.Equal("00:00", Loc.FormatTime(-5.0));
        }
        finally
        {
            Loc.Apply(UiLanguage.English);
        }
    }

    [Fact]
    public void Configuration_Sanitize_ClampsInvalidLanguageAndAccent()
    {
        var cfg = new Configuration
        {
            Language = (UiLanguage)999,
            AccentPreset = (UiAccentPreset)(-4),
            ChordTransition = (ChordTransitionMode)42,
        };

        cfg.Sanitize();

        Assert.Equal(UiLanguage.Auto, cfg.Language);
        Assert.Equal(UiAccentPreset.Rose, cfg.AccentPreset);
        Assert.Equal(ChordTransitionMode.Seamless, cfg.ChordTransition);
    }

    [Fact]
    public void PolyTheme_SetAccent_SwitchesAcrossAllPresets()
    {
        try
        {
            foreach (var preset in Enum.GetValues<UiAccentPreset>())
            {
                PolyTheme.SetAccent(preset);
                Assert.Equal(preset, PolyTheme.ActiveAccent);
                Assert.Equal(PolyTheme.GetPresetPreviewColor(preset), PolyTheme.Accent);
            }
        }
        finally
        {
            PolyTheme.SetAccent(UiAccentPreset.Rose);
        }
    }

    private static int[] ExtractPlaceholderIndices(string template)
        => PlaceholderRegex()
            .Matches(template)
            .Select(m => int.Parse(m.Groups[1].Value))
            .Distinct()
            .OrderBy(x => x)
            .ToArray();
}
