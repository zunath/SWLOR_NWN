using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The pilot's look on the ground side of a flight (a part of <c>Space</c>): the seated stand-in left in the ship's interior
    /// when a pilot enters space mode, the character's own appearance, height, head scale and tints put back when the pilot
    /// leaves it, and the stand-in destroyed. Which appearances belong to a ship comes from the stay part
    /// (<c>ISpaceService</c>).
    /// </summary>
    public class SpacePilotAppearanceService : ISpacePilotAppearanceService
    {
        private readonly IRaceService _race;
        private readonly ISpaceService _space;
        private readonly ITintMapService _tintMap;
        private readonly IHeadScaleAppearance _headScaleAppearance;

        public SpacePilotAppearanceService(IRaceService race, ISpaceService space, ITintMapService tintMap, IHeadScaleAppearance headScaleAppearance)
        {
            _race = race;
            _space = space;
            _tintMap = tintMap;
            _headScaleAppearance = headScaleAppearance;
        }

        public void ClonePlayerAndSit(uint player, Location pilotLocation)
        {
            var copy = CopyObject(player, pilotLocation, OBJECT_INVALID, "spaceship_copy");
            var chair = GetNearestObjectByTag("pilot_chair", copy);
            SetName(copy, "Pilot");
            ChangeToStandardFaction(copy, StandardFaction.Defender);
            TakeGoldFromCreature(GetGold(copy), copy, true);

            ApplyEffectToObject(DurationType.Instant, EffectHeal(GetMaxHitPoints(copy)), copy);

            for (var item = GetFirstItemInInventory(copy); GetIsObjectValid(item); item = GetNextItemInInventory(copy))
            {
                SetDroppableFlag(item, false);
                DestroyObject(item);
            }

            AssignCommand(copy, () =>
            {
                ClearAllActions();
            });

            DelayCommand(1f, () =>
            {
                AssignCommand(copy, () =>
                {
                    ActionSit(chair);
                });
            });

            SetPlotFlag(copy, true);
            SetLocalObject(player, "SPACE_PILOT_CLONE", copy);
        }

        /// <summary>
        /// Restores a player's character appearance after leaving space mode.
        /// If the stored appearance is missing or was corrupted to a ship appearance,
        /// it is repaired from the racial default and saved onto the provided entity.
        /// </summary>
        /// <param name="player">The player whose appearance will be restored.</param>
        /// <param name="dbPlayer">The player entity. Mutated if the stored appearance needs repair; the caller is responsible for persisting it.</param>
        public void RestoreCharacterAppearance(uint player, Player dbPlayer)
        {
            var appearance = dbPlayer.OriginalAppearanceType;

            if (appearance == AppearanceType.Invalid || _space.IsShipAppearance(appearance))
            {
                appearance = _race.GetDefaultAppearance(GetRacialType(player), GetGender(player)).AppearanceType;
                Log.Write(LogGroup.Space, $"Stored appearance of player {GetName(player)} ({dbPlayer.Id}) was unusable ({dbPlayer.OriginalAppearanceType}). Repaired to racial default {appearance}.");
                dbPlayer.OriginalAppearanceType = appearance;
            }

            SetCreatureAppearanceType(player, appearance);

            // The ship model leaves the previous visual transform behind; restore the character's own height.
            var scale = dbPlayer.AppearanceScale <= 0f ? 1.0f : dbPlayer.AppearanceScale;
            SetObjectVisualTransform(player, ObjectVisualTransform.Scale, scale);
            var headScale = dbPlayer.HeadAppearanceScale <= 0f ? 1.0f : dbPlayer.HeadAppearanceScale;
            _headScaleAppearance.SetHeadScale(player, headScale);

            // Reapply material colors after the client rebuilds the character model.
            _tintMap.QueueRefresh(player);
        }

        public void DestroyPilotClone(uint player)
        {
            var copy = GetLocalObject(player, "SPACE_PILOT_CLONE");
            if (GetIsObjectValid(copy))
            {
                DestroyObject(copy);
            }

            DeleteLocalObject(player, "SPACE_PILOT_CLONE");
        }
    }
}
