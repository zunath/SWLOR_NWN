using System;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Paging for a row of picture buttons that shows a fixed number of choices at a time.
    /// </summary>
    public static class AreaEditorPictureStrip
    {
        /// <summary>The first choice of the page that holds a choice.</summary>
        public static int PageStart(int choice, int perPage, int count)
        {
            if (perPage <= 0 || count <= 0)
                return 0;

            var held = Math.Clamp(choice, 0, count - 1);
            return held - held % perPage;
        }

        /// <summary>The first choice of the next page (step 1) or the one before (step -1); unchanged when there is none.</summary>
        public static int Step(int start, int step, int perPage, int count)
        {
            if (perPage <= 0 || count <= 0)
                return 0;

            var current = PageStart(start, perPage, count);
            var moved = current + Math.Sign(step) * perPage;
            return moved < 0 || moved >= count ? current : moved;
        }

        /// <summary>Whether a page exists in that direction.</summary>
        public static bool CanStep(int start, int step, int perPage, int count) =>
            Step(start, step, perPage, count) != PageStart(start, perPage, count);
    }
}
