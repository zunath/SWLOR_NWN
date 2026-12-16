using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorAreaSettingsTests
{
    private static readonly string[] Climates = { "None", "Viscara", "Hutlar" };

    private static AreaEditorAreaSettings Sample()
    {
        return new AreaEditorAreaSettings
        {
            DayNightCycle = 1,
            SunAmbientColor = 0x112233,
            SunDiffuseColor = 0x445566,
            MoonAmbientColor = 0x010203,
            MoonDiffuseColor = 0x040506,
            SunFogColor = 0x203040,
            MoonFogColor = 0x506070,
            SunFogAmount = 37,
            MoonFogAmount = 61,
            Skybox = 4,
            Weather = 1,
            WindPower = 2,
            MusicDay = 12,
            MusicNight = 13,
            MusicBattle = 14,
            AmbientDay = 5,
            AmbientNight = 6,
            AmbientDayVolume = 80,
            AmbientNightVolume = 90,
            PvP = 2,
            NoRest = true,
            Climate = "Viscara"
        };
    }

    /// <summary>
    /// Checks settings an area already has compare as the same, so applying them again is not an edit:
    /// it must not mark the area as changed or make the DM its editor.
    /// </summary>
    [Test]
    public void SameAs_IsTrueOnlyWhenEverySettingMatches()
    {
        Sample().SameAs(Sample()).Should().BeTrue();
        Sample().SameAs(null).Should().BeFalse();

        foreach (var property in typeof(AreaEditorAreaSettings).GetProperties())
        {
            var changed = Sample();
            var value = property.GetValue(changed);
            property.SetValue(changed, value switch
            {
                int number => number + 1,
                bool flag => !flag,
                _ => "Hutlar"
            });

            Sample().SameAs(changed).Should().BeFalse($"{property.Name} differs");
        }
    }

    /// <summary>Checks values inside their ranges come through unchanged.</summary>
    [Test]
    public void Normalized_KeepsValuesInRange()
    {
        Sample().Normalized(Climates).SameAs(Sample()).Should().BeTrue();
    }

    /// <summary>
    /// Checks out-of-range values become what the area takes, so they compare against what the area
    /// reads back.
    /// </summary>
    [Test]
    public void Normalized_ClampsWhatAnAreaCannotTake()
    {
        var settings = Sample();
        settings.DayNightCycle = 9;
        settings.SunFogColor = unchecked((int)0xFF203040);
        settings.SunFogAmount = 500;
        settings.MoonFogAmount = -3;
        settings.Skybox = -1;
        settings.AmbientDayVolume = 400;
        settings.PvP = 12;
        settings.Climate = "Nowhere";

        var normalized = settings.Normalized(Climates);

        normalized.DayNightCycle.Should().Be(2);
        normalized.SunFogColor.Should().Be(0x203040);
        normalized.SunFogAmount.Should().Be(200);
        normalized.MoonFogAmount.Should().Be(0);
        normalized.Skybox.Should().Be(0);
        normalized.AmbientDayVolume.Should().Be(127);
        normalized.PvP.Should().Be(3);
        normalized.Climate.Should().Be("None", "a climate the game does not know leaves the weather alone");
    }
}
