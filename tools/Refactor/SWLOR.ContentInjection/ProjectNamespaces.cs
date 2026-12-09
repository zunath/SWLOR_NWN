using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Restore = (System.Collections.Generic.Dictionary<string, System.Collections.Generic.HashSet<string>>? Packages,
    System.Collections.Generic.IReadOnlyList<string> Projects, System.Collections.Generic.IReadOnlyList<string> Frameworks);

namespace SWLOR.ContentInjection;

/// <summary>
/// The types the namespaces a project's files see hold, each as its metadata name with its arity (<c>List`1</c>): the public top-level
/// types of the shared framework the tool runs on, of every package the project's restore lists (<c>obj/project.assets.json</c>), and
/// the top-level types of every C# file of the tree. With the namespaces every file of the project imports (its global usings, in
/// files or build files, and the SDK's implicit usings), it tells whether a simple name may bind a type a namespace brings in. A
/// project that may get types from anything else knows no namespace; types a source generator writes are not read.
/// </summary>
internal sealed class ProjectNamespaces
{
    /// <summary>The namespaces <c>Microsoft.NET.Sdk</c> imports in every file of a project with implicit usings on.</summary>
    private static readonly string[] SdkImplicitUsings =
        { "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks" };

    /// <summary>A namespace no catalog holds: a project whose implicit usings the tool does not know imports it, so nothing is known there.</summary>
    private const string UnknownUsing = "?";

    private static readonly ConditionalWeakTable<SyntaxTree, ProjectNamespaces> ByTree = new();

    private static readonly Lazy<Dictionary<string, HashSet<string>>> Framework = new(() =>
    {
        var types = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "*.dll"))
            AddAssembly(types, path);
        return types;
    });

    private const string Sdk = "Microsoft.NET.Sdk";

    private readonly Lazy<Dictionary<string, HashSet<string>>?> _packages;
    private readonly Lazy<Dictionary<string, HashSet<string>>> _sources;
    private readonly Lazy<bool> _complete;

    /// <param name="projectFile">The project file.</param>
    /// <param name="root">The root of the tree.</param>
    /// <param name="buildFiles">The build files of a project: it and the <c>Directory.Build.props</c> and <c>Directory.Build.targets</c> it imports.</param>
    /// <param name="globalUsings">The namespaces its files and build files import globally.</param>
    /// <param name="sources">The top-level types of every C# file of the tree, by namespace.</param>
    public ProjectNamespaces(string projectFile, string root, Func<string, IReadOnlyList<string>> buildFiles, IReadOnlyList<string> globalUsings,
        Lazy<Dictionary<string, HashSet<string>>> sources)
    {
        var usings = globalUsings.ToList();
        var own = buildFiles(projectFile);

        // Implicit usings turned on in any build file (under any condition) count; another SDK (Web, Worker) imports more namespaces
        // than the tool lists.
        if (own.Any(file => Regex.IsMatch(File.ReadAllText(file), @"<ImplicitUsings>\s*(enable|true)\s*</ImplicitUsings>", RegexOptions.IgnoreCase)))
        {
            if (Sdks(projectFile).All(sdk => sdk == Sdk))
                usings.AddRange(SdkImplicitUsings);
            else
                usings.Add(UnknownUsing);
        }

        GlobalUsings = usings;
        var restore = new Lazy<Restore?>(() => ReadRestore(projectFile));
        _packages = new Lazy<Dictionary<string, HashSet<string>>?>(() => restore.Value?.Packages);
        _sources = sources;
        _complete = new Lazy<bool>(() =>
        {
            var tree = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            // The restore records the projects and shared frameworks the project takes as MSBuild evaluated them (a conditional reference
            // included or not); without one, the tool follows the project files and takes any package to be one it cannot read.
            IReadOnlyList<string> projects;
            if (restore.Value is { } read)
            {
                if (read.Packages == null || read.Frameworks.Any(framework => framework != "Microsoft.NETCore.App") ||
                    read.Projects.Any(project => !project.StartsWith(tree, StringComparison.OrdinalIgnoreCase) || !File.Exists(project)))
                {
                    return false;
                }

                projects = read.Projects.Prepend(Path.GetFullPath(projectFile)).ToList();
            }
            else
            {
                projects = Closure(projectFile);
                if (projects.SelectMany(buildFiles).Any(file => File.ReadAllText(file).Contains("<PackageReference", StringComparison.OrdinalIgnoreCase)))
                    return false;
            }

            return projects.SelectMany(buildFiles).Distinct(StringComparer.OrdinalIgnoreCase).All(file => ReadsEveryReference(file, tree, restore.Value != null));
        });
    }

    /// <summary>The namespaces every file of the project imports.</summary>
    public IReadOnlyList<string> GlobalUsings { get; }

    public static void Register(SyntaxTree tree, ProjectNamespaces project) => ByTree.AddOrUpdate(tree, project);

    /// <summary>The project of the file <paramref name="tree"/> is, or null for a tree no run registered.</summary>
    public static ProjectNamespaces? Of(SyntaxTree tree) => ByTree.TryGetValue(tree, out var project) ? project : null;

    /// <summary>
    /// True when the namespace <paramref name="space"/> holds a type of the metadata name <paramref name="metadataName"/> for a file of
    /// the project (<paramref name="project"/> null: a file no run registered, which sees the framework alone); false when the tool
    /// knows the namespace there and no type of it has the name; null when it does not know the namespace (one of a library it cannot
    /// read, or none at all), and for every namespace of a project that may get types from what the tool does not read (see
    /// <see cref="ReadsEveryReference"/>, and packages it cannot read), since any of them may add a type to any namespace. The global
    /// namespace (<paramref name="space"/> empty) is known wherever every catalog is.
    /// </summary>
    public static bool? Holds(ProjectNamespaces? project, string space, string metadataName)
    {
        var known = space.Length == 0;
        foreach (var catalog in new[] { Framework.Value, project?._packages.Value, project?._sources.Value })
        {
            if (catalog == null || !catalog.TryGetValue(space, out var names))
                continue;
            if (names.Contains(metadataName))
                return true;
            known = true;
        }

        return known && project?._complete.Value != false ? false : null;
    }

    /// <summary>The SDKs a project file names (<c>&lt;Project Sdk&gt;</c>, <c>&lt;Import Sdk&gt;</c>, <c>&lt;Sdk Name&gt;</c>).</summary>
    private static IEnumerable<string> Sdks(string projectFile)
    {
        var document = XDocument.Load(projectFile);
        return document.Descendants().Select(element => element.Attribute("Sdk")?.Value ?? (element.Name.LocalName == "Sdk" ? element.Attribute("Name")?.Value : null))
            .OfType<string>().SelectMany(sdks => sdks.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
    }

    /// <summary>
    /// True when the build file <paramref name="buildFile"/> gives its project no types the tool does not read: it names no SDK but
    /// <c>Microsoft.NET.Sdk</c> (another one, Web or Worker, brings in a shared framework), no direct or COM reference, and no C# file
    /// outside the tree <paramref name="tree"/> (or one whose path it cannot read, under any condition). Without a restore
    /// (<paramref name="restored"/> false), also no framework reference beyond <c>Microsoft.NETCore.App</c> and no project outside the
    /// tree; a restore records those as MSBuild evaluated them.
    /// </summary>
    private static bool ReadsEveryReference(string buildFile, string tree, bool restored)
    {
        XDocument document;
        try
        {
            document = XDocument.Load(buildFile);
        }
        catch (Exception exception) when (exception is System.Xml.XmlException or IOException)
        {
            return false;
        }

        foreach (var element in document.Descendants())
        {
            var kind = element.Name.LocalName;
            var include = element.Attribute("Include")?.Value;
            var sdk = element.Attribute("Sdk")?.Value ?? (kind == "Sdk" ? element.Attribute("Name")?.Value : null);
            if (sdk != null && sdk.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(name => name != Sdk))
                return false;
            if (include == null)
                continue;
            if (kind is "Reference" or "COMReference" or "COMFileReference" || !restored && kind == "FrameworkReference" && include.Trim() != "Microsoft.NETCore.App")
                return false;
            if ((kind == "Compile" || !restored && kind == "ProjectReference") &&
                include.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(path => !Inside(Path.GetDirectoryName(buildFile)!, path, tree)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when <paramref name="path"/>, written relative to <paramref name="folder"/>, is a path in the tree <paramref name="tree"/>.</summary>
    private static bool Inside(string folder, string path, string tree)
    {
        if (path.Contains("$(", StringComparison.Ordinal) || path.Contains("@(", StringComparison.Ordinal) || path.Contains("%(", StringComparison.Ordinal))
            return false;

        try
        {
            return Path.GetFullPath(Path.Combine(folder, path.Replace('\\', Path.DirectorySeparatorChar))).StartsWith(tree, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>The project file and every project it references, directly or through another, as far as the tree holds them.</summary>
    private static IReadOnlyList<string> Closure(string projectFile)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(projectFile));
        while (pending.Count > 0)
        {
            var project = pending.Pop();
            if (!seen.Add(project) || !File.Exists(project))
                continue;

            foreach (var reference in XDocument.Load(project).Descendants().Where(element => element.Name.LocalName == "ProjectReference")
                         .Select(element => element.Attribute("Include")?.Value).OfType<string>()
                         .SelectMany(include => include.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                         .Where(include => !include.Contains("$(", StringComparison.Ordinal)))
            {
                pending.Push(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, reference.Replace('\\', Path.DirectorySeparatorChar))));
            }
        }

        return seen.Where(File.Exists).ToList();
    }

    /// <summary>The top-level types <paramref name="roots"/> declare, by namespace.</summary>
    public static Dictionary<string, HashSet<string>> Declared(IEnumerable<SyntaxNode> roots)
    {
        var types = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var root in roots)
        {
            foreach (var declaration in root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                         .Where(node => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax && node.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax))
            {
                var arity = declaration switch
                {
                    TypeDeclarationSyntax type => type.TypeParameterList?.Parameters.Count ?? 0,
                    DelegateDeclarationSyntax @delegate => @delegate.TypeParameterList?.Parameters.Count ?? 0,
                    _ => 0
                };
                var name = declaration switch
                {
                    BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
                    DelegateDeclarationSyntax @delegate => @delegate.Identifier.ValueText,
                    _ => string.Empty
                };
                Add(types, string.Join(".", declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(space => space.Name.ToString())),
                    arity == 0 ? name : name + "`" + arity);
            }
        }

        return types;
    }

    /// <summary>
    /// What the restore of <paramref name="projectFile"/> (<c>obj/project.assets.json</c>) records, or null when it has none: the types of
    /// the packages it lists, by namespace (null when the tool cannot read them all: a compile assembly it cannot find or read, or a
    /// restore it cannot parse), the projects it references directly or through another (full paths), and its shared frameworks.
    /// </summary>
    private static Restore? ReadRestore(string projectFile)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(projectFile))!;
        var assets = Path.Combine(folder, "obj", "project.assets.json");
        if (!File.Exists(assets))
            return null;

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(assets));
            var json = document.RootElement;
            var folders = json.GetProperty("packageFolders").EnumerateObject().Select(packages => packages.Name).ToList();
            var libraries = json.GetProperty("libraries");
            var projects = libraries.EnumerateObject().Where(library => library.Value.GetProperty("type").GetString() == "project")
                .Select(library => Path.GetFullPath(Path.Combine(folder, library.Value.GetProperty("path").GetString()!.Replace('\\', Path.DirectorySeparatorChar))))
                .ToList();
            var frameworks = json.TryGetProperty("project", out var project) && project.TryGetProperty("frameworks", out var targetFrameworks)
                ? targetFrameworks.EnumerateObject()
                    .SelectMany(framework => framework.Value.TryGetProperty("frameworkReferences", out var references) ? references.EnumerateObject().Select(reference => reference.Name) : Enumerable.Empty<string>())
                    .ToList()
                : new List<string>();
            var types = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var target in json.GetProperty("targets").EnumerateObject())
            {
                foreach (var library in target.Value.EnumerateObject())
                {
                    if (library.Value.GetProperty("type").GetString() != "package" || !library.Value.TryGetProperty("compile", out var compile))
                        continue;

                    var path = libraries.GetProperty(library.Name).GetProperty("path").GetString()!;
                    foreach (var asset in compile.EnumerateObject().Select(asset => asset.Name).Where(asset => Path.GetFileName(asset) != "_._"))
                    {
                        var file = folders.Select(packages => Path.Combine(packages, path, asset)).FirstOrDefault(File.Exists);
                        if (file == null || !AddAssembly(types, file))
                            return (null, projects, frameworks);
                    }
                }
            }

            return (types, projects, frameworks);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IOException or ArgumentException)
        {
            return (null, Array.Empty<string>(), Array.Empty<string>());
        }
    }

    /// <summary>Adds the public top-level types (and type forwarders) of the assembly at <paramref name="path"/>; false when it holds no metadata the tool can read.</summary>
    private static bool AddAssembly(Dictionary<string, HashSet<string>> types, string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var image = new PEReader(stream);
            if (!image.HasMetadata)
                return false;

            var reader = image.GetMetadataReader();
            foreach (var handle in reader.TypeDefinitions)
            {
                var definition = reader.GetTypeDefinition(handle);
                if (definition.GetDeclaringType().IsNil && (definition.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public)
                    Add(types, reader.GetString(definition.Namespace), reader.GetString(definition.Name));
            }

            foreach (var handle in reader.ExportedTypes)
            {
                var exported = reader.GetExportedType(handle);
                if (exported.Implementation.Kind != HandleKind.ExportedType)
                    Add(types, reader.GetString(exported.Namespace), reader.GetString(exported.Name));
            }

            return true;
        }
        catch (Exception exception) when (exception is BadImageFormatException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Adds <paramref name="name"/> to <paramref name="space"/>, and makes each namespace that encloses it known (a using of one that holds only namespaces brings in no type).</summary>
    private static void Add(Dictionary<string, HashSet<string>> types, string space, string name)
    {
        if (!types.TryGetValue(space, out var names))
            types[space] = names = new HashSet<string>(StringComparer.Ordinal);
        names.Add(name);
        for (var dot = space.LastIndexOf('.'); dot > 0; dot = space.LastIndexOf('.', dot - 1))
        {
            if (!types.ContainsKey(space[..dot]))
                types[space[..dot]] = new HashSet<string>(StringComparer.Ordinal);
        }
    }
}
