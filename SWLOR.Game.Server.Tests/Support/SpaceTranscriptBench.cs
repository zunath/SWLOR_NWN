#nullable enable
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The bench of the space call-order transcripts: the server's real container with a recording stand-in for each engine service
/// <c>SpaceService</c> takes (<see cref="Neighbours"/>), an in-memory database whose reads and writes are recorded, the engine fake
/// and the four NWNX plugin fakes the space code calls, and the shared <c>Random</c> replaced by a seeded generator that records every
/// draw. A transcript is the one ordered list of what the code under test did: every engine and plugin call (reads included), every
/// database call and every call into a neighbour, with object ids read as the names the scenario gave them.
/// </summary>
/// <remarks>
/// <para>The space code itself is real and comes from the container, so the pull requests that split <c>SpaceService</c> into parts
/// run the same scenarios through the parts and must write the same text: the tests call the space services by their interfaces.</para>
/// <para>Determinism: the space code reads <c>DateTime.UtcNow</c>, so a time is written as <c>&lt;time&gt;</c> and a recast as its
/// length; <c>Random</c> is seeded; the neighbours answer from what the scenario scripts. <c>DelayCommand</c> and
/// <c>AssignCommand</c> are written and not run. A string is written as ASCII (a color token's bytes as their codes).</para>
/// </remarks>
public sealed class SpaceTranscriptBench : IDisposable
{
    /// <summary>The seed every space transcript starts its random generator with.</summary>
    public const int Seed = 20261206;

    public const uint Pilot = 101;
    public const uint Wingmate = 102;
    public const uint Crewmate = 103;
    public const uint Raider = 111;
    public const uint Bystander = 112;
    public const uint Asteroid = 121;
    public const uint PilotClone = 131;
    public const uint ShipClone = 132;
    public const uint Computer = 141;
    public const uint Interior = 201;
    public const uint SpaceArea = 202;
    private const uint ObjectInvalid = 0x7F000000;

    /// <summary>The engine services <c>SpaceService</c> takes besides the database, each replaced by a recording stand-in.</summary>
    public static readonly Type[] Neighbours =
    {
        typeof(IAbilityAuraService), typeof(IAbilityCooldownVisualService), typeof(ICombatLeash), typeof(IAreaService),
        typeof(IEnmityService), typeof(IEnmityChangeService), typeof(IGuiService), typeof(IMessagingService), typeof(IPerkService),
        typeof(IPlanetService), typeof(IPlayerNameService), typeof(IPropertyService), typeof(IRaceService), typeof(IRecastService),
        typeof(ICreatureStatService), typeof(IStatService), typeof(IStatusEffectService), typeof(ITintMapService)
    };

    private readonly List<IDisposable> _scopes = new();
    private readonly Dictionary<Type, TranscriptLeaf> _leaves = new();
    private readonly Dictionary<uint, string> _names = new()
    {
        [Pilot] = "Pilot", [Wingmate] = "Wingmate", [Crewmate] = "Crewmate", [Raider] = "Raider", [Bystander] = "Bystander",
        [Asteroid] = "Asteroid", [PilotClone] = "PilotClone", [ShipClone] = "ShipClone", [Computer] = "Computer",
        [Interior] = "Interior", [SpaceArea] = "SpaceArea", [ObjectInvalid] = "Invalid"
    };

    public SpaceTranscriptBench()
    {
        FacadeContainer? facades = null;
        try
        {
            Lines = new List<string>();
            Engine = new FakeNWScript();
            Locals = new LocalVariables(Engine);
            Engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is not (0 or ObjectInvalid));
            Engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! is Pilot or Wingmate or Crewmate);
            Engine.SetReturnHandler("GetObjectUUID", args => "uuid-" + Name((uint)args[0]!));
            Engine.SetReturnHandler("GetName", args => Name((uint)args[0]!));
            Engine.SetReturnHandler("GetObjectType", args => (uint)args[0]! switch
            {
                Asteroid => ObjectType.Placeable,
                Pilot or Wingmate or Crewmate or Raider or Bystander or PilotClone or ShipClone => ObjectType.Creature,
                _ => (ObjectType)0
            });
            Engine.SetReturnHandler("GetIsEnemy", args => AreEnemies((uint)args[0]!, (uint)args[1]!));
            Engine.SetReturnHandler("GetArea", args => AreaOf.TryGetValue((uint)args[0]!, out var area) ? area : Interior);
            Engine.SetReturnHandler("GetLocation", args => EngineStructures.Create<Location>((nint)(uint)args[0]!));
            Engine.SetReturn("GetDistanceBetween", 5f);

            Db = new InMemoryDBService();
            _scopes.Add(RecordingRandom.Install(Seed, Lines, Name));
            _scopes.Add(NWScriptRuntime.Override(Recorder.Wrap<INWScript>(Engine, "Engine", this)));
            PlayerFake = new FakePlayerPlugin();
            _scopes.Add(PlayerPluginRuntime.Override(Recorder.Wrap<IPlayerPlugin>(PlayerFake, "PlayerPlugin", this)));
            CreatureFake = new FakeCreaturePlugin();
            _scopes.Add(CreaturePluginRuntime.Override(Recorder.Wrap<ICreaturePlugin>(CreatureFake, "CreaturePlugin", this)));
            ObjectFake = new FakeObjectPlugin();
            _scopes.Add(ObjectPluginRuntime.Override(Recorder.Wrap<IObjectPlugin>(ObjectFake, "ObjectPlugin", this)));
            EventsFake = new FakeEventsPlugin();
            _scopes.Add(EventsPluginRuntime.Override(Recorder.Wrap<IEventsPlugin>(EventsFake, "EventsPlugin", this)));

            facades = new FacadeContainer(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<IDBService>(Recorder.Wrap<IDBService>(Db, "DB", this)));
                foreach (var type in Neighbours)
                    services.Replace(ServiceDescriptor.Singleton(type, CreateLeaf(type)));
            });
            Facades = facades;
            _scopes.Add(facades.Install());
        }
        catch
        {
            for (var index = _scopes.Count - 1; index >= 0; index--)
                _scopes[index].Dispose();
            _scopes.Clear();
            facades?.Dispose();
            throw;
        }
    }

    /// <summary>The ordered transcript of what has run since the last <see cref="Clear"/>.</summary>
    public List<string> Lines { get; }

    public FakeNWScript Engine { get; }

    /// <summary>The local variables of the engine fake; a scenario sets one on the fake directly, so the setting is not written.</summary>
    public LocalVariables Locals { get; }

    public FakePlayerPlugin PlayerFake { get; }

    public FakeCreaturePlugin CreatureFake { get; }

    public FakeObjectPlugin ObjectFake { get; }

    public FakeEventsPlugin EventsFake { get; }

    /// <summary>The database, in memory; a scenario stores its entities with <see cref="InMemoryDBService.With"/>, which is not written.</summary>
    public InMemoryDBService Db { get; }

    /// <summary>The container with the database and the neighbours replaced.</summary>
    public FacadeContainer Facades { get; }

    /// <summary>The area <c>GetArea</c> answers for an object; an object not listed is in the ship interior.</summary>
    public Dictionary<uint, uint> AreaOf { get; } = new();

    public T Get<T>()
        where T : class => Facades.Get<T>();

    /// <summary>The recording stand-in that replaced a neighbour, to script its answers.</summary>
    public TranscriptLeaf Leaf<T>()
        where T : class => _leaves[typeof(T)];

    /// <summary>The ship modules of the catalog, by item tag (the stay-part's table, which every part reads through it).</summary>
    public Dictionary<string, ShipModuleDetail> ShipModules => StayField<Dictionary<string, ShipModuleDetail>>("_shipModules");

    /// <summary>The ships of the catalog, by item tag.</summary>
    public Dictionary<string, ShipDetail> Ships => StayField<Dictionary<string, ShipDetail>>("_shipTypes");

    /// <summary>The status of each NPC ship, by creature.</summary>
    public Dictionary<uint, ShipStatus> NpcShips => StayField<Dictionary<uint, ShipStatus>>("_shipNPCs");

    /// <summary>The ship clone left in space for each player ship, by ship id.</summary>
    public Dictionary<string, uint> ShipClones => StayField<Dictionary<string, uint>>("_shipClones");

    /// <summary>The players in space mode.</summary>
    public HashSet<uint> PlayersInSpace => StayField<HashSet<uint>>("_playersInSpace");

    public string Name(uint id) => _names.TryGetValue(id, out var name) ? name : id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Forgets what has been written so far: the scenario's setup is not part of its transcript.</summary>
    public void Clear() => Lines.Clear();

    /// <summary>Writes a free line to the transcript (a step heading, what the scenario found after the call).</summary>
    public void Note(string text) => Lines.Add("-- " + text);

    /// <summary>Writes a call argument as stable text.</summary>
    public string Format(object? argument) => argument switch
    {
        uint id when _names.TryGetValue(id, out var name) => name,
        string text => Printable(text),
        DateTime => "<time>",
        EntityBase entity => entity.GetType().Name + " " + entity.Id,
        EngineStructureBase structure => structure.GetType().Name + "#" + structure.Handle.ToString(CultureInfo.InvariantCulture),
        not null when IsQuery(argument.GetType()) => QueryText(argument),
        _ => TranscriptFormat.Plain(argument)
    };

    /// <summary>
    /// Writes the arguments of one call as stable text: the first time among them is <c>&lt;time&gt;</c> and each later one is its
    /// distance from the first, so a recast's start and end read as its length.
    /// </summary>
    public string FormatArguments(IReadOnlyList<object?> arguments)
    {
        DateTime? first = null;
        var parts = new List<string>(arguments.Count);
        foreach (var argument in arguments)
        {
            if (argument is not DateTime time)
            {
                parts.Add(Format(argument));
                continue;
            }

            if (first == null)
            {
                first = time;
                parts.Add("<time>");
                continue;
            }

            var seconds = (time - first.Value).TotalSeconds;
            parts.Add("<time>" + (seconds < 0 ? "-" : "+") + Math.Abs(seconds).ToString("0.###", CultureInfo.InvariantCulture) + "s");
        }

        return string.Join(", ", parts);
    }

    public void Dispose()
    {
        for (var index = _scopes.Count - 1; index >= 0; index--)
            _scopes[index].Dispose();
        _scopes.Clear();
        Facades.Dispose();
    }

    // The raider is hostile to both players; the players are not hostile to each other.
    private static bool AreEnemies(uint creature, uint other) =>
        creature == Raider && other is Pilot or Wingmate || other == Raider && creature is Pilot or Wingmate;

    private T StayField<T>(string name) =>
        (T)typeof(SpaceService).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Get<ISpaceService>())!;

    // A string is written as it is, except a character outside printable ASCII (the color bytes of a color token), which is written
    // as its code, so the transcript stays plain ASCII text.
    private static string Printable(string text)
    {
        if (text.All(character => character is >= ' ' and <= '~'))
            return text;

        var builder = new StringBuilder(text.Length + 16);
        foreach (var character in text)
        {
            if (character is >= ' ' and <= '~')
                builder.Append(character);
            else
                builder.Append("\\u").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static bool IsQuery(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DBQuery<>);

    private static string QueryText(object query)
    {
        var built = query.GetType().GetMethod(nameof(DBQuery<Player>.BuildQuery))!.Invoke(query, new object[] { false })!;
        var member = (MemberInfo?)built.GetType().GetField("QueryString") ?? built.GetType().GetProperty("QueryString")!;
        return member is FieldInfo field ? (string)field.GetValue(built)! : (string)((PropertyInfo)member).GetValue(built)!;
    }

    private TranscriptLeaf CreateLeaf(Type contract)
    {
        var proxy = typeof(DispatchProxy).GetMethods().Single(method => method.Name == "Create" && method.IsGenericMethodDefinition)
            .MakeGenericMethod(contract, typeof(TranscriptLeaf)).Invoke(null, null)!;
        var leaf = (TranscriptLeaf)proxy;
        var name = contract.Name;
        leaf.Label = (name.StartsWith('I') ? name[1..] : name).Replace("Service", string.Empty);
        leaf.Lines = Lines;
        leaf.Format = Format;
        leaf.Describe = (label, member, arguments) => $"{label}.{member}({FormatArguments(arguments)})";
        _leaves[contract] = leaf;
        return leaf;
    }

    /// <summary>A proxy in front of an engine fake or the database: it writes every call to the bench's transcript, then forwards it.</summary>
    public class Recorder : DispatchProxy
    {
        public object Target { get; set; } = null!;

        public string Label { get; set; } = string.Empty;

        public SpaceTranscriptBench Bench { get; set; } = null!;

        public static T Wrap<T>(T target, string label, SpaceTranscriptBench bench)
            where T : class
        {
            var proxy = Create<T, Recorder>();
            var recorder = (Recorder)(object)proxy;
            recorder.Target = target;
            recorder.Label = label;
            recorder.Bench = bench;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var arguments = args ?? Array.Empty<object?>();
            var member = targetMethod!.Name.StartsWith("get_", StringComparison.Ordinal) ? targetMethod.Name[4..] : targetMethod.Name;
            if (targetMethod.IsGenericMethod)
                member += "<" + string.Join(",", targetMethod.GetGenericArguments().Select(type => type.Name)) + ">";
            Bench.Lines.Add($"{Label}.{member}({Bench.FormatArguments(arguments)})");
            try
            {
                return targetMethod.Invoke(Target, arguments);
            }
            catch (TargetInvocationException exception)
            {
                ExceptionDispatchInfo.Capture(exception.InnerException!).Throw();
                throw;
            }
        }
    }
}
