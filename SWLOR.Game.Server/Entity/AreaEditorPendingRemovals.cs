using System.Collections.Generic;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// The saved custom areas whose removal has started and is not finished: one record, read by its
    /// fixed Id, so finding it never depends on the search index. A delete writes the area's Id here
    /// before it removes anything, and the server removes whatever is listed here until it is gone,
    /// also after a restart. Link removals are recorded the same way.
    /// </summary>
    public class AreaEditorPendingRemovals : EntityBase
    {
        /// <summary>The Id of the one record of this type.</summary>
        public const string RecordId = "areaeditor-pending-removals";

        /// <summary>The Ids of the <see cref="AreaEditorSavedArea"/> records being removed.</summary>
        public List<string> AreaIds { get; set; }

        /// <summary>The links being removed from a saved area's listing, each as "area Id:link Id".</summary>
        public List<string> LinkKeys { get; set; }

        public AreaEditorPendingRemovals()
        {
            Id = RecordId;
            AreaIds = new List<string>();
            LinkKeys = new List<string>();
        }
    }
}
