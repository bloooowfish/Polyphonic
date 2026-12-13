using Polyphonic.Core;

namespace Polyphonic.Tests;

public class PresetSerializerTests
{
    [Fact]
    public void BuiltInPresets_HaveTwoValidFivePagePresets()
    {
        var presets = PresetSerializer.CreateBuiltInPresets();

        Assert.Equal(2, presets.Count);
        Assert.DoesNotContain(presets, p => p.Title.Contains("Akane", StringComparison.OrdinalIgnoreCase));
        foreach (var preset in presets)
        {
            Assert.Equal(PitchConstants.MaxPageCount, preset.Pages.Count);
            Assert.InRange(preset.Capo, -5, 12);
            Assert.InRange(preset.NetworkStrumIntervalMs, 50, 250);
            Assert.All(preset.Pages, page =>
            {
                Assert.Equal(PitchConstants.SlotsPerPage, page.Slots.Count);
                Assert.All(page.Slots, slot =>
                {
                    Assert.Equal(PitchConstants.StringCount, slot.Frets.Length);
                    Assert.Equal(PitchConstants.StringCount, slot.StrumMask.Length);
                });
            });
        }
    }

    [Fact]
    public void RoundTripSerializeDeserialize_PreservesFieldsAndSanitizesOutOfBounds()
    {
        var preset = PresetSerializer.CreateBuiltInPresets()[0];
        preset.Capo = 99;
        preset.NetworkStrumIntervalMs = 10;

        var json = PresetSerializer.Serialize(preset);
        var roundTrip = PresetSerializer.Deserialize(json);

        Assert.Equal(preset.Title, roundTrip.Title);
        Assert.Equal(24, roundTrip.Capo);
        Assert.Equal(50, roundTrip.NetworkStrumIntervalMs);
        Assert.Equal(5, roundTrip.Pages.Count);
        Assert.Equal("Em", roundTrip.Pages[0].Slots[2].Label);
        Assert.Equal([0, 2, 2, 0, 0, 0], roundTrip.Pages[0].Slots[2].Frets);
    }
}
