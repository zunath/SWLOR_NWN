using System.Collections.Generic;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class CityGazetteViewModel : GuiViewModelBase<CityGazetteViewModel, CityGazettePayload>
    {
        public const string MainContentElement = "citygazette_content";
        public const string MainContentPartial = "CITYGAZETTE_MAIN";

        private string _cityId = string.Empty;

        public string HeaderText { get => Get<string>(); set => Set(value); }
        public string EmptyText { get => Get<string>(); set => Set(value); }
        public bool IsEmpty { get => Get<bool>(); set => Set(value); }
        public GuiBindingList<string> RowDates { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> RowOfficials { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> RowTexts { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<bool> RowToggles { get => Get<GuiBindingList<bool>>(); set => Set(value); }
        public string SelectedEntryHeading { get => Get<string>(); set => Set(value); }
        public string SelectedEntryText { get => Get<string>(); set => Set(value); }
        public bool HasSelectedEntry { get => Get<bool>(); set => Set(value); }

        protected override void Initialize(CityGazettePayload initialPayload)
        {
            EnsureMinimumSize();
            var cityId = initialPayload?.CityId ?? string.Empty;
            _cityId = cityId;
            var city = string.IsNullOrWhiteSpace(cityId) ? null : DB.Get<WorldProperty>(cityId);

            // Secret entries stay out for every reader, the mayor included.
            var entries = city == null
                ? new List<CityGazetteEntry>()
                : CityGazette.GetEntries(city.Id, false);

            var dates = new GuiBindingList<string>();
            var officials = new GuiBindingList<string>();
            var texts = new GuiBindingList<string>();
            var names = new Dictionary<string, string>();
            foreach (var entry in entries)
            {
                dates.Add(entry.TimeUtc.ToString("yyyy-MM-dd"));
                officials.Add(DescribeOfficial(entry, names));
                texts.Add(entry.Text);
            }

            HeaderText = city == null ? "City Gazette" : $"{city.CustomName} Gazette";
            EmptyText = "Nothing has been published here yet.";
            IsEmpty = entries.Count == 0;
            RowDates = dates;
            RowOfficials = officials;
            RowTexts = texts;
            ShowEntry(0);

            ChangePartialView(MainContentElement, MainContentPartial);
        }

        protected override void OnClientPropertyUpdated(string propertyName)
        {
            if (propertyName != nameof(Geometry) || !EnsureMinimumSize() || WindowToken <= 0)
                return;

            // A client resize can commit after its watch callback. Republish on the next tick.
            DelayCommand(0.0f, () =>
            {
                if (Gui.IsWindowOpen(Player, WindowType))
                    OnPropertyChanged(nameof(Geometry));
            });
        }

        private bool EnsureMinimumSize()
        {
            var current = Geometry;
            if (current == null || current.Width >= CityGazetteDefinition.MinimumWindowWidth && current.Height >= CityGazetteDefinition.MinimumWindowHeight)
                return false;

            Geometry = new GuiRectangle(
                current.X,
                current.Y,
                Math.Max(current.Width, CityGazetteDefinition.MinimumWindowWidth),
                Math.Max(current.Height, CityGazetteDefinition.MinimumWindowHeight));
            return true;
        }

        /// <summary>
        /// Shows the picked entry in full below the list. A list row has one fixed height and its text cannot scroll, so a
        /// long entry is read here.
        /// </summary>
        public Action SelectEntry() => () => ShowEntry(NuiGetEventArrayIndex());

        private void ShowEntry(int index)
        {
            var count = RowTexts?.Count ?? 0;
            var toggles = new GuiBindingList<bool>();
            for (var row = 0; row < count; row++)
                toggles.Add(row == index);
            RowToggles = toggles;

            if (index < 0 || index >= count)
            {
                SelectedEntryHeading = string.Empty;
                SelectedEntryText = string.Empty;
                HasSelectedEntry = false;
                return;
            }

            var official = RowOfficials[index].Replace("\n", ", ");
            SelectedEntryHeading = string.IsNullOrWhiteSpace(official)
                ? RowDates[index]
                : $"{RowDates[index]} - {official}";
            SelectedEntryText = RowTexts[index];
            HasSelectedEntry = true;
        }

        /// <summary>Opens the city's City Projects, where anyone, visitors included, can donate materials.</summary>
        public Action OpenCityProjects() => () =>
        {
            if (!string.IsNullOrWhiteSpace(_cityId))
                Gui.TogglePlayerWindow(Player, GuiWindowType.CityProjects, new CityProjectsPayload(_cityId), TetherObject);
        };

        private string DescribeOfficial(CityGazetteEntry entry, Dictionary<string, string> names)
        {
            if (string.IsNullOrWhiteSpace(entry.OfficialPlayerId))
                return entry.OfficialTitle;

            if (!names.TryGetValue(entry.OfficialPlayerId, out var name))
            {
                var dbOfficial = DB.Get<Player>(entry.OfficialPlayerId);
                name = PlayerName.GetPlainDisplayNameByPlayerId(Player, entry.OfficialPlayerId, dbOfficial?.Name);
                names[entry.OfficialPlayerId] = name;
            }

            return string.IsNullOrWhiteSpace(entry.OfficialTitle)
                ? name
                : $"{name}\n{entry.OfficialTitle}";
        }
    }
}
