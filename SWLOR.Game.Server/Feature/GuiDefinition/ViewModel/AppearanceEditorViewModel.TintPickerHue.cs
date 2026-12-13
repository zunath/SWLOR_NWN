using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    /// <summary>
    /// The native picker re-derives its hue from the 8-bit colour on every drag step, so a slow
    /// drag on its square walks the hue away from the one the player chose (worst near greys,
    /// where 8-bit channels carry almost no hue). The editor keeps the hue at full precision:
    /// a drag on the square only changes saturation and value, and the corrected colour is sent
    /// back so the picker keeps showing the chosen hue.
    /// </summary>
    public partial class AppearanceEditorViewModel
    {
        // Below this chroma the hue bar's position is more precise than the hue the colour carries.
        private const int MinimumHueChroma = 8;

        private double? _tintPickerHue;
        private bool _tintPickerHoldsHue;
        private bool _tintPickerSetsHue;
        private int _tintPickerHueChroma;

        private AppearanceTintPickerLayout TintPickerLayout =>
            IsEquipmentSelected ? AppearanceTintPickerLayout.Equipment : AppearanceTintPickerLayout.Body;

        /// <summary>
        /// Records which part of the picker a left press landed on, before the press's colour applies.
        /// </summary>
        private void PrepareTintPickerGesture(float x)
        {
            var layout = TintPickerLayout;
            _tintPickerHoldsHue = layout.IsOnSquare(x);
            _tintPickerSetsHue = layout.IsOnHueBar(x);
            _tintPickerHueChroma = 0;
        }

        private void EndTintPickerHueGesture()
        {
            _tintPickerHoldsHue = false;
            _tintPickerSetsHue = false;
            _tintPickerHueChroma = 0;
        }

        /// <summary>
        /// A hue bar release names the hue exactly, even for colours too grey to carry one.
        /// </summary>
        private void ReleaseTintPickerHueBar(float y)
        {
            if (_tintPickerSetsHue && _tintPickerHueChroma < MinimumHueChroma)
                _tintPickerHue = TintPickerLayout.GetHueBarHue(y);
        }

        /// <summary>
        /// The colour a picker drag should apply. A drag on the square keeps the held hue; any other
        /// colour with a hue becomes the held hue.
        /// </summary>
        private GuiColor ResolveTintPickerColor(GuiColor reported)
        {
            var color = new TintMapColor(reported.R, reported.G, reported.B);
            if (_tintPickerHoldsHue && _tintPickerHue is { } hue)
            {
                color = TintMapColorHue.WithHue(color, hue);
                return color.Red == reported.R && color.Green == reported.G && color.Blue == reported.B
                    ? reported
                    : new GuiColor(color.Red, color.Green, color.Blue);
            }

            if (TintMapColorHue.TryGetHue(color, out var reportedHue))
            {
                _tintPickerHue = reportedHue;
                _tintPickerHueChroma = TintMapColorHue.GetChroma(color);
            }

            return reported;
        }

        /// <summary>
        /// A colour the server shows in the picker carries the hue the picker will derive from it.
        /// A black, grey or near-grey colour cannot name a hue (the native square turns red on it),
        /// so it keeps the hue already held: dragging out of it returns to the player's hue, not red.
        /// </summary>
        private void LoadTintPickerHue(GuiColor color)
        {
            if (color == null)
                return;

            var loaded = new TintMapColor(color.R, color.G, color.B);
            if (TintMapColorHue.TryGetHue(loaded, out var hue) &&
                (_tintPickerHue == null || TintMapColorHue.GetChroma(loaded) >= MinimumHueChroma))
                _tintPickerHue = hue;
        }

        /// <summary>
        /// Shows a corrected drag colour in the picker without ending the drag or echoing a watch.
        /// </summary>
        private void PublishTintPickerColor(GuiColor color)
        {
            SynchronizeTintControlBindings(() => Set(color, nameof(SelectedTintColor)));
        }
    }
}
