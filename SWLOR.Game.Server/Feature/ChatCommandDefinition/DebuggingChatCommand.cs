using System.Collections.Generic;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.ChatCommandService;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.KeyItemService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.ChatCommandDefinition
{
    public class DebuggingChatCommand: IChatCommandListDefinition
    {
        private readonly ChatCommandBuilder _builder = new();
        public Dictionary<string, ChatCommandDetail> BuildChatCommands()
        {
            //MoveDoor();
            EnmityDebugger();
            NuiGallery();
            PerformanceWindows();
            KitchenTester();
            CasinoPreview();
            AnimationTester();
            GetObjectId();
            ResetBeast();
            UnlockDockhands();

            return _builder.Build();
        }

        /// <summary>The CZ-220 quest whose reward, the shuttle pass, opens the starport dockhands.</summary>
        private const string DockhandPrerequisiteQuestId = "selan_request";

        private void UnlockDockhands()
        {
            _builder.Create("unlockdockhands")
                .Description("Completes Selan's Request and grants the CZ-220 Shuttle Pass, which unlocks the starport dockhands. Testing tool.")
                .Permissions(AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    if (!GetIsPC(user) || GetIsDM(user) || GetIsDMPossessed(user))
                    {
                        SendMessageToPC(user, "Only players can unlock the dockhands.");
                        return;
                    }

                    // The quest's own completion removes the three work receipts it collects; the XP and credits are not given.
                    Quest.ForceCompleteQuest(user, DockhandPrerequisiteQuestId);
                    KeyItem.RemoveKeyItem(user, KeyItemType.AvixTathamsWorkReceipt);
                    KeyItem.RemoveKeyItem(user, KeyItemType.HalronLinthsWorkReceipt);
                    KeyItem.RemoveKeyItem(user, KeyItemType.CraftingTerminalDroidOperatorsWorkReceipt);
                    KeyItem.GiveKeyItem(user, KeyItemType.CZ220ShuttlePass);

                    Log.Write(LogGroup.DM, $"Player '{GetName(user)}' ({GetObjectUUID(user)}) used unlockdockhands to complete {DockhandPrerequisiteQuestId}.");
                    SendMessageToPC(user, "Selan's Request is complete. The starport dockhands will now serve you.");
                });
        }

        private static Location GetDoorLocation(uint building, float orientationOverride = 0f, float sqrtValue = 0f)
        {
            var area = GetArea(building);
            var location = GetLocation(building);
            var orientationAdjustment = orientationOverride != 0f ? orientationOverride : 200.31f;
            var sqrtAdjustment = sqrtValue != 0f ? sqrtValue : 13.0f;

            var position = GetPositionFromLocation(location);
            var orientation = GetFacingFromLocation(location);

            orientation = orientation + orientationAdjustment;
            if (orientation > 360.0)
                orientation -= 360.0f;

            var mod = sqrt(sqrtAdjustment) * sin(orientation);
            position.X += mod;

            mod = sqrt(sqrtAdjustment) * cos(orientation);
            position.Y -= mod;
            var doorLocation = Location(area, position, orientation);
            return doorLocation;
        }

        private void MoveDoor()
        {
            _builder.Create("movedoor")
                .Description("Debugging")
                .Permissions(AuthorizationLevel.Admin)
                .Action((user, target, location, args) =>
                {
                    var orientationOverride = float.Parse(args[0]);
                    var sqrtValue = float.Parse(args[1]);
                    var placeable = GetObjectByTag("house1");

                    if (!GetIsObjectValid(placeable))
                    {
                        var waypoint = GetWaypointByTag("DEBUG_HOUSE");
                        placeable = CreateObject(ObjectType.Placeable, "house1", GetLocation(waypoint));
                    }

                    var doorLocation = GetDoorLocation(placeable, orientationOverride, sqrtValue);

                    var door = GetLocalObject(placeable, "PROPERTY_DOOR");
                    if (GetIsObjectValid(door))
                        DestroyObject(door);

                    door = CreateObject(ObjectType.Placeable, "building_ent1", doorLocation);
                    SetLocalObject(placeable, "PROPERTY_DOOR", door);

                    SendMessageToPC(user, $"{orientationOverride} {sqrtValue}");
                });
        }

        private void EnmityDebugger()
        {
            _builder.Create("enmitydebugger")
                .Description("Opens enmity debugger window")
                .Permissions(AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.DebugEnmity);
                });
        }

        private void NuiGallery()
        {
            _builder.Create("nuigallery")
                .Description("Opens the NUI control gallery debug window")
                .Permissions(AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.DebugNuiGallery);
                });
        }

        // Opens each Performance window on its own, without a performance running, to check its layout in the client.
        private void PerformanceWindows()
        {
            AddPerformanceWindowCommand("perfwindowfootwork", "Footwork", GuiWindowType.PerformanceFootwork);
            AddPerformanceWindowCommand("perfwindowsession", "Session", GuiWindowType.PerformanceSession);
            AddPerformanceWindowCommand("perfwindowperform", "Perform", GuiWindowType.PerformanceOptions);
            AddPerformanceWindowCommand("perfwindowwatching", "Watching", GuiWindowType.PerformanceWatching);
        }

        private void AddPerformanceWindowCommand(string command, string windowName, GuiWindowType window)
        {
            _builder.Create(command)
                .Description($"Opens the Performance {windowName} window for layout checks")
                .Permissions(AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, window);
                });
        }

        private void KitchenTester()
        {
            _builder.Create("kitchen")
                .Description("Opens the Kitchen window on a cooking recipe, such as /kitchen MynockMeatBall")
                .Permissions(AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    var recipe = RecipeType.MynockMeatBall;
                    if (args.Length > 0 &&
                        (!Enum.TryParse(args[0], true, out recipe) ||
                         !Enum.IsDefined(recipe) ||
                         recipe == RecipeType.Invalid))
                    {
                        SendMessageToPC(user, $"{args[0]} is not a recipe.");
                        return;
                    }

                    if (Craft.GetRecipe(recipe).Skill != SkillType.Agriculture)
                    {
                        SendMessageToPC(user, "The Kitchen cooks Agriculture recipes only.");
                        return;
                    }

                    Gui.TogglePlayerWindow(user, GuiWindowType.Kitchen, new CraftPayload(recipe, OBJECT_INVALID));
                });
        }

        private void CasinoPreview()
        {
            _builder.Create("casinopreview")
                .Description("Opens the casino window artwork preview.")
                .Permissions(AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.CasinoSlot,
                        new SWLOR.Game.Server.Feature.GuiDefinition.Payload.CasinoSlotPayload(OBJECT_INVALID));
                });
        }

        private void AnimationTester()
        {
            _builder.Create("animations")
                .Description("Opens the searchable animation tester. Preview moves on your character.")
                .Permissions(AuthorizationLevel.DM | AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Action((user, target, location, args) =>
                {
                    // Store the window under the owning DM while binding the UI and
                    // playback to the possessed creature, as with DMTools and Dice.
                    Gui.TogglePlayerWindow(AnimationPreviewCatalog.GetController(user),
                        GuiWindowType.AnimationDebug, uiTarget: user);
                });
        }

        private void GetObjectId()
        {
            _builder.Create("objectid", "oid")
                .Description("Gets the object Id of a target")
                .Permissions(AuthorizationLevel.Admin)
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    SendMessageToPC(user, $"{GetName(target)} oid = {target}");
                });
        }

        private void ResetBeast()
        {
            _builder.Create("resetbeast")
                .Description("")
                .Permissions(AuthorizationLevel.Admin)
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    var playerId = GetObjectUUID(user);
                    var dbPlayer = DB.Get<Player>(playerId);

                    dbPlayer.ActiveBeastId = string.Empty;
                    DB.Set(dbPlayer);

                    DB.Delete<Beast>(dbPlayer.ActiveBeastId);

                });
        }
    }
}
