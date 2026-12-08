using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// Persisted targeting preferences apply to all eligible native ability buttons. The logic that used to be static in
    /// <c>Service.QuickCast</c> is moved here unchanged; the set of players being updated is this instance's own. The
    /// event handlers run on the container's instance; static callers reach it through <c>GameServices.QuickCast</c>.
    /// Calls into the unconverted <c>Ability</c> sit behind one-line <c>protected virtual</c> methods whose bodies are the
    /// original calls. The automatic-targeting cast of an alias is the use part's (<see cref="AbilityUseService.TryCast"/>),
    /// which reads the settings, the feats and the flags through this service.
    /// </summary>
    public class QuickCastService : IQuickCastService
    {
        private readonly HashSet<uint> _applying = new();

        private readonly IDBService _db;
        private readonly IAbilityCatalog _catalog;

        public QuickCastService(IDBService db, IAbilityCatalog catalog)
        {
            _db = db;
            _catalog = catalog;
        }

        public FeatType GetOriginalFeat(FeatType feat) => QuickCastFeatMap.GetOriginal(feat);

        public PlayerSettings GetSettings(uint player)
        {
            if (!GetIsObjectValid(player) || !GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player))
                return null;
            var id = GetObjectUUID(player);
            return string.IsNullOrWhiteSpace(id) ? null : _db.Get<Player>(id)?.Settings;
        }

        public bool IsEnabled(PlayerSettings settings, QuickCastTargetType type) => type switch
        {
            QuickCastTargetType.Self => settings?.SelfQuickCastEnabled == true,
            QuickCastTargetType.CurrentEnemy => settings?.EnemyQuickCastEnabled == true,
            _ => false
        };

        public bool IsEnabled(uint player, QuickCastTargetType type) => IsEnabled(GetSettings(player), type);

        public bool UsesAutomaticTarget(FeatType original, PlayerSettings settings)
        {
            if (settings == null || !IsFeatRegistered(original))
                return false;
            var ability = GetAbilityDetail(original);
            return IsEnabled(settings, QuickCastTargetType.Self) && QuickCastPolicy.IsEligible(ability, QuickCastTargetType.Self) ||
                   IsEnabled(settings, QuickCastTargetType.CurrentEnemy) && QuickCastPolicy.IsEligible(ability, QuickCastTargetType.CurrentEnemy);
        }

        public FeatType GetDisplayedFeat(uint player, FeatType feat)
        {
            var original = GetOriginalFeat(feat);
            return QuickCastFeatMap.TryGetAlias(original, out var alias) && UsesAutomaticTarget(original, GetSettings(player))
                ? alias : original;
        }

        public bool KnowsFeat(uint creature, FeatType feat) => QuickCastFeatMap.KnowsFeat(creature, feat);

        public void RemoveFeat(uint creature, FeatType feat)
        {
            var original = GetOriginalFeat(feat);
            CreaturePlugin.RemoveFeat(creature, original);
            if (QuickCastFeatMap.TryGetAlias(original, out var alias))
                CreaturePlugin.RemoveFeat(creature, alias);
        }

        public void ApplyPreferences(uint player)
        {
            var settings = GetSettings(player);
            if (settings == null || !_applying.Add(player))
                return;
            try
            {
                foreach (var (alias, original) in QuickCastFeatMap.Originals)
                {
                    var hasOriginal = CreaturePlugin.GetKnowsFeat(player, original);
                    var hasAlias = CreaturePlugin.GetKnowsFeat(player, alias);
                    if (!hasOriginal && !hasAlias)
                        continue;
                    var automatic = UsesAutomaticTarget(original, settings);
                    var desired = automatic ? alias : original;
                    var other = automatic ? original : alias;
                    if (!(automatic ? hasAlias : hasOriginal))
                        CreaturePlugin.AddFeat(player, desired);
                    if (automatic ? hasOriginal : hasAlias)
                        CreaturePlugin.RemoveFeat(player, other);
                }

                // Saved layouts and newly dragged feats may still carry either representation.
                // Only ability IDs change; labels, other shortcuts and slot positions are preserved.
                for (var index = 0; index < 36; index++)
                {
                    var slot = PlayerPlugin.GetQuickBarSlot(player, index);
                    if (slot.ObjectType != QuickBarSlotType.Feat)
                        continue;

                    var current = (FeatType)slot.INTParam1;
                    var original = GetOriginalFeat(current);
                    if (!QuickCastFeatMap.TryGetAlias(original, out var alias))
                        continue;
                    var desired = KnowsFeat(player, original) && UsesAutomaticTarget(original, settings) ? alias : original;
                    if (current == desired)
                        continue;
                    slot.INTParam1 = (int)desired;
                    PlayerPlugin.SetQuickBarSlot(player, index, slot);
                }
            }
            finally { _applying.Remove(player); }
        }

        [PlayerSession(PlayerReload.LoginOnly,
            "The quick-cast feats and quickbar stay in the engine.")]
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public void ApplyOnEnter() => ApplyPreferences(GetEnteringObject());

        [NWNEventHandler(ScriptName.OnQuickbarSetButtonAfter)]
        public void ApplyOnQuickbarEdit() => ApplyPreferences(OBJECT_SELF);

        /// <summary>The unconverted <c>Ability</c> registry.</summary>
        protected virtual bool IsFeatRegistered(FeatType feat) => _catalog.IsFeatRegistered(feat);

        /// <summary>The unconverted <c>Ability</c> registry.</summary>
        protected virtual AbilityDetail GetAbilityDetail(FeatType feat) => _catalog.GetAbilityDetail(feat);
    }
}
