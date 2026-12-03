using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class CombatPerkRegressionEngineTests
    {
        [EngineTest("Focus Stim accuracy applies to queued weapon abilities", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task FocusStimQueuedWeaponAccuracy(EngineTestContext ctx)
        {
            var attacker = ctx.SpawnCreature("nw_bandit001");
            await ctx.WaitFrameAsync();
            Prepare(ctx, attacker);

            foreach (var rank in new[] { 1, 2 })
            {
                var bonus = rank == 1 ? 5 : 8;
                IStatusEffect effect = rank == 1 ? new FocusStim1StatusEffect() : new FocusStim2StatusEffect();
                ctx.AssertEqual(0, GameServices.CombatQueuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(attacker, SkillType.Vibroblade),
                    "Queued accuracy starts without a bonus or idle snapshot");
                var accuracy = Stat.GetStatAdjustment(attacker, StatType.AccuracyPercentAdjustment);
                ctx.Assert(StatusEffectApplication.ApplyStatusEffect(attacker, attacker, effect, 120f), "Focus Stim applies");
                ctx.AssertEqual(bonus, GameServices.CombatQueuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(attacker, SkillType.Vibroblade),
                    "Focus Stim affects the queued weapon roll without an idle snapshot");
                ctx.AssertEqual(76 + bonus, CombatRules.CalculateHitRate(2, 0,
                    GameServices.CombatQueuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(attacker, SkillType.Vibroblade)),
                    "Focus Stim adds percentage points to the queued hit chance");
                ctx.AssertEqual(0, GameServices.CombatQueuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(attacker, SkillType.Mimicry),
                    "Focus Stim excludes Mimicry");
                ctx.AssertEqual(accuracy, Stat.GetStatAdjustment(attacker, StatType.AccuracyPercentAdjustment),
                    "Focus Stim does not change ordinary attack accuracy");

                TemporaryStatModifier.Replace(attacker, StatType.QueuedWeaponAbilityActivationCriticalRateSkillType,
                    (int)SkillType.Vibroblade, 30f, StatType.QueuedWeaponAbilityActivationCriticalRateSkillType);
                TemporaryStatModifier.Replace(attacker, StatType.QueuedWeaponAbilityIdleHitChancePercentAdjustment,
                    3, 30f, StatType.QueuedWeaponAbilityActivationCriticalRateSkillType);
                ctx.AssertEqual(bonus + 3, GameServices.CombatQueuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(attacker, SkillType.Vibroblade),
                    "Focus Stim stacks with the matching idle bonus");
                ctx.AssertEqual(bonus, GameServices.CombatQueuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(attacker, SkillType.Rifle),
                    "Focus Stim remains when the idle bonus belongs to another skill");
                GameServices.CombatQueuedAbilityBonus.ClearQueuedWeaponAbilityActivationBonuses(attacker);
                StatusEffect.RemoveAllStatusEffects(attacker);
                ctx.AssertEqual(0, GameServices.CombatQueuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(attacker, SkillType.Vibroblade),
                    "Removing Focus Stim removes its accuracy bonus");
            }
        }

        [EngineTest("Blood Frenzy restores stamina at both ranks on bleeding targets", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task BloodFrenzyStamina(EngineTestContext ctx)
        {
            var beast = ctx.SpawnCreature("nw_bandit001");
            var target = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, beast);
            Prepare(ctx, target);
            ctx.MakeHostile(target);
            ctx.Assert(StatusEffectApplication.ApplyStatusEffect(beast, target, new BleedStatusEffect(), 120f), "Bleed applies");
            foreach (var rank in new[] { 1, 2 })
            {
                ctx.SetNPCPerkLevel(beast, PerkType.BeastBloodFrenzy, rank);
                ctx.AssertEqual(rank == 1 ? 20 : 30,
                    Stat.GetStatAdjustment(beast, StatType.DamageDealtBleedingTargetStaminaRestoreChance), "Blood Frenzy chance");
                var procs = 0;
                ctx.SeedRandom(12345);
                for (var hit = 0; hit < 100; hit++)
                {
                    SetLocalInt(beast, "STAMINA", 0);
                    GameServices.CombatHitEffects.ApplyDamageDealtEffects(beast, target, 10, SkillType.BeastMastery);
                    var restored = Stat.GetCurrentStamina(beast);
                    ctx.Assert(restored is 0 or 1, "Each proc restores exactly one STM");
                    procs += restored;
                }
                ctx.Assert(procs > 0 && procs < 100, "The chance must produce both hits and misses");
                ctx.Log($"Blood Frenzy rank {rank}: {procs} STM restores in 100 seeded direct hits.");
            }
            StatusEffect.RemoveAllStatusEffects(target);
            SetLocalInt(beast, "STAMINA", 0);
            for (var hit = 0; hit < 100; hit++)
                GameServices.CombatHitEffects.ApplyDamageDealtEffects(beast, target, 10, SkillType.BeastMastery);
            ctx.AssertEqual(0, Stat.GetCurrentStamina(beast), "Non-bleeding targets never restore STM");
        }

        [EngineTest("Control application riders require an applied Control status", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task ControlApplicationRidersRequireAppliedControl(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var immuneTarget = ctx.SpawnCreature("nw_rat001", 2f);
            var controlTarget = ctx.SpawnCreature("nw_rat001", 3f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            foreach (var target in new[] { immuneTarget, controlTarget })
                Prepare(ctx, target);

            // NPC perks feed the same stat aggregation as player perks. Clear unrelated NPC-default
            // perks so the assertions isolate Charged Blows and Skull Rattle.
            foreach (var perk in Enum.GetValues<PerkType>().Distinct().Where(perk => perk != PerkType.Invalid))
                ctx.SetNPCPerkLevel(caster, perk, 0);
            ctx.SetNPCPerkLevel(caster, PerkType.ChargedBlows, 1);
            ctx.SetNPCPerkLevel(caster, PerkType.SkullRattle, 1);
            ctx.AssertEqual((int)StatusEffectCategory.Control,
                Stat.GetStatAdjustment(caster, StatType.StatusAppliedRequiredCategory),
                "the selected NPC perks declare the Control rider category");
            ctx.AssertEqual(10, Stat.GetStatAdjustment(caster, StatType.StatusAppliedNextAttackDamageBonus),
                "Charged Blows supplies its rank-one next-attack bonus through perk stats");

            var epicenter = AbilityCatalog.GetAbilityDetail(FeatType.Epicenter1);
            var immuneTargetAccuracy = Stat.GetStatAdjustment(immuneTarget, StatType.AccuracyPercentAdjustment);
            TemporaryStatModifier.Add(immuneTarget, StatType.KnockdownImmunity, 1, 120f, "ENGINE_TEST_KNOCKDOWN_IMMUNITY");
            GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(true);
            try
            {
                async Task ApplyEpicenter(uint target)
                {
                    AbilityImpactLifecycle.BeginAbilityImpact(caster, epicenter);
                    try
                    {
                        await ctx.ExecuteInCreatureContextAsync(caster,
                            () => epicenter.ImpactAction(caster, caster, 1, GetLocation(caster)));
                    }
                    finally
                    {
                        AbilityImpactLifecycle.EndAbilityImpact(caster);
                    }
                }

                ctx.MakeHostile(immuneTarget);
                await ApplyEpicenter(immuneTarget);
                ctx.Assert(StatusEffect.HasStatusEffect<SunderStatusEffect>(immuneTarget),
                    "Epicenter's non-Control additional status applies despite Knockdown immunity");
                ctx.Assert(!StatusEffect.HasStatusEffect<KnockdownStatusEffect>(immuneTarget),
                    "the target's Knockdown immunity rejects Epicenter's Control status");
                ctx.AssertEqual(0, GameServices.CombatAbilityBonus.GetStatusAppliedNextAttackDamageBonus(caster),
                    "Sunder alone must not trigger Charged Blows");
                ctx.AssertEqual(immuneTargetAccuracy,
                    Stat.GetStatAdjustment(immuneTarget, StatType.AccuracyPercentAdjustment),
                    "Sunder alone must not trigger Skull Rattle");
                ChangeToStandardFaction(immuneTarget, StandardFaction.Defender);

                ctx.MakeHostile(controlTarget);
                var controlTargetAccuracy = Stat.GetStatAdjustment(controlTarget, StatType.AccuracyPercentAdjustment);
                await ApplyEpicenter(controlTarget);
                ctx.Assert(StatusEffect.HasStatusEffect<SunderStatusEffect>(controlTarget), "Epicenter applies Sunder");
                ctx.Assert(StatusEffect.HasStatusEffect<KnockdownStatusEffect>(controlTarget),
                    "a fresh target accepts Epicenter's Control status");
                ctx.AssertEqual(10, GameServices.CombatAbilityBonus.GetStatusAppliedNextAttackDamageBonus(caster),
                    "successfully applied Control triggers Charged Blows");
                ctx.AssertEqual(controlTargetAccuracy - 10,
                    Stat.GetStatAdjustment(controlTarget, StatType.AccuracyPercentAdjustment),
                    "successfully applied Control triggers Skull Rattle");
            }
            finally
            {
                GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(null);
            }
        }

        [EngineTest("Guard Counter III counts as a Control ability only after a guarded hit", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task GuardCounterGuardedDazeCountsAsControl(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var unguardedTarget = ctx.SpawnCreature("nw_rat001", 2f);
            var guardedTarget = ctx.SpawnCreature("nw_rat001", 3f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            foreach (var target in new[] { unguardedTarget, guardedTarget })
                Prepare(ctx, target);

            foreach (var perk in Enum.GetValues<PerkType>().Distinct().Where(perk => perk != PerkType.Invalid))
                ctx.SetNPCPerkLevel(caster, perk, 0);
            ctx.SetNPCPerkLevel(caster, PerkType.GuardTraining, 1);
            ctx.AssertEqual((int)StatusEffectCategory.Control,
                Stat.GetStatAdjustment(caster, StatType.StatusAppliedRequiredCategory),
                "Guard Training declares the Control rider category");

            var guardCounter = AbilityCatalog.GetAbilityDetail(FeatType.GuardCounter3);
            async Task ApplyGuardCounter(uint target)
            {
                ctx.MakeHostile(target);
                AbilityImpactLifecycle.BeginAbilityImpact(caster, guardCounter);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(caster,
                        () => guardCounter.ImpactAction(caster, target, 3, GetLocation(target)));
                }
                finally
                {
                    AbilityImpactLifecycle.EndAbilityImpact(caster);
                }
                ChangeToStandardFaction(target, StandardFaction.Defender);
            }

            var defense = Stat.GetStatAdjustment(caster, StatType.PhysicalDefensePercentAdjustment);
            ctx.Assert(!GameServices.CombatDefenseMemory.HasRecentGuardedHit(caster, 30f), "the caster starts without a guarded hit");
            await ApplyGuardCounter(unguardedTarget);
            ctx.Assert(!StatusEffect.HasStatusEffect<DazedStatusEffect>(unguardedTarget),
                "without a guarded hit Guard Counter III inflicts no Daze");
            ctx.AssertEqual(defense, Stat.GetStatAdjustment(caster, StatType.PhysicalDefensePercentAdjustment),
                "without its Daze Guard Counter III is not a Control ability for Guard Training");

            GameServices.CombatGuardedHitEffects.TrackGuardedHit(caster);
            await ApplyGuardCounter(guardedTarget);
            ctx.Assert(StatusEffect.HasStatusEffect<DazedStatusEffect>(guardedTarget),
                "after a guarded hit Guard Counter III inflicts Daze");
            ctx.AssertEqual(defense + 10, Stat.GetStatAdjustment(caster, StatType.PhysicalDefensePercentAdjustment),
                "the guarded Daze makes Guard Counter III a Control ability for Guard Training");
        }

        [EngineTest("Scrapper Control accuracy reaches queued Guard Counter III only after a guarded hit", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task ScrapperControlAccuracyReachesQueuedGuardCounter(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            foreach (var perk in Enum.GetValues<PerkType>().Distinct().Where(perk => perk != PerkType.Invalid))
                ctx.SetNPCPerkLevel(caster, perk, 0);
            ctx.SetNPCPerkLevel(caster, PerkType.ScrapperControl, 1);

            // Queued abilities roll with the weapon attack, so the category accuracy must be added there.
            int QueuedHitChance(FeatType feat) => GameServices.CombatQueuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(
                caster, SkillType.Katar, AbilityCatalog.GetAbilityDetail(feat));
            var baseline = QueuedHitChance(FeatType.GuardCounter1);
            ctx.AssertEqual(baseline, QueuedHitChance(FeatType.GuardCounter3),
                "without a guarded hit Guard Counter III is not a control ability for Scrapper Control");

            GameServices.CombatGuardedHitEffects.TrackGuardedHit(caster);
            ctx.AssertEqual(baseline + 3, QueuedHitChance(FeatType.GuardCounter3),
                "after a guarded hit Scrapper Control adds +3% Ability Accuracy to Guard Counter III's queued roll");
            ctx.AssertEqual(baseline, QueuedHitChance(FeatType.GuardCounter1),
                "Guard Counter I never applies a control status");
        }

        [EngineTest("A conditional Control status counts for Control riders when it lands", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task ConditionalControlStatusTriggersControlRiders(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var quietTarget = ctx.SpawnCreature("nw_rat001", 2f);
            var attackingTarget = ctx.SpawnCreature("nw_rat001", 3f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            foreach (var target in new[] { quietTarget, attackingTarget })
                Prepare(ctx, target);

            foreach (var perk in Enum.GetValues<PerkType>().Distinct().Where(perk => perk != PerkType.Invalid))
                ctx.SetNPCPerkLevel(caster, perk, 0);
            ctx.SetNPCPerkLevel(caster, PerkType.ChargedBlows, 1);

            // Reprisal has no status of its own: it Dazes (a Control status) only a target that recently damaged you.
            var reprisal = AbilityCatalog.GetAbilityDetail(FeatType.Reprisal1);
            ctx.AssertEqual(StatusEffectCategory.None, reprisal.ResolveImpactStatusCategories(caster),
                "Reprisal authors no impact status, so only its conditional Daze can make it Control");
            async Task ApplyReprisal(uint target)
            {
                ctx.MakeHostile(target);
                AbilityImpactLifecycle.BeginAbilityImpact(caster, reprisal);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(caster,
                        () => reprisal.ImpactAction(caster, target, 1, GetLocation(target)));
                }
                finally
                {
                    AbilityImpactLifecycle.EndAbilityImpact(caster);
                }
                ChangeToStandardFaction(target, StandardFaction.Defender);
            }

            GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(true);
            try
            {
                await ApplyReprisal(quietTarget);
                ctx.Assert(!StatusEffect.HasStatusEffect<DazedStatusEffect>(quietTarget),
                    "Reprisal does not Daze a target that has not damaged you");
                ctx.AssertEqual(0, GameServices.CombatAbilityBonus.GetStatusAppliedNextAttackDamageBonus(caster),
                    "without its Daze Reprisal does not trigger Charged Blows");

                GameServices.CombatHitEffects.ApplyDamageDealtEffects(attackingTarget, caster, 5, SkillType.Invalid);
                ctx.Assert(GameServices.CombatActivity.HasRecentDamageTarget(attackingTarget, caster, 30f), "the target recently damaged the caster");
                await ApplyReprisal(attackingTarget);
                ctx.Assert(StatusEffect.HasStatusEffect<DazedStatusEffect>(attackingTarget),
                    "Reprisal Dazes a target that recently damaged you");
                ctx.AssertEqual(10, GameServices.CombatAbilityBonus.GetStatusAppliedNextAttackDamageBonus(caster),
                    "the conditional Daze triggers Charged Blows like any applied Control status");
            }
            finally
            {
                GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(null);
            }
        }

        [EngineTest("Redirecting Guard draws Enmity only from a controlled target attacking an ally", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task RedirectingGuardRequiresTargetAttackingAlly(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var ally = ctx.SpawnCreature("nw_bandit001", 1.5f);
            var allyAttacker = ctx.SpawnCreature("nw_rat001", 2f);
            var casterAttacker = ctx.SpawnCreature("nw_rat001", 2.5f);
            var idleTarget = ctx.SpawnCreature("nw_rat001", 3f);
            var challengedTarget = ctx.SpawnCreature("nw_rat001", 3.5f);
            await ctx.WaitFrameAsync();
            foreach (var creature in new[] { caster, ally, allyAttacker, casterAttacker, idleTarget, challengedTarget })
                Prepare(ctx, creature);

            foreach (var perk in Enum.GetValues<PerkType>().Distinct().Where(perk => perk != PerkType.Invalid))
                ctx.SetNPCPerkLevel(caster, perk, 0);
            ctx.SetNPCPerkLevel(caster, PerkType.RedirectingGuard, 1);
            ctx.AssertEqual(0, Stat.GetStatAdjustment(caster, StatType.StatusAppliedSelfEnmityPercentAdjustment),
                "Redirecting Guard no longer raises the caster's Enmity against every enemy");

            await ctx.ExecuteInCreatureContextAsync(caster, () => AddHenchman(caster, ally));
            await ctx.WaitUntilAsync(() => Party.IsInParty(caster, ally), 5f, "the ally to join the caster's party");

            var jointLock = AbilityCatalog.GetAbilityDetail(FeatType.JointLock1);
            async Task ApplyJointLock(uint target)
            {
                ctx.MakeHostile(target);
                AbilityImpactLifecycle.BeginAbilityImpact(caster, jointLock);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(caster,
                        () => jointLock.ImpactAction(caster, target, 1, GetLocation(target)));
                }
                finally
                {
                    AbilityImpactLifecycle.EndAbilityImpact(caster);
                }
                ChangeToStandardFaction(target, StandardFaction.Defender);
            }

            int ChallengeFromCaster(uint target) => StatusEffect.GetCreatureStatusEffects(target)
                .GetAllEffects()
                .Where(effect => effect is ChallengeEnmityStatusEffect && effect.Source == caster && !effect.IsFlaggedForRemoval)
                .Select(effect => effect.StatGroup.Stats.GetValueOrDefault(StatType.EnmityToStatusSourcePercentAdjustment))
                .DefaultIfEmpty(0)
                .Max();

            // A small lead, so Joint Lock's own damage and Enmity would make the caster the top target
            // if the check ran after the hit.
            EnmityChange.ModifyEnmity(ally, allyAttacker, 1);
            EnmityChange.ModifyEnmity(caster, casterAttacker, 100);
            EnmityChange.ModifyEnmity(ally, challengedTarget, 1);
            StatusEffectApplication.ApplyStatusEffect(caster, challengedTarget, new ChallengeEnmityStatusEffect(25), 60f);

            GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(true);
            try
            {
                await ApplyJointLock(allyAttacker);
                ctx.Assert(StatusEffect.HasStatusEffect<DazedStatusEffect>(allyAttacker), "Joint Lock Dazes the ally's attacker");
                ctx.AssertEqual(15, ChallengeFromCaster(allyAttacker),
                    "controlling a target attacking an ally gives +15% Enmity toward the caster on that target");
                ctx.AssertEqual(0, Stat.GetStatAdjustment(caster, StatType.EnmityPercentAdjustment),
                    "the caster's Enmity against other enemies is unchanged");

                await ApplyJointLock(casterAttacker);
                ctx.Assert(StatusEffect.HasStatusEffect<DazedStatusEffect>(casterAttacker), "Joint Lock Dazes the caster's attacker");
                ctx.AssertEqual(0, ChallengeFromCaster(casterAttacker), "a target attacking the caster is not attacking an ally");

                await ApplyJointLock(idleTarget);
                ctx.AssertEqual(0, ChallengeFromCaster(idleTarget), "a target attacking no one is not attacking an ally");

                await ApplyJointLock(challengedTarget);
                ctx.AssertEqual(25, ChallengeFromCaster(challengedTarget),
                    "Redirecting Guard does not replace a stronger Challenge from the same caster");
            }
            finally
            {
                GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(null);
            }
        }

        [EngineTest("Breaker Reversal's bonus waits for the next Katar control ability", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task BreakerReversalRequiresControlAbility(EngineTestContext ctx)
        {
            var defender = ctx.SpawnCreature("nw_bandit001");
            var attacker = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, defender);
            Prepare(ctx, attacker);

            foreach (var perk in Enum.GetValues<PerkType>().Distinct().Where(perk => perk != PerkType.Invalid))
                ctx.SetNPCPerkLevel(defender, perk, 0);
            ctx.SetNPCPerkLevel(defender, PerkType.BreakerReversal, 1);
            ctx.AssertEqual((int)StatusEffectCategory.Control,
                Stat.GetStatAdjustment(defender, StatType.DamageTakenNextSkillAbilityRequiredCategory),
                "Breaker Reversal requires a Control ability");

            StatusEffectCategory Categories(FeatType feat) =>
                AbilityCatalog.GetAbilityDetail(feat).ResolveImpactStatusCategories(defender);

            GameServices.CombatDamageTakenEffects.ApplyDamageTakenEffects(defender, attacker, 5);
            ctx.AssertEqual((0, 0, 0), GameServices.CombatAbilityBonus.ConsumeNextSkillAbilityBonuses(defender, SkillType.Katar, Categories(FeatType.GuardCounter1)),
                "a Katar ability without a Control status does not spend Breaker Reversal");
            ctx.AssertEqual((0, 0, 0), GameServices.CombatAbilityBonus.ConsumeNextSkillAbilityBonuses(defender, SkillType.Katar, Categories(FeatType.GuardCounter3)),
                "Guard Counter III without a guarded hit is not a Control ability");
            ctx.AssertEqual((20, 0, 0), GameServices.CombatAbilityBonus.ConsumeNextSkillAbilityBonuses(defender, SkillType.Katar, Categories(FeatType.JointLock1)),
                "the next Katar control ability spends Breaker Reversal's +20 DMG");
            ctx.AssertEqual((0, 0, 0), GameServices.CombatAbilityBonus.ConsumeNextSkillAbilityBonuses(defender, SkillType.Katar, Categories(FeatType.JointLock1)),
                "the bonus is spent once");

            GameServices.CombatDamageTakenEffects.ApplyDamageTakenEffects(defender, attacker, 5);
            GameServices.CombatGuardedHitEffects.TrackGuardedHit(defender);
            ctx.AssertEqual((20, 0, 0), GameServices.CombatAbilityBonus.ConsumeNextSkillAbilityBonuses(defender, SkillType.Katar, Categories(FeatType.GuardCounter3)),
                "Guard Counter III after a guarded hit is a control ability for Breaker Reversal");
        }

        [EngineTest("Beast areas select a single enemy and self-centered impacts select the beast", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task BeastAreaTargets(EngineTestContext ctx)
        {
            var beast = ctx.SpawnCreature("nw_bandit001");
            var target = ctx.SpawnCreature("nw_rat001", 2f);
            var edgeTarget = ctx.SpawnCreature("nw_rat001", 9.5f);
            var farTarget = ctx.SpawnCreature("nw_rat001", 11f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, beast);
            Prepare(ctx, target);
            Prepare(ctx, edgeTarget);
            Prepare(ctx, farTarget);
            ctx.MakeHostile(target);
            EnmityChange.ModifyEnmity(target, beast, 10);
            foreach (var feat in new[]
            {
                FeatType.PoisonBreath1, FeatType.PoisonBreath2, FeatType.PoisonBreath3,
                FeatType.IceBreath1, FeatType.IceBreath2, FeatType.IceBreath3,
                FeatType.CrushingSlam1, FeatType.CrushingSlam2, FeatType.CrushingSlam3,
                FeatType.Rampage1, FeatType.Rampage2, FeatType.PrimalOverrun1
            })
            {
                var ability = AbilityCatalog.GetAbilityDetail(feat);
                var action = AIInternals.Profiles[AIProfileType.BeastCompanion].Actions
                    .Single(candidate => candidate.Type == AIActionType.Ability && candidate.Feat == feat);
                var context = new AIContext(CompanionTargetAuthority, Enmity, EnmityAttack, Stealth, beast, AITriggerType.Heartbeat, target,
                    new AIProfile { Type = AIProfileType.BeastCompanion }, new AIState(), Array.Empty<uint>());
                ctx.Assert(ability.GetAITargetSelector() != null, $"{feat} declares its AI target");
                var selected = action.TargetSelector(context);
                var aimed = feat is FeatType.PoisonBreath1 or FeatType.PoisonBreath2 or FeatType.PoisonBreath3
                    or FeatType.IceBreath1 or FeatType.IceBreath2 or FeatType.IceBreath3;
                ctx.AssertEqual(aimed ? target : beast, selected, $"{feat} target");
                context.SetEvaluatedTarget(selected);
                ctx.Assert(action.Score(context) > 0, $"{feat} scores with one enemy in the actual companion profile");
                if (aimed)
                {
                    ctx.MakeHostile(edgeTarget);
                    Enmity.ClearEnmityTable(beast);
                    EnmityChange.ModifyEnmity(edgeTarget, beast, 10);
                    var edgeContext = new AIContext(CompanionTargetAuthority, Enmity, EnmityAttack, Stealth, beast, AITriggerType.Heartbeat, edgeTarget,
                        context.Profile, new AIState(), Array.Empty<uint>());
                    ctx.AssertEqual(edgeTarget, ability.GetAITargetSelector()(edgeContext), $"{feat} can reach beyond 6m within its 10m cone");
                    ChangeToStandardFaction(edgeTarget, StandardFaction.Defender);

                    ctx.MakeHostile(farTarget);
                    Enmity.ClearEnmityTable(beast);
                    EnmityChange.ModifyEnmity(farTarget, beast, 10);
                    var farContext = new AIContext(CompanionTargetAuthority, Enmity, EnmityAttack, Stealth, beast, AITriggerType.Heartbeat, farTarget,
                        context.Profile, new AIState(), Array.Empty<uint>());
                    ctx.AssertEqual(OBJECT_INVALID, ability.GetAITargetSelector()(farContext), $"{feat} rejects enemies beyond cone reach");
                    ChangeToStandardFaction(farTarget, StandardFaction.Defender);
                    Enmity.ClearEnmityTable(beast);
                    EnmityChange.ModifyEnmity(target, beast, 10);
                }
                else
                {
                    ctx.MakeHostile(farTarget);
                    Enmity.ClearEnmityTable(beast);
                    EnmityChange.ModifyEnmity(farTarget, beast, 10);
                    var farContext = new AIContext(CompanionTargetAuthority, Enmity, EnmityAttack, Stealth, beast, AITriggerType.Heartbeat, farTarget,
                        context.Profile, new AIState(), Array.Empty<uint>());
                    var farSelected = action.TargetSelector(farContext);
                    ctx.AssertEqual(OBJECT_INVALID, farSelected, $"{feat} rejects an enemy outside its 5m radius");
                    farContext.SetEvaluatedTarget(farSelected);
                    ctx.AssertEqual(0, action.Score(farContext), $"{feat} does not spend stamina on an empty area");
                    ChangeToStandardFaction(farTarget, StandardFaction.Defender);
                    Enmity.ClearEnmityTable(beast);
                    EnmityChange.ModifyEnmity(target, beast, 10);
                }
            }
        }

        [EngineTest("Companion natural regeneration preserves resource caps and stamina delay", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task CompanionRegeneration(EngineTestContext ctx)
        {
            var beast = ctx.SpawnCreature("nw_bandit001");
            // Spawn initialization resets NPC pools to full some time after the first frame, which turned the 31 stamina
            // this test sets into 32. Wait it out before setting them.
            await ctx.DelaySecondsAsync(1f);
            Prepare(ctx, beast);
            ctx.SetNPCResources(beast, 10, 10);
            var maxFP = Stat.GetMaxFP(beast);
            var maxSTM = Stat.GetMaxStamina(beast);
            // The creature's own heartbeat also regenerates stamina whatever the beast delay says, so the whole sequence
            // runs inside one script call: nothing else can act on the creature until it returns.
            int fpDuringDelay = 0, stmDuringDelay = 0, stmAfterDelay = 0, fpCapped = 0, stmCapped = 0;
            await ctx.ExecuteInCreatureContextAsync(beast, () =>
            {
                SetLocalInt(beast, "FP", maxFP - 1);
                SetLocalInt(beast, "STAMINA", maxSTM - 1);
                DeleteLocalInt(beast, CreatureStatService.SuppressNaturalRegenVariable);
                // The delay is read against the game clock, which another test may have moved off the wall clock.
                SetLocalString(beast, "BEAST_STAMINA_REGEN_AVAILABLE_AT", SWLOR.Game.Server.Core.Clock.UtcNow.AddMinutes(1).Ticks.ToString());
                CreatureStat.RestoreBeastStats();
                fpDuringDelay = Stat.GetCurrentFP(beast);
                stmDuringDelay = Stat.GetCurrentStamina(beast);
                DeleteLocalString(beast, "BEAST_STAMINA_REGEN_AVAILABLE_AT");
                CreatureStat.RestoreBeastStats();
                stmAfterDelay = Stat.GetCurrentStamina(beast);
                CreatureStat.RestoreBeastStats();
                fpCapped = Stat.GetCurrentFP(beast);
                stmCapped = Stat.GetCurrentStamina(beast);
                SetLocalInt(beast, CreatureStatService.SuppressNaturalRegenVariable, 1);
            });
            ctx.AssertEqual(maxFP, fpDuringDelay, "FP regenerates while stamina is delayed");
            ctx.AssertEqual(maxSTM - 1, stmDuringDelay, "Spending stamina delays its regeneration");
            ctx.AssertEqual(maxSTM, stmAfterDelay, "Stamina regenerates when its delay expires");
            ctx.AssertEqual(maxFP, fpCapped, "FP stays capped");
            ctx.AssertEqual(maxSTM, stmCapped, "Stamina stays capped");
        }

        [EngineTest("Beast defensive buffs retain their full reduction and Force Suppression reports the combined penalty", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task DefensiveAndAttackModifiers(EngineTestContext ctx)
        {
            var beast = ctx.SpawnCreature("nw_bandit001");
            await ctx.WaitFrameAsync();
            Prepare(ctx, beast);
            foreach (var entry in new[] { (FeatType.RampartHide1, -20), (FeatType.UnbreakableBeast1, -25) })
            {
                var ability = AbilityCatalog.GetAbilityDetail(entry.Item1);
                await ctx.ExecuteInCreatureContextAsync(beast, () => ability.ImpactAction(beast, beast, 1, GetLocation(beast)));
                ctx.AssertEqual(entry.Item2, Stat.GetStatAdjustment(beast, StatType.DamageTakenPercentAdjustment), "Buff reduction");
                ctx.AssertEqual(100 + entry.Item2, GameServices.CombatDamageTaken.ApplyDamageTakenModifiers(beast, 100), "Reduction of a 100-point hit");
                StatusEffect.RemoveAllStatusEffects(beast);
            }
            StatusEffectApplication.ApplyStatusEffect(beast, beast, new ForceSuppressionStatusEffect(), 30f);
            ctx.AssertEqual(-10, CombatRating.GetAttackPercentAdjustment(beast, SkillType.Vibroblade), "Physical Attack penalty");
            ctx.AssertEqual(-25, CombatRating.GetAttackPercentAdjustment(beast, SkillType.Force), "Combined Force Attack penalty");
        }

        [EngineTest("Control-only Mimicry casts never gain direct damage from flat or potency bonuses", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task NonDamagingTechniques(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var target = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            Prepare(ctx, target);
            ctx.MakeHostile(target);
            TemporaryStatModifier.Add(caster, StatType.FirstHostileAbilityHitDamageBonus, 75, 120f);
            TemporaryStatModifier.Add(caster, StatType.FirstHostileAbilityHitMaximumCount, 3, 120f);
            TemporaryStatModifier.Add(caster, StatType.FirstHostileAbilityHitCooldownSeconds, 90, 120f);
            TemporaryStatModifier.Add(caster, StatType.MimicryPotencyPercent, 100, 120f);
            GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(true);
            try
            {
                foreach (var feat in new[] { FeatType.PiercingQuillsTechnique, FeatType.DarkShockTechnique,
                    FeatType.NullShockTechnique, FeatType.InnerCircleBindTechnique })
                {
                    var ability = AbilityCatalog.GetAbilityDetail(feat);
                    var hp = GetCurrentHitPoints(target);
                    AbilityImpactLifecycle.BeginAbilityImpact(caster, ability);
                    try
                    {
                        await ctx.ExecuteInCreatureContextAsync(caster,
                            () => ability.ImpactAction(caster, target, 1, GetLocation(target)));
                    }
                    finally { AbilityImpactLifecycle.EndAbilityImpact(caster); }
                    await ctx.DelaySecondsAsync(0.5f);
                    ctx.AssertEqual(hp, GetCurrentHitPoints(target), $"{feat} causes no direct damage");
                    ctx.Assert(StatusEffect.GetCreatureStatusEffects(target).GetAllEffects().Count > 0,
                        $"{feat} still applies its control effect");
                    StatusEffect.RemoveAllStatusEffects(target);
                }

                // All three damage bonuses must remain available after the four control-only casts.
                var attack = AbilityCatalog.GetAbilityDetail(FeatType.ApexBite1);
                for (var stack = 0; stack < 3; stack++)
                {
                    ctx.AssertEqual(75, GameServices.CombatAbilityDamageBonus.GetAbilityImpactBaseDamageBonus(caster, target, attack, SkillType.BeastMastery),
                        "Control-only casts preserve every First Strike stack without starting recharge");
                    CreatureStat.SetNPCMaxHitPoints(target, 1000, true);
                    AbilityImpactLifecycle.BeginAbilityImpact(caster, attack);
                    try
                    {
                        await ctx.ExecuteInCreatureContextAsync(caster,
                            () => attack.ImpactAction(caster, target, 1, GetLocation(target)));
                    }
                    finally { AbilityImpactLifecycle.EndAbilityImpact(caster); }
                }
                ctx.AssertEqual(0, GameServices.CombatAbilityDamageBonus.GetAbilityImpactBaseDamageBonus(caster, target, attack, SkillType.BeastMastery),
                    "Damaging attacks consume all three stacks and enter recharge normally");
            }
            finally { GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(null); }
        }

        [EngineTest("Flash preserves armed activation bonuses through its delayed impact", Category = "CombatPerkRegression", TimeoutSeconds = 15f)]
        public static async Task FlashPreservesActivationBonuses(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var target = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            Prepare(ctx, target);
            ctx.MakeHostile(target);
            GameServices.CombatAbilityBonus.GrantNextAbilityDamageBonus(caster, (int)PerkType.Flash, 31, 120);
            GameServices.CombatAbilityBonus.GrantNextSkillAbilityBonuses(caster, (int)SkillType.HeavyVibroblade, 37, 11, 120);
            TemporaryStatModifier.Add(caster, StatType.NextAttackGuardedHitDMGBonus, 41, 120,
                StatType.NextAttackGuardedHitDMGBonus);
            TemporaryStatModifier.Add(caster, StatType.NextAttackGuardedHitCriticalRatePercentAdjustment, 13, 120,
                StatType.NextAttackGuardedHitDMGBonus);
            TemporaryStatModifier.Add(caster, StatType.NextAttackGuardedHitEnmityBonus, 43, 120,
                StatType.NextAttackGuardedHitDMGBonus);
            var ability = AbilityCatalog.GetAbilityDetail(FeatType.Flash1);
            var hp = GetCurrentHitPoints(target);
            GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(true);
            try
            {
                AbilityImpactLifecycle.BeginAbilityImpact(caster, ability);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(caster,
                        () => ability.ImpactAction(caster, target, 1, GetLocation(target)));
                }
                finally { AbilityImpactLifecycle.EndAbilityImpact(caster); }
                await ctx.DelaySecondsAsync(0.75f);
                ctx.Assert(StatusEffect.HasStatusEffect(target, typeof(FlashStatusEffect)),
                    "Flash delayed impact resolves");
                ctx.AssertEqual(hp, GetCurrentHitPoints(target), "Flash causes no direct damage");
                ctx.AssertEqual(31, GameServices.CombatAbilityBonus.ConsumeNextAbilityDamageBonus(caster, PerkType.Flash), "Perk damage remains armed");
                var skill = GameServices.CombatAbilityBonus.ConsumeNextSkillAbilityBonuses(caster, SkillType.HeavyVibroblade);
                ctx.AssertEqual(37, skill.DamageBonus, "Skill damage remains armed");
                ctx.AssertEqual(11, skill.CriticalRatePercentAdjustment, "Skill critical rate remains armed");
                var guarded = GameServices.CombatAbilityBonus.ConsumeNextAttackGuardedHitBonuses(caster);
                ctx.AssertEqual(41, guarded.DMGBonus, "Guarded damage remains armed");
                ctx.AssertEqual(13, guarded.CriticalRatePercentAdjustment, "Guarded critical rate remains armed");
                ctx.AssertEqual(43, guarded.EnmityBonus, "Guarded enmity remains armed");
            }
            finally { GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(null); }
        }

        [EngineTest("Repeated damage uses captured bonuses once and preserves newer bonuses", Category = "CombatPerkRegression", TimeoutSeconds = 15f)]
        public static async Task RepeatedDamageUsesCapturedBonuses(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var target = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            Prepare(ctx, target);
            ctx.MakeHostile(target);
            CreatureStat.SetNPCMaxHitPoints(target, 1000, true);
            var ability = new AbilityDetail { SkillType = SkillType.Force, IsHostileAbility = true,
                ActivationType = AbilityActivationType.Casted };
            GameServices.CombatAbilityBonus.GrantNextSkillAbilityBonuses(caster, (int)SkillType.Force, 75, 0, 120);
            AbilityImpactLifecycle.BeginAbilityImpact(caster, ability);
            var pulse = AbilityImpactLifecycle.CaptureRepeatedAbilityImpact(caster, () => Ability.ApplyCombatImpact(
                caster, target, GetLocation(target), SkillType.Force, 10, 0, null, false,
                resolvesHit: false, canCritical: false, useUnscaledDamage: true), baseDamage: 10);
            AbilityImpactLifecycle.EndAbilityImpact(caster);
            GameServices.CombatAbilityBonus.GrantNextSkillAbilityBonuses(caster, (int)SkillType.Force, 101, 0, 120);
            await ctx.ExecuteInCreatureContextAsync(caster, pulse);
            var first = AbilityImpactState.GetLastCompletedAbilityImpactSummary(caster).AttributedDamage;
            await ctx.ExecuteInCreatureContextAsync(caster, pulse);
            var second = AbilityImpactState.GetLastCompletedAbilityImpactSummary(caster).AttributedDamage;
            ctx.Assert(first > second && second > 0, "Only the first impacting pulse uses the captured damage");
            ctx.AssertEqual(101, GameServices.CombatAbilityBonus.ConsumeNextSkillAbilityBonuses(caster, SkillType.Force).DamageBonus,
                "Pulses preserve bonuses granted after the originating cast");
        }

        [EngineTest("Force Choke applies its full scaled damage budget over thirty seconds", Category = "CombatPerkRegression", TimeoutSeconds = 55f)]
        public static async Task ForceChokeDamageBudget(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var targets = new[] { ctx.SpawnCreature("nw_rat001", 1f), ctx.SpawnCreature("nw_rat001", 2f),
                ctx.SpawnCreature("nw_rat001", 3f), ctx.SpawnCreature("nw_rat001", 4f) };
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            SWLOR.NWN.API.NWNX.CreaturePlugin.SetRawAbilityScore(caster, AbilityType.Willpower, 26);
            var budgets = new[] { 10, 20, 30, 43 };
            var feats = new[] { FeatType.ForceChoke1, FeatType.ForceChoke2, FeatType.ForceChoke3, FeatType.ForceChoke4 };
            GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(true);
            try
            {
                for (var i = 0; i < targets.Length; i++)
                {
                    var target = targets[i];
                    Prepare(ctx, target);
                    ctx.MakeHostile(target);
                    var ability = AbilityCatalog.GetAbilityDetail(feats[i]);
                    AbilityImpactLifecycle.BeginAbilityImpact(caster, ability);
                    try
                    {
                        await ctx.ExecuteInCreatureContextAsync(caster,
                            () => ability.ImpactAction(caster, target, 1, GetLocation(target)));
                    }
                    finally { AbilityImpactLifecycle.EndAbilityImpact(caster); }
                    ctx.Assert(StatusEffect.HasStatusEffect(target, typeof(ImmobilizedStatusEffect)), "Choke immobilizes");
                }
                await ctx.DelaySecondsAsync(32f);
                for (var i = 0; i < targets.Length; i++)
                    ctx.AssertEqual(budgets[i], 1000 - GetCurrentHitPoints(targets[i]), $"{feats[i]} total WIL-scaled damage");

                TemporaryStatModifier.Add(caster, StatType.FirstHostileAbilityHitDamageBonus, 75, 120f);
                TemporaryStatModifier.Add(caster, StatType.FirstHostileAbilityHitMaximumCount, 1, 120f);
                TemporaryStatModifier.Add(caster, StatType.FirstHostileAbilityHitCooldownSeconds, 90, 120f);
                var choke = AbilityCatalog.GetAbilityDetail(FeatType.ForceChoke1);
                ctx.Assert(choke.DealsDeferredDamage, "Choke declares its damaging status effect");
                ctx.AssertEqual(75, GameServices.CombatAbilityDamageBonus.GetAbilityImpactBaseDamageBonus(caster, targets[0], choke, SkillType.Force),
                    "First Strike is initially available for Choke");
                AbilityImpactLifecycle.BeginAbilityImpact(caster, choke);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(caster,
                        () => choke.ImpactAction(caster, targets[0], 1, GetLocation(targets[0])));
                }
                finally { AbilityImpactLifecycle.EndAbilityImpact(caster); }
                ctx.Assert(AbilityImpactState.GetLastCompletedAbilityImpactSummary(caster).AttributedDamage > 0,
                    "Choke applies the hostile-hit damage bonus despite having no immediate base damage");
                ctx.AssertEqual(0, GameServices.CombatAbilityDamageBonus.GetAbilityImpactBaseDamageBonus(caster, targets[0], choke, SkillType.Force),
                    "Choke consumes the applied First Strike stack");
                GameServices.CombatAbilityBonus.GrantNextSkillAbilityBonuses(caster, (int)SkillType.Force, 75, 0, 120);
                AbilityImpactLifecycle.BeginAbilityImpact(caster, choke);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(caster,
                        () => choke.ImpactAction(caster, targets[0], 1, GetLocation(targets[0])));
                }
                finally { AbilityImpactLifecycle.EndAbilityImpact(caster); }
                ctx.Assert(AbilityImpactState.GetLastCompletedAbilityImpactSummary(caster).AttributedDamage > 0,
                    "Choke applies captured flat damage even without a separate base-damage rider");
            }
            finally { GameServices.CombatAbilityHit.SetAbilityHitResolutionOverride(null); }
        }

        [EngineTest("Apex Bite critical chance belongs to its impact and Overclocked Analyzer increases status procs", Category = "CombatPerkRegression", TimeoutSeconds = 30f)]
        public static async Task ConditionalCriticalAndProcBonuses(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var target = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            Prepare(ctx, caster);
            Prepare(ctx, target);
            ctx.MakeHostile(target);
            var passiveCritical = Stat.GetStatAdjustment(caster, StatType.CriticalRatePercentAdjustment);
            var baseRate = GameServices.CombatAbilityHitAdjustment.GetAbilityCriticalRate(caster, SkillType.BeastMastery, false);
            ctx.AssertEqual(baseRate + 25, GameServices.CombatAbilityHitAdjustment.GetAbilityCriticalRate(caster, SkillType.BeastMastery, false, 25), "Apex Bite impact critical chance");
            var apex = AbilityCatalog.GetAbilityDetail(FeatType.ApexBite1);
            var criticals = 0;
            ctx.SeedRandom(54321);
            for (var i = 0; i < 40; i++)
            {
                CreatureStat.SetNPCMaxHitPoints(target, 1000, true);
                AbilityImpactLifecycle.BeginAbilityImpact(caster, apex);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(caster,
                        () => apex.ImpactAction(caster, target, 1, GetLocation(target)));
                }
                finally { AbilityImpactLifecycle.EndAbilityImpact(caster); }
                criticals += AbilityImpactState.GetLastCompletedAbilityImpactSummary(caster).CriticalHitCount;
            }
            ctx.Assert(criticals > 0 && criticals < 40, "Apex Bite actually rolls critical impacts");
            ctx.AssertEqual(passiveCritical, Stat.GetStatAdjustment(caster, StatType.CriticalRatePercentAdjustment), "Apex Bite does not change passive critical rate");
            var overload = AbilityCatalog.GetAbilityDetail(FeatType.Overload);
            await ctx.ExecuteInCreatureContextAsync(caster, () => overload.ImpactAction(caster, caster, 1, GetLocation(caster)));
            foreach (var stat in new[] { StatType.DamageDealtBleedChance, StatType.DamageDealtFreezingChance,
                StatType.DamageDealtShockChance, StatType.DamageDealtSunderChance, StatType.DamageDealtHemorrhageChance })
                ctx.AssertEqual(15, Stat.GetStatAdjustment(caster, stat), "Overclocked on-hit proc bonus");
            ctx.AssertEqual(50, Stat.GetStatAdjustment(caster, StatType.MimicryPotencyPercent), "Overclocked potency");
            ctx.AssertEqual(0, Stat.GetStatAdjustment(caster, StatType.AccuracyPercentAdjustment), "Overclocked does not increase hit accuracy");
        }

        private static void Prepare(EngineTestContext ctx, uint creature)
        {
            ctx.SuppressNPCNaturalRegen(creature);
            CreatureStat.SetNPCMaxHitPoints(creature, 1000, true);
            SetAILevel(creature, AILevel.VeryLow);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), creature, 120f);
        }
    }
}
