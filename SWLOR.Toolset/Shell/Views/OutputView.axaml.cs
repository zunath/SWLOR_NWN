using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SWLOR.Toolset.Shell.Panels;

namespace SWLOR.Toolset.Shell.Views
{
    public partial class OutputView : UserControl
    {
        private INotifyCollectionChanged? _lines;
        private readonly OutputFollowState _follow = new();
        private ScrollViewer? _scroller;

        public OutputView()
        {
            InitializeComponent();
            LinesList.TemplateApplied += (_, e) => HookScroller(e.NameScope.Find<ScrollViewer>("PART_ScrollViewer"));
            DataContextChanged += (_, _) => HookLines();
        }

        /// <summary>Whether new lines currently scroll the list to the end (false while the user has scrolled up).</summary>
        internal bool IsFollowing => _follow.IsFollowing;

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            HookLines();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            if (_lines != null)
                _lines.CollectionChanged -= OnLinesChanged;
            _lines = null;
            base.OnDetachedFromVisualTree(e);
        }

        private void HookLines()
        {
            if (_lines != null)
                _lines.CollectionChanged -= OnLinesChanged;

            _lines = (DataContext as OutputViewModel)?.Lines;
            if (_lines != null)
                _lines.CollectionChanged += OnLinesChanged;
        }

        private void HookScroller(ScrollViewer? scroller)
        {
            if (_scroller != null)
                _scroller.ScrollChanged -= OnScrollChanged;

            _scroller = scroller;
            if (_scroller != null)
                _scroller.ScrollChanged += OnScrollChanged;
        }

        private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
        {
            if (_scroller == null)
                return;

            _follow.OnScrollChanged(
                _scroller.Offset.Y, _scroller.Extent.Height, _scroller.Viewport.Height,
                extentChanged: e.ExtentDelta.Y != 0, offsetChanged: e.OffsetDelta.Y != 0);
        }

        /// <summary>
        /// Scrolls the Output list to the newest line as entries arrive, unless the user has scrolled
        /// up to read. Posted so the new row is measured before scrolling, and so appends from
        /// background threads are marshaled safely.
        /// </summary>
        private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Add)
                return;

            Dispatcher.UIThread.Post(() =>
            {
                if (!_follow.IsFollowing)
                    return;

                _scroller?.ScrollToEnd();
                // The list virtualizes: when the viewer has not measured the new row yet,
                // ScrollToEnd stops short, so also ask for the last item explicitly.
                var count = LinesList.ItemCount;
                if (count > 0)
                    LinesList.ScrollIntoView(count - 1);
            }, DispatcherPriority.Background);
        }
    }
}
