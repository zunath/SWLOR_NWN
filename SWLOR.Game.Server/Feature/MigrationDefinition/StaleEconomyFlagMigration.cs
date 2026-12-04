using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Service;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// The combat upgrade put <see cref="Item.NoEconomyVariable"/> on the Perfect slicing supplies, so every copy made since then
/// carries that local and older copies do not. NWN stacks only items whose locals match, so the two kinds never stacked.
/// The blueprints no longer carry it; this removes it from saved copies so every copy stacks again, in the next release's
/// item pass (<see cref="NextReleaseItemMigration"/>).
/// </summary>
public static class StaleEconomyFlagMigration
{
    private static readonly HashSet<string> Resrefs = new(StringComparer.OrdinalIgnoreCase)
    {
        "lth_perfect",
        "fiberp_perfect",
        "elec_perfect",
    };

    /// <summary>The blueprints whose saved copies lose the flag.</summary>
    public static IReadOnlyCollection<string> CleanedResrefs => Resrefs;

    internal static bool HasStaleFlag(string resref) => resref != null && Resrefs.Contains(resref);
}
