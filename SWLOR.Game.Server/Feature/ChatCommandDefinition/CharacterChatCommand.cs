using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Feature.AppearanceDefinition.RacialAppearance;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.AstromechService;
using SWLOR.Game.Server.Service.ChatCommandService;
using SWLOR.Game.Server.Service.CompanionControlService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Associate;
using HoloCom = SWLOR.Game.Server.Service.HoloCom;
using Player = SWLOR.Game.Server.Entity.Player;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;

namespace SWLOR.Game.Server.Feature.ChatCommandDefinition
{
    public class CharacterChatCommand: IChatCommandListDefinition
    {
        private readonly ChatCommandBuilder _builder = new ChatCommandBuilder();

        public Dictionary<string, ChatCommandDetail> BuildChatCommands()
        {
            Char();
            CDKey();
            Skills();
            EndCall();
            AnswerCall();
            DeclineCall();
            Recipes();
            Perks();
            Techniques();
            Hotbars();
            DeleteCommand();
            LanguageCommand();
            ToggleEmoteStyle();
            Customize();
            ArmorVisibility();
            Disguises();
            HeadScale();
            AlwaysWalk();
            AssociateCommands();
            Follow();
            Afk();
            SetKnownName();
            ForgetKnownName();
            Introductions();
            ChangeDescription();
            OrderCompanion();
            ResetWindows();
            Overflow();

            return _builder.Build();
        }

        private void Char()
        {
            _builder.Create("character", "char")
                .Description("Displays your character's info.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) =>
                {
                    if (GetIsDM(user))
                    {
                        return "This command can only be used on PCs.";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var playerId = GetObjectUUID(user);
                    var dbPlayer = DB.Get<Player>(playerId);
                    var cdKey = GetPCPublicCDKey(user);
                    var daysOld = (DateTime.UtcNow - dbPlayer.DateCreated).Days;
                    var daysOldMessage = daysOld == 1 ? "day old" : "days old";
                    var statRebuild = "Now";

                    var (isOnDelay, timeToWait) = Recast.IsOnRecastDelay(user, RecastGroup.StatRebuild);
                    if (isOnDelay)
                    {
                        statRebuild = timeToWait;
                    }

                    var message = $"{ColorToken.Green("Character Info:")}\n" +
                                  $"{ColorToken.Green("Public CD Key:")} {ColorToken.White(cdKey)}\n" +
                                  $"{ColorToken.Green("Player Id:")} {ColorToken.White(playerId)}\n" +
                                  $"{ColorToken.Green("Date Created:")} {ColorToken.White(dbPlayer.DateCreated.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))}\n" +
                                  $"{ColorToken.Green("Age:")} {ColorToken.White(daysOld.ToString())} {ColorToken.White(daysOldMessage)}\n" +
                                  $"{ColorToken.Green("AP Rebuild Available:")} {ColorToken.White(statRebuild)}";

                    SendMessageToPC(user, message);
                });
        }

        private void CDKey()
        {
            _builder.Create("cdkey")
                .Description("Displays your public CD key.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, target, location, args) =>
                {
                    var cdKey = GetPCPublicCDKey(user);
                    SendMessageToPC(user, "Your public CD Key is: " + cdKey);
                });
        }

        private void Skills()
        {
            _builder.Create("skills")
                .Description("Toggles the skills menu.")
                .Permissions(AuthorizationLevel.Player)
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.Skills);
                });
        }

        private void EndCall()
        {
            _builder.Create("endcall")
                .Description("Ends your current HoloCom call or cancels an outgoing call attempt.")
                .Permissions(AuthorizationLevel.Player, AuthorizationLevel.DM, AuthorizationLevel.Admin)
                .Action((user, target, location, args) =>
                {
                    if (!HoloCom.EndCall(user))
                    {
                        SendMessageToPC(user, "You don't have any active calls or outgoing call attempts to end.");
                    }
                });
        }

        private void AnswerCall()
        {
            _builder.Create("answer")
                .Description("Answers your incoming HoloCom call.")
                .Permissions(AuthorizationLevel.Player)
                .Action((user, target, location, args) =>
                {
                    if (!HoloCom.IsCallReceiver(user) || HoloCom.IsInCall(user))
                    {
                        SendMessageToPC(user, "You don't have an incoming HoloCom call.");
                        return;
                    }

                    HoloCom.AnswerCall(user);
                });
        }

        private void DeclineCall()
        {
            _builder.Create("decline")
                .Description("Declines your incoming HoloCom call.")
                .Permissions(AuthorizationLevel.Player)
                .Action((user, target, location, args) =>
                {
                    if (!HoloCom.IsCallReceiver(user) || HoloCom.IsInCall(user))
                    {
                        SendMessageToPC(user, "You don't have an incoming HoloCom call.");
                        return;
                    }

                    HoloCom.DeclineCall(user);
                });
        }

        private void Recipes()
        {
            _builder.Create("recipe", "recipes")
                .Description("Toggles the recipes menu.")
                .Permissions(AuthorizationLevel.Player)
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.Recipes);
                });
        }

        private void Perks()
        {
            _builder.Create("perk", "perks")
                .Description("Toggles the perks menu.")
                .Permissions(AuthorizationLevel.Player)
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.Perks);
                });

        }

        private void Techniques()
        {
            _builder.Create("techniques", "tech")
                .Description("Toggles the techniques menu, where mimicked techniques can be equipped and unequipped.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) =>
                {
                    if (Perk.GetPerkLevel(user, PerkType.CombatAnalyzer) < 1)
                    {
                        return ColorToken.Red("You need the Combat Analyzer perk to use this feature.");
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.Techniques, new TechniquesPayload());
                });
        }

        private void Hotbars()
        {
            _builder.Create("hotbars")
                .Description("Toggles the Hotbars window, where extra hotbars are turned on, sized and moved.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) => GetIsPC(user) && !GetIsDM(user) && !GetIsDMPossessed(user)
                    ? string.Empty
                    : ColorToken.Red("Only player characters have extra hotbars."))
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.ExtraHotbarSetup);
                });
        }

        private void Disguises()
        {
            _builder.Create("disguise", "disguises")
                .Description("Toggles the disguises menu.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, target, location, args) =>
                {
                    Gui.TogglePlayerWindow(user, GuiWindowType.Disguises);
                });
        }

        private void LanguageCommand()
        {
            _builder.Create("language")
                .Description("Switches the active language. Use /language help for more information.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) =>
                {
                    if (args.Length < 1)
                    {
                        return ColorToken.Red("Please enter /language help for more information on how to use this command.");
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var command = args[0].ToLower();
                    var race = GetRacialType(user);
                    var languages = Language.Languages;

                    if (command == "help")
                    {
                        var commands = new List<string>
                        {
                            "help: Displays this help text."
                        };

                        foreach (var language in languages)
                        {
                            var chatText = language.ChatNames.ElementAt(0);
                            var count = language.ChatNames.Count();

                            for (var x = 1; x < count; x++)
                            {
                                chatText += ", " + language.ChatNames.ElementAt(x);
                            }

                            commands.Add($"{chatText}: Sets the active language to {language.ProperName}.");
                        }

                        SendMessageToPC(user, commands.Aggregate((a, b) => a + '\n' + b));
                        return;
                    }

                    // Wookiees can only speak Shyriiwook and astromechs can only speak Droidspeak.
                    var onlyLanguage = Language.GetOnlySpokenLanguage(race);
                    if (onlyLanguage != SkillType.Invalid &&
                        command != onlyLanguage.ToString().ToLower())
                    {
                        Language.SetActiveLanguage(user, onlyLanguage);
                        SendMessageToPC(user, ColorToken.Red(Language.GetOnlySpokenLanguageMessage(race)));
                        return;
                    }


                    foreach (var language in Language.Languages)
                    {
                        if (language.ChatNames.Contains(command))
                        {
                            Language.SetActiveLanguage(user, language.Skill);
                            SendMessageToPC(user, $"Set active language to {language.ProperName}.");
                            return;
                        }
                    }

                    SendMessageToPC(user, ColorToken.Red($"Unknown language {command}."));
                });
        }

        private void DeleteCommand()
        {
            _builder.Create("delete")
                .Description("Permanently deletes your character.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) =>
                {
                    if (!GetIsPC(user) || GetIsDM(user))
                        return "You can only delete a player character.";

                    var cdKey = GetPCPublicCDKey(user);
                    var enteredCDKey = args.Length > 0 ? args[0] : string.Empty;

                    if (cdKey != enteredCDKey)
                    {
                        return "Invalid CD key entered. Please enter the command as follows: \"/delete <CD Key>\". You can retrieve your CD key with the /CDKey chat command.";
                    }

                    if (GetIsDM(user) || GetIsDMPossessed(user))
                    {
                        return "DM characters cannot use this chat command.";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var lastSubmission = GetLocalString(user, "DELETE_CHARACTER_LAST_SUBMISSION");
                    var isFirstSubmission = true;

                    // Check for the last submission, if any.
                    if (!string.IsNullOrWhiteSpace(lastSubmission))
                    {
                        // Found one, parse it.
                        var dateTime = DateTime.ParseExact(lastSubmission, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        if (DateTime.UtcNow <= dateTime.AddSeconds(30))
                        {
                            // Player submitted a second request within 30 seconds of the last one.
                            // This is a confirmation they want to delete.
                            isFirstSubmission = false;
                        }
                    }

                    // Player hasn't submitted or time has elapsed
                    if (isFirstSubmission)
                    {
                        SetLocalString(user, "DELETE_CHARACTER_LAST_SUBMISSION", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                        FloatingTextStringOnCreature("Please confirm your deletion by entering another \"/delete <CD Key>\" command within 30 seconds.", user, false);
                    }
                    else
                    {
                        var playerId = GetObjectUUID(user);
                        var entity = DB.Get<Player>(playerId);
                        entity.IsDeleted = true;
                        DB.Set(entity);

                        // A candidate who is deleted during an election leaves the ballot, and the votes for them are dropped.
                        ElectionBallot.RemoveDepartedCandidate(entity.CitizenPropertyId, playerId);
                        CityOfficers.OnCitizenLeft(entity.CitizenPropertyId, playerId);

                        var playerName = GetPCPlayerName(user);
                        var characterName = GetName(user);
                        AdministrationPlugin.DeletePlayerCharacter(user, true, "Your character has been deleted.");
                        AdministrationPlugin.DeleteTURD(playerName, characterName);
                    }
                });
        }

        private void ToggleEmoteStyle()
        {
            _builder.Create("emotestyle")
                .Description("Toggles your emote style between regular and novel.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, target, location, args) =>
                {
                    var curStyle = Communication.GetEmoteStyle(user);
                    var newStyle = curStyle == EmoteStyle.Novel ? EmoteStyle.Regular : EmoteStyle.Novel;
                    if (!Communication.SetEmoteStyle(user, newStyle))
                    {
                        SendMessageToPC(user, ColorToken.Red("Your emote style could not be saved."));
                        return;
                    }

                    SendMessageToPC(user, $"Toggled emote style to {newStyle}.");
                });
        }


        private void ArmorVisibility()
        {
            _builder.Create("helm", "helmet")
                .Description("Shows or hides your helmet.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, target, location, args) => ToggleArmorVisibility(user, true));

            _builder.Create("cloak")
                .Description("Shows or hides your cloak.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, target, location, args) => ToggleArmorVisibility(user, false));
        }

        private static void ToggleArmorVisibility(uint user, bool helmet)
        {
            var item = helmet ? "helmet" : "cloak";
            if (!ArmorDisplay.Toggle(user, helmet, out var shown))
            {
                SendMessageToPC(user, ColorToken.Red($"Your {item} setting could not be saved."));
                return;
            }

            SendMessageToPC(user, shown ? $"Your {item} is now shown." : $"Your {item} is now hidden.");
        }

        private void Customize()
        {
            _builder.Create("customize", "customise")
                .Description("Opens the appearance editor window.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, target, location, args) =>
                {
                    var payload = new AppearanceEditorPayload(user);

                    // A DM's window can still be open on the avatar or a creature they possessed before; DMPresence
                    // moves it to the creature they control now instead of rebinding it under the open copy.
                    if (DMPresence.IsControlledByDM(user))
                        DMPresence.ToggleWindow(user, GuiWindowType.AppearanceEditor, payload);
                    else
                        Gui.TogglePlayerWindow(user, GuiWindowType.AppearanceEditor, payload);
                });
        }

        private void HeadScale()
        {
            const float Increment = 0.01f;

            _builder.Create("headscale")
                .Description("Adjusts your head size separately from body height. Usage: /headscale [value|+/-]. Omit value to view current size. Limits depend on your race.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) =>
                {
                    if (GetIsDM(user) || GetIsDMPossessed(user))
                    {
                        return "This command can only be used by players.";
                    }

                    if (Astromech.IsAstromech(user))
                    {
                        return Astromech.HeadScaleMessage;
                    }

                    if (!RacialAppearanceRegistry.TryGet(GetAppearanceType(user), out var appearance))
                    {
                        return "Your appearance type does not support head scaling.";
                    }

                    if (args.Length <= 0)
                        return string.Empty;

                    var arg = args[0];
                    if (arg == "+" || arg == "-" || arg.Equals("up", StringComparison.OrdinalIgnoreCase) ||
                        arg.Equals("down", StringComparison.OrdinalIgnoreCase))
                    {
                        return string.Empty;
                    }

                    if (!float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                        !float.IsFinite(value))
                    {
                        return $"Please specify a value between {appearance.MinimumHeadScale} and {appearance.MaximumHeadScale}, or use + / -.";
                    }

                    if (value < appearance.MinimumHeadScale || value > appearance.MaximumHeadScale)
                    {
                        return $"Please specify a value between {appearance.MinimumHeadScale} and {appearance.MaximumHeadScale}.";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    if (!RacialAppearanceRegistry.TryGet(GetAppearanceType(user), out var appearance))
                    {
                        SendMessageToPC(user, "Your appearance type does not support head scaling.");
                        return;
                    }

                    var minScale = appearance.MinimumHeadScale;
                    var maxScale = appearance.MaximumHeadScale;
                    var playerId = GetObjectUUID(user);
                    var dbPlayer = DB.Get<Player>(playerId);
                    var current = dbPlayer.HeadAppearanceScale <= 0f ? 1.0f : dbPlayer.HeadAppearanceScale;
                    float newScale;

                    if (args.Length <= 0)
                    {
                        SendMessageToPC(user, $"Head Size: {current:0.##} (range {minScale}-{maxScale}). Use /headscale <value>, /headscale +, or /headscale -.");
                        return;
                    }

                    var arg = args[0];
                    if (arg == "+" || arg.Equals("up", StringComparison.OrdinalIgnoreCase))
                    {
                        newScale = Math.Min(maxScale, current + Increment);
                    }
                    else if (arg == "-" || arg.Equals("down", StringComparison.OrdinalIgnoreCase))
                    {
                        newScale = Math.Max(minScale, current - Increment);
                    }
                    else
                    {
                        newScale = float.Parse(arg, NumberStyles.Float, CultureInfo.InvariantCulture);
                    }

                    if (Math.Abs(newScale - current) < 0.0001f &&
                        (arg == "+" || arg == "-" || arg.Equals("up", StringComparison.OrdinalIgnoreCase) ||
                         arg.Equals("down", StringComparison.OrdinalIgnoreCase)))
                    {
                        SendMessageToPC(user, newScale >= maxScale
                            ? "You cannot increase your head size any further."
                            : "You cannot decrease your head size any further.");
                        return;
                    }

                    dbPlayer.HeadAppearanceScale = newScale;
                    DB.Set(dbPlayer);

                    HelmetModelRenderer.SetHeadScale(user, newScale);

                    SendMessageToPC(user, $"Head Size: {newScale:0.##}");
                });
        }

        private void AlwaysWalk()
        {
            _builder.Create("alwayswalk", "walk")
                .Description("Toggles forced walking at normal walking speed.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, _, _, _) =>
                {
                    var isWalking = Stat.ToggleWalkMode(user);
                    var status = isWalking ? ColorToken.Green("enabled") : ColorToken.Red("disabled");
                    SendMessageToPC(user, $"Walk mode {status}.");
                });
        }

        private void AssociateCommands()
        {
            _builder.Create("associate", "a")
                .Description("Makes your associate (droid, pet, etc.) speak a message.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) =>
                {
                    var associate = GetAssociate(AssociateType.Henchman, user);
                    if (!GetIsObjectValid(associate))
                    {
                        return "You do not have an active associate.";
                    }

                    if (GetIsDead(associate))
                    {
                        return "Your associate is dead.";
                    }

                    if (args.Length <= 0)
                    {
                        return "Please enter a message. Example: /associate Hello!";
                    }

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    var associate = GetAssociate(AssociateType.Henchman, user);
                    var message = string.Join(' ', args);

                    AssignCommand(associate, () => SpeakString(message));
                });
        }

        private void Follow()
        {
            _builder.Create("follow")
                .Description("Makes you follow a selected target.")
                .Permissions(AuthorizationLevel.All)
                .RequiresTarget()
                .Action((user, target, location, args) =>
                {
                    // A newer /follow retires any chain still queued for an earlier target.
                    var token = GetLocalInt(user, FollowTokenVariable) + 1;
                    SetLocalInt(user, FollowTokenVariable, token);
                    AssignCommand(user, () => ActionDoCommand(() => FollowStep(user, target, token, 0f)));
                });
        }

        private const string FollowTokenVariable = "CHAT_FOLLOW_TOKEN";
        private const float FollowPauseSeconds = 0.25f;
        private const float FollowSlack = 1f;

        // A single move ends once the follower reaches the target, so each step queues the
        // next one behind it. Any player input clears the queue and ends the follow, as with
        // the engine's own follow, and a plain move never jumps the follower to another area.
        // A move starts only once the target pulls away from where the last one ended: a move
        // toward a target that leaves the area never finishes, and a move that cannot reach
        // the target must not repeat every step.
        private static void FollowStep(uint follower, uint target, int token, float settledDistance)
        {
            if (GetLocalInt(follower, FollowTokenVariable) != token ||
                target == follower ||
                !GetIsObjectValid(target) ||
                GetArea(target) != GetArea(follower))
                return;

            var distance = GetDistanceBetween(follower, target);
            if (distance > settledDistance + FollowSlack)
            {
                ActionMoveToObject(target, true);
                ActionDoCommand(() => FollowStep(follower, target, token, GetDistanceBetween(follower, target)));
                return;
            }

            ActionWait(FollowPauseSeconds);
            ActionDoCommand(() => FollowStep(follower, target, token, Math.Min(settledDistance, distance)));
        }

        private void Afk()
        {
            _builder.Create("afk")
                .Description("Toggles a purple [AFK] indicator on your displayed name. Moving or using /afk again removes it.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) => !GetIsPC(user) || GetIsDM(user)
                    ? "This command can only be used on player characters."
                    : string.Empty)
                .Action((user, target, location, args) =>
                {
                    var isAfk = PlayerName.ToggleAfk(user);
                    SendMessageToPC(user, isAfk
                        ? ColorToken.Purple("You are now AFK. Move or use /afk again when you return.")
                        : "You are no longer AFK.");
                });
        }

        private void SetKnownName()
        {
            _builder.Create("name")
                .Description("Target another player to save a private label only you can see. Target yourself to set your gray public description.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) =>
                {
                    var rawName = string.Join(" ", args);
                    return PlayerName.ValidateKnownNameInput(rawName);
                })
                .RequiresTarget(ObjectType.Creature)
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target) || !GetIsPC(target) || GetIsDM(target) || GetIsDMPossessed(target))
                    {
                        SendMessageToPC(user, ColorToken.Red("You may only name player characters."));
                        return;
                    }

                    var rawName = string.Join(" ", args);
                    var validationError = PlayerName.ValidateKnownNameInput(rawName);
                    if (!string.IsNullOrWhiteSpace(validationError))
                    {
                        SendMessageToPC(user, ColorToken.Red(validationError));
                        return;
                    }

                    var name = PlayerName.SanitizeKnownName(rawName);
                    if (target == user)
                    {
                        PlayerDescriptor.SetUnknownDisplayName(user, name);
                        SendMessageToPC(user, ColorToken.Green($"Public description set to '{name}'. Players who have not labeled your current identity will see this in gray."));
                        return;
                    }

                    validationError = PlayerName.ValidateKnownNameAssignment(user, target, name);
                    if (!string.IsNullOrWhiteSpace(validationError))
                    {
                        SendMessageToPC(user, ColorToken.Red(validationError));
                        return;
                    }

                    var previousName = PlayerName.TryGetKnownName(user, target, out var knownName)
                        ? knownName
                        : string.Empty;
                    var identityKey = Disguise.GetIdentityKey(target);
                    PlayerName.SetKnownName(user, target, name);

                    Log.WriteStructured(
                        LogGroup.PrivateNames,
                        "Player identity name change: Action={Action} ObserverPlayerId={ObserverPlayerId} ObserverName={ObserverName} TargetPlayerId={TargetPlayerId} TargetName={TargetName} IdentityKey={IdentityKey} PreviousName={PreviousName} Name={Name}",
                        "name-set",
                        GetObjectUUID(user),
                        PlayerName.GetAuditName(user),
                        GetObjectUUID(target),
                        PlayerName.GetAuditName(target),
                        identityKey,
                        previousName,
                        name);
                    SendMessageToPC(user, ColorToken.Green($"Private label saved as '{name}'. Only you can see this label."));
                });
        }

        private void Introductions()
        {
            _builder.Create("introduce")
                .Description("Offers a name or alias to visible players within 20m. They choose whether to remember it.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) => PlayerIntroduction.ValidateIntroduction(user, string.Join(" ", args)))
                .Action((user, target, location, args) => PlayerIntroduction.Introduce(user, string.Join(" ", args)));

            _builder.Create("introductions", "intro")
                .Description("Review nearby introductions. Remembering a name requires your approval.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, target, location, args) => Gui.TogglePlayerWindow(user, GuiWindowType.Introductions));
        }

        private void ForgetKnownName()
        {
            _builder.Create("forgetname")
                .Description("Removes the private label only you can see for a targeted player character's current identity.")
                .Permissions(AuthorizationLevel.All)
                .RequiresTarget(ObjectType.Creature)
                .Action((user, target, location, args) =>
                {
                    if (!GetIsObjectValid(target) || !GetIsPC(target) || GetIsDM(target) || GetIsDMPossessed(target))
                    {
                        SendMessageToPC(user, ColorToken.Red("You may only forget names for player characters."));
                        return;
                    }

                    if (target == user)
                    {
                        SendMessageToPC(user, ColorToken.Red("You cannot forget your own name."));
                        return;
                    }

                    var previousName = PlayerName.TryGetKnownName(user, target, out var knownName)
                        ? knownName
                        : string.Empty;
                    var identityKey = Disguise.GetIdentityKey(target);
                    PlayerName.ForgetKnownName(user, target);
                    Log.WriteStructured(
                        LogGroup.PrivateNames,
                        "Player identity name change: Action={Action} ObserverPlayerId={ObserverPlayerId} ObserverName={ObserverName} TargetPlayerId={TargetPlayerId} TargetName={TargetName} IdentityKey={IdentityKey} PreviousName={PreviousName} Name={Name}",
                        "name-forget",
                        GetObjectUUID(user),
                        PlayerName.GetAuditName(user),
                        GetObjectUUID(target),
                        PlayerName.GetAuditName(target),
                        identityKey,
                        previousName,
                        string.Empty);
                    SendMessageToPC(user, ColorToken.Green("Private label removed. This changes only what you see."));
                });
        }

        private void OrderCompanion()
        {
            _builder.Create("ordercompanion", "order", "oc")
                .Description("Orders your active companion to move to perform an interaction with a target. Use this command on your henchman to cancel all actions.")
                .Permissions(AuthorizationLevel.All)
                .RequiresTarget()
                .Action((user, target, _, _) =>
                {
                    var associate = GetHenchman(user);
                    if (target == associate)
                    {
                        CompanionControl.CancelExplicitOrder(associate);
                        AssignCommand(associate, () =>
                        {
                            ClearAllActions();
                        });
                    }
                    else if (GetIsEnemy(target, user) || GetObjectType(target) == ObjectType.Placeable)
                    {
                        CompanionControl.BeginExplicitOrder(associate);
                        AssignCommand(associate, () =>
                        {
                            ClearAllActions();
                            ActionAttack(target);
                        });
                    }
                    else if (GetObjectType(target) == ObjectType.Door && !GetLocked(target))
                    {
                        CompanionControl.BeginExplicitOrder(associate);
                        AssignCommand(associate, () =>
                        {
                            ClearAllActions();
                            ActionOpenDoor(target);
                        });
                    }
                });
        }
        private void ChangeDescription()
        {
            _builder.Create("description", "desc")
                .Description("Brings up a window to change the description of a target.")
                .Permissions(AuthorizationLevel.All)
                .RequiresTarget()
                .Action((user, target, _, _) =>
                {
                    var isDM = GetIsDM(user) || GetIsDMPossessed(user);

                    if (!isDM || GetIsObjectValid(target) == false)
                    {
                        if (!GetIsObjectValid(target) || GetItemPossessor(target) != user || GetObjectType(target) != ObjectType.Item)
                        {
                            SendMessageToPC(user, "You can only change descriptions of items in your inventory with this command.");
                            return;
                        }
                    }

                    var payload = new TargetDescriptionPayload(target);
                    Gui.TogglePlayerWindow(user, GuiWindowType.TargetDescription, payload);
                });
        }

        private void Overflow()
        {
            _builder.Create("overflow")
                .Description("Moves items that did not fit in your inventory during a character update back into your inventory.")
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) =>
                {
                    if (!GetIsPC(user) || GetIsDM(user) || GetIsDMPossessed(user))
                        return "Only player characters can claim overflow items.";

                    return string.Empty;
                })
                .Action((user, target, location, args) =>
                {
                    OverflowStorage.Claim(user);
                });
        }

        private void ResetWindows()
        {
            _builder.Create("resetwindows")
                .Description("Resets all window positions and sizes to their default values.")
                .Permissions(AuthorizationLevel.All)
                .Action((user, target, location, args) =>
                {
                    // A DM possessing a creature types as the creature, but their windows are cached under the DM avatar
                    // and can be shown on the creature, the avatar, or a creature they possessed earlier.
                    var owner = DMPresence.GetDM(user);

                    // Close all open windows for the player
                    foreach (GuiWindowType type in Enum.GetValues(typeof(GuiWindowType)))
                    {
                        // The DM toolbar stands in for the hidden native taskbar and has a fixed position, so it stays as it is.
                        if (type == GuiWindowType.Invalid || type == GuiWindowType.DMToolbar) continue;
                        foreach (var uiTarget in DMPresence.GetShownOn(user, type))
                        {
                            if (Gui.IsWindowOpen(uiTarget, type))
                            {
                                Gui.TogglePlayerWindow(owner, type, uiTarget: uiTarget);
                            }
                        }
                    }

                    var playerId = GetObjectUUID(owner);
                    var dbPlayer = DB.Get<Player>(playerId);

                    if (dbPlayer != null)
                    {
                        // Clear all stored window geometries
                        dbPlayer.WindowGeometries.Clear();

                        // Save the player data
                        DB.Set(dbPlayer);
                    }

                    // Update all player window instances with default geometries
                    // This ensures that when windows are reopened, they use default positions
                    foreach (GuiWindowType type in Enum.GetValues(typeof(GuiWindowType)))
                    {
                        // The DM toolbar stands in for the hidden native taskbar and has a fixed position, so it stays as it is.
                        if (type == GuiWindowType.Invalid || type == GuiWindowType.DMToolbar) continue;

                        try
                        {
                            var playerWindow = Gui.GetPlayerWindow(owner, type);
                            var template = Gui.GetWindowTemplate(type);
                            playerWindow.ViewModel.ResetGeometry(template.InitialGeometry);
                        }
                        catch
                        {
                            // Window might not exist for this player, skip it
                            continue;
                        }
                    }

                    // Extra hotbars are part of the HUD, so the ones the player turned on come back at their default spots.
                    ExtraHotbars.ApplyVisibility(owner);

                    SendMessageToPC(user, ColorToken.Green("All window positions and sizes have been reset to their default values."));
                });
        }
    }
}
