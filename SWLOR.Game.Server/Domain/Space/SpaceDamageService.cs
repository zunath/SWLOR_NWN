using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.World;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The damage a ship takes (a part of <c>Space</c>): shields first and then the hull, or the hull alone; a ship at zero explodes
    /// and its attacker's target clears. A player ship's shield and hull are saved and its crew hear the impact; an NPC ship's are
    /// kept in the stay part's NPC ship registry (<c>ISpaceService.NpcShips</c>). The players near the attacker, and a targeted pilot
    /// further away, read the damage message.
    /// </summary>
    public class SpaceDamageService : ISpaceDamageService
    {
        private const float ShipDamageMessageRange = 10f;

        private readonly IDBService _db;
        private readonly IMessagingService _messaging;
        private readonly IPlayerNameService _playerName;
        private readonly IPropertyService _property;
        private readonly ISpaceService _space;
        private readonly ISpaceTargetService _target;

        public SpaceDamageService(
            IDBService db,
            IMessagingService messaging,
            IPlayerNameService playerName,
            IPropertyService property,
            ISpaceService space,
            ISpaceTargetService target)
        {
            _db = db;
            _messaging = messaging;
            _playerName = playerName;
            _property = property;
            _space = space;
            _target = target;
        }

        /// <summary>
        /// Applies damage to a ship target. Damage will first be taken to the shields.
        /// When shields reaches zero, damage will be taken on the hull.
        /// When hull reaches zero, the ship will explode.
        /// </summary>
        /// <param name="attacker">The attacking ship</param>
        /// <param name="target">The defending, targeted ship</param>
        /// <param name="amount">The amount of damage to apply to the target.</param>
        public void ApplyShipDamage(uint attacker, uint target, int amount)
        {
            if (amount < 0) return;

            var targetShipStatus = _space.GetShipStatus(target);

            // Leashed ships neither take nor deal damage while they return home, like plot-flagged ground enemies.
            if (targetShipStatus == null || CreatureAIRules.IsLeashEvading(target) || CreatureAIRules.IsLeashEvading(attacker))
                return;

            var remainingDamage = amount;
            // First deal damage to target's shields.
            if (remainingDamage <= targetShipStatus.Shield)
            {
                // Shields have enough to cover the attack.
                targetShipStatus.Shield -= remainingDamage;
                remainingDamage = 0;
                ApplyEffectToObject(DurationType.Temporary, EffectVisualEffect(VisualEffect.Vfx_Dur_Aura_Pulse_Cyan_Blue), target, 1.0f);
                ShipSound.Play(target, ShipSound.Deflect);
            }
            else
            {
                remainingDamage -= targetShipStatus.Shield;
                targetShipStatus.Shield = 0;
            }


            // If damage is remaining, deal it to the hull.
            if (remainingDamage > 0)
            {
                targetShipStatus.Hull -= remainingDamage;
                ShipSound.Play(target, ShipSound.Explosion);
            }

            // Safety clamping
            if (targetShipStatus.Shield < 0)
                targetShipStatus.Shield = 0;
            if (targetShipStatus.Hull < 0)
                targetShipStatus.Hull = 0;

            // Apply death if shield and hull have reached zero.
            if (targetShipStatus.Shield <= 0 && targetShipStatus.Hull <= 0)
            {
                // Lexicon Note regarding GetFirstObjectInShape/GetNextObjectInShape
                // Do not apply EffectDamage without a DelayCommand (do DelayCommand(0.0, Apply...) at minimum).
                // If you do fire it the OnDamaged or OnDeath OnPlayerDeath script may fire, causing this loop to reset
                // and start from scratch when you call GetNextObjectInShape
                // (since those scripts may call their own GetFirstObjectInShape).
                // To work around this, put the death effect on a 0f delay.
                DelayCommand(0f, () =>
                {
                    AssignCommand(attacker, () => ApplyEffectToObject(DurationType.Instant, EffectDeath(), target));
                });
                _target.ClearCurrentTarget(attacker);
            }
            else
            {
                if (GetIsPC(target))
                {
                    var targetPlayerId = GetObjectUUID(target);
                    var dbTargetPlayer = _db.Get<Player>(targetPlayerId);
                    var dbPlayerShip = _db.Get<PlayerShip>(dbTargetPlayer.ActiveShipId);

                    if (_property.TryGetLoadedInstance(dbPlayerShip.PropertyId, out var instance))
                    {
                        ShipSound.PlayForCrew(instance.Players, ShipSound.InteriorImpact);
                    }

                    dbPlayerShip.Status.Shield = targetShipStatus.Shield;
                    dbPlayerShip.Status.Hull = targetShipStatus.Hull;

                    _db.Set(dbPlayerShip);
                    ExecuteScript("pc_shld_adjusted", target);
                    ExecuteScript("pc_hull_adjusted", target);
                }
                else
                {
                    // Update NPC cache.
                    _space.NpcShips[target] = targetShipStatus;
                }
            }

            // Notify nearby players of damage taken by target.
            NotifyShipDamage(
                attacker,
                target,
                receiver => $"{_playerName.GetDisplayName(receiver, attacker)} deals {amount} damage to {_playerName.GetDisplayName(receiver, target)}.");

            if(GetIsPC(attacker))
                ExecuteScript("pc_target_upd", attacker);

        }

        /// <summary>
        /// Applies damage to a ship target's armor only. This bypasses shields.
        /// When hull reaches zero, the ship will explode.
        /// </summary>
        /// <param name="attacker">The attacking ship</param>
        /// <param name="target">The defending, targeted ship</param>
        /// <param name="amount">The amount of damage to apply to the target.</param>
        public void ApplyHullDamage(uint attacker, uint target, int amount)
        {
            if (amount < 0) return;

            var targetShipStatus = _space.GetShipStatus(target);

            // Leashed ships neither take nor deal damage while they return home, like plot-flagged ground enemies.
            if (targetShipStatus == null || CreatureAIRules.IsLeashEvading(target) || CreatureAIRules.IsLeashEvading(attacker))
                return;

            if (targetShipStatus.Hull > 0)
            {
                targetShipStatus.Hull -= amount;
                ShipSound.Play(target, ShipSound.Explosion);
            }

            // Safety clamping
            if (targetShipStatus.Hull < 0)
            targetShipStatus.Hull = 0;

            // Apply death if hull has reached zero. Shields are reduced to 0 in this instance as well.
            if (targetShipStatus.Hull <= 0)
            {
                targetShipStatus.Shield = 0;
                AssignCommand(attacker, () => ApplyEffectToObject(DurationType.Instant, EffectDeath(), target));
                _target.ClearCurrentTarget(attacker);
            }
            else
            {
                if (GetIsPC(target))
                {
                    var targetPlayerId = GetObjectUUID(target);
                    var dbTargetPlayer = _db.Get<Player>(targetPlayerId);
                    var dbPlayerShip = _db.Get<PlayerShip>(dbTargetPlayer.ActiveShipId);

                    if (_property.TryGetLoadedInstance(dbPlayerShip.PropertyId, out var instance))
                    {
                        ShipSound.PlayForCrew(instance.Players, ShipSound.InteriorImpact);
                    }

                    dbPlayerShip.Status.Shield = targetShipStatus.Shield;
                    dbPlayerShip.Status.Hull = targetShipStatus.Hull;

                    _db.Set(dbPlayerShip);
                    ExecuteScript("pc_shld_adjusted", target);
                    ExecuteScript("pc_hull_adjusted", target);
                }
                else
                {
                    // Update NPC cache.
                    _space.NpcShips[target] = targetShipStatus;
                }
            }

            // Notify nearby players of damage taken by target.
            NotifyShipDamage(
                attacker,
                target,
                receiver => $"{_playerName.GetDisplayName(receiver, attacker)} deals {amount} damage directly to hull of {_playerName.GetDisplayName(receiver, target)}.");

            if (GetIsPC(attacker))
                ExecuteScript("pc_target_upd", attacker);

        }

        /// <summary>
        /// Notifies players near the attacker, plus a targeted pilot who is outside that radius, of ship damage.
        /// </summary>
        private void NotifyShipDamage(uint attacker, uint target, BuildMessageDelegate buildMessage)
        {
            _messaging.SendMessageNearbyToPlayers(attacker, buildMessage, ShipDamageMessageRange);

            if (GetIsPC(target) &&
                target != attacker &&
                GetDistanceBetween(attacker, target) > ShipDamageMessageRange)
            {
                SendMessageToPC(target, buildMessage(target));
            }
        }
    }
}
