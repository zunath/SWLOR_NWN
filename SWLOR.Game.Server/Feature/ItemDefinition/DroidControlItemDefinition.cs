using System.Collections.Generic;
using System.Collections.Immutable;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.ItemDefinition
{
    public class DroidControlItemDefinition: IItemListDefinition
    {
        private readonly ItemBuilder _builder = new();

        public Dictionary<string, ItemDetail> BuildItems()
        {
            DroidControlUnit();

            return _builder.Build();
        }

        private static readonly ImmutableArray<SkillType> _skillsUsedForAverages = ImmutableArray.Create(
            SkillType.Vibroblade,
            SkillType.Vibroknife,
            SkillType.Lightsaber,
            SkillType.HeavyVibroblade,
            SkillType.Spear,
            SkillType.TwinBlade,
            SkillType.Saberstaff,
            SkillType.Katar,
            SkillType.Staff,
            SkillType.Pistol,
            SkillType.Rifle,
            SkillType.Throwing,
            SkillType.Unarmed,
            SkillType.TwinPistol,
            SkillType.Force,
            SkillType.Devices,
            SkillType.FirstAid);

        private int GetAverageSkillLevel(uint player)
        {
            if (!GetIsPC(player))
                return 50;

            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);

            var skillLevel = 0;
            foreach (var skill in _skillsUsedForAverages)
            {
                // Records saved before a skill existed have no entry for it.
                var rank = dbPlayer.Skills.TryGetValue(skill, out var playerSkill) ? playerSkill.Rank : 0;
                if (rank > skillLevel)
                    skillLevel = rank;
            }

            skillLevel += dbPlayer.Skills[SkillType.Armor].Rank;

            return (int)(skillLevel / 2f);
        }

        private void DroidControlUnit()
        {
            _builder.Create("droid_control")
                .Delay(3f)
                .PlaysAnimation(Animation.LoopingGetMid)
                .ValidationAction((user, item, target, location, itemPropertyIndex) =>
                {
                    var droid = Droid.GetDroid(user);
                    var droidDetails = Droid.LoadDroidItemPropertyDetails(item);
                    if (Space.IsPlayerInSpaceMode(user))
                    {
                        return "Droids cannot be activated or adjusted while in space.";
                    }

                    // Droid Activation
                    if (itemPropertyIndex == 0)
                    {
                        var (onDelay, timeToWait) = Recast.IsOnRecastDelay(user, RecastGroup.DroidController);

                        if (onDelay)
                        {
                            return $"This item can be used in {timeToWait}.";
                        }

                        if (GetIsObjectValid(droid))
                        {
                            return "Only one droid may be activated at a time.";
                        }

                        var companionSlotError = BeastSpawn.GetCompanionSlotValidationError(user);
                        if (!string.IsNullOrEmpty(companionSlotError))
                        {
                            return companionSlotError;
                        }

                        var averageLevel = GetAverageSkillLevel(user);
                        var requiredLevel = droidDetails.Tier * 10 - 10;

                        if (averageLevel < requiredLevel)
                        {
                            return $"Average combat level requirement not met. (Required: {requiredLevel}, Your Average: {averageLevel})";
                        }
                    }
                    // Modify Appearance
                    else if (itemPropertyIndex == 1)
                    {
                        if (!GetIsObjectValid(droid))
                        {
                            return "Your droid must be active in order to change its appearance.";
                        }
                    }
                    // Reprogramming
                    else if (itemPropertyIndex == 2)
                    {
                        if (GetIsObjectValid(droid))
                        {
                            return "Droid AI cannot be adjusted while active. Please dismiss your droid and try again.";
                        }

                        if (CraftRankMilestones.GetDroidAssemblyTier(user) < droidDetails.Tier)
                        {
                            return $"Your Engineering rank is too low to configure this droid's AI. (Required rank: {CraftRankMilestonesService.RequiredRankForTier(droidDetails.Tier)})";
                        }
                    }

                    return string.Empty;
                })
                .ApplyAction((user, item, target, location, itemPropertyIndex) =>
                {
                    // Droid Activation
                    if (itemPropertyIndex == 0)
                    {
                        DroidSpawn.SpawnDroid(user, item);
                        SetItemCursedFlag(item, true);

                    }
                    // Modify Appearance
                    else if (itemPropertyIndex == 1)
                    {
                        var droid = Droid.GetDroid(user);
                        var payload = new AppearanceEditorPayload(droid);
                        Gui.TogglePlayerWindow(user, GuiWindowType.AppearanceEditor, payload);
                    }
                    // Reprogramming
                    else if (itemPropertyIndex == 2)
                    {
                        SetItemCursedFlag(item, true);
                        var payload = new DroidAIPayload(item);
                        Gui.TogglePlayerWindow(user, GuiWindowType.DroidAI, payload);
                    }
                });
        }
    }
}
