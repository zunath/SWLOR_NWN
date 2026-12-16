using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// Sizes a scrolling tab panel to its window. A group that scrolls gives its content no width to fill, so the client lays
    /// a tall tab out at its narrowest width however wide the window is (verified in the client 2026-12). The view model
    /// sends the tab again with the panel as wide as the window's content area whenever the tab or the window's width changes.
    /// </summary>
    public static class WindowWidthPanel
    {
        // The window's border and the standard layout's groups and padding, measured in the client at 1260 wide.
        public const float WindowChrome = 66f;

        // Composed layouts nest deeper than System.Text.Json's default of 64.
        private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 512 };
        private static readonly JsonSerializerOptions WriteOptions = new() { MaxDepth = 512 };

        /// <summary>The width a panel takes in a window <paramref name="windowWidth"/> wide.</summary>
        public static float For(float windowWidth) => Math.Max(0f, windowWidth - WindowChrome);

        /// <summary>
        /// Returns <paramref name="layoutJson"/> with the group whose id is <paramref name="panelId"/> set
        /// <paramref name="width"/> wide. A layout without that group comes back unchanged.
        /// </summary>
        public static string WithWidth(string layoutJson, string panelId, float width)
        {
            var root = JsonNode.Parse(layoutJson, documentOptions: ParseOptions);
            var panel = Find(root, panelId);
            if (panel == null)
                return layoutJson;

            panel["width"] = width;
            return root!.ToJsonString(WriteOptions);
        }

        private static JsonObject Find(JsonNode node, string id)
        {
            switch (node)
            {
                case JsonObject obj:
                    if (obj["id"] is JsonValue value && value.TryGetValue<string>(out var nodeId) && nodeId == id)
                        return obj;
                    foreach (var (_, child) in obj)
                    {
                        var found = Find(child, id);
                        if (found != null)
                            return found;
                    }
                    return null;
                case JsonArray array:
                    foreach (var child in array)
                    {
                        var found = Find(child, id);
                        if (found != null)
                            return found;
                    }
                    return null;
                default:
                    return null;
            }
        }
    }
}
