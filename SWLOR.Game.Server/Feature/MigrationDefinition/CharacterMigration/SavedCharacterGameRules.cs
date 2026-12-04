using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration;

/// <summary>
/// The reads of the game's rules that <see cref="ISavedCharacterDataService.Load()"/> makes on the main thread before any
/// character is upgraded. They name the Character, Combat and Items services, so they are content that the store
/// (Foundation) calls.
/// </summary>
internal sealed class SavedCharacterGameRules : ISavedCharacterCacheWarmup
{
    private IResistanceService Resistance { get; }
    private ICombatDamageCatalogService CombatDamageCatalog { get; }
    private IPerkGrantedFeatService PerkGrantedFeat { get; }

    public SavedCharacterGameRules(IResistanceService resistance, ICombatDamageCatalogService combatDamageCatalog, IPerkGrantedFeatService perkGrantedFeat)
    {
        Resistance = resistance;
        CombatDamageCatalog = combatDamageCatalog;
        PerkGrantedFeat = perkGrantedFeat;
    }

    /// <summary>These caches fill on first use; fill them before worker threads read them.</summary>
    public void FillCaches()
    {
        Resistance.IsValidResistanceType(ResistanceType.Fire);
        Resistance.GetAllResistanceTypes();
        CombatDamageCatalog.GetDefenseDamageTypes();
        PerkGrantedFeat.GetAllActiveAbilityFeats(PerkType.Invalid);
    }
}
