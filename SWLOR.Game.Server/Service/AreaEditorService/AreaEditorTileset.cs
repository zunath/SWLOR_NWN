using System;
using System.Collections.Generic;
using System.Linq;
using Nwn.Authoring.Areas.Tiles;
using Nwn.Formats.Tilesets;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// A parsed tileset reduced to what the in-game area editor needs: its brushes, palette entries and default tile.
    /// Building one never throws; a tileset that cannot be used reports <see cref="IsUsable"/> false.
    /// </summary>
    public sealed class AreaEditorTileset
    {
        private AreaEditorTileset()
        {
        }

        /// <summary>Lower-case resource reference of the tileset.</summary>
        public string ResRef { get; private set; } = string.Empty;

        /// <summary>Display name.</summary>
        public string Name { get; private set; } = string.Empty;

        /// <summary>The parsed .set definition.</summary>
        public TilesetDefinition Definition { get; private set; } = new TilesetDefinition();

        /// <summary>Terrains the tileset can fill a whole cell with.</summary>
        public IReadOnlyList<string> Terrains { get; private set; } = Array.Empty<string>();

        /// <summary>Crossers (roads, walls and the like) the tileset can draw on an edge.</summary>
        public IReadOnlyList<string> Crossers { get; private set; } = Array.Empty<string>();

        /// <summary>Feature, group and single-tile palette entries.</summary>
        public IReadOnlyList<AreaEditorPaletteEntry> Entries { get; private set; } = Array.Empty<AreaEditorPaletteEntry>();

        /// <summary>True when the tileset has tiles whose corners differ in height.</summary>
        public bool CanChangeHeight { get; private set; }

        /// <summary>The solid tile of the default fill terrain at height 0, or null when there is none.</summary>
        public AreaEditorTile? DefaultTile { get; private set; }

        /// <summary>True when the tileset has tiles and a default tile.</summary>
        public bool IsUsable => TileCount > 0 && DefaultTile.HasValue;

        /// <summary>Number of tiles in the tileset.</summary>
        public int TileCount => Definition?.Tiles?.Count ?? 0;

        /// <summary>Parses .set text. Malformed text yields an unusable tileset, never an exception.</summary>
        public static AreaEditorTileset Parse(string resRef, string setText, Func<int, string> resolveStrRef = null)
        {
            TilesetDefinition definition;
            try
            {
                definition = SetFileParser.Parse(setText ?? string.Empty);
            }
            catch (Exception)
            {
                definition = new TilesetDefinition();
            }

            return FromDefinition(resRef, definition, resolveStrRef);
        }

        /// <summary>Builds the editor view of an already parsed definition.</summary>
        public static AreaEditorTileset FromDefinition(string resRef, TilesetDefinition definition, Func<int, string> resolveStrRef = null)
        {
            var result = new AreaEditorTileset
            {
                ResRef = (resRef ?? string.Empty).Trim().ToLowerInvariant(),
                Definition = definition ?? new TilesetDefinition()
            };

            result.Name = ResolveName(result.ResRef, result.Definition, resolveStrRef);

            try
            {
                var def = result.Definition;
                result.Terrains = TilePainter.FillableTerrains(def).ToList();
                result.Crossers = TilePainter.PaintableCrossers(def).ToList();
                result.CanChangeHeight = TilePainter.MaxCornerRise(def) > 0;

                var fill = TilePainter.DefaultFillTerrain(def);
                if (fill != null && TilePainter.FindSolidTile(def, fill) is TileCandidate solid)
                    result.DefaultTile = new AreaEditorTile(solid.TileId, 0, 0);

                Func<uint, string> adapter = null;
                if (resolveStrRef != null)
                    adapter = id => SafeResolve(resolveStrRef, (int)id);

                result.Entries = BuildEntries(def, TilePaletteBuilder.Build(def, adapter));
            }
            catch (Exception)
            {
                result.Terrains = Array.Empty<string>();
                result.Crossers = Array.Empty<string>();
                result.CanChangeHeight = false;
                result.DefaultTile = null;
                result.Entries = Array.Empty<AreaEditorPaletteEntry>();
            }

            return result;
        }

        private static string ResolveName(string resRef, TilesetDefinition definition, Func<int, string> resolveStrRef)
        {
            if (!string.IsNullOrWhiteSpace(definition.UnlocalizedName))
                return definition.UnlocalizedName.Trim();

            if (definition.DisplayName >= 0 && resolveStrRef != null)
            {
                var resolved = SafeResolve(resolveStrRef, definition.DisplayName);
                if (!string.IsNullOrWhiteSpace(resolved))
                    return resolved.Trim();
            }

            if (!string.IsNullOrWhiteSpace(definition.Name))
                return definition.Name.Trim();

            return resRef;
        }

        private static string SafeResolve(Func<int, string> resolveStrRef, int strRef)
        {
            try
            {
                return resolveStrRef(strRef);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static IReadOnlyList<AreaEditorPaletteEntry> BuildEntries(TilesetDefinition definition, TilePalette palette)
        {
            var entries = new List<AreaEditorPaletteEntry>();
            foreach (var category in palette.Categories)
            {
                AreaEditorPaletteKind kind;
                if (category.Name == TilePaletteBuilder.FeaturesCategoryName)
                    kind = AreaEditorPaletteKind.Feature;
                else if (category.Name == TilePaletteBuilder.GroupsCategoryName)
                    kind = AreaEditorPaletteKind.Group;
                else if (category.Name == TilePaletteBuilder.AllTilesCategoryName)
                    kind = AreaEditorPaletteKind.Tile;
                else
                    continue;

                foreach (var entry in category.Entries)
                {
                    if (entry.Terrain != null || entry.Crosser != null || entry.IsElevation)
                        continue;

                    entries.Add(new AreaEditorPaletteEntry
                    {
                        Label = entry.Label,
                        Kind = kind,
                        Columns = entry.Columns,
                        Rows = entry.Rows,
                        TileIds = entry.TileIds.ToArray(),
                        Icon = IconFor(definition, entry.TileIds)
                    });
                }
            }

            return entries;
        }

        private static string IconFor(TilesetDefinition definition, IReadOnlyList<int> tileIds)
        {
            foreach (var id in tileIds)
            {
                if (id < 0)
                    continue;
                if (id >= definition.Tiles.Count)
                    return string.Empty;
                var icon = definition.Tiles[id].ImageMap2D;
                return string.IsNullOrWhiteSpace(icon) ? string.Empty : icon.Trim().ToLowerInvariant();
            }

            return string.Empty;
        }
    }
}
