using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;

namespace SWLOR.Toolset.Shell;

internal sealed class TestSetupWindow : Window
{
    internal TestSetupWindow(string message)
    {
        Title = "Test Module";
        Width = 600;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var close = new Button { Content = "Close", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 14,
            Children =
            {
                new TextBlock { Text = "Test Module stopped", FontWeight = FontWeight.SemiBold, FontSize = 18 },
                new ScrollViewer
                {
                    MaxHeight = 320,
                    Content = new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap }
                },
                close
            }
        };
    }

    internal static Task ShowAsync(string message) =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }
            ? new TestSetupWindow(message).ShowDialog(owner) : Task.CompletedTask;
}
