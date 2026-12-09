using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// Runs the tool over a tree (what the command line and the tests call). Apply and check need the branch: a tree without
/// <c>SWLOR.Game.Server/Core/IContentFactory.cs</c> (master, the parity copy) is left alone. Reverse runs on any folder.
/// </summary>
internal static class ContentInjectionRunner
{
    /// <summary>Success (and, for a check, nothing to change).</summary>
    public const int Ok = 0;

    /// <summary>A check found something <see cref="RunMode.Apply"/> would change.</summary>
    public const int Differs = 1;

    /// <summary>The input could not be processed; nothing was written.</summary>
    public const int Failed = 2;

    /// <summary>Something needs a person (the refusal list); every file without a refusal was converted.</summary>
    public const int Refused = 3;

    /// <summary>The branch marker: a tree without it is not the branch, and apply and check change nothing there.</summary>
    public const string MarkerPath = "SWLOR.Game.Server/Core/IContentFactory.cs";

    public static int Run(RunOptions options, TextWriter log)
    {
        try
        {
            return options.Mode == RunMode.Reverse ? Reverse(options, log) : ApplyOrCheck(options, log);
        }
        catch (ContentInjectionException exception)
        {
            log.WriteLine("Nothing was written: " + exception.Message);
            return Failed;
        }
    }

    private static int ApplyOrCheck(RunOptions options, TextWriter log)
    {
        var root = options.Root;
        if (!File.Exists(Path.Combine(root, MarkerPath)))
        {
            log.WriteLine($"Skipped: this tree has no {MarkerPath}, so it is not the branch (master, or the parity copy of it).");
            return Ok;
        }

        var data = ContentInjectionData.Load(options.DataPath);
        var names = NameTable.Load(root);
        var files = SourceTree.Load(root);
        var converted = files.Where(file => data.IsConverted(file.RelativePath)).ToList();

        // An entry that names no file the run reads (a file or folder moved or deleted) leaves what it named out of the run, and the
        // registrations of the singletons there with it: the list is fixed first.
        var stale = data.Converted.Where(entry => !files.Any(file => entry.EndsWith('/') ? file.RelativePath.StartsWith(entry, StringComparison.Ordinal) : file.RelativePath == entry)).ToList();
        if (stale.Count > 0)
        {
            throw new ContentInjectionException($"{string.Join(", ", stale)} in {Path.GetFileName(options.DataPath)} name(s) no C# file the tool reads: correct the entry to the file or folder " +
                                                "that now holds that content, or remove it.");
        }

        TargetTyping.DeclaredNames = files.SelectMany(file => file.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            .Select(declaration => declaration.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);

        // The tool reads a bare Activator as System.Activator (SyntaxHelpers.IsActivatorType); a type of that name in the tree could be the one a call binds.
        if (TargetTyping.DeclaredNames.Contains("Activator"))
        {
            var declaring = files.First(file => file.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Any(declaration => declaration.Identifier.ValueText == "Activator"));
            throw new ContentInjectionException($"{declaring.RelativePath} declares a type named Activator, and the tool cannot tell a call to it from System.Activator: rename it first.");
        }
        TypeDirectory? directory = null;
        TypeDirectory Types() => directory ??= new TypeDirectory(files.Where(file => file.Kind == ProjectKind.Server));
        DeclarationIndex? declarations = null;
        DeclarationIndex Declarations() => declarations ??= new DeclarationIndex(files);

        // A singleton converts only when every caller can take it (MaintainabilityRefactorContentInjection.md, "Static members other
        // code calls"): one that a caller cannot take is held as it is, and the conversion runs again until no caller is left out.
        var held = new Dictionary<string, IReadOnlyList<Refusal>>(StringComparer.Ordinal);
        ContentAnalysis analysis;
        List<Refusal> refusals;
        List<(string Path, byte[] Bytes)> changes;
        Dictionary<TreeFile, string> texts;
        List<string> changed;
        while (true)
        {
            analysis = ContentAnalyzer.Analyze(converted, names, held, Declarations);
            refusals = new List<Refusal>(analysis.Refusals);
            changes = new List<(string Path, byte[] Bytes)>();
            texts = new Dictionary<TreeFile, string>();
            changed = new List<string>();
            var untaken = new List<(string Singleton, Refusal Caller)>();
            if (converted.Count > 0 || names.RegisteredSingletons.Count > 0)
            {
                foreach (var file in files)
                {
                    var result = ContentRewriter.Apply(file, analysis, converted.Contains(file), Types, Declarations);
                    refusals.AddRange(result.Refusals);
                    untaken.AddRange(result.Untaken);
                    if (string.Equals(result.Text, file.Text, StringComparison.Ordinal))
                        continue;

                    texts[file] = result.Text;
                    changes.Add((Path.Combine(root, file.RelativePath), file.Source.Encode(result.Text)));
                    changed.Add($"{file.RelativePath}: {result.Edits} edit(s)");
                }
            }

            // A class converts as a unit with every file that holds one of its parts: a refused file stays as written, so a class declared in it
            // is held (its singleton is not registered, its other parts are not written), or the parts would disagree (static beside instance).
            var refusedPaths = refusals.Where(refusal => refusal.Line > 0).Select(refusal => refusal.Path).ToHashSet(StringComparer.Ordinal);
            var split = analysis.Classes.Where(type => type.Refusals.Count == 0 && !held.ContainsKey(type.FullName) &&
                                                       type.Parts.Any(part => refusedPaths.Contains(part.File.RelativePath))).ToList();
            foreach (var type in split)
            {
                // The held class carries the refusals of the file that keeps it as written, so the next pass still reports them.
                var paths = type.Parts.Select(part => part.File.RelativePath).Where(refusedPaths.Contains).ToHashSet(StringComparer.Ordinal);
                held[type.FullName] = refusals.Where(refusal => refusal.Line > 0 && paths.Contains(refusal.Path)).Distinct().ToList();
            }

            // A service-taking base stays as written while a class derived from it sits in a refused file: that class keeps calling the base
            // constructor as it was, and would not match the one with services.
            var derivedKept = files.Where(file => refusedPaths.Contains(file.RelativePath))
                .SelectMany(file => file.Root.DescendantNodes().OfType<TypeDeclarationSyntax>().Select(declared => (File: file, Declared: declared)))
                .ToList();
            var bases = analysis.Classes.Where(type => type.Refusals.Count == 0 && !held.ContainsKey(type.FullName) && type.CtorServices.Count > 0 &&
                                                       derivedKept.Any(entry => entry.Declared.Identifier.ValueText != type.Name &&
                                                                                Declarations().Ancestors(entry.Declared.Identifier.ValueText).Contains(type.Name))).ToList();
            // A creation inside a refused file stays as written, in any form (new X(...), new(...), Activator.CreateInstance), so the made
            // type it names or may build stays as it was too.
            var made = analysis.MadeWithServices;
            var createdInKept = files.Where(file => refusedPaths.Contains(file.RelativePath))
                .SelectMany(file => MadeCreations.Names(file, made, Declarations).Select(name => (File: file, Name: name)))
                .ToList();
            var created = analysis.Classes.Where(type => type.Refusals.Count == 0 && !held.ContainsKey(type.FullName) && type.CtorServices.Count > 0 && !bases.Contains(type) &&
                                                         createdInKept.Any(entry => entry.Name == type.Name && !type.Parts.Any(part => part.File == entry.File))).ToList();
            foreach (var type in created)
            {
                var entry = createdInKept.First(candidate => candidate.Name == type.Name && !type.Parts.Any(part => part.File == candidate.File));
                // The hold carries the refusals of that file, so the next pass still reports why it does not convert.
                var keptPaths = createdInKept.Where(candidate => candidate.Name == type.Name && !type.Parts.Any(part => part.File == candidate.File)).Select(candidate => candidate.File.RelativePath).ToHashSet(StringComparer.Ordinal);
                held[type.FullName] = refusals.Where(refusal => refusal.Line > 0 && keptPaths.Contains(refusal.Path)).Distinct()
                    .Prepend(type.Refuse(type.Syntax, $"{type.Name} takes services, but {entry.File.RelativePath} creates it and does not convert: it stays as written until that file converts.")).ToList();
            }

            foreach (var type in bases)
            {
                var keptName = derivedKept.First(entry => entry.Declared.Identifier.ValueText != type.Name && Declarations().Ancestors(entry.Declared.Identifier.ValueText).Contains(type.Name)).Declared.Identifier.ValueText;
                var keptClass = analysis.Classes.FirstOrDefault(other => other.Name == keptName && other.Refusals.Count > 0);
                var why = keptClass == null ? string.Empty : $" {keptName} does not convert: {keptClass.Refusals[0]}";
                var kept = derivedKept.First(entry => entry.Declared.Identifier.ValueText != type.Name && Declarations().Ancestors(entry.Declared.Identifier.ValueText).Contains(type.Name));
                held[type.FullName] = new[] { type.Refuse(type.Syntax, $"{type.Name} takes services, but {kept.Declared.Identifier.ValueText} derives from it in {kept.File.RelativePath}, which does not convert: it stays as written until that file converts.{why}") };
            }

            if (split.Count > 0 || bases.Count > 0 || created.Count > 0)
                continue;

            var blocked = untaken.Where(entry => !held.ContainsKey(entry.Singleton)).GroupBy(entry => entry.Singleton, StringComparer.Ordinal).ToList();
            if (blocked.Count == 0)
                break;

            foreach (var group in blocked)
            {
                var singleton = analysis.Classes.First(type => type.FullName == group.Key);
                var callers = group.Select(entry => entry.Caller).Distinct()
                    .OrderBy(caller => caller.Path, StringComparer.Ordinal).ThenBy(caller => caller.Line).ToList();
                var shown = string.Join("; ", callers.Take(3).Select(caller => $"{caller.Path}:{caller.Line}")) + (callers.Count > 3 ? $"; {callers.Count - 3} more" : string.Empty);

                // A caller in a converted class that is refused this time round: once the singleton is held, that class may reach nothing and
                // print no refusal of its own, so the hold names what keeps it from converting.
                var owners = callers.Select(caller => analysis.Classes.FirstOrDefault(type => type.Refusals.Count > 0 && type.Parts.Any(part => Encloses(part, caller))))
                    .OfType<ContentClass>().Distinct().ToList();
                var why = string.Concat(owners.Select(owner => $" {owner.Name} does not convert: {owner.Refusals[0]}" +
                                                                (owner.Refusals.Count > 1 ? $" ({owner.Refusals.Count - 1} more)" : string.Empty)));
                held[group.Key] = new[]
                {
                    singleton.Refuse(singleton.Syntax, $"{singleton.Name} would become a content singleton, but {callers.Count} call(s) cannot take it ({shown}): it stays static until those callers convert.{why}")
                };
            }
        }

        foreach (var line in changed)
            log.WriteLine(line);

        // A registered singleton the tree still declares outside the converted files (moved out of a listed file or folder) is not read,
        // so the registrations written below would drop it while it stays a content singleton.
        var stranded = names.RegisteredSingletons
            .Where(name => analysis.Classes.All(type => type.FullName != name) &&
                           (Types().DeclaresTopLevel(name) || Types().DeclaresNested(name[(name.LastIndexOf('.') + 1)..])))
            .OrderBy(name => name, StringComparer.Ordinal).ToList();
        if (stranded.Count > 0)
        {
            throw new ContentInjectionException($"{string.Join(", ", stranded)} is registered as a content singleton, but no file in {Path.GetFileName(options.DataPath)} declares it: " +
                                                "list the file that now holds it, or remove its registration by hand.");
        }

        var singletons = analysis.Singletons.Where(type => type.Refusals.Count == 0).Select(type => type.FullName)
            .Concat(names.RegisteredSingletons.Where(name => analysis.Classes.Any(type => type.FullName == name && type.Refusals.Count > 0)))
            .ToList();
        // The server's files as the run writes them; the members of their types tell which receivers hold the content factory.
        // A re-parsed file keeps the project's global using aliases and namespaces its first parse was given.
        var serverFiles = files.Where(file => file.Kind == ProjectKind.Server)
            .Select(file =>
            {
                if (!texts.TryGetValue(file, out var text))
                    return file;
                var written = new TreeFile(file.RelativePath, file.Kind, file.ImportsGameServicesGlobally, new SourceFile(file.Source.Bom, text), file.SharedWith);
                if (SyntaxHelpers.ProjectAliases.TryGetValue(file.Root.SyntaxTree, out var aliases))
                    SyntaxHelpers.ProjectAliases.AddOrUpdate(written.Root.SyntaxTree, aliases);
                if (ProjectNamespaces.Of(file.Root.SyntaxTree) is { } namespaces)
                    ProjectNamespaces.Register(written.Root.SyntaxTree, namespaces);
                return written;
            })
            .ToList();
        var members = RegistrationsWriter.DeclaredMembers(serverFiles);
        var signatures = serverFiles.SelectMany(file => RegistrationsWriter.Signatures(file, analysis, members, Types, Declarations, refusals)).ToList();
        var registrationsPath = Path.Combine(root, NameTable.RegistrationsPath);
        var registrations = File.Exists(registrationsPath) ? SourceFile.Read(registrationsPath) : new SourceFile(string.Empty, string.Empty);
        var written = RegistrationsWriter.Write(singletons, signatures, registrations.Text.Length == 0 ? "\n" : registrations.LineEnding);
        if (!string.Equals(written, registrations.Text, StringComparison.Ordinal))
        {
            changes.Add((registrationsPath, registrations.Encode(written)));
            log.WriteLine($"{NameTable.RegistrationsPath}: {singletons.Count} singleton(s), {signatures.Distinct().Count()} signature(s)");
        }

        if (options.Mode == RunMode.Apply)
        {
            foreach (var (path, bytes) in changes)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
        }

        foreach (var refusal in refusals.Distinct().OrderBy(refusal => refusal.Path, StringComparer.Ordinal).ThenBy(refusal => refusal.Line))
            log.WriteLine("REFUSED " + refusal);

        var verb = options.Mode == RunMode.Apply ? "Changed" : "Would change";
        log.WriteLine($"{verb} {changes.Count} file(s) for {converted.Count} converted file(s), {singletons.Count} content singleton(s), " +
                      $"{analysis.MadeWithServices.Count} made type(s) with services; {refusals.Distinct().Count()} refusal(s).");
        if (refusals.Count > 0)
            return Refused;
        return options.Mode == RunMode.Check && changes.Count > 0 ? Differs : Ok;
    }

    /// <summary>Whether the refused line lies in this declaration of a class.</summary>
    private static bool Encloses(ContentClassPart part, Refusal refusal) =>
        part.File.RelativePath == refusal.Path &&
        refusal.Line >= part.File.LineOf(part.Syntax.SpanStart) && refusal.Line <= part.File.LineOf(part.Syntax.Span.End);

    private static int Reverse(RunOptions options, TextWriter log)
    {
        if (!Directory.Exists(options.Root))
            throw new ContentInjectionException($"The folder {options.Root} does not exist.");

        var files = 0;
        var rewrites = 0;
        foreach (var path in SourceTree.Files(options.Root))
        {
            var source = SourceFile.Read(path);
            var (text, count, left) = ReverseRewriter.Apply(source.Text);
            foreach (var (line, reason) in left)
                log.WriteLine($"LEFT {SourceTree.Relative(options.Root, path)}:{line}: {reason}");
            if (count == 0)
                continue;

            File.WriteAllBytes(path, source.Encode(text));
            files++;
            rewrites += count;
            log.WriteLine($"{SourceTree.Relative(options.Root, path)}: {count} creation site(s) and fixture propert(ies) reversed");
        }

        log.WriteLine($"Reversed {files} file(s): {rewrites} change(s).");
        return Ok;
    }
}
