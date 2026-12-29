using System.Collections.Generic;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Service.GuiService
{
    public class GuiConstructedWindow
    {
        public GuiWindowType Type { get; set; }
        public string WindowId { get; set; }
        public Json Window { get; set; }
        public CreatePlayerWindowDelegate CreatePlayerWindowAction { get; set; }

        /// <summary>
        /// The window's default geometry. Every read returns a separate copy: the template is shared by all players, so a
        /// window that changed the rectangle it was given would change the default size for everyone until a restart.
        /// </summary>
        public GuiRectangle InitialGeometry
        {
            get => _initialGeometry?.Copy();
            set => _initialGeometry = value?.Copy();
        }

        private GuiRectangle _initialGeometry;

        public Dictionary<string, Json> PartialViews { get; set; }
        public IReadOnlyList<string> LayoutFindings { get; set; }

        /// <summary>
        /// When true, the window stays open when its player changes areas.
        /// </summary>
        public bool KeepsOpenOnAreaChange { get; set; }

        /// <summary>
        /// The JSON text of each partial view, keyed by partial name.
        /// </summary>
        public IReadOnlyDictionary<string, string> PartialViewLayouts { get; set; }

        public GuiConstructedWindow(
            GuiWindowType type,
            string windowId,
            Json window,
            GuiRectangle initialGeometry,
            Dictionary<string, Json> partialViews,
            IReadOnlyList<string> layoutFindings,
            IReadOnlyDictionary<string, string> partialViewLayouts,
            CreatePlayerWindowDelegate createPlayerWindowAction)
        {
            Type = type;
            WindowId = windowId;
            Window = window;
            InitialGeometry = initialGeometry;
            PartialViews = partialViews;
            LayoutFindings = layoutFindings;
            PartialViewLayouts = partialViewLayouts;
            CreatePlayerWindowAction = createPlayerWindowAction;
        }
    }
}
