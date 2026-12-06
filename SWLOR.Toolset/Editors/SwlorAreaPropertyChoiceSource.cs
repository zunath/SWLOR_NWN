using Nwn.Authoring.Areas.Properties;
using Nwn.Authoring.Documents.NimGff;
using Nwn.Toolset.Avalonia.Areas.Properties;
using Nwn.Toolset.Avalonia.Fields;
using SWLOR.Toolset.Domain.Editors;
using SWLOR.Toolset.Domain.GameData.Lookups;

namespace SWLOR.Toolset.Editors
{
    /// <summary>
    /// Names for the area Properties page's table-backed numbers: lighting schemes from
    /// environment.2da, sky boxes from skyboxes.2da and load screens from loadscreens.2da.
    /// </summary>
    /// <remarks>
    /// A stored id the table does not list stays selectable under its number, so the page never
    /// shows another choice in its place or a blank box. When a table cannot be read the list is
    /// empty and the field shows the stored number read-only, as every other 2DA dropdown does.
    /// </remarks>
    public sealed class SwlorAreaPropertyChoiceSource : IAreaPropertyChoiceSource
    {
        private readonly LookupOptionProvider _lookups;
        private readonly JsonGffDocument _area;

        public SwlorAreaPropertyChoiceSource(LookupOptionProvider lookups, JsonGffDocument area)
        {
            _lookups = lookups ?? throw new ArgumentNullException(nameof(lookups));
            _area = area ?? throw new ArgumentNullException(nameof(area));
        }

        public IReadOnlyList<LookupOption>? ChoicesFor(AreaPropertyFieldId field)
        {
            var (key, table) = field switch
            {
                AreaPropertyFieldId.LightingScheme => (LookupKeys.LightingSchemes, TwoDaLookupTables.LightingScheme),
                AreaPropertyFieldId.SkyBox => (LookupKeys.SkyBoxes, TwoDaLookupTables.SkyBox),
                AreaPropertyFieldId.LoadScreenID => (LookupKeys.LoadScreens, TwoDaLookupTables.LoadScreen),
                _ => ((string?)null, (TwoDaLookupTable?)null)
            };
            if (key == null || table == null)
                return null;

            var options = _lookups.GetOptions(key);
            if (options.Count == 0)
                return options;

            var nativeName = AreaPropertyCatalog.Groups.SelectMany(group => group.Fields)
                .Single(candidate => candidate.Id == field).NativeName;
            if (_area.Root.GetOrNull(nativeName)?.GetInteger() is not { } stored ||
                options.Any(option => option.Id == stored))
                return options;

            return options
                .Append(new LookupOption(stored, $"{stored} (not in {table.TableName}.2da)", ShowId: false))
                .OrderBy(option => option.Id)
                .ToList();
        }
    }
}
