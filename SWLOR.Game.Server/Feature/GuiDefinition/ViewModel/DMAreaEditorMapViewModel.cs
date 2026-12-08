using System.Collections.Generic;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class DMAreaEditorMapViewModel : GuiViewModelBase<DMAreaEditorMapViewModel, GuiPayloadBase>,
        IGuiRefreshable<AreaEditorRefreshEvent>
    {
        public const string MapElement = "dmareaeditormap_content";
        public const string MapPartial = "DMAREAEDITORMAP_EMPTY";
        public const string CanvasElement = "dmareaeditormap_canvas";

        private const string NoAreaText = "Enter a custom area to see its map.";

        // Room the window needs around the drawn map: borders, the status line and the title bar.
        private const float WindowPaddingWidth = 72f;
        private const float WindowPaddingHeight = 152f;
        private const float MinimumWindowWidth = 420f;

        private string _areaId;
        private int _width;
        private int _height;
        private int _cellPixels;

        // The arrays the client already has, by bind name.
        private readonly Dictionary<string, string> _sent = new();

        public string StatusText
        {
            get => Get<string>();
            set => Set(value);
        }

        protected override void Initialize(GuiPayloadBase initialPayload)
        {
            _areaId = null;
            _sent.Clear();
            StatusText = NoAreaText;
            ShowCurrentArea();
        }

        public void Refresh(AreaEditorRefreshEvent payload)
        {
            var session = AreaEditor.GetCurrentSession(Player);
            if (session == null || session.Id != _areaId || payload.CurrentAreaChanged || payload.AreaListChanged)
            {
                ShowCurrentArea();
                return;
            }

            if (payload.AreaId != _areaId || payload.ToolChanged || payload.SettingsChanged || payload.ObjectsChanged) return;

            ShowTiles(session);
        }

        public Action OnMapMouseDown() => () =>
        {
            var payload = NuiGetEventPayload();
            if ((NuiMouseButton)JsonGetInt(JsonObjectGet(payload, "mouse_btn")) != NuiMouseButton.Left) return;

            var session = AreaEditor.GetCurrentSession(Player);
            if (session == null || session.Id != _areaId)
            {
                ShowCurrentArea();
                return;
            }

            // The click is on the map's list: its place counts from the list's corner.
            var position = JsonObjectGet(payload, "mouse_pos");
            var (x, y) = AreaEditorMapLayout.ToAreaPosition(
                JsonGetFloat(JsonObjectGet(position, "x")),
                JsonGetFloat(JsonObjectGet(position, "y")),
                _width,
                _height,
                _cellPixels);

            var message = AreaEditor.UseTool(Player, session, x, y);
            StatusText = string.IsNullOrEmpty(message) ? DescribeArea(session) : message;
        };

        // Draws the map of the custom area the DM is standing in, or the empty view when there is none.
        private void ShowCurrentArea()
        {
            var session = AreaEditor.GetCurrentSession(Player);
            if (session == null)
            {
                _areaId = null;
                StatusText = NoAreaText;
                ChangePartialView(MapElement, MapPartial);
                return;
            }

            var sizeChanged = session.Id != _areaId || session.Grid.Width != _width || session.Grid.Height != _height;
            _areaId = session.Id;
            _width = session.Grid.Width;
            _height = session.Grid.Height;
            _cellPixels = AreaEditorMapLayout.GetCellPixels(_width, _height);
            StatusText = DescribeArea(session);

            // Values first: the layout send republishes every bind the layout names.
            ShowTiles(session);
            if (!sizeChanged) return;

            SetGroupLayout(MapElement,
                JsonParse(AreaEditorMapLayout.Build(CanvasElement, _width, _height, _cellPixels)));
            Geometry = new GuiRectangle(
                Geometry.X,
                Geometry.Y,
                Math.Max(MinimumWindowWidth, _width * _cellPixels + WindowPaddingWidth),
                _height * _cellPixels + WindowPaddingHeight);
        }

        // Sends what the map draws. The whole area is worked out again on every change, and only the
        // arrays that differ from what the client already has are sent: a tile change touches its column's.
        private void ShowTiles(AreaEditorSession session)
        {
            var content = AreaEditorMapContent.Build(
                session.Grid,
                session.Tileset,
                AreaEditor.GetTilePicture,
                _cellPixels,
                AreaEditorMapLayout.GetBlocks(_width, _height, _cellPixels));

            foreach (var (bindName, json) in content.Binds)
                Send(bindName, json);
        }

        private void Send(string bindName, string json)
        {
            if (_sent.TryGetValue(bindName, out var last) && last == json) return;

            _sent[bindName] = json;
            Set(new GuiJsonText(json), bindName);
        }

        private static string DescribeArea(AreaEditorSession session)
        {
            return $"{session.Name} ({session.Grid.Width} x {session.Grid.Height})";
        }
    }
}
