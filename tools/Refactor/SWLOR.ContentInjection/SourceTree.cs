using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// The <c>.cs</c> files of a tree that the conversion may touch: the server's and those of every project that references it, outside
/// build output and data folders, with the kind of their project.
/// </summary>
internal static class SourceTree
{
    public const string ServerProject = "SWLOR.Game.Server";
    public const string EngineTestProject = "SWLOR.Game.Server.EngineTests";

    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", ".git", ".vs", ".idea", ".claude", "node_modules", "packages", "TestResults", "SWLOR_Haks", "Module"
    };

    private static readonly Regex ProjectReference = new(@"<ProjectReference\s+Include\s*=\s*""([^""]+)""", RegexOptions.IgnoreCase);

    /// <summary>Every file under <paramref name="root"/> whose project is the server or references it, in ordinal path order.</summary>
    public static IReadOnlyList<TreeFile> Load(string root)
    {
        var projects = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var references = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var globals = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var byProject = new Dictionary<string, List<TreeFile>>(StringComparer.OrdinalIgnoreCase);
        var files = new List<TreeFile>();
        var unrelated = new List<string>();
        foreach (var path in Files(root))
        {
            var project = ProjectFileOf(Path.GetDirectoryName(path)!, root, projects);
            var kind = project == null ? ProjectKind.Unrelated : KindOf(project, references);
            if (kind == ProjectKind.Unrelated)
            {
                unrelated.Add(path);
                continue;
            }

            if (!globals.TryGetValue(project!, out var imports))
            {
                var globalUsings = Path.Combine(Path.GetDirectoryName(project!)!, "GlobalUsings.cs");
                imports = File.Exists(globalUsings) &&
                          SourceFile.Read(globalUsings).Text.Contains("global " + ContentRewriter.UsingStatic, StringComparison.Ordinal);
                globals[project!] = imports;
            }

            var file = new TreeFile(Relative(root, path), kind, imports, SourceFile.Read(path));
            files.Add(file);
            (byProject.TryGetValue(project!, out var members) ? members : byProject[project!] = new List<TreeFile>()).Add(file);
        }

        // The top-level types of every C# file of the tree, those of the projects the run leaves alone too: a project may reference one.
        var sources = new Lazy<Dictionary<string, HashSet<string>>>(() =>
            ProjectNamespaces.Declared(files.Select(file => file.Root).Concat(unrelated.Select(path => TreeFile.Parse(SourceFile.Read(path).Text)))));

        // A global using, in any file of a project or as a Using item of its build files, binds in every file of the project.
        foreach (var (project, members) in byProject)
        {
            var globalUsings = members.SelectMany(member => ((CompilationUnitSyntax)member.Root).Usings.Where(directive => directive.GlobalKeyword.ValueText.Length > 0))
                .Concat(BuildUsings(project, root))
                .ToList();
            var aliases = globalUsings.Where(directive => directive.Alias != null).ToList();
            var statics = globalUsings.Where(directive => directive.StaticKeyword.ValueText.Length > 0).ToList();
            var namespaces = new ProjectNamespaces(project, root, file => BuildFiles(file, root),
                globalUsings.Where(directive => directive.Alias == null && directive.StaticKeyword.ValueText.Length == 0 && directive.Name != null)
                    .Select(directive => directive.Name!.ToString()).ToList(),
                sources);
            foreach (var member in members)
            {
                SyntaxHelpers.ProjectAliases.AddOrUpdate(member.Root.SyntaxTree, aliases);
                SyntaxHelpers.ProjectStaticUsings.AddOrUpdate(member.Root.SyntaxTree, statics);
                ProjectNamespaces.Register(member.Root.SyntaxTree, namespaces);
            }
        }

        return files;
    }

    private static readonly Regex ProjectNameTerm = new(@"^\s*'\$\(MSBuildProjectName\)'\s*==\s*'([^']*)'\s*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// The <c>&lt;Using Include="..." /&gt;</c> items that apply to <paramref name="project"/> (with <c>Alias</c>, <c>Static="true"</c> or
    /// neither): in the project file and in the <c>Directory.Build.props</c> and <c>Directory.Build.targets</c> MSBuild imports for it
    /// (<see cref="BuildFiles"/>). An item applies when the conditions above it (its own, its group's and a <c>Choose</c> branch's, which
    /// also needs every earlier <c>When</c> of its <c>Choose</c> to fail) are absent or name the project as
    /// <c>'$(MSBuildProjectName)' == '...'</c> terms joined by <c>Or</c>. For an alias or a using static any other condition the tool
    /// cannot evaluate, so it stops, and so does an item in a target; a namespace using there is taken to apply, which only leaves more
    /// names the tool cannot tell. A <c>Using</c> item that removes or updates others stops it too.
    /// </summary>
    private static IEnumerable<UsingDirectiveSyntax> BuildUsings(string project, string root)
    {
        var name = Path.GetFileNameWithoutExtension(project);
        foreach (var buildFile in BuildFiles(project, root))
        {
            var document = XDocument.Load(buildFile);
            foreach (var item in document.Descendants().Where(element => element.Name.LocalName == "Using"))
            {
                // An item that removes or updates others changes which usings apply in a way the tool does not follow.
                if (item.Attribute("Remove") != null || item.Attribute("Update") != null)
                {
                    throw new ContentInjectionException($"{Relative(root, buildFile)} removes or updates the global using {item.Attribute("Remove")?.Value ?? item.Attribute("Update")?.Value}, " +
                                                        "and the tool cannot tell which usings apply: write the usings it keeps as Include items, or move them into the files that use them.");
                }

                var alias = item.Attribute("Alias")?.Value;
                var plain = alias == null && !string.Equals(item.Attribute("Static")?.Value?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                var include = item.Attribute("Include")?.Value;
                if (plain && include is { Length: > 0 } && !include.Trim().Split('.').All(SyntaxFacts.IsValidIdentifier))
                {
                    throw new ContentInjectionException($"{Relative(root, buildFile)} adds the global using {include}, which the tool cannot read as a namespace, " +
                                                        "so it cannot tell which types it brings in: write the namespace by name, or move the using into the files that use it.");
                }

                var directive = include is { Length: > 0 }
                    ? SyntaxFactory.ParseCompilationUnit(alias != null ? $"global using {alias} = {include};" : plain ? $"global using {include};" : $"global using static {include};").Usings[0]
                    : null;
                var what = alias != null ? $"the global using alias {alias}" : $"the global using static {include}";
                if (item.Ancestors().Any(ancestor => ancestor.Name.LocalName == "Target"))
                {
                    if (plain)
                    {
                        if (directive != null)
                            yield return directive;
                        continue;
                    }

                    throw new ContentInjectionException($"{Relative(root, buildFile)} adds {what} in a target, which adds it only when the target runs, " +
                                                        "and the tool cannot tell whether it applies: move the using into an item group, or into the files that use it.");
                }

                // True or false; null for a namespace using under a condition the tool does not evaluate.
                bool? Holds(string? condition)
                {
                    if (string.IsNullOrWhiteSpace(condition))
                        return true;

                    var terms = Regex.Split(condition, @"\s+Or\s+", RegexOptions.IgnoreCase).Select(term => ProjectNameTerm.Match(term)).ToList();
                    if (terms.Any(term => !term.Success))
                    {
                        if (plain)
                            return null;

                        throw new ContentInjectionException($"{Relative(root, buildFile)} adds {what} under the condition {condition}, " +
                                                            "and the tool cannot tell whether it applies: write the condition on MSBuildProjectName only, or move the using into the files that use it.");
                    }

                    return terms.Any(term => term.Groups[1].Value == name);
                }

                // Every condition above the item holds (its own, its group's, a Choose branch's), and a Choose takes its first When whose
                // condition holds, or its Otherwise when none does. A condition the tool does not evaluate may go either way.
                var applies = true;
                foreach (var element in item.AncestorsAndSelf())
                {
                    applies &= Holds(element.Attribute("Condition")?.Value) != false;
                    if (element.Name.LocalName is "When" or "Otherwise")
                        applies &= element.ElementsBeforeSelf().Where(sibling => sibling.Name.LocalName == "When").All(sibling => Holds(sibling.Attribute("Condition")?.Value) != true);
                }

                if (applies && directive != null)
                    yield return directive;
            }
        }
    }

    /// <summary>The project file and the <c>Directory.Build.props</c> and <c>Directory.Build.targets</c> MSBuild imports for it: the nearest of each name above it, up to the root.</summary>
    private static IReadOnlyList<string> BuildFiles(string project, string root)
    {
        var buildFiles = new List<string> { project };
        foreach (var import in new[] { "Directory.Build.props", "Directory.Build.targets" })
        {
            for (var folder = Path.GetDirectoryName(Path.GetFullPath(project)); folder != null; folder = Path.GetDirectoryName(folder))
            {
                var candidate = Path.Combine(folder, import);
                if (File.Exists(candidate))
                {
                    buildFiles.Add(candidate);
                    break;
                }

                if (string.Equals(folder.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                    break;
            }
        }

        return buildFiles;
    }

    /// <summary>Every <c>.cs</c> file under <paramref name="root"/>, in ordinal order, outside build output and data folders.</summary>
    public static IReadOnlyList<string> Files(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        var result = new List<string>();
        while (pending.Count > 0)
        {
            var folder = pending.Pop();
            result.AddRange(Directory.EnumerateFiles(folder, "*.cs"));
            foreach (var child in Directory.EnumerateDirectories(folder))
            {
                var info = new DirectoryInfo(child);
                if (SkippedFolders.Contains(info.Name) || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                    continue;
                pending.Push(child);
            }
        }

        result.Sort(StringComparer.Ordinal);
        return result;
    }

    public static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static ProjectKind KindOf(string projectFile, Dictionary<string, bool> references)
    {
        var name = Path.GetFileNameWithoutExtension(projectFile);
        if (name == ServerProject)
            return ProjectKind.Server;
        if (!ReferencesServer(projectFile, references))
            return ProjectKind.Unrelated;
        if (name == EngineTestProject)
            return ProjectKind.EngineTests;
        return name.EndsWith("Tests", StringComparison.Ordinal) ? ProjectKind.UnitTests : ProjectKind.Tool;
    }

    private static string? ProjectFileOf(string folder, string root, Dictionary<string, string?> cache)
    {
        if (cache.TryGetValue(folder, out var known))
            return known;

        var project = Directory.EnumerateFiles(folder, "*.csproj").OrderBy(file => file, StringComparer.Ordinal).FirstOrDefault();
        if (project == null &&
            !string.Equals(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) &&
            Path.GetDirectoryName(folder) is { } parent)
        {
            project = ProjectFileOf(parent, root, cache);
        }

        cache[folder] = project;
        return project;
    }

    private static bool ReferencesServer(string projectFile, Dictionary<string, bool> cache)
    {
        var full = Path.GetFullPath(projectFile);
        if (cache.TryGetValue(full, out var known))
            return known;

        cache[full] = false; // a reference cycle ends here
        var result = string.Equals(Path.GetFileNameWithoutExtension(full), ServerProject, StringComparison.OrdinalIgnoreCase);
        if (!result)
        {
            foreach (Match match in ProjectReference.Matches(File.ReadAllText(full)))
            {
                var include = match.Groups[1].Value;
                if (include.Contains("$(", StringComparison.Ordinal))
                    continue;

                var referenced = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(full)!, include.Replace('\\', Path.DirectorySeparatorChar)));
                if (File.Exists(referenced) && ReferencesServer(referenced, cache))
                {
                    result = true;
                    break;
                }
            }
        }

        cache[full] = result;
        return result;
    }
}
