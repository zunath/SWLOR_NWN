namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Picks where to send someone who is still inside a custom area that is closing. The engine drops
    /// a jump to a spot nobody can land on, such as a link end something now blocks, and an area cannot
    /// be destroyed while someone is inside, so each way out gets a few tries before the next one.
    /// </summary>
    public static class AreaEditorEvacuation
    {
        /// <param name="attempt">How many tries at closing the area came before this one.</param>
        /// <param name="triesPerWayOut">How many tries a way out gets before the next one is used.</param>
        /// <param name="hasLinkExit">Whether the area has a link that leads to an area that still exists.</param>
        public static AreaEditorWayOut GetWayOut(int attempt, int triesPerWayOut, bool hasLinkExit)
        {
            var tries = triesPerWayOut < 1 ? 1 : triesPerWayOut;
            var stage = (attempt < 0 ? 0 : attempt) / tries;
            if (!hasLinkExit) stage++;

            if (stage <= 0) return AreaEditorWayOut.LinkExit;
            return stage == 1 ? AreaEditorWayOut.OwnLocation : AreaEditorWayOut.ModuleStart;
        }
    }
}
