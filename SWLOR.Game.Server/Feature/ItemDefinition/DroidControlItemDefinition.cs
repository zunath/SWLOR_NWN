using System.Collections.Generic;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.HoldingService;
using SWLOR.Game.Server.Service.ItemService;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.NWN.API.NWScript.Enum;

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

        private static readonly SkillType[] _skillsUsedForAverages =
        {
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
            SkillType.FirstAid
        };

        private int GetAverageSkillLevel(uint player)
        {
            if (!GetIsPC(player) || GetIsDMPossessed(player))
                return 50;

            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);

            var skillLevel = 0;
            foreach (var skill in _skillsUsedForAverages)
            {
                // Records saved before a skill existed have no entry for it. An astromech counts the skill that
                // mirrors a humanoid one (Armaments for Staff and Rifle, Utility Systems for First Aid).
                var counted = SkillBodyFrames.GetMirror(skill, dbPlayer.BodyFrame);
                var rank = dbPlayer.Skills.TryGetValue(counted, out var playerSkill) ? playerSkill.Rank : 0;
                if (rank > skillLevel)
                    skillLevel = rank;
            }

            skillLevel += dbPlayer.Skills[SkillBodyFrames.GetDefenseSkill(dbPlayer.BodyFrame)].Rank;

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

                        // A droid posted at a ship's station or a holding stays there and does not count toward the follow limit.
                        if (HoldingRules.IsDroidPosting(Droid.GetPostedShipId(item)))
                        {
                            return "This droid works a Planetary Holding. Recall it in the Holdings window first.";
                        }

                        var activationError = DroidCrewRules.GetActivationError(Droid.IsPosted(item), GetIsObjectValid(droid) ? 1 : 0);
                        if (!string.IsNullOrEmpty(activationError))
                        {
                            return activationError;
                        }

                        var companionSlotError = BeastMastery.GetCompanionSlotValidationError(user);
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

                        if (Droid.IsPosted(item))
                        {
                            return "Droid AI cannot be adjusted while the droid is posted at a ship's station or a holding.";
                        }

                        if (CraftRankMilestones.GetDroidAssemblyTier(user) < droidDetails.Tier)
                        {
                            return $"Your Engineering rank is too low to configure this droid's AI. (Required rank: {CraftRankMilestones.RequiredRankForTier(droidDetails.Tier)})";
                        }
                    }

                    return string.Empty;
                })
                .ApplyAction((user, item, target, location, itemPropertyIndex) =>
                {
                    // Droid Activation
                    if (itemPropertyIndex == 0)
                    {
                        Droid.SpawnDroid(user, item);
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
