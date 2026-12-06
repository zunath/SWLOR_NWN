using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Toolset.Shell.Views;

namespace SWLOR.Toolset.Tests
{
    /// <summary>The resize dialog previews and applies the whole tile count its boxes show.</summary>
    public class AreaResizeDialogTests
    {
        [AvaloniaTest]
        public void AFractionalSizeIsStoredAsTheWholeNumberItShows()
        {
            var previewed = new List<(int Width, int Height)>();
            var dialog = new AreaResizeDialog(4, 4, (width, height, _) =>
            {
                previewed.Add((width, height));
                return null;
            });
            var widthBox = dialog.FindControl<NumericUpDown>("WidthBox")!;
            var heightBox = dialog.FindControl<NumericUpDown>("HeightBox")!;

            widthBox.Value = 2.7m;
            heightBox.Value = 5.2m;

            widthBox.Value.Should().Be(3m);
            heightBox.Value.Should().Be(5m);
            widthBox.ParsingNumberStyle.Should().Be(System.Globalization.NumberStyles.Integer, "a typed fraction is not accepted");
            previewed[^1].Should().Be((3, 5));
            previewed.Should().NotContain(size => size.Width == 2, "the hidden fraction is never previewed");
        }
    }
}
