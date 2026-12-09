using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>Enemy-bound melee sequences driven by ability metadata and source-scoped stats.</summary>
    public class MeleeTechniqueService : IMeleeTechniqueService, IStatusEffectMeleeListener
    {
        private readonly Dictionary<SkillType, MeleeTechniqueProfile> Profiles = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, OwnerState> Owners = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, Activation> Activations = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, OrdinaryAttempt> OrdinaryAttempts = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, DirectDamageSnapshot> DirectDamage = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, AbilityDetail> PendingMissRecasts = new();
        private readonly IStatService _stat;
        private readonly ICombatImpactGeometryService _geometry;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly IStatusEffectService _statusEffect;
        private readonly IStatusEffectApplicationService _statusEffectApplication;
        private readonly ICombatActivityService _combatActivity;
        private readonly ICombatResourcesService _resources;
        private readonly IAbilityImpactState _impactState;
        private readonly IRecastService _recast;
        private readonly IWeaponDamageService _weaponDamage;

        public MeleeTechniqueService(
            IStatService stat,
            ICombatImpactGeometryService geometry,
            ICombatRecorderService combatRecorder,
            IStatusEffectService statusEffect,
            IStatusEffectApplicationService statusEffectApplication,
            ICombatActivityService combatActivity,
            ICombatResourcesService resources,
            IAbilityImpactState impactState,
            IRecastService recast,
            IWeaponDamageService weaponDamage)
        {
            _stat = stat;
            _geometry = geometry;
            _combatRecorder = combatRecorder;
            _statusEffect = statusEffect;
            _statusEffectApplication = statusEffectApplication;
            _combatActivity = combatActivity;
            _resources = resources;
            _impactState = impactState;
            _recast = recast;
            _weaponDamage = weaponDamage;
        }

        /// <summary>One notification per completed, landed technique which paid stamina.</summary>
        public event Action<uint, uint, AbilityDetail, MeleeTechniqueStage> TechniqueLanded;

        /// <summary>Replaces this skill's content profile; invalid definitions fail closed.</summary>
        public void RegisterProfile(SkillType skill, MeleeTechniqueProfile profile)
        {
            UnregisterProfile(skill);
            if (skill == SkillType.Invalid || profile?.IsValid != true)
                throw new ArgumentException("A technique profile requires a weapon skill and presentation factories.");
            Profiles[skill] = profile;
        }

        public void UnregisterProfile(SkillType skill)
        {
            Profiles.Remove(skill);
            foreach (var (creature, owner) in Owners.Where(pair =>
                         pair.Value.ProfileSkill == skill || pair.Value.DiscountProfileSkill == skill || pair.Value.RetaliationProfileSkill == skill))
            {
                ClearBenefits(creature);
                owner.Profile = null;
                owner.ProfileSkill = SkillType.Invalid;
            }
        }

        /// <summary>
        /// Gives the status effects this service as the listener of their stance and direct damage notices. A reload runs boot
        /// handlers that rerun before it adopts the carried status effects, so the list is full before the first notice.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterStatusEffectListener()
        {
            _statusEffect.RegisterMeleeListener(this);
        }

        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void ResetProfiles()
        {
            foreach (var (creature, owner) in Owners)
            {
                ClearBenefits(creature);
                owner.Profile = null;
                owner.ProfileSkill = SkillType.Invalid;
            }
            Profiles.Clear();
            DirectDamage.Clear();
            PendingMissRecasts.Clear();
        }

        public int GetLineStat(uint creature, MeleeTechniqueLine line, StatType payload) =>
            GetStatSources(creature, payload)
                .Where(source => source[StatType.TechniqueLine] == (int)line)
                .Sum(source => source[payload]);

        public string ValidateActivation(uint creature, AbilityDetail ability, uint target)
        {
            if (ability?.MeleeTechnique == null)
                return string.Empty;
            // Techniques are cross-skill: any equipped weapon can perform them.
            if (!Profiles.TryGetValue(ability.SkillType, out var profile) || !profile.IsValid)
                return "This technique's weapon profile is unavailable.";
            if (ability.IsHostileAbility && !GetOwner(creature).Resources.CanActivate(Clock.UtcNow))
                return "Wait a moment before using another technique.";
            var required = ability.MeleeTechnique.RequiredStages;
            if (required != MeleeTechniqueStage.None && (GetRequiredSetupStage(creature, target, ability) & required) == 0)
                return $"{ability.Name} requires your {DescribeStages(required)} against this enemy.";
            return string.Empty;
        }

        /// <summary>
        /// Called when a cast starts. A technique which requires a setup keeps the one it started with
        /// until that same cast completes, so the setup cannot expire under its cast time.
        /// </summary>
        public void HoldSetupForCast(uint creature, uint target, AbilityDetail ability, string activationId)
        {
            if (!Owners.TryGetValue(creature, out var owner))
                return;
            owner.HeldCast = null;
            var required = ability?.MeleeTechnique?.RequiredStages ?? MeleeTechniqueStage.None;
            if (required == MeleeTechniqueStage.None || string.IsNullOrEmpty(activationId))
                return;
            Refresh(creature, owner);
            if (!owner.Setups.TryGetValue(ability.MeleeTechnique.Line, out var setup) ||
                !setup.Sequence.Matches(target, Clock.UtcNow) || (setup.Sequence.Stage & required) == 0)
                return;
            owner.HeldCast = new HeldCast(activationId, ability, target, setup.Sequence.Stage, setup.Sequence.ExpiresAt);
        }

        private MeleeTechniqueStage GetRequiredSetupStage(uint creature, uint target, AbilityDetail ability)
        {
            if (!Owners.TryGetValue(creature, out var owner))
                return MeleeTechniqueStage.None;
            Refresh(creature, owner);
            return owner.Setups.TryGetValue(ability.MeleeTechnique.Line, out var setup) &&
                   SetupMatches(creature, owner, setup, target, ability, Clock.UtcNow)
                ? setup.Sequence.Stage : MeleeTechniqueStage.None;
        }

        /// <summary>The line's live setup, or the one held for this ability's cast in progress.</summary>
        private bool SetupMatches(uint creature, OwnerState owner, SetupState setup, uint target, AbilityDetail ability, DateTime now) =>
            setup.Sequence.Matches(target, now) || IsSetupHeld(creature, owner, setup, target, ability);

        private bool IsSetupHeld(uint creature, OwnerState owner, SetupState setup, uint target, AbilityDetail ability) =>
            owner.HeldCast is { } held && held.Ability == ability && held.Ability.MeleeTechnique?.Line == setup.Line &&
            held.Target == target && setup.Sequence.Target == target && setup.Sequence.Stage == held.Stage &&
            setup.Sequence.ExpiresAt == held.ExpiresAt &&
            GetActiveAbilityActivationId(creature) == held.ActivationId;

        /// <summary>Measured Technique's accuracy follows an Opening or Finish against this enemy, whichever line owns it.</summary>
        private int GetSetupAbilityAccuracy(uint creature, OwnerState owner, uint target, AbilityDetail ability, DateTime now) =>
            owner.Setups.Values
                .Where(setup => setup.Sequence.Stage is MeleeTechniqueStage.Opening or MeleeTechniqueStage.Finish &&
                                SetupMatches(creature, owner, setup, target, ability, now))
                .Select(setup => GetLineStat(creature, setup.Line, StatType.TechniqueSetupAbilityAccuracy))
                .DefaultIfEmpty()
                .Max();

        private string DescribeStages(MeleeTechniqueStage stages) => string.Join(" or ",
            new[] { MeleeTechniqueStage.Opening, MeleeTechniqueStage.Finish, MeleeTechniqueStage.Distraction }
                .Where(stage => (stages & stage) != 0));

        /// <summary>Called after all paid requirements, before an impact is launched.</summary>
        public void BeginPaidActivation(uint creature, uint target, AbilityDetail ability)
        {
            if (ability == null)
                return;
            var detail = ability.MeleeTechnique;
            if (detail?.ClearSetup == true)
                ClearSetup(creature);
            if (!ability.IsHostileAbility)
                return;
            // Only technique casts create state; other abilities only update an existing owner's benefits.
            if (detail == null && !Owners.ContainsKey(creature))
                return;

            var owner = GetOwner(creature);
            Refresh(creature, owner);
            PendingMissRecasts.Remove(creature);
            var selectedEnemy = IsValidEnemy(creature, target);
            if (selectedEnemy && owner.Reactions.WindowTarget != 0 && owner.Reactions.WindowTarget != target)
                ClearReactiveWindows(creature, owner);
            if (selectedEnemy && owner.Reactions.RetaliationTarget != 0 && owner.Reactions.RetaliationTarget != target)
                ClearRetaliation(creature, owner);
            if (selectedEnemy)
                ClearSetupsAgainstOtherEnemies(creature, owner, target);
            OrdinaryAttempts.Remove(creature);
            Activations.Remove(creature);
            var now = Clock.UtcNow;
            owner.LastHostileActivity = now;

            // Other skills can use the earned opening without replacing or cancelling its source.
            if (detail == null)
                return;
            if (!Profiles.TryGetValue(ability.SkillType, out var profile))
                return;
            var setupAccuracy = GetSetupAbilityAccuracy(creature, owner, target, ability, now);
            if (owner.Profile != profile || owner.ProfileSkill != ability.SkillType)
                ClearSetup(creature);
            owner.Profile = profile;
            owner.ProfileSkill = ability.SkillType;

            // Each line keeps its own setup: a technique spends, keeps or replaces only its line's setup,
            // so the other line's Opening, Finish or Rattled survives it.
            var setup = owner.GetSetup(detail.Line);
            var matching = SetupMatches(creature, owner, setup, target, ability, now);
            owner.HeldCast = null;
            var stage = matching && (detail.ConsumedStages & setup.Sequence.Stage) != 0
                ? setup.Sequence.Stage : MeleeTechniqueStage.None;
            var retaliation = detail.ConsumesRetaliation || stage == MeleeTechniqueStage.Distraction && detail.CreatedStage == MeleeTechniqueStage.None
                ? owner.Reactions.TakeRetaliation(target, now) : 0;
            if (retaliation > 0)
                ClearRetaliation(creature, owner);
            if (!detail.PreservesMatchingSetup || !matching)
                ClearSetup(creature, owner, detail.Line);

            owner.Resources.LockAction(now);
            var main = GetItemInSlot(InventorySlot.RightHand, creature);
            var off = GetItemInSlot(InventorySlot.LeftHand, creature);
            var conditionalPower = (stage == MeleeTechniqueStage.None ? 0 :
                detail.GetStagePower(stage) + GetLineStat(creature, detail.Line, StatType.TechniqueConditionalPower)) + retaliation +
                (detail.UsesAbilityPower ? GetLineStat(creature, detail.Line, StatType.TechniqueAbilityPower) : 0);
            Activations[creature] = new Activation
            {
                Ability = ability,
                Profile = owner.Profile,
                Skill = owner.ProfileSkill,
                Target = target,
                SecondaryTarget = stage == MeleeTechniqueStage.Opening && detail.ImpactCount == 2 && detail.OpeningSweepRadiusMeters > 0f
                    ? GetHostileTargetsInSphere(creature, GetLocation(creature), detail.OpeningSweepRadiusMeters)
                        .FirstOrDefault(enemy => enemy != target && enemy != creature, OBJECT_INVALID)
                    : OBJECT_INVALID,
                Stage = stage,
                ConditionalPower = conditionalPower,
                ConditionalAccuracy = setupAccuracy,
                Weapon = main,
                OffHand = off,
                Area = GetArea(creature),
                WeaponDamage = GetAbilityDMG(creature, main, ability.SkillType),
                WeaponDamageType = GetWeaponDamageType(main)
            };
        }

        public int GetConditionalPower(uint creature, uint target, int impactIndex)
        {
            if (!TryGetImpactActivation(creature, target, out var activation))
                return 0;
            return TechniqueSequence.SplitPower(activation.ConditionalPower,
                activation.Ability.MeleeTechnique.ImpactCount, impactIndex);
        }

        public uint GetImpactTarget(uint creature, uint primaryTarget, int impactIndex) =>
            Activations.TryGetValue(creature, out var activation) && activation.Target == primaryTarget &&
            impactIndex == 1 && activation.SecondaryTarget != OBJECT_INVALID
                ? activation.SecondaryTarget : primaryTarget;

        public bool IsSweepActivation(uint creature, AbilityDetail ability) =>
            Activations.TryGetValue(creature, out var activation) && activation.Ability == ability &&
            activation.SecondaryTarget != OBJECT_INVALID;

        public int GetConditionalAccuracy(uint creature, uint target) =>
            TryGetActivation(creature, target, out var activation) ? activation.ConditionalAccuracy : 0;

        /// <summary>Enemy-bound accuracy follows the setup, not the current weapon or ability skill.</summary>
        public int GetAbilityAccuracy(uint creature, uint target, AbilityDetail ability)
        {
            if (ability == null || !ability.IsHostileAbility)
                return 0;
            if (TryGetActivation(creature, target, out var activation) && activation.Ability == ability)
                return activation.ConditionalAccuracy;
            if (!Owners.TryGetValue(creature, out var owner))
                return 0;
            Refresh(creature, owner);
            var now = Clock.UtcNow;
            var accuracy = 0;
            foreach (var setup in owner.Setups.Values)
            {
                if (setup.Sequence.Stage is MeleeTechniqueStage.Opening or MeleeTechniqueStage.Finish &&
                    setup.Sequence.Matches(target, now))
                    accuracy = Math.Max(accuracy, GetLineStat(creature, setup.Line, StatType.TechniqueSetupAbilityAccuracy));
            }

            return accuracy;
        }

        /// <summary>Every setup the creature holds against this enemy, combined across lines.</summary>
        public MeleeTechniqueStage GetSetupStage(uint creature, uint target)
        {
            if (!Owners.TryGetValue(creature, out var owner))
                return MeleeTechniqueStage.None;
            Refresh(creature, owner);
            // Loops, not LINQ: a lambda capturing the parameters allocates its closure even when the creature holds no state.
            var now = Clock.UtcNow;
            var stages = MeleeTechniqueStage.None;
            foreach (var setup in owner.Setups.Values)
            {
                if (setup.Sequence.Matches(target, now))
                    stages |= setup.Sequence.Stage;
            }

            return stages;
        }

        /// <summary>The setup one line holds against this enemy.</summary>
        public MeleeTechniqueStage GetSetupStage(uint creature, uint target, MeleeTechniqueLine line)
        {
            if (!Owners.TryGetValue(creature, out var owner))
                return MeleeTechniqueStage.None;
            Refresh(creature, owner);
            return owner.Setups.TryGetValue(line, out var setup) && setup.Sequence.Matches(target, Clock.UtcNow)
                ? setup.Sequence.Stage : MeleeTechniqueStage.None;
        }

        public int GetPendingWeavePower(uint creature, uint target)
        {
            if (!Owners.TryGetValue(creature, out var owner))
                return 0;
            Refresh(creature, owner);
            var now = Clock.UtcNow;
            var power = 0;
            foreach (var setup in owner.Setups.Values)
            {
                if (setup.Sequence.Stage == MeleeTechniqueStage.Opening && setup.Sequence.Matches(target, now))
                    power += setup.Sequence.WeavePower;
            }

            return power;
        }

        public int GetPendingRetaliationPower(uint creature, uint target)
        {
            if (!Owners.TryGetValue(creature, out var owner))
                return 0;
            Refresh(creature, owner);
            return owner.Reactions.GetRetaliation(target, Clock.UtcNow);
        }

        public int? GetCapturedWeaponDamage(uint creature, AbilityDetail ability) =>
            Activations.TryGetValue(creature, out var activation) && activation.Ability == ability
                ? activation.WeaponDamage : null;

        public CombatDamageType? GetCapturedWeaponDamageType(uint creature, AbilityDetail ability) =>
            Activations.TryGetValue(creature, out var activation) && activation.Ability == ability
                ? activation.WeaponDamageType : null;

        public bool IsImpactValid(uint creature, uint target, AbilityDetail ability) =>
            ability?.MeleeTechnique == null ||
            TryGetImpactActivation(creature, target, out var activation) && activation.Ability == ability;

        public void CompleteActivation(uint creature, AbilityImpactSummary summary)
        {
            if (!Activations.TryGetValue(creature, out var activation) || activation.Ability != summary?.Ability)
                return;
            Activations.Remove(creature);
            var detail = activation.Ability.MeleeTechnique;
            var landed = summary.ImpactedTargetCount > 0;
            if (!landed && detail.MissRecastSeconds > 0f && IsValidEnemy(creature, activation.Target))
                PendingMissRecasts[creature] = activation.Ability;
            if (!landed || !IsEquipmentSnapshotValid(creature, activation.Weapon, activation.OffHand, activation.Area) ||
                !GetIsObjectValid(activation.Target) || GetArea(activation.Target) != activation.Area ||
                !GetIsReactionTypeHostile(activation.Target, creature))
                return;

            var owner = GetOwner(creature);
            var paid = GetPaidAbilityStaminaCost(creature, activation.Ability);
            if (detail.RefundEligible && (!detail.RefundRequiresSetup || activation.Stage != MeleeTechniqueStage.None))
            {
                var requested = GetLineStat(creature, detail.Line, StatType.TechniqueRefundStamina);
                var cooldown = GetLineStat(creature, detail.Line, StatType.TechniqueRefundCooldownSeconds);
                using var recorderAttribution = BeginStatTriggerAttribution(creature, StatType.TechniqueRefundStamina);
                owner.Resources.TryRefund(paid, requested, cooldown, Clock.UtcNow,
                    amount => RestoreAbilityHitStamina(creature, activation.Ability, amount, retainMinimumCost: false), out _);
            }
            if (paid > 0)
                TechniqueLanded?.Invoke(creature, activation.Target, activation.Ability, activation.Stage);
            if (activation.Stage != MeleeTechniqueStage.None &&
                detail.CreatedStage == MeleeTechniqueStage.None && IsValidEnemy(creature, activation.Target))
                TryOpenFinisherWindow(creature, activation.Target, detail.Line, activation.Stage, owner);

            if (!IsValidEnemy(creature, activation.Target) || detail.CreatedStage == MeleeTechniqueStage.None ||
                detail.CreatesStageOnlyWhenSequenced && activation.Stage == MeleeTechniqueStage.None)
                return;

            var setup = owner.GetSetup(detail.Line);
            var duration = detail.SetupDurationSeconds + GetLineStat(creature, detail.Line, StatType.TechniqueWindowExtensionSeconds);
            var status = detail.SourceOwnedSetupStatusEffectFactory?.Invoke();
            if (status != null)
            {
                if (!ApplyStatusEffect(creature, activation.Target, status, duration, activation.WeaponDamageType))
                    return;
                duration = (int)Math.Ceiling(status.GetRemainingDurationSeconds(Clock.UtcNow));
            }
            else
            {
                var marker = activation.Profile.SetupMarkerFactory(detail.CreatedStage);
                setup.MarkerType = ApplyOwnedEffect(creature, marker, duration);
                // The marker's icon is easy to miss mid-fight, so a player also sees the setup's name.
                if (setup.MarkerType != null && GetIsPC(creature))
                    FloatingTextStringOnCreature(ColorToken.Combat(marker.Name), creature, false);
            }
            setup.Area = activation.Area;
            setup.SourceOwnedStatusType = status?.GetType();
            setup.OrdinaryAccuracy = detail.OrdinaryAccuracyBonus +
                (status == null ? 0 : GetLineStat(creature, detail.Line, StatType.TechniqueDebuffTargetOrdinaryAccuracy));
            var weave = detail.CreatedStage == MeleeTechniqueStage.Opening &&
                        GetLineStat(creature, detail.Line, StatType.TechniqueWeaveEnabled) > 0
                ? GetLineStat(creature, detail.Line, StatType.TechniqueWeavePower) : 0;
            setup.Sequence.Begin(activation.Target, detail.CreatedStage, Clock.UtcNow.AddSeconds(duration), weave);
        }

        /// <summary>
        /// Called once the cast's own cooldown is running. A technique whose cast landed no hit keeps
        /// at most its miss cooldown; this never lengthens a cooldown.
        /// </summary>
        public void ApplyMissRecast(uint creature, AbilityDetail ability)
        {
            if (ability?.MeleeTechnique == null || !PendingMissRecasts.Remove(creature, out var missed) || missed != ability)
                return;
            _recast.LimitRecastDelay(creature, ability.RecastGroup, ability.MeleeTechnique.MissRecastSeconds);
        }

        private void TryOpenFinisherWindow(uint creature, uint target, MeleeTechniqueLine line,
            MeleeTechniqueStage stage, OwnerState owner)
        {
            var evasion = GetLineStat(creature, line, StatType.TechniqueOpeningFinisherEvasionPercent);
            var movement = GetLineStat(creature, line, StatType.TechniqueOpeningFinisherMovementSpeedPercent);
            var haste = GetLineStat(creature, line, StatType.TechniqueFinishFinisherHastePercent);
            if (stage == MeleeTechniqueStage.Opening && evasion <= 0 && movement <= 0 ||
                stage == MeleeTechniqueStage.Finish && haste <= 0)
                return;
            var duration = GetLineStat(creature, line, StatType.TechniqueFinisherWindowDurationSeconds);
            if (!owner.Reactions.TryOpenWindow(target, stage, duration,
                    GetLineStat(creature, line, StatType.TechniqueFinisherWindowCooldownSeconds), Clock.UtcNow))
                return;
            RemoveOwnedEffect(creature, owner.WindowStatusType);
            owner.WindowLine = line;
            owner.WindowStatusType = ApplyOwnedEffect(creature, stage == MeleeTechniqueStage.Opening
                ? owner.Profile.OpeningFinisherWindowFactory(evasion, movement)
                : owner.Profile.FinishFinisherWindowFactory(haste), duration);
        }

        public void AbortActivation(uint creature) => Activations.Remove(creature);

        /// <summary>One sample per real native roll, including misses, excluding queued replacements.</summary>
        public int PrepareOrdinaryAttempt(uint creature, uint target, SkillType skill, bool queuedReplacement, int attackIndex)
        {
            OrdinaryAttempts.Remove(creature);
            if (!Owners.TryGetValue(creature, out var owner))
                return 0;
            Refresh(creature, owner);
            var targetsEnemy = IsValidEnemy(creature, target);
            if (targetsEnemy && owner.Reactions.WindowTarget != 0 && owner.Reactions.WindowTarget != target)
                ClearReactiveWindows(creature, owner);
            if (targetsEnemy && owner.Reactions.RetaliationTarget != 0 && owner.Reactions.RetaliationTarget != target)
                ClearRetaliation(creature, owner);
            // Each line's setup is checked on its own; clearing one only resets that setup's state.
            var now = Clock.UtcNow;
            var matched = false;
            foreach (var setup in owner.Setups.Values)
            {
                if (setup.Sequence.Stage == MeleeTechniqueStage.None)
                    continue;
                if (setup.Sequence.Matches(target, now))
                    matched = true;
                else
                    ClearSetup(creature, owner, setup.Line);
            }
            if (!matched || queuedReplacement)
                return 0;
            var power = 0;
            var accuracy = 0;
            foreach (var setup in owner.Setups.Values)
            {
                if (!setup.Sequence.Matches(target, now))
                    continue;
                power += setup.Sequence.TakeWeave(target, now);
                accuracy += setup.OrdinaryAccuracy;
            }
            OrdinaryAttempts[creature] = new OrdinaryAttempt(target, skill, attackIndex, power);
            return accuracy;
        }

        /// <summary>Duplicate/discarded damage queries cannot pay the sampled weave again.</summary>
        public int TakeOrdinaryPower(uint creature, uint target, SkillType skill, int attackIndex, bool landed)
        {
            if (!landed || !OrdinaryAttempts.TryGetValue(creature, out var attempt) ||
                attempt.Target != target || attempt.Skill != skill || attempt.AttackIndex != attackIndex)
                return 0;
            OrdinaryAttempts.Remove(creature);
            return attempt.Power;
        }

        public int ApplyOrdinaryDamageModifiers(uint creature, int damage, CombatDamageType damageType)
        {
            if (damageType.IsPhysicalDamageType())
                damage = ApplyPercentDamageAdjustment(damage,
                    -GetStatAdjustment(creature, StatType.OrdinaryPhysicalDamagePenaltyPercent));
            return damage;
        }

        public int GetStaminaDiscount(uint creature, AbilityDetail ability, int cost, bool consume)
        {
            if (cost <= 0 || ability == null || !Owners.TryGetValue(creature, out var owner))
                return 0;
            Refresh(creature, owner);
            var amount = consume ? owner.Resources.TakeDiscount(cost, Clock.UtcNow) :
                Math.Min(cost, owner.Resources.GetDiscount(Clock.UtcNow));
            if (consume && amount > 0)
            {
                RemoveOwnedEffect(creature, owner.DiscountStatusType);
                owner.DiscountStatusType = null;
            }
            return amount;
        }

        /// <summary>Captures actual HP before a typed direct hit; periodic/triggered/reflected paths never enter.</summary>
        public void OnBeforeDirectDamage(uint attacker, uint defender, CombatDamageDeliveryType deliveryType)
        {
            if (deliveryType != CombatDamageDeliveryType.Direct || attacker == defender ||
                !GetIsObjectValid(defender) || !GetIsObjectValid(attacker) ||
                !GetIsReactionTypeHostile(attacker, defender))
                return;
            if (GetStatAdjustment(defender, StatType.TechniqueRetaliationPower) <= 0 &&
                GetStatAdjustment(defender, StatType.DirectHostileDamageNextAbilityStaminaDiscount) <= 0)
                return;
            // Native GetCurrentHitPoints includes temporary HP; subtract its pool so absorbed hits cannot arm HP-damage reactions.
            DirectDamage[defender] = new DirectDamageSnapshot(attacker,
                Math.Max(0, GetCurrentHitPoints(defender) - GetTemporaryHitPoints(defender)), Clock.UtcNow);
        }

        [NWNEventHandler(ScriptName.OnCreatureDamagedAfter)]
        [NWNEventHandler(ScriptName.OnPlayerDamaged)]
        public void OnDirectDamageApplied()
        {
            var creature = OBJECT_SELF;
            if (!DirectDamage.Remove(creature, out var snapshot) ||
                snapshot.Attacker != GetLastDamager(creature) ||
                (Clock.UtcNow - snapshot.CapturedAt).TotalSeconds > 1 || GetIsDead(creature))
                return;
            var hp = Math.Max(0, GetCurrentHitPoints(creature) - GetTemporaryHitPoints(creature));
            if (hp >= snapshot.HitPoints || !GetIsReactionTypeHostile(snapshot.Attacker, creature))
                return;

            var owner = GetOwner(creature);
            owner.LastHostileActivity = Clock.UtcNow;
            Refresh(creature, owner);
            foreach (var source in GetStatSources(creature, StatType.TechniqueRetaliationPower))
            {
                var skill = (SkillType)source[StatType.TechniquePresentationSkillType];
                var line = (MeleeTechniqueLine)source[StatType.TechniqueLine];
                if (line == MeleeTechniqueLine.None || !Profiles.TryGetValue(skill, out var profile) ||
                    !IsValidEnemy(creature, snapshot.Attacker) || !owner.Reactions.TryGrantIndependentRetaliation(snapshot.Attacker,
                        source[StatType.TechniqueRetaliationPower], source[StatType.TechniqueRetaliationDurationSeconds],
                        source[StatType.TechniqueRetaliationCooldownSeconds], Clock.UtcNow))
                    continue;
                owner.RetaliationLine = line;
                owner.RetaliationProfileSkill = skill;
                owner.RetaliationArea = GetArea(creature);
                RemoveOwnedEffect(creature, owner.RetaliationStatusType);
                owner.RetaliationStatusType = ApplyOwnedEffect(creature, profile.RetaliationMarkerFactory(),
                    source[StatType.TechniqueRetaliationDurationSeconds]);
                break;
            }
            foreach (var source in GetStatSources(creature, StatType.DirectHostileDamageNextAbilityStaminaDiscount))
            {
                var skill = (SkillType)source[StatType.TechniquePresentationSkillType];
                if (!Profiles.TryGetValue(skill, out var profile) || !owner.Resources.TryGrantDiscount(
                        source[StatType.DirectHostileDamageNextAbilityStaminaDiscount],
                        source[StatType.DirectHostileDamageNextAbilityDiscountDurationSeconds],
                        source[StatType.DirectHostileDamageNextAbilityDiscountCooldownSeconds], Clock.UtcNow))
                    continue;
                owner.DiscountProfileSkill = skill;
                owner.DiscountStatusType = ApplyOwnedEffect(creature, profile.StaminaDiscountMarkerFactory(),
                    source[StatType.DirectHostileDamageNextAbilityDiscountDurationSeconds]);
                break;
            }
        }

        /// <summary>Clears every line's setup.</summary>
        public void ClearSetup(uint creature)
        {
            if (!Owners.TryGetValue(creature, out var owner))
                return;
            foreach (var setup in owner.Setups.Values)
                ClearSetup(creature, owner, setup.Line);
        }

        private void ClearSetup(uint creature, OwnerState owner, MeleeTechniqueLine line)
        {
            if (!owner.Setups.TryGetValue(line, out var setup))
                return;
            if (setup.SourceOwnedStatusType != null && GetIsObjectValid(setup.Sequence.Target))
                RemoveStatusEffect(setup.Sequence.Target, setup.SourceOwnedStatusType, creature, false);
            setup.SourceOwnedStatusType = null;
            setup.Sequence.Clear();
            OrdinaryAttempts.Remove(creature);
            RemoveOwnedEffect(creature, setup.MarkerType);
            setup.MarkerType = null;
        }

        /// <summary>Setups are enemy-bound: turning a technique on another enemy clears every line's setup on the old one.</summary>
        private void ClearSetupsAgainstOtherEnemies(uint creature, OwnerState owner, uint target)
        {
            foreach (var setup in owner.Setups.Values)
            {
                if (setup.Sequence.Stage != MeleeTechniqueStage.None && setup.Sequence.Target != target)
                    ClearSetup(creature, owner, setup.Line);
            }
        }

        private void ClearRetaliation(uint creature, OwnerState owner)
        {
            owner.Reactions.ClearRetaliation();
            RemoveOwnedEffect(creature, owner.RetaliationStatusType);
            owner.RetaliationStatusType = null;
            owner.RetaliationProfileSkill = SkillType.Invalid;
            owner.RetaliationLine = MeleeTechniqueLine.None;
            owner.RetaliationArea = OBJECT_INVALID;
        }

        public void OnStanceChanged(uint creature)
        {
            ClearSetup(creature);
            if (Owners.TryGetValue(creature, out var owner))
            {
                ClearReactiveWindows(creature, owner);
                ClearRetaliation(creature, owner);
            }
        }

        private void ClearReactiveWindows(uint creature, OwnerState owner)
        {
            owner.Reactions.ClearWindow();
            RemoveOwnedEffect(creature, owner.WindowStatusType);
            owner.WindowStatusType = null;
        }

        public void ClearBenefits(uint creature)
        {
            ClearSetup(creature);
            Activations.Remove(creature);
            if (Owners.TryGetValue(creature, out var owner))
            {
                owner.Resources.ClearBenefits();
                ClearRetaliation(creature, owner);
                ClearReactiveWindows(creature, owner);
                RemoveOwnedEffect(creature, owner.DiscountStatusType);
                owner.DiscountStatusType = null;
                owner.DiscountProfileSkill = SkillType.Invalid;
            }
        }

        [NWNEventHandler(ScriptName.OnModuleEquip)]
        public void OnEquip() => OnEquipmentChanged(GetPCItemLastEquippedBy());

        [NWNEventHandler(ScriptName.OnModuleUnequip)]
        public void OnUnequip() => OnEquipmentChanged(GetPCItemLastUnequippedBy());

        private void OnEquipmentChanged(uint creature)
        {
            // A cast still cannot change weapons mid-impact. Already earned benefits retain
            // their original target, expiry and cooldown when equipment changes.
            Activations.Remove(creature);
        }

        [PlayerSession(PlayerReload.Quiesce,
            "The technique chains cannot be carried (they hold ability definitions), so their status effects are taken off as at logout instead of outliving their owner.",
            Step = nameof(ClearTechniquesFor))]
        [NWNEventHandler(ScriptName.OnAreaExit)]
        [NWNEventHandler(ScriptName.OnModuleExit)]
        public void OnExit()
        {
            ClearTechniquesFor(GetExitingObject());
        }

        /// <summary>
        /// The work of <see cref="OnExit"/> for <paramref name="creature"/>: the logout's handler, and a hot reload's quiescence step for a player who stays online.
        /// </summary>
        public void ClearTechniquesFor(uint creature)
        {
            ClearBenefits(creature);
            ClearTargetReferences(creature);
        }

        [NWNEventHandler(ScriptName.OnCreatureDeathAfter)]
        public void OnDeath()
        {
            ClearBenefits(OBJECT_SELF);
            ClearTargetReferences(OBJECT_SELF);
        }

        [NWNEventHandler(ScriptName.OnModuleDeath)]
        public void OnPlayerDeath()
        {
            var creature = GetLastPlayerDied();
            ClearBenefits(creature);
            ClearTargetReferences(creature);
        }

        [NWNEventHandler(ScriptName.OnModuleHeartbeat)]
        public void RefreshAll()
        {
            foreach (var (creature, owner) in Owners.ToArray())
            {
                if (!GetIsObjectValid(creature))
                {
                    ClearSetup(creature);
                    Owners.Remove(creature);
                    Activations.Remove(creature);
                    DirectDamage.Remove(creature);
                    PendingMissRecasts.Remove(creature);
                    continue;
                }
                Refresh(creature, owner);
            }
            foreach (var creature in DirectDamage.Where(pair => (Clock.UtcNow - pair.Value.CapturedAt).TotalSeconds > 1)
                         .Select(pair => pair.Key).ToArray())
                DirectDamage.Remove(creature);
        }

        /// <summary>A departing enemy clears only the setups, windows and counters bound to it.</summary>
        private void ClearTargetReferences(uint target)
        {
            foreach (var (creature, owner) in Owners.ToArray())
            {
                foreach (var setup in owner.Setups.Values)
                {
                    if (setup.Sequence.Stage != MeleeTechniqueStage.None && setup.Sequence.Target == target)
                        ClearSetup(creature, owner, setup.Line);
                }
                if (owner.Reactions.WindowTarget == target)
                    ClearReactiveWindows(creature, owner);
                if (owner.Reactions.RetaliationTarget == target)
                    ClearRetaliation(creature, owner);
            }
        }

        private OwnerState GetOwner(uint creature)
        {
            if (!Owners.TryGetValue(creature, out var owner))
                Owners[creature] = owner = new OwnerState();
            return owner;
        }

        private void Refresh(uint creature, OwnerState owner)
        {
            var combatEnded = (Clock.UtcNow - owner.LastHostileActivity).TotalSeconds > 30 && !HasRecentHostileCombatActivity(creature);
            if (!GetIsObjectValid(creature) || GetIsDead(creature) || combatEnded)
            {
                ClearBenefits(creature);
                return;
            }
            if (owner.Reactions.WindowTarget != 0 &&
                (owner.Reactions.GetWindowStage(Clock.UtcNow) == MeleeTechniqueStage.None ||
                 !IsValidEnemy(creature, owner.Reactions.WindowTarget) ||
                 GetLineStat(creature, owner.WindowLine, StatType.TechniqueFinisherWindowDurationSeconds) <= 0))
                ClearReactiveWindows(creature, owner);
            if (owner.Reactions.RetaliationTarget != 0 &&
                (owner.Reactions.GetRetaliation(owner.Reactions.RetaliationTarget, Clock.UtcNow) <= 0 ||
                 !IsValidEnemy(creature, owner.Reactions.RetaliationTarget) || GetArea(creature) != owner.RetaliationArea ||
                 !Profiles.ContainsKey(owner.RetaliationProfileSkill) ||
                 GetLineStat(creature, owner.RetaliationLine, StatType.TechniqueRetaliationPower) <= 0))
                ClearRetaliation(creature, owner);
            var now = Clock.UtcNow;
            foreach (var setup in owner.Setups.Values)
            {
                if (setup.Sequence.Stage == MeleeTechniqueStage.None)
                    continue;
                if (!SetupMatches(creature, owner, setup, setup.Sequence.Target, owner.HeldCast?.Ability, now) ||
                    !IsValidEnemy(creature, setup.Sequence.Target) ||
                    GetArea(creature) != setup.Area ||
                    setup.SourceOwnedStatusType != null && !HasStatusEffect(setup.Sequence.Target, setup.SourceOwnedStatusType, creature))
                    ClearSetup(creature, owner, setup.Line);
            }
        }

        private bool TryGetActivation(uint creature, uint target, out Activation activation)
        {
            return Activations.TryGetValue(creature, out activation) && activation.Target == target &&
                   IsEquipmentSnapshotValid(creature, activation.Weapon, activation.OffHand, activation.Area) &&
                   IsValidEnemy(creature, target);
        }

        private bool TryGetImpactActivation(uint creature, uint target, out Activation activation)
        {
            return Activations.TryGetValue(creature, out activation) &&
                   (activation.Target == target || activation.SecondaryTarget == target) &&
                   IsEquipmentSnapshotValid(creature, activation.Weapon, activation.OffHand, activation.Area) &&
                   IsValidEnemy(creature, target);
        }

        /// <summary>A cast resolves only with the hands it started with, whatever those weapons are.</summary>
        private bool IsEquipmentSnapshotValid(uint creature, uint main, uint off, uint area) =>
            GetIsObjectValid(creature) && !GetIsDead(creature) &&
            GetArea(creature) == area && GetItemInSlot(InventorySlot.RightHand, creature) == main &&
            GetItemInSlot(InventorySlot.LeftHand, creature) == off;

        private Type ApplyOwnedEffect(uint creature, IStatusEffect effect, float duration)
        {
            if (effect == null || !ApplyStatusEffect(creature, creature, effect, duration))
                return null;
            return effect.GetType();
        }

        private void RemoveOwnedEffect(uint creature, Type effectType)
        {
            if (effectType != null && GetIsObjectValid(creature))
                RemoveStatusEffect(creature, effectType, creature, false);
        }

        private bool IsValidEnemy(uint creature, uint target) =>
            GetIsObjectValid(target) && !GetIsDead(target) && GetArea(creature) == GetArea(target) &&
            GetIsReactionTypeHostile(target, creature);

        protected virtual IReadOnlyList<StatAdjustmentSource> GetStatSources(uint creature, StatType payloadStat) =>
            _stat.GetStatSources(creature, payloadStat);

        protected virtual int GetStatAdjustment(uint creature, StatType stat) =>
            _stat.GetStatAdjustment(creature, stat);

        protected virtual IReadOnlyList<uint> GetHostileTargetsInSphere(uint activator, Location location, float radius) =>
            _geometry.GetHostileTargetsInSphere(activator, location, radius);

        protected virtual string GetActiveAbilityActivationId(uint activator) =>
            _impactState.GetActiveAbilityActivationId(activator);

        protected virtual int GetAbilityDMG(uint creature, uint weapon, SkillType abilitySkill) =>
            _weaponDamage.GetAbilityDMG(creature, weapon, abilitySkill);

        protected virtual CombatDamageType GetWeaponDamageType(uint weapon) =>
            WeaponDamageService.GetDamageType(weapon);

        protected virtual int GetPaidAbilityStaminaCost(uint creature, AbilityDetail ability) =>
            _resources.GetPaidAbilityStaminaCost(creature, ability);

        protected virtual int RestoreAbilityHitStamina(uint creature, AbilityDetail ability, int requested, bool retainMinimumCost) =>
            _resources.RestoreAbilityHitStamina(creature, ability, requested, retainMinimumCost: retainMinimumCost);

        protected virtual int ApplyPercentDamageAdjustment(int damage, int adjustment) =>
            CombatRules.ApplyPercentDamageAdjustment(damage, adjustment);

        protected virtual bool HasRecentHostileCombatActivity(uint creature) =>
            _combatActivity.HasRecentHostileCombatActivity(creature);

        protected virtual CombatRecordAttributionScope BeginStatTriggerAttribution(uint creature, StatType stat) =>
            _combatRecorder.BeginStatTriggerAttribution(creature, stat);

        protected virtual bool ApplyStatusEffect(uint source, uint creature, IStatusEffect statusEffect, float durationSeconds) =>
            _statusEffectApplication.ApplyStatusEffect(source, creature, statusEffect, durationSeconds);

        protected virtual bool ApplyStatusEffect(uint source, uint creature, IStatusEffect statusEffect, float durationSeconds, CombatDamageType sourceDamageType) =>
            _statusEffectApplication.ApplyStatusEffect(source, creature, statusEffect, durationSeconds, sourceDamageType);

        protected virtual void RemoveStatusEffect(uint creature, Type statusEffectClass, uint source, bool sendsWornOffMessage) =>
            _statusEffect.RemoveStatusEffect(creature, statusEffectClass, source, sendsWornOffMessage);

        protected virtual bool HasStatusEffect(uint creature, Type statusEffectClass, uint source) =>
            _statusEffect.HasStatusEffect(creature, statusEffectClass, source);

        protected virtual int GetTemporaryHitPoints(uint target) =>
            TemporaryHitPointEffectsService.GetRemaining(target);

        private sealed class OwnerState
        {
            public MeleeTechniqueProfile Profile { get; set; }
            public SkillType ProfileSkill { get; set; } = SkillType.Invalid;
            public Type WindowStatusType { get; set; }
            public Type DiscountStatusType { get; set; }
            public Type RetaliationStatusType { get; set; }
            public MeleeTechniqueLine RetaliationLine { get; set; }
            public SkillType RetaliationProfileSkill { get; set; } = SkillType.Invalid;
            public uint RetaliationArea { get; set; }
            /// <summary>One setup per line, so Martial Artist and Brawler techniques never clear each other's.</summary>
            public Dictionary<MeleeTechniqueLine, SetupState> Setups { get; } = new();
            public TechniqueResourceState Resources { get; } = new();
            public TechniqueReactiveState Reactions { get; } = new();
            public MeleeTechniqueLine WindowLine { get; set; }
            public SkillType DiscountProfileSkill { get; set; } = SkillType.Invalid;
            public DateTime LastHostileActivity { get; set; }
            public HeldCast HeldCast { get; set; }

            public SetupState GetSetup(MeleeTechniqueLine line)
            {
                if (!Setups.TryGetValue(line, out var setup))
                    Setups[line] = setup = new SetupState(line);
                return setup;
            }
        }

        /// <summary>One line's enemy-bound setup and the benefits it grants.</summary>
        private sealed class SetupState
        {
            public SetupState(MeleeTechniqueLine line) => Line = line;
            public MeleeTechniqueLine Line { get; }
            public TechniqueSequence Sequence { get; } = new();
            public Type MarkerType { get; set; }
            public Type SourceOwnedStatusType { get; set; }
            public int OrdinaryAccuracy { get; set; }
            public uint Area { get; set; }
        }

        /// <summary>The setup a cast in progress started with; valid only while that activation is running.</summary>
        private sealed record HeldCast(string ActivationId, AbilityDetail Ability, uint Target, MeleeTechniqueStage Stage, DateTime ExpiresAt);

        private sealed class Activation
        {
            public AbilityDetail Ability { get; init; }
            public MeleeTechniqueProfile Profile { get; init; }
            public SkillType Skill { get; init; }
            public uint Target { get; init; }
            public uint SecondaryTarget { get; init; } = OBJECT_INVALID;
            public MeleeTechniqueStage Stage { get; init; }
            public int ConditionalPower { get; init; }
            public int ConditionalAccuracy { get; init; }
            public uint Weapon { get; init; }
            public uint OffHand { get; init; }
            public uint Area { get; init; }
            public int WeaponDamage { get; init; }
            public CombatDamageType WeaponDamageType { get; init; }
        }

        private sealed record OrdinaryAttempt(uint Target, SkillType Skill, int AttackIndex, int Power);
        private sealed record DirectDamageSnapshot(uint Attacker, int HitPoints, DateTime CapturedAt);
    }
}
