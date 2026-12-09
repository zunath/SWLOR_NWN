using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// The types the namespaces a project's files see hold, each as its metadata name with its arity (<c>List`1</c>): the public top-level
/// types of the shared framework the tool runs on, of every package the project's restore lists (<c>obj/project.assets.json</c>), and
/// the top-level types of every C# file of the tree. With the namespaces every file of the project imports (its global usings, in
/// files or build files, and the SDK's implicit usings), it tells whether a simple name may bind a type a namespace brings in.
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

    private readonly Lazy<Dictionary<string, HashSet<string>>?> _packages;
    private readonly Lazy<Dictionary<string, HashSet<string>>> _sources;

    /// <param name="projectFile">The project file.</param>
    /// <param name="buildFiles">The project file and the <c>Directory.Build.props</c> and <c>Directory.Build.targets</c> it imports.</param>
    /// <param name="globalUsings">The namespaces its files and build files import globally.</param>
    /// <param name="sources">The top-level types of every C# file of the tree, by namespace.</param>
    public ProjectNamespaces(string projectFile, IEnumerable<string> buildFiles, IReadOnlyList<string> globalUsings, Lazy<Dictionary<string, HashSet<string>>> sources)
    {
        var usings = globalUsings.ToList();

        // Implicit usings turned on in any build file (under any condition) count; another SDK (Web, Worker) imports more namespaces
        // than the tool lists.
        if (buildFiles.Any(file => Regex.IsMatch(File.ReadAllText(file), @"<ImplicitUsings>\s*(enable|true)\s*</ImplicitUsings>", RegexOptions.IgnoreCase)))
        {
            var sdk = Regex.Match(File.ReadAllText(projectFile), @"\bSdk\s*=\s*""([^""]*)""");
            if (sdk.Success && sdk.Groups[1].Value == "Microsoft.NET.Sdk")
                usings.AddRange(SdkImplicitUsings);
            else
                usings.Add(UnknownUsing);
        }

        GlobalUsings = usings;
        _packages = new Lazy<Dictionary<string, HashSet<string>>?>(() => Packages(projectFile));
        _sources = sources;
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
    /// read, or none at all). The packages of a project the tool cannot read are not known, and the namespaces the framework and the
    /// tree hold are taken as complete without them.
    /// </summary>
    public static bool? Holds(ProjectNamespaces? project, string space, string metadataName)
    {
        var known = false;
        foreach (var catalog in new[] { Framework.Value, project?._packages.Value, project?._sources.Value })
        {
            if (catalog == null || !catalog.TryGetValue(space, out var names))
                continue;
            if (names.Contains(metadataName))
                return true;
            known = true;
        }

        return known ? false : null;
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
    /// The types of the packages the restore of <paramref name="projectFile"/> lists, by namespace; null when the tool cannot read them
    /// all: no restore, or a compile assembly it cannot find or read. A shared framework other than <c>Microsoft.NETCore.App</c> (ASP.NET
    /// Core) is not read, so its namespaces are not known.
    /// </summary>
    private static Dictionary<string, HashSet<string>>? Packages(string projectFile)
    {
        var assets = Path.Combine(Path.GetDirectoryName(projectFile)!, "obj", "project.assets.json");
        if (!File.Exists(assets))
            return null;

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(assets));
            var json = document.RootElement;
            var folders = json.GetProperty("packageFolders").EnumerateObject().Select(folder => folder.Name).ToList();
            var libraries = json.GetProperty("libraries");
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
                        var file = folders.Select(folder => Path.Combine(folder, path, asset)).FirstOrDefault(File.Exists);
                        if (file == null || !AddAssembly(types, file))
                            return null;
                    }
                }
            }

            return types;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IOException)
        {
            return null;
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
