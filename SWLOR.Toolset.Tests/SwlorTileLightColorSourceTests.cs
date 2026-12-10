using Avalonia.Media;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Toolset.Domain.GameData.TwoDa;
using SWLOR.Toolset.Editors;

namespace SWLOR.Toolset.Tests
{
    /// <summary>
    /// The tile inspector offers only real lightcolor.2da rows, under their own row ids, and no
    /// colours at all when the table cannot show which rows are real.
    /// </summary>
    [TestFixture]
    public class SwlorTileLightColorSourceTests
    {
        private string _directory = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "swlor-lightcolor-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        [Test]
        public void PlaceholderRowsAreSkippedAndRealRowsKeepTheirIds()
        {
            var colors = Load(
                "       RED   GREEN  BLUE  LABEL        TOOLSETRED  TOOLSETGREEN  TOOLSETBLUE",
                "0      0.00  0.00   0.00  Black        0.00        0.00          0.00",
                "1      ****  ****   ****  DELETED      ****        ****          ****",
                "2      1.20  1.20   1.20  ****         0.66        0.66          0.66",
                "3      2.00  0.00   abc   BadBlue      1.00        0.00          0.00",
                "4      2.00  2.00   2.00  BrightWhite  1.00        1.00          1.00");

            colors.Select(color => (color.Id, color.Label)).Should().Equal((0, "Black"), (4, "BrightWhite"));
            colors[1].Color.Should().Be(Color.FromRgb(255, 255, 255));
        }

        [Test]
        public void WithoutToolsetColumnsTheSwatchIsTheHalvedIntensity()
        {
            var colors = Load(
                "       RED   GREEN  BLUE  LABEL",
                "0      1.00  0.50   2.00  Mixed");

            colors.Should().ContainSingle().Which.Color.Should().Be(Color.FromRgb(128, 64, 255));
        }

        [Test]
        public void ATableWithoutItsIntensityColumnsOffersNoColours()
        {
            Load(
                "       LABEL        TOOLSETRED  TOOLSETGREEN  TOOLSETBLUE",
                "0      Black        0.00        0.00          0.00").Should().BeEmpty();
        }

        private IReadOnlyList<Nwn.Toolset.Avalonia.Areas.Tiles.TileLightColor> Load(params string[] lines)
        {
            File.WriteAllText(
                Path.Combine(_directory, "lightcolor.2da"),
                "2DA V2.0\r\n\r\n" + string.Join("\r\n", lines) + "\r\n");
            return new SwlorTileLightColorSource(new TwoDaService(_directory)).GetColors();
        }
    }
}
