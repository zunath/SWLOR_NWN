using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Nwn.Authoring.Areas.Editing;
using Nwn.Authoring.Areas.Tiles;

namespace SWLOR.Toolset.Shell.Views
{
    /// <summary>What the builder asked a resize to do.</summary>
    public sealed record AreaResizeRequest(int Width, int Height, AreaResizeAnchor Anchor);

    /// <summary>
    /// Asks for an area's new size and which part of it stays put, and says before anything
    /// happens how many tiles change and which placed objects would be deleted.
    /// </summary>
    public partial class AreaResizeDialog : Window
    {
        // North is the top row, as the map shows it from above.
        private static readonly (AreaResizeAnchor Anchor, string Glyph, string Tip)[] Anchors =
        {
            (AreaResizeAnchor.NorthWest, "↖", "Keep the north-west corner"),
            (AreaResizeAnchor.North, "↑", "Keep the north edge"),
            (AreaResizeAnchor.NorthEast, "↗", "Keep the north-east corner"),
            (AreaResizeAnchor.West, "←", "Keep the west edge"),
            (AreaResizeAnchor.Center, "●", "Keep the middle"),
            (AreaResizeAnchor.East, "→", "Keep the east edge"),
            (AreaResizeAnchor.SouthWest, "↙", "Keep the south-west corner"),
            (AreaResizeAnchor.South, "↓", "Keep the south edge"),
            (AreaResizeAnchor.SouthEast, "↘", "Keep the south-east corner"),
        };

        private readonly Func<int, int, AreaResizeAnchor, AreaResizePreview?> _preview;
        private readonly int _currentWidth;
        private readonly int _currentHeight;
        private AreaResizeAnchor _anchor = AreaResizeAnchor.SouthWest;

        public AreaResizeDialog() : this(1, 1, (_, _, _) => null) { }

        public AreaResizeDialog(int width, int height, Func<int, int, AreaResizeAnchor, AreaResizePreview?> preview)
        {
            _currentWidth = width;
            _currentHeight = height;
            _preview = preview;
            InitializeComponent();
            WidthBox.Value = width;
            HeightBox.Value = height;
            foreach (var (anchor, glyph, tip) in Anchors)
            {
                var button = new RadioButton
                {
                    Content = glyph,
                    GroupName = "anchor",
                    IsChecked = anchor == _anchor,
                    HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    Padding = new Avalonia.Thickness(4),
                    Tag = anchor,
                };
                ToolTip.SetTip(button, tip);
                button.IsCheckedChanged += (_, _) =>
                {
                    if (button.IsChecked == true)
                    {
                        _anchor = (AreaResizeAnchor)button.Tag!;
                        UpdatePreview();
                    }
                };
                AnchorGrid.Children.Add(button);
            }

            UpdatePreview();
        }

        private int NewWidth => (int)(WidthBox.Value ?? _currentWidth);

        private int NewHeight => (int)(HeightBox.Value ?? _currentHeight);

        private void OnSizeChanged(object? sender, NumericUpDownValueChangedEventArgs e)
        {
            // FormatString "0" shows a fraction rounded but keeps it as the value; store what is shown,
            // so the preview and the resize use the size on screen.
            if (sender is NumericUpDown box && e.NewValue is { } value && value != decimal.Truncate(value))
            {
                box.Value = decimal.Round(value, MidpointRounding.AwayFromZero);
                return;
            }

            UpdatePreview();
        }

        private void UpdatePreview()
        {
            if (PreviewText == null || ConfirmButton == null)
                return;

            var preview = _preview(NewWidth, NewHeight, _anchor);
            PreviewText.Foreground = null;
            ConfirmButton.IsEnabled = preview?.Outcome == AreaTileEditOutcome.Changed;
            ConfirmButton.Content = "Resize";
            if (preview == null)
            {
                PreviewText.Text = "This area's tiles cannot be read, so it cannot be resized.";
                return;
            }

            if (preview.Outcome == AreaTileEditOutcome.NoChange)
            {
                PreviewText.Text = $"The area is already {_currentWidth} x {_currentHeight}.";
                return;
            }

            if (preview.Outcome != AreaTileEditOutcome.Changed)
            {
                PreviewText.Text = "This size cannot be applied.";
                return;
            }

            var parts = new List<string>();
            if (preview.AddedTileCount > 0)
                parts.Add($"adds {preview.AddedTileCount} tiles of the tileset's default ground");
            if (preview.RemovedTileCount > 0)
                parts.Add($"removes {preview.RemovedTileCount} tiles");
            var text = $"{_currentWidth} x {_currentHeight} becomes {preview.NewWidth} x {preview.NewHeight}: " +
                       string.Join(" and ", parts) + ".";
            var removed = preview.RemovedInstances.Count;
            if (removed > 0)
            {
                text += $" {removed} placed object{(removed == 1 ? "" : "s")} outside the new edge will be deleted.";
                PreviewText.Foreground = Brushes.Orange;
                ConfirmButton.Content = $"Resize and delete {removed}";
            }

            PreviewText.Text = text + " Undo takes it back.";
        }

        private void OnConfirmClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
            Close(new AreaResizeRequest(NewWidth, NewHeight, _anchor));

        private void OnCancelClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close(null);

        /// <summary>Shows the dialog; null when cancelled or when there is no window to own it.</summary>
        public static Task<AreaResizeRequest?> ShowAsync(
            string areaName,
            int width,
            int height,
            Func<int, int, AreaResizeAnchor, AreaResizePreview?> preview)
        {
            try
            {
                var owner = (Avalonia.Application.Current?.ApplicationLifetime
                    as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
                if (owner == null)
                    return Task.FromResult<AreaResizeRequest?>(null);

                var dialog = new AreaResizeDialog(width, height, preview);
                dialog.HeadlineText.Text = $"Resize {areaName}";
                return dialog.ShowDialog<AreaResizeRequest?>(owner);
            }
            catch
            {
                return Task.FromResult<AreaResizeRequest?>(null);
            }
        }
    }
}
