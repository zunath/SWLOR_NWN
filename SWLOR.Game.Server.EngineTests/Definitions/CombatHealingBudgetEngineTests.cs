using System;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Feature.AbilityDefinition.Force;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class CombatHealingBudgetEngineTests
    {
        [EngineTest("Lifesteal stacks share hit and rolling limits while active drains retain their allowance", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task SharedBudgets(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            Prepare(ctx, target, 1000, 1000);
            TemporaryStatModifier.Add(source, StatType.HealingReceivedPercentAdjustment, 35, 30f);

            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
            {
                ctx.AssertEqual(60, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "ordinary passive is capped after healing bonuses");
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 8), "another passive cannot refill the same hit");
                ctx.AssertEqual(150, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 40, true), "active drain keeps its separate allowance");
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 40, true), "one hit cannot repeat the active allowance");
            }
            ctx.AssertEqual(211, GetCurrentHitPoints(source), "combined spike heals 210 HP");

            for (var i = 0; i < 3; i++)
            {
                using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                    ctx.AssertEqual(60, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "subsequent hits use the remaining rolling allowance");
            }
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "fifth hit cannot exceed 240 HP within six seconds");
        }

        [EngineTest("Soul Ascension preserves ordinary stacked lifesteal sustain", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task StackedSustain(EngineTestContext ctx)
        {
            var baseline = ctx.SpawnCreature("civilian", 1f);
            var ascended = ctx.SpawnCreature("civilian", 2f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, baseline, 1000, 1);
            Prepare(ctx, ascended, 1000, 1);
            Prepare(ctx, target, 1000, 1000);
            foreach (var source in new[] { baseline, ascended })
            {
                TemporaryStatModifier.Add(source, StatType.LowHPDamageDealtHPRestoreThresholdPercent, 40, 30f);
                TemporaryStatModifier.Add(source, StatType.LowHPDamageDealtHPPercentRestore, 8, 30f);
            }
            ctx.Assert(StatusEffectApplication.ApplyStatusEffect(ascended, ascended, typeof(SoulAscensionBurstStatusEffect), 45f),
                "Soul Ascension applies its real lifesteal buff");
            for (var i = 0; i < 6; i++)
            {
                foreach (var source in new[] { baseline, ascended })
                {
                    using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                        GameServices.CombatHitEffects.ApplyDamageDealtEffects(source, target, 250, SkillType.HeavyVibroblade,
                            CombatDamageType.Physical, isAbilityDamage: true);
                }
            }
            ctx.AssertEqual(121, GetCurrentHitPoints(baseline), "six ordinary hits retain the full 120 HP of 8% lifesteal");
            ctx.AssertEqual(241, GetCurrentHitPoints(ascended), "Soul Ascension doubles recovery to 240 HP across the same hits");
        }

        [EngineTest("Vampiric Fury adds recovery to stacked lifesteal while sharing its rolling budget", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task CriticalStackedSustain(EngineTestContext ctx)
        {
            var baseline = ctx.SpawnCreature("civilian", 1f);
            var criticalFirst = ctx.SpawnCreature("civilian", 2f);
            var passiveFirst = ctx.SpawnCreature("civilian", 3f);
            var target = ctx.SpawnCreature("civilian", 4f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, target, 1000, 1000);
            foreach (var source in new[] { baseline, criticalFirst, passiveFirst })
            {
                Prepare(ctx, source, 1000, 1);
                CreaturePlugin.SetRawAbilityScore(source, AbilityType.Might, 26);
                ctx.SetNPCPerkLevel(source, PerkType.LifeSiphon, 1);
                ctx.AssertEqual(8, Stat.GetStatAdjustment(source, StatType.LowHPDamageDealtHPPercentRestore),
                    "Life Siphon supplies its authored 8% recovery");
                ctx.Assert(StatusEffectApplication.ApplyStatusEffect(source, source, typeof(SoulAscensionBurstStatusEffect), 45f),
                    "Soul Ascension applies its real lifesteal buff");
            }
            foreach (var source in new[] { criticalFirst, passiveFirst })
            {
                ctx.SetNPCPerkLevel(source, PerkType.VampiricFury, 1);
                ctx.AssertEqual(25, Stat.GetStatAdjustment(source, StatType.CriticalHPPercentOfDamageRestore),
                    "Vampiric Fury reaches its authored 25% recovery at 26 MGT");
                ctx.AssertEqual(8, Stat.GetStatAdjustment(source, StatType.CriticalHPPercentOfDamageRestoreCooldownSeconds),
                    "Vampiric Fury retains its eight-second cooldown");
            }
            TemporaryStatModifier.Add(passiveFirst, StatType.HealingReceivedPercentAdjustment, 35, 30f);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(baseline, target))
                GameServices.CombatHitEffects.ApplyDamageDealtEffects(baseline, target, 684, SkillType.HeavyVibroblade,
                    CombatDamageType.Physical, isAbilityDamage: true);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(criticalFirst, target))
            {
                GameServices.CombatCriticalHitEffects.ApplyCriticalHitEffects(criticalFirst, target, 684, 1);
                ctx.AssertEqual(121, GetCurrentHitPoints(criticalFirst), "the critical proc uses only its separate 120-HP allowance");
                GameServices.CombatHitEffects.ApplyDamageDealtEffects(criticalFirst, target, 684, SkillType.HeavyVibroblade,
                    CombatDamageType.Physical, isAbilityDamage: true);
            }
            using (GameServices.CombatResources.BeginDamageDerivedHealing(passiveFirst, target))
            {
                GameServices.CombatHitEffects.ApplyDamageDealtEffects(passiveFirst, target, 684, SkillType.HeavyVibroblade,
                    CombatDamageType.Physical, isAbilityDamage: true);
                GameServices.CombatCriticalHitEffects.ApplyCriticalHitEffects(passiveFirst, target, 684, 1);
            }
            ctx.AssertEqual(61, GetCurrentHitPoints(baseline), "ordinary stacked lifesteal heals 60 HP");
            ctx.AssertEqual(181, GetCurrentHitPoints(criticalFirst), "critical healing adds 120 HP alongside ordinary lifesteal");
            ctx.AssertEqual(181, GetCurrentHitPoints(passiveFirst), "reversed trigger order and healing bonuses preserve the same caps");

            using (GameServices.CombatResources.BeginDamageDerivedHealing(criticalFirst, target))
            {
                GameServices.CombatCriticalHitEffects.ApplyCriticalHitEffects(criticalFirst, target, 684, 1);
                ctx.AssertEqual(181, GetCurrentHitPoints(criticalFirst), "another critical hit cannot heal during the eight-second cooldown");
                GameServices.CombatHitEffects.ApplyDamageDealtEffects(criticalFirst, target, 684, SkillType.HeavyVibroblade,
                    CombatDamageType.Physical, isAbilityDamage: true);
            }
            ctx.AssertEqual(241, GetCurrentHitPoints(criticalFirst), "cooldown prevents another proc while ordinary healing spends the last 60 HP");
            using (GameServices.CombatResources.BeginDamageDerivedHealing(criticalFirst, target))
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(criticalFirst, 684, 25),
                    "critical and ordinary healing together exhaust the shared 240-HP rolling budget");

            await ctx.DelaySecondsAsync(8.1f);
            ObjectPlugin.SetCurrentHitPoints(criticalFirst, 1);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(criticalFirst, target))
            {
                GameServices.CombatCriticalHitEffects.ApplyCriticalHitEffects(criticalFirst, target, 684, 1);
                GameServices.CombatHitEffects.ApplyDamageDealtEffects(criticalFirst, target, 684, SkillType.HeavyVibroblade,
                    CombatDamageType.Physical, isAbilityDamage: true);
            }
            ctx.AssertEqual(181, GetCurrentHitPoints(criticalFirst), "expired cooldown and rolling receipts allow the next critical proc");
        }

        [EngineTest("Critical healing without a cooldown uses the ordinary passive allowance", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task UnrestrictedCriticalHealing(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            Prepare(ctx, target, 1000, 1000);
            TemporaryStatModifier.Add(source, StatType.CriticalHPPercentOfDamageRestore, 25, 30f);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
            {
                GameServices.CombatCriticalHitEffects.ApplyCriticalHitEffects(source, target, 684, 1);
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 8),
                    "a critical proc with no cooldown shares the ordinary per-hit allowance");
            }
            ctx.AssertEqual(61, GetCurrentHitPoints(source), "unrestricted critical healing cannot claim the larger allowance");
        }

        [EngineTest("Cooldown healing respects aggregate damage and overkill limits", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task CriticalDamageLimits(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            Prepare(ctx, target, 1000, 1000);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
            {
                ctx.AssertEqual(120, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 300, 100, passiveHealingCooldownSeconds: 8),
                    "cooldown recovery can use its 120-HP allowance");
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 300, 100, passiveHealingCooldownSeconds: 8),
                    "the same hit cannot refill its cooldown allowance");
                ctx.AssertEqual(30, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 300, 100),
                    "ordinary lifesteal only uses the remaining 50%-of-damage allowance");
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 300, 100, true),
                    "active healing shares the aggregate damage ceiling");
            }
            ObjectPlugin.SetCurrentHitPoints(target, 20);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
            {
                ctx.AssertEqual(10, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 100, passiveHealingCooldownSeconds: 8),
                    "cooldown healing cannot draw more than half the target's remaining HP");
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 100),
                    "ordinary healing cannot reuse the target's overkill health");
            }
        }

        [EngineTest("Lifesteal excludes overkill and overhealing does not spend recovery budgets", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task EffectiveHealing(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1000);
            Prepare(ctx, target, 1000, 1000);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "full-health healing spends nothing");

            ObjectPlugin.SetCurrentHitPoints(source, 999);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(1, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "only the missing HP spends allowance");
            ObjectPlugin.SetCurrentHitPoints(source, 1);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(60, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "next hit retains its per-hit allowance");

            ObjectPlugin.SetCurrentHitPoints(target, 20);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(10, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 50, true), "a 20-HP target supplies at most 10 HP of healing");

            SetPlotFlag(target, true);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 50, true), "an invulnerable plot target cannot supply healing");
        }

        [EngineTest("Kill recovery shares a six-second allowance without suppressing other kill rewards", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task KillRecovery(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            TemporaryStatModifier.Add(source, StatType.DefeatedEnemyHPPercentRestore, 22, 30f);
            TemporaryStatModifier.Add(source, StatType.HealingReceivedPercentAdjustment, 35, 30f);
            TemporaryStatModifier.Add(source, StatType.DefeatedEnemyAttackPercentAdjustment, 15, 30f);
            TemporaryStatModifier.Add(source, StatType.DefeatedEnemyAttackDurationSeconds, 30, 30f);
            for (var i = 0; i < 5; i++)
                GameServices.CombatDefeatedEnemyEffects.ApplyDefeatedEnemyEffects(source);
            ctx.AssertEqual(121, GetCurrentHitPoints(source), "five kills share a 120-HP allowance after bonuses");
            ctx.Assert(Stat.GetStatAdjustment(source, StatType.AttackPercentAdjustment) >= 15, "kill attack reward still applies");
            await ctx.DelaySecondsAsync(6.1f);
            GameServices.CombatDefeatedEnemyEffects.ApplyDefeatedEnemyEffects(source);
            ctx.AssertEqual(241, GetCurrentHitPoints(source), "expired receipts release their allowance");
        }

        [EngineTest("Force Drain uses its shared healing cap and does not apply Combat Readiness twice", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task ForceDrain(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var source = fixture.Creature;
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, target, 1000, 1000);
            ctx.MakeHostile(target);
            ctx.Assert(GetIsReactionTypeHostile(target, source), "drain target is hostile to the player fixture");
            fixture.Update(record =>
            {
                record.Perks[PerkType.ForceDrain] = 3;
                CreatureStat.AdjustPlayerMaxHP(record, source, 1000 - GetMaxHitPoints(source));
            });
            ObjectPlugin.SetCurrentHitPoints(source, 1);
            TemporaryStatModifier.Add(source, StatType.CombatReadinessPercent, 15, 30f);
            TemporaryStatModifier.Add(source, StatType.HealingReceivedPercentAdjustment, 20, 30f);
            ctx.SetResources(source, 100, 100);
            GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(true);
            try
            {
                var definition = new ForceDrainAbilityDefinition().BuildAbilities()[FeatType.ForceDrain3];
                AbilityImpactLifecycle.BeginAbilityImpact(source, definition);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(source,
                        () => definition.ImpactAction(source, target, 3, GetLocation(target)));
                }
                finally
                {
                    AbilityImpactLifecycle.EndAbilityImpact(source);
                }
                await ctx.DelaySecondsAsync(0.5f);
                var damage = 1000 - GetCurrentHitPoints(target);
                ctx.Assert(damage > 0, "Force Drain lands against the target");
                ctx.Assert(GetCurrentHitPoints(target) > 500, "target remains above the enhanced-drain threshold");
                var requested = CombatResources.ApplyHealingReceivedAdjustment(source, GameMath.PercentOf(damage, 40), false);
                var expected = Math.Min(GameMath.PercentOf(damage, 50), Math.Min(requested,
                    CombatRules.CalculateMaxHPHealingBudget(GetMaxHitPoints(source), CombatResourcesService.MaximumActivatedDamageHealingMaxHPPercent)));
                ctx.AssertEqual(expected, GetCurrentHitPoints(source) - 1, "healing applies the damage and maximum-HP caps without another Readiness multiplier");
            }
            finally
            {
                GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(null);
            }
        }

        [EngineTest("Area lifesteal shares one passive budget across all struck targets", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task AreaHealing(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var targets = new uint[20];
            for (var i = 0; i < targets.Length; i++)
                targets[i] = ctx.SpawnCreature("civilian", 3f + i);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            foreach (var target in targets)
                Prepare(ctx, target, 1000, 1000);
            TemporaryStatModifier.Add(source, StatType.DamageDealtHPPercentRestore, 12, 30f);
            var definition = AbilityCatalog.GetAbilityDetail(FeatType.ForceDrain3);
            AbilityImpactLifecycle.BeginAbilityImpact(source, definition);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(source, () =>
                {
                    foreach (var target in targets)
                        AbilityHostileImpact.ApplyHostileCombatImpact(source, target, SkillType.Force, 200, CombatDamageType.Force);
                });
            }
            finally { AbilityImpactLifecycle.EndAbilityImpact(source); }
            ctx.AssertEqual(241, GetCurrentHitPoints(source), "twenty targets share 240 HP of passive healing");
        }

        [EngineTest("Repeated queued impacts cannot heal from the same overkill health twice", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task QueuedOverkill(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            Prepare(ctx, target, 1000, 20);
            TemporaryStatModifier.Add(source, StatType.DamageDealtHPPercentRestore, 8, 30f);
            var definition = AbilityCatalog.GetAbilityDetail(FeatType.ForceDrain3);
            AbilityImpactLifecycle.BeginAbilityImpact(source, definition);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(source, () =>
                {
                    AbilityHostileImpact.ApplyHostileCombatImpact(source, target, SkillType.Force, 200, CombatDamageType.Force);
                    AbilityHostileImpact.ApplyHostileCombatImpact(source, target, SkillType.Force, 200, CombatDamageType.Force);
                });
            }
            finally { AbilityImpactLifecycle.EndAbilityImpact(source); }
            ctx.AssertEqual(3, GetCurrentHitPoints(source), "only the first impact can draw 8% of the target's 20 remaining HP");
        }

        [EngineTest("Lifesteal includes temporary HP once when calculating damageable health", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task TemporaryHealthDamage(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            Prepare(ctx, target, 1000, 1);
            TemporaryHitPointEffects.ApplyFlat(target, "LIFESTEAL_TARGET", 100, 30f);
            ctx.AssertEqual(1, ObjectPlugin.GetCurrentHitPoints(target), "NWNX reports the target's underlying HP");
            ctx.AssertEqual(100, TemporaryHitPointEffectsService.GetRemaining(target), "target has a 100-HP temporary pool");
            ctx.AssertEqual(101, GetCurrentHitPoints(target), "native current HP already includes the temporary pool");
            ctx.AssertEqual(101, AbilityImpactState.GetRemainingDamageTargetHP(source, target),
                "damageable health counts the temporary pool exactly once");
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(50, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 100, 50, true),
                    "a hit absorbed by temporary HP still supplies its full damage-derived healing");

            AssignCommand(source, () => ApplyEffectToObject(DurationType.Instant, EffectDamage(100), target));
            await ctx.WaitUntilAsync(() => TemporaryHitPointEffectsService.GetRemaining(target) == 0,
                3f, "the real hit to consume the temporary pool");
            ctx.AssertEqual(1, GetCurrentHitPoints(target), "underlying HP remains after the shield absorbs the hit");
            ctx.AssertEqual(51, GetCurrentHitPoints(source), "the source receives 50 HP from shield damage");
            ctx.AssertEqual(1, AbilityImpactState.GetRemainingDamageTargetHP(source, target), "consumed temporary HP cannot supply another hit");
        }

        [EngineTest("Queued lifesteal cannot reuse stacked temporary HP or heal from shield overkill", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task QueuedTemporaryHealthOverkill(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            Prepare(ctx, target, 1000, 1);
            TemporaryHitPointEffects.ApplyFlat(target, "LIFESTEAL_TARGET_FIRST", 100, 30f);
            TemporaryHitPointEffects.ApplyFlat(target, "LIFESTEAL_TARGET_SECOND", 50, 30f);
            TemporaryStatModifier.Add(source, StatType.DamageDealtHPPercentRestore, 8, 30f);
            var definition = AbilityCatalog.GetAbilityDetail(FeatType.ForceDrain3);
            AbilityImpactLifecycle.BeginAbilityImpact(source, definition);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(source, () =>
                {
                    ctx.AssertEqual(151, AbilityImpactState.GetRemainingDamageTargetHP(source, target),
                        "both temporary pools and underlying HP are counted once");
                    AbilityHostileImpact.ApplyHostileCombatImpact(source, target, SkillType.Force, 100, CombatDamageType.Force);
                    ctx.AssertEqual(51, AbilityImpactState.GetRemainingDamageTargetHP(source, target),
                        "the first queued hit reserves 100 HP from the combined pool");
                    AbilityHostileImpact.ApplyHostileCombatImpact(source, target, SkillType.Force, 100, CombatDamageType.Force);
                    ctx.AssertEqual(0, AbilityImpactState.GetRemainingDamageTargetHP(source, target),
                        "the second queued hit claims the last 51 HP and excludes overkill");
                    AbilityHostileImpact.ApplyHostileCombatImpact(source, target, SkillType.Force, 100, CombatDamageType.Force);
                });
            }
            finally { AbilityImpactLifecycle.EndAbilityImpact(source); }
            ctx.AssertEqual(14, GetCurrentHitPoints(source), "8% lifesteal heals 8 HP, then 5 HP, then zero");
        }

        [EngineTest("Shielded recipients recover base HP from drains, lifesteal and kills", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task ShieldedRecipientRecovery(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 600);
            Prepare(ctx, target, 1000, 1000);
            TemporaryHitPointEffects.ApplyFlat(source, "LIFESTEAL_RECIPIENT", 500, 30f);
            TemporaryStatModifier.Add(source, StatType.HealingReceivedAttackPercentAdjustment, 10, 30f);
            TemporaryStatModifier.Add(source, StatType.HealingReceivedAttackDurationSeconds, 30, 30f);
            TemporaryStatModifier.Add(source, StatType.DefeatedEnemyHPPercentRestore, 12, 30f);
            ctx.AssertEqual(1100, GetCurrentHitPoints(source), "native HP exceeds maximum while base HP is missing");
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
            {
                ctx.AssertEqual(150, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 40, true),
                    "active drain restores missing base HP despite the shield");
                ctx.AssertEqual(60, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25),
                    "ordinary lifesteal also restores base HP");
            }
            ctx.AssertEqual(810, ObjectPlugin.GetCurrentHitPoints(source), "both damage-derived heals reach base HP");
            ctx.AssertEqual(10, Stat.GetStatAdjustment(source, StatType.AttackPercentAdjustment),
                "receiving healing still triggers the attack reward while shielded");
            GameServices.CombatDefeatedEnemyEffects.ApplyDefeatedEnemyEffects(source);
            GameServices.CombatDefeatedEnemyEffects.ApplyDefeatedEnemyEffects(source);
            ctx.AssertEqual(930, ObjectPlugin.GetCurrentHitPoints(source), "kill recovery heals base HP and retains its 120-HP budget");
            ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetRemaining(source), "healing does not replace or consume temporary HP");
        }

        [EngineTest("Shielded overhealing spends only recovered base HP from shared budgets", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task ShieldedRecipientOverhealing(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 999);
            Prepare(ctx, target, 1000, 1000);
            TemporaryHitPointEffects.ApplyFlat(source, "LIFESTEAL_RECIPIENT", 500, 30f);
            TemporaryStatModifier.Add(source, StatType.DefeatedEnemyHPPercentRestore, 12, 30f);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(1, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "only one missing base HP is healed");
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "full base HP cannot spend passive budget");
            GameServices.CombatDefeatedEnemyEffects.ApplyDefeatedEnemyEffects(source);
            ObjectPlugin.SetCurrentHitPoints(source, 500);
            GameServices.CombatDefeatedEnemyEffects.ApplyDefeatedEnemyEffects(source);
            ctx.AssertEqual(620, ObjectPlugin.GetCurrentHitPoints(source), "a full-health kill did not spend the kill budget");
            foreach (var expected in new[] { 60, 60, 60, 59 })
            {
                using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                    ctx.AssertEqual(expected, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25),
                        "only the one effective HP from the first hit was charged to the passive budget");
            }
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                ctx.AssertEqual(0, GameServices.CombatResources.ApplyDamageDerivedHealing(source, 684, 25), "the 240-HP rolling limit still applies");
            ctx.AssertEqual(859, ObjectPlugin.GetCurrentHitPoints(source), "base HP receives 120 kill HP plus 239 remaining passive HP");
            ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetRemaining(source), "overhealing does not refill or consume the shield");
        }

        [EngineTest("Ability lifesteal includes reactive shields before reserving queued damage", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task ReactiveShieldAbilityHealing(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            PrepareReactiveShield(ctx, target);
            ctx.MakeHostile(target);
            ctx.Assert(GetIsReactionTypeHostile(target, source), "the ability target is hostile");
            TemporaryStatModifier.Add(source, StatType.DamageDealtHPPercentRestore, 8, 30f);
            AbilityImpactLifecycle.BeginAbilityImpact(source, AbilityCatalog.GetAbilityDetail(FeatType.ForceDrain3));
            try
            {
                await ctx.ExecuteInCreatureContextAsync(source, () =>
                {
                    int damage;
                    using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
                    {
                        damage = Ability.ApplyCombatImpact(source, target, GetLocation(target), SkillType.Force,
                            400, 0, null, false, damageType: CombatDamageType.Force, awardsCombatPoints: false,
                            resolvesHit: false, canCritical: false, useUnscaledDamage: true);
                        ctx.Assert(damage >= 375 && damage < 600, "the hit is fatal without the reactive shield and survivable with it");
                        ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetRemaining(target), "damage calculation grants the shield before queueing the hit");
                        ctx.AssertEqual(1 + GameMath.PercentOf(damage, 8), ObjectPlugin.GetCurrentHitPoints(source),
                            "passive recovery uses the hit's full damage, including shield absorption");
                        ctx.AssertEqual(150, GameServices.CombatResources.ApplyDamageDerivedHealing(source, damage, 40, true),
                            "the outer active-drain scope also observes the newly granted shield");
                    }
                    ctx.AssertEqual(600 - damage, AbilityImpactState.GetRemainingDamageTargetHP(source, target),
                        "the queued hit is subtracted from base HP plus the new shield exactly once");
                    AbilityHostileImpact.ApplyHostileCombatImpact(source, target, SkillType.Force, 400, CombatDamageType.Force);
                    var expected = 1 + 150 + GameMath.PercentOf(damage, 8) + GameMath.PercentOf(600 - damage, 8);
                    ctx.AssertEqual(expected, ObjectPlugin.GetCurrentHitPoints(source), "the second hit only draws from unclaimed shield and base HP");
                    AbilityHostileImpact.ApplyHostileCombatImpact(source, target, SkillType.Force, 400, CombatDamageType.Force);
                    ctx.AssertEqual(expected, ObjectPlugin.GetCurrentHitPoints(source), "the third hit cannot heal from shield overkill");
                });
            }
            finally { AbilityImpactLifecycle.EndAbilityImpact(source); }
        }

        [EngineTest("Critical lifesteal sees shields granted by damage-taken modifiers", Category = "CombatHealing", TimeoutSeconds = 20f)]
        public static async Task ReactiveShieldCriticalHealing(EngineTestContext ctx)
        {
            var source = ctx.SpawnCreature("civilian", 1f);
            var target = ctx.SpawnCreature("civilian", 3f);
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, source, 1000, 1);
            PrepareReactiveShield(ctx, target);
            TemporaryStatModifier.Add(source, StatType.CriticalHPPercentOfDamageRestore, 25, 30f);
            TemporaryStatModifier.Add(source, StatType.CriticalHPPercentOfDamageRestoreCooldownSeconds, 8, 30f);
            using (GameServices.CombatResources.BeginDamageDerivedHealing(source, target))
            {
                var damage = GameServices.CombatDamageTaken.ApplyDamageTakenModifiers(target, 400, source, CombatDamageType.Force);
                ctx.AssertEqual(400, damage, "the shield preserves the incoming damage amount");
                ctx.AssertEqual(600, GetCurrentHitPoints(target), "reactive shield increases damageable HP from 100 to 600");
                GameServices.CombatCriticalHitEffects.ApplyCriticalHitEffects(source, target, damage, 1);
                ctx.AssertEqual(101, ObjectPlugin.GetCurrentHitPoints(source), "the critical proc heals 25% of 400 instead of 25% of the old 100 HP");
                ctx.AssertEqual(60, GameServices.CombatResources.ApplyDamageDerivedHealing(source, damage, 25), "ordinary healing keeps its separate allowance");
            }
        }

        private static void PrepareReactiveShield(EngineTestContext ctx, uint target)
        {
            Prepare(ctx, target, 1000, 100);
            TemporaryStatModifier.Add(target, StatType.LowHPTemporaryHPThresholdPercent, 10, 30f);
            TemporaryStatModifier.Add(target, StatType.LowHPTemporaryHPPercent, 50, 30f);
            TemporaryStatModifier.Add(target, StatType.LowHPTemporaryHPDurationSeconds, 30, 30f);
            TemporaryStatModifier.Add(target, StatType.LowHPTemporaryHPCooldownSeconds, 30, 30f);
        }

        private static void Prepare(EngineTestContext ctx, uint creature, int maximumHP, int currentHP)
        {
            ctx.SuppressNPCNaturalRegen(creature);
            SetPlotFlag(creature, false);
            CreatureStat.SetNPCMaxHitPoints(creature, maximumHP, true);
            ObjectPlugin.SetCurrentHitPoints(creature, currentHP);
        }
    }
}
