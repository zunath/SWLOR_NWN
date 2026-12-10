using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// Chat commands: the logic and state that used to be static in <c>ChatCommand</c>, moved here unchanged.
    /// The event handlers run on the container's instance; static callers reach it through <c>GameServices.ChatCommand</c>.
    /// </summary>
    public class ChatCommandService : IChatCommandService
    {
        private readonly IAuthorizationService _authorization;
        private readonly ITargetingService _targeting;

        public ChatCommandService(IAuthorizationService authorization, ITargetingService targeting)
        {
            _authorization = authorization;
            _targeting = targeting;
        }

        private readonly Dictionary<string, ChatCommandDetail> _chatCommands = new();
        private readonly Dictionary<string, ChatCommandDetail> _emoteCommands = new();
        public string HelpTextPlayer { get; private set; }
        public string HelpTextEmote { get; private set; }
        public string HelpTextDM { get; private set; }
        public string HelpTextAdmin { get; private set; }

        public GuiBindingList<string> EmoteNames { get; } = new();
        public GuiBindingList<string> EmoteDescriptions { get; } = new();
        public List<Animation> EmoteAnimations { get; } = new();
        public GuiBindingList<bool> EmoteIsLooping { get; } = new();

        private const string InvalidChatCommandMessage = "Invalid chat command. Use '/help' to get a list of available commands.";

        // The settings used to be read when the static class first ran; reading them where they are used keeps the
        // constructor free of work.
        private static ApplicationSettings AppSettings => ApplicationSettings.Get();

        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void OnModuleLoad()
        {
            LoadChatCommands();
            BuildHelpText();
            BuildEmoteUILists();
        }

        [NWNEventHandler(ScriptName.OnNWNXChat)]
        public void HandleChatMessage()
        {
            var sender = OBJECT_SELF;
            var originalMessage = ChatPlugin.GetMessage().Trim();

            if (!CanHandleChat(sender, originalMessage))
            {
                return;
            }

            ChatPlugin.SkipMessage();
            RunCommand(sender, originalMessage);
        }

        public void RunCommand(uint sender, string originalMessage)
        {
            originalMessage = originalMessage.Trim();
            if (!CanHandleChat(sender, originalMessage))
            {
                SendMessageToPC(sender, ColorToken.Red("Invalid chat command. Use '/help' to get a list of available commands."));
                return;
            }

            var split = originalMessage.Split(' ').ToList();

            // Commands with no arguments won't be split, so if we didn't split anything then add the command to the split list manually.
            if (split.Count <= 0)
                split.Add(originalMessage);

            split[0] = split[0].ToLower();
            var command = split[0].Substring(1, split[0].Length - 1);
            split.RemoveAt(0);

            if (!_chatCommands.ContainsKey(command))
            {
                SendMessageToPC(sender, ColorToken.Red("Invalid chat command. Use '/help' to get a list of available commands."));
                return;
            }

            var chatCommand = _chatCommands[command];

            var args = string.Join(" ", split);

            if (!chatCommand.RequiresTarget)
            {
                ProcessChatCommand(command, sender, OBJECT_INVALID, null, args);
            }
            else
            {
                var error = chatCommand.ValidateArguments?.Invoke(sender, split.ToArray());
                if (!string.IsNullOrWhiteSpace(error))
                {
                    SendMessageToPC(sender, error);
                    return;
                }


                var authorization = _authorization.GetAuthorizationLevel(sender);

                if (CanUseCommand(chatCommand, authorization))
                {
                    _targeting.EnterTargetingMode(sender, chatCommand.ValidTargetTypes, "Please click on a target for this chat command.",
                    target =>
                    {
                        // Clicking a bare ground tile still returns a "valid" target of the area itself
                        // (rather than OBJECT_INVALID), so that case must be treated as a location target.
                        var location = GetIsObjectValid(target) && target != GetArea(sender)
                            ? GetLocation(target)
                            : Location(GetArea(sender), GetTargetingModeSelectedPosition(), 0.0f);
                        ProcessChatCommand(command, sender, target, location, args);
                    },
                    chatCommand.AllowsLocationTarget);
                }
                else
                {
                    SendMessageToPC(sender, ColorToken.Red(InvalidChatCommandMessage));
                }
            }

        }

        public List<(string Name, string Description)> GetAvailableCommands(uint sender)
        {
            var authorization = _authorization.GetAuthorizationLevel(sender);
            return _chatCommands
                .Where(command => CanUseCommand(command.Value, authorization))
                .OrderBy(command => command.Key)
                .Select(command => (command.Key, command.Value.Description))
                .ToList();
        }

        private static bool CanUseCommand(ChatCommandDetail command, AuthorizationLevel authorization)
        {
            return AppSettings.ServerEnvironment == ServerEnvironmentType.Test && command.AvailableToAllOnTestEnvironment ||
                   command.Authorization.HasFlag(authorization);
        }

        /// <summary>
        /// Parse the message and ensure it starts with a slash.
        /// Sender must be a player or DM.
        /// </summary>
        /// <param name="sender">The sender of the message.</param>
        /// <param name="message">The message sent.</param>
        /// <returns>true if this is a chat command, false otherwise</returns>
        private static bool CanHandleChat(uint sender, string message)
        {
            var validTarget = GetIsPC(sender) || GetIsDM(sender) || GetIsDMPossessed(sender);
            var validMessage = message.Length >= 2 && message[0] == '/' && message[1] != '/';
            return validTarget && validMessage;
        }

        /// <summary>
        /// Processes and runs the specific chat command entered by the user.
        /// </summary>
        /// <param name="commandName">Name of the command</param>
        /// <param name="sender">The sender object</param>
        /// <param name="target">The target of the command. OBJECT_INVALID if no target is necessary.</param>
        /// <param name="targetLocation">The target location of the command. null if no target is necessary.</param>
        /// <param name="args">User-entered arguments</param>
        private void ProcessChatCommand(string commandName, uint sender, uint target, Location targetLocation, string args)
        {
            var command = _chatCommands[commandName];
            if (targetLocation == null)
            {
                targetLocation = CreateEmptyLocation();
            }

            var authorization = _authorization.GetAuthorizationLevel(sender);

            if (CanUseCommand(command, authorization))
            {
                var argsArr = string.IsNullOrWhiteSpace(args) ? new string[0] : args.Split(' ').ToArray();
                var error = command.ValidateArguments?.Invoke(sender, argsArr);

                if (!string.IsNullOrWhiteSpace(error))
                {
                    SendMessageToPC(sender, error);
                }
                else
                {
                    if (ChatCommandAudit.IsAudited(command))
                    {
                        ChatCommandAudit.Write(commandName, argsArr, authorization, sender, target, targetLocation);
                    }

                    command.DoAction?.Invoke(sender, target, targetLocation, argsArr);
                }
            }
            else
            {
                SendMessageToPC(sender, ColorToken.Red(InvalidChatCommandMessage));
            }
        }

        /// <summary>
        /// The location a command without a target receives. <c>protected virtual</c> so a unit test can hand out one whose
        /// finalizer does not call the engine; the implementation here is the original <c>new Location(IntPtr.Zero)</c>.
        /// </summary>
        protected virtual Location CreateEmptyLocation()
        {
            return new Location(IntPtr.Zero);
        }

        /// <summary>
        /// Builds all chat commands and puts them into cache.
        /// </summary>
        private void LoadChatCommands()
        {
            var types = GameAssemblies.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(IChatCommandListDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);

            foreach (var type in types)
            {
                var instance = (IChatCommandListDefinition) Activator.CreateInstance(type);
                var commands = instance.BuildChatCommands();

                foreach (var (key, value) in commands)
                {
                    _chatCommands[key] = value;

                    if (value.IsEmote)
                    {
                        _emoteCommands[key] = value;
                    }
                }
            }

            Console.WriteLine($"Loaded {_chatCommands.Count} chat commands.");
        }

        /// <summary>
        /// Builds text used by the /help command for each authorization level.
        /// This must be called after LoadChatCommands or there will be nothing to process.
        /// </summary>
        private void BuildHelpText()
        {
            var orderedCommands = _chatCommands.OrderBy(o => o.Key);

            foreach (var command in orderedCommands)
            {
                var text = command.Key;
                var definition = command.Value;

                if (definition.Authorization.HasFlag(AuthorizationLevel.Player))
                {
                    if (definition.IsEmote)
                    {
                        HelpTextEmote += ColorToken.Green("/" + text) + ColorToken.White(": " + definition.Description) + "\n";
                    }
                    else
                    {
                        HelpTextPlayer += ColorToken.Green("/" + text) + ColorToken.White(": " + definition.Description) + "\n";
                    }
                }

                if (definition.Authorization.HasFlag(AuthorizationLevel.DM))
                {
                    if(!definition.IsEmote)
                        HelpTextDM += ColorToken.Green("/" + text) + ColorToken.White(": " + definition.Description) + "\n";
                }

                if (definition.Authorization.HasFlag(AuthorizationLevel.Admin))
                {
                    if (!definition.IsEmote)
                        HelpTextAdmin += ColorToken.Green("/" + text) + ColorToken.White(": " + definition.Description) + "\n";
                }
            }
        }

        private void BuildEmoteUILists()
        {
            foreach (var (text, command) in _emoteCommands)
            {
                EmoteNames.Add(text);
                EmoteDescriptions.Add(command.Description);
                EmoteAnimations.Add(command.EmoteAnimation);
                EmoteIsLooping.Add(command.IsEmoteLooping);
            }
        }

    }
}
