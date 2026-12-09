using System.Text.Json;
using System.Text.RegularExpressions;

namespace SWLOR.ContentInjection;

/// <summary>
/// The names content reaches services by (MaintainabilityRefactorContentInjection.md, "The master sync"): every service and further
/// class of <c>SWLOR.Architecture.Tests/ConvertedServices.json</c> (<c>Stat</c> is <c>IStatService</c> in <c>Domain.Character</c>),
/// every other <c>GameServices</c> member typed as an interface, every content singleton <c>Composition/ContentRegistrations.cs</c>
/// registers, and <c>Content</c>.
/// </summary>
internal sealed class NameTable
{
    public const string ConvertedServicesPath = "SWLOR.Architecture.Tests/ConvertedServices.json";
    public const string RegistrationsPath = "SWLOR.Game.Server/Composition/ContentRegistrations.cs";

    private const string ServerFolder = "SWLOR.Game.Server";

    private static readonly Regex Registration = new(@"services\.AddSingleton<(?<type>[A-Za-z_][A-Za-z0-9_.]*)>\(\);", RegexOptions.Compiled);

    private static readonly Regex Accessor = new(@"public static (?<type>I[A-Z][A-Za-z0-9_]*) (?<name>[A-Za-z_][A-Za-z0-9_]*) => FacadeAccessor\.Resolve<\k<type>>\(\);", RegexOptions.Compiled);

    private static readonly Regex Namespace = new(@"^\s*namespace\s+(?<name>[A-Za-z_][A-Za-z0-9_.]*)", RegexOptions.Compiled | RegexOptions.Multiline);

    private readonly Dictionary<string, ServiceName> _names = new(StringComparer.Ordinal);

    private NameTable()
    {
    }

    /// <summary>Every name, by the text that names it.</summary>
    public IReadOnlyDictionary<string, ServiceName> Names => _names;

    /// <summary>The full names of the content singletons <c>ContentRegistrations.cs</c> registers.</summary>
    public IReadOnlySet<string> RegisteredSingletons { get; private set; } = new HashSet<string>(StringComparer.Ordinal);

    public bool TryGet(string name, out ServiceName service) => _names.TryGetValue(name, out service!);

    /// <summary>Reads the names of the tree under <paramref name="root"/>.</summary>
    public static NameTable Load(string root)
    {
        var table = new NameTable();
        var services = Path.Combine(root, ConvertedServicesPath);
        if (!File.Exists(services))
            throw new ContentInjectionException($"This tree has no {ConvertedServicesPath}: the tool maps a service name to its interface from it.");

        using (var document = JsonDocument.Parse(File.ReadAllText(services)))
        {
            foreach (var entry in document.RootElement.GetProperty("services").EnumerateArray())
            {
                var name = entry.GetProperty("name").GetString()!;
                var domain = entry.GetProperty("domain").GetString()!;
                var space = "SWLOR.Game.Server.Domain." + domain;
                table.Add(new ServiceName(name, "I" + name + "Service", space));
                if (!entry.TryGetProperty("extras", out var extras))
                    continue;

                foreach (var extra in extras.EnumerateArray())
                {
                    var extraName = extra.TryGetProperty("class", out var type) ? type.GetString() : extra.GetProperty("part").GetString();
                    table.Add(new ServiceName(extraName!, "I" + extraName + "Service", space));
                }
            }
        }

        AddAccessorInterfaces(table, root);
        table.Add(ServiceName.Content);
        var registered = new HashSet<string>(StringComparer.Ordinal);
        var registrations = Path.Combine(root, RegistrationsPath);
        if (File.Exists(registrations))
        {
            foreach (Match match in Registration.Matches(SourceFile.Read(registrations).Text))
            {
                var full = match.Groups["type"].Value;
                registered.Add(full);
                table.AddSingleton(full);
            }
        }

        table.RegisteredSingletons = registered;
        return table;
    }

    /// <summary>A table of the given names, for the tests.</summary>
    public static NameTable Of(IEnumerable<ServiceName> names)
    {
        var table = new NameTable();
        foreach (var name in names)
            table.Add(name);
        table.Add(ServiceName.Content);
        return table;
    }

    /// <summary>Adds a content singleton by its full name: injected under its class name, typed as the class.</summary>
    public void AddSingleton(string fullName)
    {
        var dot = fullName.LastIndexOf('.');
        var name = dot < 0 ? fullName : fullName[(dot + 1)..];
        var space = dot < 0 ? string.Empty : fullName[..dot];
        _names[name] = new ServiceName(name, name, space, IsSingleton: true);
    }

    /// <summary>
    /// The <c>GameServices</c> members typed as an interface <c>ConvertedServices.json</c> cannot name (it names <c>I&lt;Name&gt;Service</c>
    /// only), such as <c>AbilityImpactState</c> (<c>IAbilityImpactState</c>): content reaches them like any service. The interface's
    /// namespace comes from its file, which is named like it (one type per file); a member whose file is not found is left out.
    /// </summary>
    private static void AddAccessorInterfaces(NameTable table, string root)
    {
        var server = Path.Combine(root, ServerFolder);
        var composition = Path.Combine(server, "Composition");
        if (!Directory.Exists(composition))
            return;

        var accessors = new List<(string Name, string Type)>();
        foreach (var path in Directory.EnumerateFiles(composition, "GameServices*.cs").OrderBy(path => path, StringComparer.Ordinal))
        {
            foreach (Match match in Accessor.Matches(SourceFile.Read(path).Text))
            {
                if (!table._names.ContainsKey(match.Groups["name"].Value))
                    accessors.Add((match.Groups["name"].Value, match.Groups["type"].Value));
            }
        }

        if (accessors.Count == 0)
            return;

        var wanted = accessors.Select(accessor => accessor.Type + ".cs").ToHashSet(StringComparer.Ordinal);
        var declarations = SourceTree.Files(server).Where(path => wanted.Contains(Path.GetFileName(path)))
            .GroupBy(path => Path.GetFileNameWithoutExtension(path), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        foreach (var (name, type) in accessors)
        {
            if (!declarations.TryGetValue(type, out var declaring))
                continue;

            var text = SourceFile.Read(declaring).Text;
            var space = Namespace.Match(text);
            if (space.Success && Regex.IsMatch(text, @"\binterface\s+" + Regex.Escape(type) + @"\b"))
                table.Add(new ServiceName(name, type, space.Groups["name"].Value));
        }
    }

    private void Add(ServiceName name) => _names.TryAdd(name.Name, name);
}
