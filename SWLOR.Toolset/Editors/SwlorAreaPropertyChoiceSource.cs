using Nwn.Authoring.Areas.Properties;
using Nwn.Authoring.Documents.NimGff;
using Nwn.Toolset.Avalonia.Areas.Properties;
using Nwn.Toolset.Avalonia.Fields;
using SWLOR.Toolset.Domain.Editors;
using SWLOR.Toolset.Domain.GameData.Lookups;

namespace SWLOR.Toolset.Editors
{
    /// <summary>
    /// Names for the area settings' table-backed numbers: lighting schemes from environment.2da,
    /// sky boxes from skyboxes.2da, load screens from loadscreens.2da, music from ambientmusic.2da,
    /// ambient sound from ambientsound.2da and the environment audio preset from soundeax.2da.
    /// </summary>
    /// <remarks>
    /// A stored id the table does not list stays selectable under its number, so the page never
    /// shows another choice in its place or a blank box. When a table cannot be read the list is
    /// empty and the field shows the stored number read-only, as every other 2DA dropdown does.
    /// <para>
    /// Music and ambient sound row 0 is "none": the engine plays nothing for it, and the row has no
    /// resource, so the table lookup skips it. It is offered here as "(none)" so a builder can turn
    /// an area's music off again.
    /// </para>
    /// </remarks>
    public sealed class SwlorAreaPropertyChoiceSource : IAreaPropertyChoiceSource
    {
        private const string NoneLabel = "(none)";

        private readonly LookupOptionProvider _lookups;
        private readonly JsonGffDocument _area;
        private readonly JsonGffDocument? _instances;

        /// <param name="lookups">The module's table lookups.</param>
        /// <param name="area">The .are document, which stores the lighting, sky box and load screen.</param>
        /// <param name="instances">
        /// The .git document, whose AreaProperties struct stores the music and ambient sound; the
        /// audio fields offer no choices without it.
        /// </param>
        public SwlorAreaPropertyChoiceSource(LookupOptionProvider lookups, JsonGffDocument area,
            JsonGffDocument? instances = null)
        {
            _lookups = lookups ?? throw new ArgumentNullException(nameof(lookups));
            _area = area ?? throw new ArgumentNullException(nameof(area));
            _instances = instances;
        }

        public IReadOnlyList<LookupOption>? ChoicesFor(AreaPropertyFieldId field)
        {
            var source = SourceFor(field);
            if (source == null)
                return null;

            var (key, tableName, hasNoneRow) = source.Value;
            var options = _lookups.GetOptions(key);
            if (options.Count == 0)
                return options;

            var catalogField = AreaPropertyCatalog.Groups.SelectMany(group => group.Fields)
                .Single(candidate => candidate.Id == field);
            var list = options.ToList();
            if (hasNoneRow && list.All(option => option.Id != 0))
                list.Insert(0, new LookupOption(0, NoneLabel, ShowId: false));

            if (StoredValue(catalogField) is { } stored && list.All(option => option.Id != stored))
                list.Add(new LookupOption(stored, $"{stored} (not in {tableName}.2da)", ShowId: false));

            return list.OrderBy(option => option.Id).ToList();
        }

        private (string Key, string TableName, bool HasNoneRow)? SourceFor(AreaPropertyFieldId field)
        {
            switch (field)
            {
                case AreaPropertyFieldId.LightingScheme:
                    return (LookupKeys.LightingSchemes, TwoDaLookupTables.LightingScheme.TableName, false);
                case AreaPropertyFieldId.SkyBox:
                    return (LookupKeys.SkyBoxes, TwoDaLookupTables.SkyBox.TableName, false);
                case AreaPropertyFieldId.LoadScreenID:
                    return (LookupKeys.LoadScreens, TwoDaLookupTables.LoadScreen.TableName, false);
            }

            if (_instances == null)
                return null;

            return field switch
            {
                AreaPropertyFieldId.MusicDay or AreaPropertyFieldId.MusicNight or AreaPropertyFieldId.MusicBattle =>
                    (LookupKeys.AmbientMusic, TwoDaLookupTables.AmbientMusic.TableName, true),
                AreaPropertyFieldId.AmbientSndDay or AreaPropertyFieldId.AmbientSndNight =>
                    (LookupKeys.AmbientSounds, TwoDaLookupTables.AmbientSound.TableName, true),
                AreaPropertyFieldId.EnvAudio =>
                    (LookupKeys.EnvironmentAudio, TwoDaLookupTables.EnvironmentAudio.TableName, false),
                _ => null
            };
        }

        private long? StoredValue(AreaPropertyField field)
        {
            if (field.ParentStruct == null)
                return _area.Root.GetOrNull(field.NativeName)?.GetInteger();

            var parent = _instances?.Root.GetOrNull(field.ParentStruct)?.Struct;
            return parent?.GetOrNull(field.NativeName)?.GetInteger();
        }
    }
}
