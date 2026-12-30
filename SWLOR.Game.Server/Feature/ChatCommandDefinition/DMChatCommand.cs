using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Async;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.BeastMasteryService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.ChatCommandService;
using SWLOR.Game.Server.Service.CombatRecorderService;
using SWLOR.Game.Server.Service.FactionService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.QuestService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.MusicService;
using Faction = SWLOR.Game.Server.Service.Faction;
using ChatChannel = SWLOR.Game.Server.Core.NWNX.Enum.ChatChannel;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Feature.ChatCommandDefinition
{
    public class DMChatCommand: IChatCommandListDefinition
    {
        private readonly ChatCommandBuilder _builder = new ChatCommandBuilder();
        private static readonly ApplicationSettings _appSettings = ApplicationSettings.Get();
        private static string[] _spawnBeastEggHelpMessages = Array.Empty<string>();

        private const int SpawnEggTypesPerHelpMessage = 20;

        public Dictionary<string, ChatCommandDetail> BuildChatCommands()
        {
            CopyTargetItem();
            Day();
            Night();
            GetPlot();
            Kill();
            Resurrect();
            SpawnGold();
            TeleportWaypoint();
            TeleportToTarget();
            GetLocalVariable();
            SetLocalVariable();
            SetPortrait();
            SpawnItem();
            SpawnBeastEgg();
            GiveRPXP();
            ResetPerkCooldown();
            PlayVFX();
            ResetAbilityRecastTimers();
            AdjustFactionStanding();
            GetFactionStanding();
            RestartServer();
            SetXPBonus();
            GetXPBonus();
            GetPlayerId();
            GetTag();
            Notes();
            CreatureManager();
            DMTools();
            Cities();
            BattleGrid();
            AreaEditorWindow();
            MusicWindow();
            Broadcast();
            AreaShout();
            CommsFilter();
            DMSettings();
            SetScale();
            GetScale();
            ShipStats();
            RepairShip();
            LearnAllTechniques();
            UnlockCapstoneQuests();

            return _builder.Build();
        }

        [NWNEventHandler(ScriptName.OnModuleCacheAfter)]
        public static void CacheSpawnBeastEggHelp()
        {
            var beastTypes = BeastMastery.GetAllBeastTypes()
                .OrderBy(type => type.ToString())
                .ToArray();
            var messages = new List<string>
            {
                "Usage: /spawnegg <beast type>",
                "Available beast types:"
            };

            for (var index = 0; index < beastTypes.Length; index += SpawnEggTypesPerHelpMessage)
            {
                messages.Add(string.Join(", ", beastTypes.Skip(index).Take(SpawnEggTypesPerHelpMessage)));
            }

            _spawnBeastEggHelpMessages = messages.ToArray();
        }

        private void UnlockCapstoneQuests()
        {
            _builder.Create("unlockcapstones")
                .Description("Marks every perk-gating quest chain (capstone mastery lines) complete for yourself. Testing tool.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(user) || GetIsDM(user))
                    {
                        SendMessageToPC(user, "Only players may unlock capstone quest gates.");
                        return;
                    }

                    var questIds = GetPerkGatingQuestChains();
                    foreach (var questId in questIds)
                    {
                        Quest.ForceCompleteQuest(user, questId);
                    }

                    Log.Write(LogGroup.DM,
                        $"Player '{GetName(user)}' ({GetObjectUUID(user)}) used unlockcapstones to mark {questIds.Count} perk-gating quest(s) complete: {string.Join(", ", questIds.OrderBy(x => x))}");

                    SendMessageToPC(user,
                        $"Marked {questIds.Count} perk-gating quest(s) complete. Quest-gated perks can now be purchased and their abilities tested.");
                });
        }

        private static HashSet<string> GetPerkGatingQuestChains()
        {
            var questIds = new HashSet<string>();
            foreach (var perk in Perk.GetAllPerks().Values)
            {
                foreach (var perkLevel in perk.PerkLevels.Values)
                {
                    foreach (var requirement in perkLevel.Requirements.OfType<PerkRequirementQuest>())
                    {
                        CollectQuestChain(requirement.QuestId, questIds);
                    }
                }
            }

            return questIds;
        }

        private static void CollectQuestChain(string questId, ISet<string> questIds)
        {
            if (string.IsNullOrWhiteSpace(questId) || questIds.Contains(questId))
                return;

            var quest = Quest.GetQuestByIdOrDefault(questId);
            if (quest == null)
                return;

            questIds.Add(questId);

            foreach (var prerequisite in quest.Prerequisites.OfType<RequiredQuestPrerequisite>())
            {
                CollectQuestChain(prerequisite.QuestId, questIds);
            }
        }

        private void LearnAllTechniques()
        {
            _builder.Create("learntechniques")
                .Description("Grants (learns) every Mimicry technique to yourself. Testing tool.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(user) || GetIsDM(user))
                    {
                        SendMessageToPC(user, "Only players may learn Mimicry techniques.");
                        return;
                    }

                    var learnedCount = Mimicry.GrantAllTechniques(user);
                    SendMessageToPC(user,
                        $"Learned {learnedCount} new Mimicry technique(s). Open the Techniques window to equip them.");
                });
        }

        private void CopyTargetItem()
        {
            _builder.Create("copyitem")
                .Description("Copies the targeted item.")
                .RequiresTarget()
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    if (GetObjectType(target) != ObjectType.Item)
                    {
                        SendMessageToPC(user, "You can only copy items with this command.");
                        return;
                    }

                    CopyItem(target, user, true);
                    SendMessageToPC(user, "Item copied successfully.");
                });
        }

        private void Day()
        {
            _builder.Create("day")
                .Description("Sets the world time to 8 AM.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    SetTime(8, 0, 0, 0);
                });
        }

        private void Night()
        {
            _builder.Create("night")
                .Description("Sets the world time to 8 PM.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    SetTime(20, 0, 0, 0);
                });
        }

        private void GetPlot()
        {
            _builder.Create("getplot")
                .Description("Gets whether an object is marked plot.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    SendMessageToPC(user, GetPlotFlag(target) ? "Target is marked plot." : "Target is NOT marked plot.");
                })
                .RequiresTarget();
        }

        private void Kill()
        {
            _builder.Create("kill")
                .Description("Kills your target.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    var amount = GetMaxHitPoints(target) + 11;
                    var damage = EffectDamage(amount);
                    ApplyEffectToObject(DurationType.Instant, damage, target);
                })
                .RequiresTarget();
        }

        private void Resurrect()
        {
            _builder.Create("rez")
                .Description("Revives you, heals you to full, and restores all FP/STM.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget(ObjectType.Creature)
                .Action((user, target, location, args) =>
                {
                    using var recorderAttribution = CombatRecorder.BeginAttribution(user, CombatRecordSourceKind.DungeonMaster);
                    if (GetIsDead(target))
                    {
                        ApplyEffectToObject(DurationType.Instant, EffectResurrection(), target);
                        PlayerTemporaryEffects.RestoreGhostAfterRevive(target);
                        if (CombatRecorder.IsRecording)
                            CombatRecorder.RecordResurrection(target);
                        Ability.ReapplyPlayerAuraAOE(target);
                    }

                    ApplyEffectToObject(DurationType.Instant, EffectHeal(999), target);
                    Stat.RestoreFP(target, Stat.GetMaxFP(target));
                    Stat.RestoreStamina(target, Stat.GetMaxStamina(target));
                });
        }

        private void SpawnGold()
        {
            _builder.Create("spawngold")
                .Description("Spawns gold of a specific quantity on your character. Example: /spawngold 33")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                    {
                        return ColorToken.Red("Please specify a quantity. Example: /spawngold 34");
                    }
                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var quantity = 1;

                    if (args.Length >= 1)
                    {
                        if (!int.TryParse(args[0], out quantity))
                        {
                            return;
                        }
                    }

                    GiveGoldToCreature(user, quantity);
                });
        }

        private void TeleportWaypoint()
        {
            _builder.Create("tpwp")
                .Description("Teleports you to a waypoint with a specified tag.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Validate((user, args) =>
                {
                    if (args.Length < 1)
                    {
                        return "You must specify a waypoint tag. Example: /tpwp MY_WAYPOINT_TAG";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var tag = args[0];
                    var wp = GetWaypointByTag(tag);

                    if (!GetIsObjectValid(wp))
                    {
                        SendMessageToPC(user, "Invalid waypoint tag. Did you enter the right tag?");
                        return;
                    }

                    AssignCommand(user, () => ActionJumpToLocation(GetLocation(wp)));
                });
        }

        private void TeleportToTarget()
        {
            _builder.Create("tpto")
                .Description("Teleports you to a selected creature or ground location.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget(ObjectType.Creature | ObjectType.Tile)
                .AllowsLocationTarget()
                .Action((user, target, location, args) =>
                {
                    AssignCommand(user, () => ActionJumpToLocation(location));
                });
        }

        private void GetLocalVariable()
        {
            _builder.Create("getlocalfloat")
                .Description("Gets a local float on a target.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length < 1)
                    {
                        return "Missing arguments. Format should be: /GetLocalFloat Variable_Name. Example: /GetLocalFloat MY_VARIABLE";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target))
                    {
                        SendMessageToPC(user, "Target is invalid. Targeting area instead.");
                        target = GetArea(user);
                    }

                    var variableName = Convert.ToString(args[0]);
                    var value = GetLocalFloat(target, variableName);

                    SendMessageToPC(user, variableName + " = " + value);
                });

            _builder.Create("getlocalint")
                .Description("Gets a local integer on a target.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length < 1)
                    {
                        return "Missing arguments. Format should be: /GetLocalInt Variable_Name. Example: /GetLocalInt MY_VARIABLE";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target))
                    {
                        SendMessageToPC(user, "Target is invalid. Targeting area instead.");
                        target = GetArea(user);
                    }

                    var variableName = Convert.ToString(args[0]);
                    var value = GetLocalInt(target, variableName);

                    SendMessageToPC(user, variableName + " = " + value);
                });

            _builder.Create("getlocalstring")
                .Description("Gets a local string on a target.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length < 1)
                    {
                        return "Missing arguments. Format should be: /GetLocalString Variable_Name. Example: /GetLocalString MY_VARIABLE";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target))
                    {
                        SendMessageToPC(user, "Target is invalid. Targeting area instead.");
                        target = GetArea(user);
                    }

                    var variableName = Convert.ToString(args[0]);
                    var value = GetLocalString(target, variableName);

                    SendMessageToPC(user, variableName + " = " + value);
                });
        }

        private void SetLocalVariable()
        {
            _builder.Create("setlocalfloat")
                .Description("Sets a local float on a target.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length < 2)
                    {
                        return "Missing arguments. Format should be: /SetLocalFloat Variable_Name <VALUE>. Example: /SetLocalFloat MY_VARIABLE 6.9";
                    }

                    if (!float.TryParse(args[1], out var value))
                    {
                        return "Invalid value entered. Please try again.";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target))
                    {
                        SendMessageToPC(user, "Target is invalid. Targeting area instead.");
                        target = GetArea(user);
                    }

                    var variableName = args[0];
                    var value = float.Parse(args[1]);

                    SetLocalFloat(target, variableName, value);

                    SendMessageToPC(user, "Local float set: " + variableName + " = " + value);
                });


            _builder.Create("setlocalint")
                .Description("Sets a local int on a target.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length < 2)
                    {
                        return "Missing arguments. Format should be: /SetLocalInt Variable_Name <VALUE>. Example: /SetLocalInt MY_VARIABLE 69";
                    }

                    if (!int.TryParse(args[1], out var value))
                    {
                        return "Invalid value entered. Please try again.";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target))
                    {
                        SendMessageToPC(user, "Target is invalid. Targeting area instead.");
                        target = GetArea(user);
                    }

                    var variableName = args[0];
                    var value = Convert.ToInt32(args[1]);

                    SetLocalInt(target, variableName, value);

                    SendMessageToPC(user, "Local integer set: " + variableName + " = " + value);
                });

            _builder.Create("setlocalstring")
                .Description("Sets a local string on a target.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length < 1)
                    {
                        return "Missing arguments. Format should be: /SetLocalString Variable_Name <VALUE>. Example: /SetLocalString MY_VARIABLE My Text";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target))
                    {
                        SendMessageToPC(user, "Target is invalid. Targeting area instead.");
                        target = GetArea(user);
                    }

                    var variableName = Convert.ToString(args[0]);
                    var value = string.Empty;

                    for (var x = 1; x < args.Length; x++)
                    {
                        value += " " + args[x];
                    }

                    value = value.Trim();

                    SetLocalString(target, variableName, value);
                    // The variable may be a summoned droid's record on its controller.
                    Droid.RefreshDetails(target);

                    SendMessageToPC(user, "Local string set: " + variableName + " = " + value);
                });

            _builder.Create("tptag")
                .Description("Sets a local tag on a target Teleport Object placeable.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                    {
                        return "Missing arguments. Format should be: /TPTag <VALUE>. Example: /TPTag DUNGEON_ENTRANCE";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (GetResRef(target) != "tele_obj")
                    {
                        SendMessageToPC(user, "This command can only be used on the Teleport Object placeable.");
                    }
                    else
                    {
                        SetTag(target, args[0]);

                        SendMessageToPC(user, "Tag set to: " + args[0] + ".");
                    }
                });

            _builder.Create("tpdest")
                .Description("Changes the destination of a selected Teleport Object placeable to point toward a given waypoint or placeable tag.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                    {
                        return "Missing arguments. Format should be: /destination <VALUE>. Example: /destination EventEntrance";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (GetResRef(target) != "tele_obj")
                    {
                        SendMessageToPC(user, "Target is invalid. Please target a Teleport Object placeable.");
                    }
                    else
                    {
                        SetLocalString(target, "DESTINATION", args[0]);
                        SendMessageToPC(user, "Destination tag set to " + args[0] + ".");
                    }
                });
        }

        private void SetPortrait()
        {
            _builder.Create("setportrait")
                .Description("Sets portrait of the target player using the string specified. (Remember to add po_ to the portrait)")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                    {
                        return "Please enter the name of the portrait and try again. Example: /SetPortrait po_myportrait";
                    }

                    if (args[0].Length > 16)
                    {
                        return "The portrait you entered is too long. Portrait names should be between 1 and 16 characters.";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target) || GetObjectType(target) != ObjectType.Creature)
                    {
                        SendMessageToPC(user, "Only creatures may be targeted with this command.");
                        return;
                    }

                    SetPortraitResRef(target, args[0]);
                    FloatingTextStringOnCreature("Your portrait has been changed.", target, false);
                });
        }

        private void SpawnItem()
        {
            _builder.Create("spawnitem")
                .Description("Spawns an item of a specific quantity on your character. Example: /spawnitem my_item 3")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                    {
                        return ColorToken.Red("Please specify a resref and optionally a quantity. Example: /spawnitem my_resref 20");
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var resref = args[0];
                    var quantity = 1;

                    if (args.Length > 1)
                    {
                        if (!int.TryParse(args[1], out quantity))
                        {
                            return;
                        }
                    }

                    var item = CreateItemOnObject(resref, user, quantity);

                    if (!GetIsObjectValid(item))
                    {
                        SendMessageToPC(user, ColorToken.Red("Item not found! Did you enter the correct ResRef?"));
                        return;
                    }

                    SetIdentified(item, true);
                });
        }

        private void SpawnBeastEgg()
        {
            _builder.Create("spawnegg")
                .Description("Spawns a beast egg by beast type. Use /spawnegg help to list available types.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                    {
                        return ColorToken.Red("Please specify a beast type. Use /spawnegg help to list available types.");
                    }

                    if (args[0].Equals("help", StringComparison.OrdinalIgnoreCase))
                        return string.Empty;

                    if (!Enum.TryParse(args[0], true, out BeastType beastType) ||
                        !BeastMastery.GetAllBeastTypes().Contains(beastType))
                    {
                        return ColorToken.Red($"Unknown beast type '{args[0]}'. Use /spawnegg help to list available types.");
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (args[0].Equals("help", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var message in _spawnBeastEggHelpMessages)
                        {
                            SendMessageToPC(user, message);
                        }

                        return;
                    }

                    Enum.TryParse(args[0], true, out BeastType beastType);
                    var egg = BeastMastery.CreateBeastEgg(beastType, user);
                    var beastDetail = BeastMastery.GetBeastDetail(beastType);

                    SendMessageToPC(user, $"Spawned '{GetName(egg)}' for beast type {beastType} ({beastDetail.Name}).");
                });
        }

        private void GiveRPXP()
        {
            const int MaxAmount = 500000;

            _builder.Create("giverpxp", "xp")
                .Description("Gives XP to a target player or beast.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    // Missing an amount argument?
                    if (args.Length <= 0)
                    {
                        return "Please specify an amount of RP XP to give. Valid range: 1-" + MaxAmount;
                    }

                    // Can't parse the amount?
                    if (!int.TryParse(args[0], out var amount))
                    {
                        return "Please specify a valid amount between 1 and " + MaxAmount + ".";
                    }

                    // Amount is outside of our allowed range?
                    if (amount < 1 || amount > MaxAmount)
                    {
                        return "Please specify a valid amount between 1 and " + MaxAmount + ".";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var amount = int.Parse(args[0]);

                    if (GetIsPC(target) && !GetIsDM(target) && !GetIsDMPossessed(target))
                    {
                        var playerId = GetObjectUUID(target);
                        var dbPlayer = DB.Get<Player>(playerId);
                        dbPlayer.UnallocatedXP += amount;

                        DB.Set(dbPlayer);
                        SendMessageToPC(target, $"A DM has awarded you with {amount} roleplay XP.");
                        Gui.PublishRefreshEvent(target, new RPXPRefreshEvent());
                    }
                    else if (BeastMastery.IsPlayerBeast(target))
                    {
                        var player = GetMaster(target);
                        BeastMastery.GiveBeastXP(target, amount, true);

                        SendMessageToPC(player, $"A DM has awarded your beast with {amount} XP.");
                    }
                    else
                    {
                        SendMessageToPC(user, "Only players or beasts may be targeted with this command.");
                    }

                });
        }

        private void ResetPerkCooldown()
        {
            _builder.Create("resetperkcooldown")
                .Description("Resets a player's perk refund cooldowns.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(target) || GetIsDM(target) || GetIsDMPossessed(target))
                    {
                        SendMessageToPC(user, "Only players may be targeted with this command.");
                        return;
                    }

                    var playerId = GetObjectUUID(target);
                    var dbPlayer = DB.Get<Player>(playerId);
                    dbPlayer.DatePerkRefundAvailable = DateTime.UtcNow;

                    DB.Set(dbPlayer);
                    Gui.PublishRefreshEvent(target, new PerkRefundCooldownResetRefreshEvent());
                    SendMessageToPC(target, $"A DM has reset your perk refund cooldown.");
                });
        }

        private void PlayVFX()
        {
            _builder.Create("playvfx")
                .Description("Plays a visual effect from visualeffects.2da.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    if (args.Length != 1 || !int.TryParse(args[0], out var vfxId) || vfxId < 0)
                        return "Enter a visualeffects.2da ID. Example: /playvfx 843";

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                    ApplyEffectToObject(DurationType.Instant,
                        EffectVisualEffect((VisualEffect)int.Parse(args[0])), target));
        }

        private void ResetAbilityRecastTimers()
        {
            _builder.Create("resetcooldown", "resetcooldowns")
                .Description("Resets a player's ability, disguise, introduction, and perk refund cooldowns.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(target) || GetIsDM(target) || GetIsDMPossessed(target))
                    {
                        SendMessageToPC(target, "Only players may be targeted with this command.");
                        return;
                    }

                    var targetName = GetName(target);
                    var playerId = GetObjectUUID(target);
                    var dbPlayer = DB.Get<Player>(playerId);
                    dbPlayer.RecastTimes ??= new();
                    dbPlayer.RecastTimes.Clear();
                    dbPlayer.DatePerkRefundAvailable = DateTime.UtcNow;
                    DB.Set(dbPlayer);
                    Gui.PublishRefreshEvent(target, new PerkRefundCooldownResetRefreshEvent());
                    AbilityCooldownVisual.ClearAllRecastDelays(target);
                    Disguise.ResetActivationCooldowns(target, user);

                    SendMessageToPC(user, $"You have reset all of {targetName}'s cooldowns.");
                    SendMessageToPC(target, "A DM has reset all of your cooldowns.");
                });
        }

        private void AdjustFactionStanding()
        {
            _builder.Create("adjustfactionstanding")
                .Description($"Modifies a player's standing toward a particular faction. Scale ranges from {Faction.MinimumFaction} to {Faction.MaximumFaction}")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    var factions = Faction.GetAllFactions();
                    var factionList = string.Join(", ", factions.Keys
                        .OrderBy(faction => (int)faction)
                        .Select(faction => $"{(int)faction} = {factions[faction].Name}"));
                    var usage = $"Usage: /adjustfactionstanding <faction id> <amount>. Example: /adjustfactionstanding 1 100. " +
                                $"Amount ranges from {Faction.MinimumFaction} to {Faction.MaximumFaction}. Faction ids: {factionList}";

                    if (args.Length != 2)
                    {
                        return usage;
                    }

                    if (!int.TryParse(args[0], out var factionId) ||
                        !factions.ContainsKey((FactionType)factionId))
                    {
                        return $"Invalid faction id. {usage}";
                    }

                    if (!int.TryParse(args[1], out var amount) ||
                        amount < Faction.MinimumFaction ||
                        amount > Faction.MaximumFaction)
                    {
                        return $"Invalid amount. {usage}";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(target) || GetIsDM(target) || GetIsDMPossessed(target))
                    {
                        SendMessageToPC(user, "Only players may be targeted with this command.");
                        return;
                    }

                    var faction = (FactionType)int.Parse(args[0]);
                    var amount = int.Parse(args[1]);
                    Faction.AdjustPlayerFactionStanding(target, faction, amount);

                    var dbPlayer = DB.Get<Player>(GetObjectUUID(target));
                    var standing = dbPlayer.Factions.TryGetValue(faction, out var standingDetail)
                        ? standingDetail.Standing
                        : 0;

                    SendMessageToPC(user, FormatAdjustedFactionStanding(GetName(target), Faction.GetFactionDetail(faction).Name, amount, standing));
                });
        }

        public static string FormatAdjustedFactionStanding(string targetName, string factionName, int amount, int standing)
        {
            return $"{targetName}'s standing with {factionName} adjusted by {amount:+#;-#;0}. New standing: {standing}.";
        }

        private void GetFactionStanding()
        {
            _builder.Create("getfactionstanding")
                .Description($"Retrieves a player's standing towards all factions. Scale ranges from {Faction.MinimumFaction} to {Faction.MaximumFaction}")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(target) || GetIsDM(target) || GetIsDMPossessed(target))
                    {
                        SendMessageToPC(user, "Only players may be targeted with this command.");
                        return;
                    }

                    var playerId = GetObjectUUID(target);
                    var dbPlayer = DB.Get<Player>(playerId);

                    foreach (var (faction, standingDetail) in dbPlayer.Factions)
                    {
                        var factionDetail = Faction.GetFactionDetail(faction);

                        SendMessageToPC(user, $"{factionDetail.Name}: {standingDetail.Standing}");
                    }
                });
        }

        private void RestartServer()
        {
            _builder.Create("restartserver")
                .Description("Restarts the server. Requires CD Key to be entered. Example: /restartserver XXXXYYYY")
                .Permissions(AuthorizationLevel.Admin, AuthorizationLevel.DM)
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                    {
                        return "Requires CD Key to be entered. Example: /restartserver XXXXYYYY";
                    }
                    else if (String.IsNullOrWhiteSpace(args[0]))
                    {
                        return "Please enter your public CD Key to confirm the server reset. Use /cdkey to retrieve this. E.G: /restartserver XXXXYYYY";
                    }
                    else if (GetPCPublicCDKey(user) != args[0])
                    {
                        return $"Invalid public CD Key. {args[0]} does not match your CDKey:{GetPCPublicCDKey(user)}. Try again. E.G: /restartserver XXXXYYYY";
                    }
                    else
                    {
                        return string.Empty;
                    }
                })
                .Action((user, target, location, args) =>
                {
                    var initiatorName = GetName(user);
                    var accountName = GetPCPlayerName(user);
                    var cdKey = GetPCPublicCDKey(user);
                    var restartUtc = DateTime.UtcNow;

                    Log.Write(
                        LogGroup.Server,
                        $"Manual restart audit: InitiatorName={initiatorName}, AccountName={accountName}, CdKey={cdKey}, RestartUtc={restartUtc:O}, Reason=Manual /restartserver command");

                    var notificationMessage = $"Manual restart initiated by {initiatorName} ({accountName}) [{cdKey}] at {restartUtc:yyyy-MM-dd HH:mm:ss} UTC.";
                    ServerTasks.SendServerLifecycleNotificationForShutdown(notificationMessage);

                    ServerRestart.BootAllPlayers("The server is restarting.");

                    AdministrationPlugin.ShutdownServer();
                });
        }

        private void SetXPBonus()
        {
            _builder.Create("setxpbonus")
                .Description("Sets a player's XP bonus to the specified value. Example: /setxpbonus 10")
                .Permissions(AuthorizationLevel.Admin, AuthorizationLevel.DM)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget(ObjectType.Creature)
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                    {
                        return "Requires a number to be entered. Example: /setxpbonus 10";
                    }

                    if (!int.TryParse(args[0], out var amount) || amount < 0 || amount > 25)
                    {
                        return "Value must be between 0 and 25.";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(target) || GetIsDM(target) || GetIsDMPossessed(target))
                    {
                        SendMessageToPC(user, "Only players may be targeted with this command.");
                        return;
                    }

                    var amount = Convert.ToInt32(args[0]);
                    var playerId = GetObjectUUID(target);
                    var dbPlayer = DB.Get<Player>(playerId);
                    dbPlayer.DMXPBonus = amount;

                    DB.Set(dbPlayer);

                    SendMessageToPC(user, $"{GetName(target)}'s DM XP bonus set to {amount}%.");
                    SendMessageToPC(target, $"Your DM XP bonus has been changed to {amount}%.");
                });
        }

        private void GetXPBonus()
        {
            _builder.Create("getxpbonus")
                .Description("Gets a player's DM XP bonus.")
                .Permissions(AuthorizationLevel.Admin, AuthorizationLevel.DM)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget(ObjectType.Creature)
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(target) || GetIsDM(target) || GetIsDMPossessed(target))
                    {
                        SendMessageToPC(user, "Only players may be targeted with this command.");
                        return;
                    }

                    var playerId = GetObjectUUID(target);
                    var dbPlayer = DB.Get<Player>(playerId);

                    SendMessageToPC(user, $"{GetName(target)}'s DM XP bonus is {dbPlayer.DMXPBonus}%.");
                });
        }

        private void GetPlayerId()
        {
            _builder.Create("playerid")
                .Description("Gets a player's Id.")
                .Permissions(AuthorizationLevel.Admin, AuthorizationLevel.DM)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget(ObjectType.Creature)
                .Action((user, target, location, args) =>
                {
                    var playerId = GetObjectUUID(target);

                    SendMessageToPC(user, $"{GetName(target)}'s player Id is {playerId}.");
                });
        }

        private void GetTag()
        {
            _builder.Create("gettag")
                .Description("Gets a target's tag.")
                .Permissions(AuthorizationLevel.Admin, AuthorizationLevel.DM)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    var tag = NWScript.GetTag(target);

                    SendMessageToPC(user, $"Target's tag: {tag}");
                });
        }

        private void Notes()
        {
            _builder.Create("notes", "note")
                .Description("Toggles the area notes window.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    DMPresence.ToggleWindow(user, GuiWindowType.AreaNotes);
                });
        }

        private void CreatureManager()
        {
            _builder.Create("cm")
                .Description("Toggles the Creature Manager window.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    DMPresence.ToggleWindow(user, GuiWindowType.CreatureManager);
                });
        }

        private void DMTools()
        {
            _builder.Create("plctools", "placeabletools")
                .Description("Toggles the DM Placeable Tools window.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Action((user, target, location, args) =>
                {
                    DMPresence.ToggleWindow(user, GuiWindowType.DMTools);
                });
        }

        private void Cities()
        {
            _builder.Create("cities", "citywindow")
                .Description("Toggles the City window: every city's mayor, officers, recent logins, Edicts, Gazette, and story request, with a planetary council summons.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Action((user, target, location, args) =>
                {
                    DMPresence.ToggleWindow(user, GuiWindowType.DMCities);
                });
        }

        private void BattleGrid()
        {
            _builder.Create("battlegrid")
                .Description("Toggles the Battle Grid window: show, size and move a grid over the current area.")
                // DMs, the creatures they possess, and admins on their own characters may all run a battle.
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Action((user, target, location, args) =>
                {
                    DMPresence.ToggleWindow(user, GuiWindowType.DMBattleGrid);
                });
        }

        private void AreaEditorWindow()
        {
            _builder.Create("areaeditor")
                .Description("Toggles the Area Editor window: build, save and load custom areas.")
                // Admins on their own characters may build areas too, the same as DMs.
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Action((user, target, location, args) =>
                {
                    DMPresence.ToggleWindow(user, GuiWindowType.DMAreaEditor);
                });
        }

        private void MusicWindow()
        {
            _builder.Create("music")
                .Description("Toggles the area music window, which can play any track.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    DMPresence.ToggleWindow(user, GuiWindowType.MusicPicker, new MusicPickerPayload(MusicPickerMode.DungeonMaster));
                });
        }

        private void Broadcast()
        {
            _builder.Create("broadcast", "bc")
                .Description("Sends your DM shout to Discord.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                        return "Please enter a message.";

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var message = string.Join(" ", args);
                    var url = _appSettings.DMShoutWebhookUrl;

                    for (var onlinePlayer = GetFirstPC(); GetIsObjectValid(onlinePlayer); onlinePlayer = GetNextPC())
                        ChatPlugin.SendMessage(ChatChannel.DMShout, message, user, DMPresence.GetControlledCreature(onlinePlayer));

                    var authorName = $"{GetName(user)} ({GetPCPlayerName(user)}) [{GetPCPublicCDKey(user)}]";
                    if (!string.IsNullOrWhiteSpace(url))
                    {
                        _ = SendDMShoutWebhookAsync(user, url, authorName, message);
                    }
                });
        }

        private void AreaShout()
        {
            _builder.Create("areashout", "ashout")
                .Description("Shouts a message to everyone in your current area only.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Validate((user, args) =>
                {
                    if (args.Length <= 0)
                        return "Please enter a message.";

                    if (!GetIsObjectValid(GetArea(user)))
                        return "You are not in an area.";

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var message = string.Join(" ", args);
                    foreach (var recipient in GetAreaShoutRecipients(user))
                        ChatPlugin.SendMessage(ChatChannel.DMShout, message, user, recipient);

                    Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(user)} shouted to {GetResRef(GetArea(user))}: {message}");
                });
        }

        /// <summary>
        /// Returns the speaker and everyone whose controlled creature is in the speaker's area. A possessing DM is
        /// addressed through the creature they possess, because chat sent to their avatar is dropped.
        /// </summary>
        /// <param name="speaker">The creature shouting.</param>
        private static List<uint> GetAreaShoutRecipients(uint speaker)
        {
            var area = GetArea(speaker);
            var recipients = new List<uint> { speaker };
            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                var controlled = DMPresence.GetControlledCreature(player);
                if (GetArea(controlled) == area && !recipients.Contains(controlled))
                    recipients.Add(controlled);
            }

            return recipients;
        }

        private void CommsFilter()
        {
            const string Usage = "Usage: /commsfilter [all|mine]";

            _builder.Create("commsfilter")
                .Description("Chooses whose Comms you see as a DM: 'all' for every party, or 'mine' for only your own party (none while you are not in one). Omit the option to switch between them.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Validate((user, args) =>
                {
                    if (!GetIsDM(user) && !GetIsDMPossessed(user))
                        return "Only a DM avatar, or a creature a DM possesses, receives other parties' Comms.";

                    if (args.Length > 1 || args.Length == 1 && args[0].ToLower() is not ("all" or "mine"))
                        return Usage;

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    DMCommsFilter filter;
                    if (args.Length == 0)
                        filter = DMPreference.Get(user).CommsFilter == DMCommsFilter.AllParties
                            ? DMCommsFilter.OwnParty
                            : DMCommsFilter.AllParties;
                    else
                        filter = args[0].ToLower() == "mine"
                            ? DMCommsFilter.OwnParty
                            : DMCommsFilter.AllParties;

                    if (!DMPreference.Update(user, preferences => preferences.CommsFilter = filter))
                    {
                        SendMessageToPC(user, ColorToken.Red("Your Comms filter could not be saved."));
                        return;
                    }

                    SendMessageToPC(user, filter == DMCommsFilter.AllParties
                        ? "Comms filter: showing every party's Comms."
                        : "Comms filter: showing only your own party's Comms. You see none while you are not in a party.");
                });
        }

        private void DMSettings()
        {
            _builder.Create("dmsettings")
                .Description("Toggles the DM Settings window: emote style, Comms filter, helmet and cloak.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Validate((user, args) =>
                    GetIsDM(user) || GetIsDMPossessed(user)
                        ? string.Empty
                        : "Only a DM avatar, or a creature a DM possesses, has DM settings.")
                .Action((user, target, location, args) =>
                {
                    DMPresence.ToggleWindow(user, GuiWindowType.DMSettings);
                });
        }

        private static async Task SendDMShoutWebhookAsync(uint user, string url, string authorName, string message)
        {
            try
            {
                var userId = GetObjectUUID(user);
                var enqueued = await BackgroundJob.EnqueueDiscordWebhook(url, authorName, message, 15105570);
                await NwTask.SwitchToMainThread();

                if (!GetIsObjectValid(user) || !GetIsPC(user) || GetObjectUUID(user) != userId)
                    return;

                if (!enqueued)
                {
                    Log.Write(LogGroup.Error, "Failed to queue DM shout Discord webhook.");
                    SendMessageToPC(user, ColorToken.Red("ERROR: Unable to queue DM shout Discord webhook. Please notify an admin."));
                }
            }
            catch (Exception ex)
            {
                Log.WriteError(ex, "DM shout Discord webhook submission failed.");
            }
        }

        private void SetScale()
        {
            const int MaxAmount = 50;

            _builder.Create("setscale")
                .Description("Sets an object's scale.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Validate((user, args) =>
                {
                    // Missing an amount argument?
                    if (args.Length <= 0)
                    {
                        return "Please specify the object's scale you want to set to. Valid range: 0.1-" + MaxAmount;
                    }

                    // Can't parse the amount?
                    if (!float.TryParse(args[0], out var value))
                    {
                        return "Please specify a value between 0.1 and " + MaxAmount + ".";
                    }

                    // Amount is outside of our allowed range?
                    if (value < 0.1f || value > MaxAmount)
                    {
                        return "Please specify a value between 0.1 and " + MaxAmount + ".";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    // Allows the scale value to be a decimal number.
                    var finalValue = float.TryParse(args[0], out var value) ? value : 1f;

                    SetObjectVisualTransform(target, ObjectVisualTransform.Scale, finalValue);
                    // Lets linked objects, such as the other gun of a Twin Pistols pair, follow the new scale.
                    ExecuteScript(ScriptName.OnObjectScaled, target);

                    // Lets the DM know what he set the scale to, but round it to the third decimal place.
                    var targetName = GetName(target);
                    var shownValue = finalValue.ToString("0.###");

                    SendMessageToPC(user, $"{targetName} scaled to {shownValue}.");
                });
        }

        private void GetScale()
        {
            _builder.Create("getscale")
                .Description("Gets an object's scale.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    var targetScale = GetObjectVisualTransform(target, ObjectVisualTransform.Scale);
                    var targetName = GetName(target);
                    var shownScale = targetScale.ToString("0.###");

                    SendMessageToPC(user, $"{targetName} has a scale of {shownScale}.");
                });
        }

        private void ShipStats()
        {
            _builder.Create("shipstats")
                .Description("Provides a readout of a given ship's stats.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    if (GetIsDM(target) != true && GetIsDMPossessed(target) != true)
                    {
                        if (Space.GetShipStatus(target) != null)
                        {
                            var npcStats = Stat.GetNPCStats(target);
                            var level = npcStats.Level;
                            if (GetIsPC(target) == true)
                            {
                                var playerId = GetObjectUUID(target);
                                var dbPlayer = DB.Get<Player>(playerId);
                                level = dbPlayer.Skills[Service.SkillService.SkillType.Piloting].Rank;
                            }
                            var targetName = GetName(target);
                            var targetStatus = Space.GetShipStatus(target);
                            SendMessageToPC(user, $"{targetName} stats: \n" +
                                $"Armor: {targetStatus.Hull} Max: {targetStatus.MaxHull} \n" +
                                $"Shields: {targetStatus.Shield} Max: {targetStatus.MaxShield} \n" +
                                $"Capacitor: {targetStatus.Capacitor} Max: {targetStatus.MaxCapacitor} \n" +
                                $"Shield Regen: {targetStatus.ShieldRechargeRate} \n" +
                                $"EM Damage Bonus: {targetStatus.EMDamage} \n" +
                                $"Thermal Damage Bonus: {targetStatus.ThermalDamage} \n" +
                                $"Explosive Damage Bonus: {targetStatus.ExplosiveDamage} \n" +
                                $"Accuracy: {targetStatus.Accuracy} \n" +
                                $"Evasion: {targetStatus.Evasion} \n" +
                                $"Thermal Defense: {targetStatus.ThermalDefense} \n" +
                                $"EM Defense: {targetStatus.EMDefense} \n" +
                                $"Explosive Defense: {targetStatus.ExplosiveDefense} \n" +
                                $"Skill Level: {level}");
                        }
                    }
                });
        }

        private void RepairShip()
        {
            _builder.Create("repairship")
                .Description("Restores a ship's armor, shield and capacitor by the indicated amount.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    if (Space.GetShipStatus(target) != null && !GetIsDM(target) && !GetIsDMPossessed(target))
                    {
                        var targetStatus = Space.GetShipStatus(target);

                        if (args.Length <= 0)
                        {
                            targetStatus.Capacitor = targetStatus.MaxCapacitor;
                            targetStatus.Hull = targetStatus.MaxHull;
                            targetStatus.Shield = targetStatus.MaxShield;
                        }
                        else if (int.TryParse(args[0], out var amount))
                        {
                            Space.RestoreHull(target, Space.GetShipStatus(target), amount);
                            Space.RestoreShield(target, Space.GetShipStatus(target), amount);
                            Space.RestoreCapacitor(target, Space.GetShipStatus(target), amount);
                        }

                        if (GetIsPC(target))
                        {
                            var targetPlayerId = GetObjectUUID(target);
                            var dbTargetPlayer = DB.Get<Player>(targetPlayerId);
                            var dbPlayerShip = DB.Get<PlayerShip>(dbTargetPlayer.ActiveShipId);

                            dbPlayerShip.Status.Shield = targetStatus.Shield;
                            dbPlayerShip.Status.Hull = targetStatus.Hull;

                            DB.Set(dbPlayerShip);

                            // Trigger UI refresh events after database update
                            ExecuteScript(ScriptName.OnPlayerShieldAdjusted, target);
                            ExecuteScript(ScriptName.OnPlayerHullAdjusted, target);
                            ExecuteScript(ScriptName.OnPlayerCapAdjusted, target);
                        }
                    }
                });
        }

    }
}
