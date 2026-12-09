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
        foreach (var path in Files(root))
        {
            var project = ProjectFileOf(Path.GetDirectoryName(path)!, root, projects);
            var kind = project == null ? ProjectKind.Unrelated : KindOf(project, references);
            if (kind == ProjectKind.Unrelated)
                continue;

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

        // A global using alias or using static, in any file of a project or as a Using item of its build files, binds in every file of
        // the project.
        foreach (var (project, members) in byProject)
        {
            var globalUsings = members.SelectMany(member => ((CompilationUnitSyntax)member.Root).Usings.Where(directive => directive.GlobalKeyword.ValueText.Length > 0))
                .Concat(BuildUsings(project, root))
                .ToList();
            var aliases = globalUsings.Where(directive => directive.Alias != null).ToList();
            var statics = globalUsings.Where(directive => directive.StaticKeyword.ValueText.Length > 0).ToList();
            foreach (var member in members)
            {
                SyntaxHelpers.ProjectAliases.AddOrUpdate(member.Root.SyntaxTree, aliases);
                SyntaxHelpers.ProjectStaticUsings.AddOrUpdate(member.Root.SyntaxTree, statics);
            }
        }

        return files;
    }

    private static readonly Regex ProjectNameTerm = new(@"^\s*'\$\(MSBuildProjectName\)'\s*==\s*'([^']*)'\s*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// The <c>&lt;Using Include="..." Alias="..." /&gt;</c> and <c>&lt;Using Include="..." Static="true" /&gt;</c> items that apply to
    /// <paramref name="project"/>: in the project file and in the <c>Directory.Build.props</c> and <c>Directory.Build.targets</c> MSBuild
    /// imports for it (the nearest of each name above it). An item applies when the conditions above it (its own, its group's and a
    /// <c>Choose</c> branch's, which also needs every earlier <c>When</c> of its <c>Choose</c> to fail) are absent or name the project as
    /// <c>'$(MSBuildProjectName)' == '...'</c> terms joined by <c>Or</c>; any other condition the tool cannot evaluate, so it stops, and so
    /// does an item in a target or a <c>Using</c> item that removes or updates others.
    /// </summary>
    private static IEnumerable<UsingDirectiveSyntax> BuildUsings(string project, string root)
    {
        var name = Path.GetFileNameWithoutExtension(project);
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

        foreach (var buildFile in buildFiles)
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
                if (alias == null && !string.Equals(item.Attribute("Static")?.Value?.Trim(), "true", StringComparison.OrdinalIgnoreCase))
                    continue;

                var what = alias != null ? $"the global using alias {alias}" : $"the global using static {item.Attribute("Include")?.Value}";
                if (item.Ancestors().Any(ancestor => ancestor.Name.LocalName == "Target"))
                {
                    throw new ContentInjectionException($"{Relative(root, buildFile)} adds {what} in a target, which adds it only when the target runs, " +
                                                        "and the tool cannot tell whether it applies: move the using into an item group, or into the files that use it.");
                }

                bool Holds(string? condition)
                {
                    if (string.IsNullOrWhiteSpace(condition))
                        return true;

                    var terms = Regex.Split(condition, @"\s+Or\s+", RegexOptions.IgnoreCase).Select(term => ProjectNameTerm.Match(term)).ToList();
                    if (terms.Any(term => !term.Success))
                    {
                        throw new ContentInjectionException($"{Relative(root, buildFile)} adds {what} under the condition {condition}, " +
                                                            "and the tool cannot tell whether it applies: write the condition on MSBuildProjectName only, or move the using into the files that use it.");
                    }

                    return terms.Any(term => term.Groups[1].Value == name);
                }

                // Every condition above the item holds (its own, its group's, a Choose branch's), and a Choose takes its first When whose
                // condition holds, or its Otherwise when none does.
                var applies = true;
                foreach (var element in item.AncestorsAndSelf())
                {
                    applies &= Holds(element.Attribute("Condition")?.Value);
                    if (element.Name.LocalName is "When" or "Otherwise")
                        applies &= element.ElementsBeforeSelf().Where(sibling => sibling.Name.LocalName == "When").All(sibling => !Holds(sibling.Attribute("Condition")?.Value));
                }

                if (applies && item.Attribute("Include")?.Value is { Length: > 0 } include)
                    yield return SyntaxFactory.ParseCompilationUnit(alias != null ? $"global using {alias} = {include};" : $"global using static {include};").Usings[0];
            }
        }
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
