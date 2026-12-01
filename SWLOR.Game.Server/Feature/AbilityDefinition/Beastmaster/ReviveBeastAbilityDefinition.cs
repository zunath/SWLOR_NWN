using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Associate;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Beastmaster
{
    public class ReviveBeastAbilityDefinition : IAbilityListDefinition
    {
        private readonly AbilityBuilder _builder = new();


        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            ReviveBeast1();
            ReviveBeast2();
            ReviveBeast3();

            return _builder.Build();
        }

        private string Validation(uint activator)
        {
            if (!GetIsPC(activator) || GetIsDM(activator) || GetIsDMPossessed(activator))
            {
                return "Only players may use this ability.";
            }

            if (GetIsObjectValid(GetAssociate(AssociateType.Henchman, activator)))
            {
                return "You already have a companion active.";
            }

            var playerId = GetObjectUUID(activator);
            var dbPlayer = DB.Get<Player>(playerId);

            if (string.IsNullOrWhiteSpace(dbPlayer.ActiveBeastId))
            {
                return "You do not have an active beast.";
            }

            var dbBeast = DB.Get<Beast>(dbPlayer.ActiveBeastId);

            if (!dbBeast.IsDead)
            {
                return "Your beast is not unconscious.";
            }

            return ReviveRules.ValidateReviveBeast(activator, dbBeast.Id);
        }

        private void ReviveBeast1()
        {
            _builder
                .Create(FeatType.ReviveBeast1, PerkType.ReviveBeast)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_ReviveBeast)
                .Name("Revive Beast I")
                .Level(1)
                .HasRecastDelay(RecastGroup.ReviveBeast, 90f)
                .UsesAnimation(Animation.LoopingGetMid)
                .UsesImmediateAuthoredAnimation()
                .HasActivationDelay(4f)
                .RequirementStamina(15)
                .IsCastedAbility()
                .HasCustomValidation((activator, target, level, location) => Validation(activator))
                .IsInterruptedByDamage()
                .HasImpactAction((activator, _, _, targetLocation) =>
                {
                    var playerId = GetObjectUUID(activator);
                    var dbPlayer = DB.Get<Player>(playerId);
                    var dbBeast = DB.Get<Beast>(dbPlayer.ActiveBeastId);

                    dbBeast.IsDead = false;

                    DB.Set(dbBeast);

                    var previousBeast = GetAssociate(AssociateType.Henchman, activator);
                    BeastSpawn.SpawnBeast(activator, dbBeast.Id, 0);
                    var summonedBeast = GetAssociate(AssociateType.Henchman, activator);
                    if (summonedBeast != previousBeast && BeastMastery.IsPlayerBeast(summonedBeast))
                    {
                        Ability.PlaySuccessfulImpactVisualEffect(activator, summonedBeast);
                        if (CombatRecorder.IsRecording)
                            CombatRecordDamage.RecordResurrection(summonedBeast);
                    }
                    EnmityChange.ModifyEnmityOnAll(activator, 500);
                    CombatPoint.AddReviveSupportCombatPoint(activator, activator, SkillType.BeastMastery);
                });
        }

        private void ReviveBeast2()
        {
            _builder
                .Create(FeatType.ReviveBeast2, PerkType.ReviveBeast)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_ReviveBeast)
                .Name("Revive Beast II")
                .Level(2)
                .HasRecastDelay(RecastGroup.ReviveBeast, 90f)
                .UsesAnimation(Animation.LoopingGetMid)
                .UsesImmediateAuthoredAnimation()
                .HasActivationDelay(4f)
                .RequirementStamina(17)
                .IsCastedAbility()
                .HasCustomValidation((activator, target, level, location) => Validation(activator))
                .IsInterruptedByDamage()
                .HasImpactAction((activator, _, _, targetLocation) =>
                {
                    var playerId = GetObjectUUID(activator);
                    var dbPlayer = DB.Get<Player>(playerId);
                    var dbBeast = DB.Get<Beast>(dbPlayer.ActiveBeastId);

                    dbBeast.IsDead = false;

                    DB.Set(dbBeast);

                    var hpPercentage = Math.Min(100, 10 + GetAbilityScore(activator, AbilityType.Social));
                    var previousBeast = GetAssociate(AssociateType.Henchman, activator);
                    BeastSpawn.SpawnBeast(activator, dbBeast.Id, hpPercentage);
                    var summonedBeast = GetAssociate(AssociateType.Henchman, activator);
                    if (summonedBeast != previousBeast && BeastMastery.IsPlayerBeast(summonedBeast))
                    {
                        Ability.PlaySuccessfulImpactVisualEffect(activator, summonedBeast);
                        if (CombatRecorder.IsRecording)
                            CombatRecordDamage.RecordResurrection(summonedBeast);
                    }
                    EnmityChange.ModifyEnmityOnAll(activator, 500);
                    CombatPoint.AddReviveSupportCombatPoint(activator, activator, SkillType.BeastMastery);
                });
        }

        private void ReviveBeast3()
        {
            _builder
                .Create(FeatType.ReviveBeast3, PerkType.ReviveBeast)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_ReviveBeast)
                .Name("Revive Beast III")
                .Level(3)
                .HasRecastDelay(RecastGroup.ReviveBeast, 90f)
                .UsesAnimation(Animation.LoopingGetMid)
                .UsesImmediateAuthoredAnimation()
                .HasActivationDelay(4f)
                .RequirementStamina(18)
                .IsCastedAbility()
                .HasCustomValidation((activator, target, level, location) => Validation(activator))
                .IsInterruptedByDamage()
                .HasImpactAction((activator, _, _, targetLocation) =>
                {
                    var playerId = GetObjectUUID(activator);
                    var dbPlayer = DB.Get<Player>(playerId);
                    var dbBeast = DB.Get<Beast>(dbPlayer.ActiveBeastId);

                    dbBeast.IsDead = false;

                    DB.Set(dbBeast);

                    var hpPercentage = Math.Min(100, 45 + GetAbilityScore(activator, AbilityType.Social));
                    var previousBeast = GetAssociate(AssociateType.Henchman, activator);
                    BeastSpawn.SpawnBeast(activator, dbBeast.Id, hpPercentage);
                    var summonedBeast = GetAssociate(AssociateType.Henchman, activator);
                    if (summonedBeast != previousBeast && BeastMastery.IsPlayerBeast(summonedBeast))
                    {
                        Ability.PlaySuccessfulImpactVisualEffect(activator, summonedBeast);
                        if (CombatRecorder.IsRecording)
                            CombatRecordDamage.RecordResurrection(summonedBeast);
                    }
                    EnmityChange.ModifyEnmityOnAll(activator, 500);
                    CombatPoint.AddReviveSupportCombatPoint(activator, activator, SkillType.BeastMastery);
                });
        }
    }
}
