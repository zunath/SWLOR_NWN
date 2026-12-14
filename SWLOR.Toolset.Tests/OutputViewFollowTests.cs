using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Toolset.Shell.Panels;
using SWLOR.Toolset.Shell.Views;
using SWLOR.Toolset.Workspace;

namespace SWLOR.Toolset.Tests
{
    /// <summary>The Output panel follows new lines until the reader scrolls up, and resumes at the bottom.</summary>
    public class OutputViewFollowTests
    {
        private static (Window Window, OutputView View, OutputLogService Log, ScrollViewer Scroller) Open()
        {
            var log = new OutputLogService();
            for (var i = 0; i < 100; i++)
                log.AppendLine("line " + i);

            var view = new OutputView { DataContext = new OutputViewModel(log) };
            var window = new Window { Content = view, Width = 400, Height = 120 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var scroller = view.GetVisualDescendants().OfType<ScrollViewer>().First();
            return (window, view, log, scroller);
        }

        private static void Settle()
        {
            for (var i = 0; i < 5; i++)
                Dispatcher.UIThread.RunJobs();
        }

        private static bool AtBottom(ScrollViewer scroller) =>
            scroller.Offset.Y + scroller.Viewport.Height >= scroller.Extent.Height - 2;

        [AvaloniaTest]
        public void NewLinesScrollTheListToTheNewestLine()
        {
            var (window, _, log, scroller) = Open();
            try
            {
                log.AppendLine("newest");
                Settle();

                scroller.Extent.Height.Should().BeGreaterThan(scroller.Viewport.Height);
                AtBottom(scroller).Should().BeTrue();
            }
            finally
            {
                window.Close();
            }
        }

        [AvaloniaTest]
        public void AReaderScrolledUpIsLeftAloneUntilTheyReturnToTheBottom()
        {
            var (window, view, log, scroller) = Open();
            try
            {
                log.AppendLine("first new");
                Settle();
                AtBottom(scroller).Should().BeTrue();

                scroller.Offset = scroller.Offset.WithY(0);
                Settle();
                view.IsFollowing.Should().BeFalse();

                log.AppendLine("while reading");
                Settle();
                scroller.Offset.Y.Should().Be(0, "a reader who scrolled up keeps their place");

                scroller.ScrollToEnd();
                Settle();
                view.IsFollowing.Should().BeTrue();

                log.AppendLine("after returning");
                Settle();
                AtBottom(scroller).Should().BeTrue();
            }
            finally
            {
                window.Close();
            }
        }
    }
}
