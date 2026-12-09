using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service
{
    [TestFixture]
    public class WeaponImpactProfileTests
    {
        private static WeaponShotProfile Gun(uint id, int damage, CombatDamageType type) =>
            new(id, SkillType.TwinPistol, damage, type, 120, 120, AbilityType.Perception, "captured");

        [Test]
        public void EachHandUsesItsOwnProfileAndNestedScopesRestoreTheOriginalSource()
        {
            // The current source of each actor is state of the container's ability impact state store.
            using var facades = new FacadeContainer();
            using var installed = facades.Install();
            var store = facades.Get<IAbilityImpactState>();
            var main = Gun(11, 22, CombatDamageType.Physical);
            var companion = Gun(12, 14, CombatDamageType.Electrical);
            var activation = new WeaponImpactActivation();
            using (var first = new WeaponImpactProfile(store, 1, main, activation))
            {
                Assert.That(store.GetWeaponImpactProfile(1).Weapon, Is.SameAs(main));
                using (var second = new WeaponImpactProfile(store, 1, companion, activation, 5))
                {
                    Assert.That(store.GetWeaponImpactProfile(1).Weapon.Damage, Is.EqualTo(14));
                    Assert.That(store.GetWeaponImpactProfile(1).Weapon.DamageType, Is.EqualTo(CombatDamageType.Electrical));
                    Assert.That(store.GetWeaponImpactProfile(1).AccuracyAdjustment, Is.EqualTo(5));
                    Assert.That(store.GetWeaponImpactProfile(2), Is.Null);
                }
                Assert.That(store.GetWeaponImpactProfile(1).Weapon, Is.SameAs(main));
            }
            Assert.That(store.GetWeaponImpactProfile(1), Is.Null);
        }

        [Test]
        public void EachContainerKeepsItsOwnSources()
        {
            using var first = new FacadeContainer();
            using var second = new FacadeContainer();
            var shot = Gun(11, 22, CombatDamageType.Physical);
            using var firstScope = first.Install();
            using var profile = new WeaponImpactProfile(first.Get<IAbilityImpactState>(), 1, shot, new WeaponImpactActivation());

            Assert.That(first.Get<IAbilityImpactState>().GetWeaponImpactProfile(1), Is.SameAs(profile));
            Assert.That(second.Get<IAbilityImpactState>().GetWeaponImpactProfile(1), Is.Null);
        }

        [Test]
        public void MultiHandImpactsPermitOneProcPerTargetAndOneCriticalNotificationPerCast()
        {
            var activation = new WeaponImpactActivation();
            Assert.That(activation.TryDamageEffects(100), Is.True);
            Assert.That(activation.TryDamageEffects(100), Is.False);
            Assert.That(activation.TryDamageEffects(101), Is.True);
            Assert.That(activation.TryHitRiders(100), Is.True);
            Assert.That(activation.TryHitRiders(100), Is.False);
            Assert.That(activation.TryHitRiders(101), Is.True);
            Assert.That(activation.TryCriticalNotification(), Is.True);
            Assert.That(activation.TryCriticalNotification(), Is.False);
            Assert.That(new WeaponImpactActivation().TryCriticalNotification(), Is.True);
        }

        [Test]
        public void NativeRollIdentityCannotLeakAcrossActorsTargetsOrReusedAttackSlots()
        {
            var weapons = new CombatAttackWeaponService(null);
            var first = weapons.BeginRoll(7, 11, 100, 0);
            var second = weapons.BeginRoll(7, 12, 100, 0);
            Assert.That(second.Id, Is.GreaterThan(first.Id));
            Assert.That(weapons.GetRoll(7, 100, 0).Weapon, Is.EqualTo(12));
            Assert.That(weapons.GetRoll(7, 101, 0), Is.Null);
            Assert.That(weapons.GetRoll(7, 100, 1), Is.Null);
            Assert.That(weapons.GetRoll(8, 100, 0), Is.Null);
            weapons.Clear(7);
            Assert.That(weapons.GetRoll(7, 100, 0), Is.Null);
        }
    }
}
