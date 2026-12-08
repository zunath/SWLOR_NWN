using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// Reads the code of the static helpers, rule objects and collaborators from a repository folder and a table of homes
/// (<see cref="StaticHelperSource"/> holds the real one), so the reader's own tests can show each rule on a small folder.
/// A <i>home</i> is a file that holds the code of a file the helper started in: the file itself, then the files the static helper
/// conversion moves its members to (the service, a fold host, a part), in reading order. A home that does not exist (yet, or any
/// more) is skipped.
/// </summary>
public sealed class StaticHelperReader
{
    private const string ServerFolder = "SWLOR.Game.Server";

    private readonly string _root;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _homes;
    private readonly Regex _typeReceiver;
    private readonly Regex _fieldReceiver;
    private readonly Regex _requirementReceiver = new(
        @"(?<![\w.@])(?:requirement|detail)\.(?=[A-Za-z_])",
        RegexOptions.CultureInvariant);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SyntaxTree> _normalisedTrees = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="repositoryRoot">The folder that holds <c>SWLOR.Game.Server</c>.</param>
    /// <param name="homes">For each file name a helper started in, its homes (relative to <c>SWLOR.Game.Server</c>), the file itself first.</param>
    /// <param name="receiverNames">The names whose receivers the moves change (the properties of <c>GameServices</c>); every key of <paramref name="homes"/> is one as well.</param>
    public StaticHelperReader(
        string repositoryRoot,
        IReadOnlyDictionary<string, IReadOnlyList<string>> homes,
        IEnumerable<string> receiverNames = null)
    {
        _root = repositoryRoot;
        _homes = homes;

        var names = homes.Keys
            .Select(key => Path.GetFileNameWithoutExtension(key))
            .Concat(receiverNames ?? [])
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(name => name.Length)
            .ThenBy(name => name, StringComparer.Ordinal)
            .ToArray();

        // <Name>. and <Name>Service. (the class the conversion renames it to), with or without the GameServices that held the
        // property. The lookahead keeps a file name (AITarget.cs) intact.
        _typeReceiver = new Regex(
            @"(?<![\w.@])(?:GameServices\.)?(?:" + string.Join("|", names.Select(Regex.Escape)) + @")(?:Service)?\.(?=(?!cs\b)[A-Za-z_])",
            RegexOptions.CultureInvariant);

        // _<camelName>. (the field a container-built caller takes the service in).
        _fieldReceiver = new Regex(
            @"(?<![\w.@])_(?:" + string.Join("|", names.SelectMany(CamelNames).Distinct(StringComparer.Ordinal).Select(Regex.Escape)) + @")\.(?=[A-Za-z_])",
            RegexOptions.CultureInvariant);
    }

    /// <summary>The server-relative homes of a file name, in reading order (existing or not).</summary>
    public IReadOnlyList<string> HomesOf(string fileName) =>
        _homes.TryGetValue(fileName, out var homes)
            ? homes
            : throw new ArgumentException($"{fileName} is not a file the static helpers started in; add it to StaticHelperSource.Homes.", nameof(fileName));

    /// <summary>The full paths of the homes of these files that exist, in reading order, without repeats.</summary>
    public IReadOnlyList<string> PathsOf(params string[] fileNames) =>
        fileNames
            .SelectMany(HomesOf)
            .Select(FullPath)
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>The text of the homes of these files, combined in reading order, receivers dropped (<see cref="Normalise"/>).</summary>
    public string Read(params string[] fileNames)
    {
        var builder = new StringBuilder();
        foreach (var path in PathsOf(fileNames))
        {
            var text = Normalise(File.ReadAllText(path));
            builder.Append(text);
            if (!text.EndsWith('\n'))
                builder.Append(Environment.NewLine);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The text of the homes of these files exactly as the files hold it, receivers kept, for a test that compiles the production
    /// text into a harness that supplies those receivers itself. A needle never reads this text.
    /// </summary>
    public string ReadRaw(params string[] fileNames)
    {
        var builder = new StringBuilder();
        foreach (var path in PathsOf(fileNames))
        {
            var text = File.ReadAllText(path);
            builder.Append(text);
            if (!text.EndsWith('\n'))
                builder.Append(Environment.NewLine);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The text of the member of this name (a method, constructor, property or field) in whichever home of the file declares it,
    /// receivers dropped. Overloads in one home read together; a name declared in two homes is an error that names both.
    /// </summary>
    public string Member(string fileName, string name)
    {
        var found = Declarations(fileName, name);
        var homes = found.Select(declaration => declaration.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (homes.Length > 1)
        {
            throw new InvalidOperationException(
                $"{name} is declared in more than one home of {fileName}: " +
                string.Join(", ", homes.Select(Relative)) + ". Name the file that holds the code, or remove the copy.");
        }

        return string.Join("\n", found.Select(declaration => declaration.Node.ToString()));
    }

    /// <summary>The text of each of these members of one file, in the order given, one per line break.</summary>
    public string Members(string fileName, params string[] names) =>
        string.Join("\n", names.Select(name => Member(fileName, name)));

    /// <summary>The home, relative to <c>SWLOR.Game.Server</c>, that <see cref="Member"/> reads for a name.</summary>
    public string HomeOf(string fileName, string name)
    {
        Member(fileName, name);
        return Relative(Declarations(fileName, name)[0].Path);
    }

    /// <summary>
    /// The text of the homes of the file when it contains every needle, or an error that names the file, the homes read and the
    /// first needle that matches nothing.
    /// </summary>
    public string Require(string fileName, params string[] needles)
    {
        var text = Read(fileName);
        foreach (var needle in needles)
        {
            if (!text.Contains(needle, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The needle \"{needle}\" matches nothing in {fileName}; homes read: " +
                    string.Join(", ", PathsOf(fileName).Select(Relative)) + ".");
            }
        }

        return text;
    }

    /// <summary>Every node of a type across the homes of these files, receivers dropped.</summary>
    public IEnumerable<TNode> NodesOf<TNode>(params string[] fileNames)
        where TNode : SyntaxNode =>
        PathsOf(fileNames).SelectMany(path => NormalisedTree(path).GetRoot().DescendantNodes().OfType<TNode>());

    /// <summary>
    /// Drops the receivers the conversion changes from a file's text: <c>GameServices.X.</c>, <c>X.</c> and <c>XService.</c> for a
    /// helper or rule type of the table, <c>_x.</c> for the field a caller holds its service in, <c>requirement.</c> for the rule a
    /// checker reads and <c>detail.</c> for the quest the quest lifecycle reads. Only code is rewritten: string and character literals
    /// and comments keep their text. Everything else stays.
    /// </summary>
    public string Normalise(string text)
    {
        var builder = new StringBuilder(text.Length);
        var start = 0;
        foreach (var kept in NotCode(text))
        {
            builder.Append(NormaliseCode(text[start..kept.Start])).Append(text, kept.Start, kept.Length);
            start = kept.End;
        }

        return builder.Append(NormaliseCode(text[start..])).ToString();
    }

    private static readonly Regex LeadingModifiers = new(
        @"^\s*(?:(?:public|private|protected|internal|static|sealed|readonly|override|virtual|abstract|unsafe|partial|async|new)\s+)+",
        RegexOptions.CultureInvariant);

    /// <summary>A declaration without its leading modifiers, for a needle that a move may leave with other modifiers.</summary>
    public static string WithoutModifiers(string declaration) => LeadingModifiers.Replace(declaration, string.Empty);

    private string NormaliseCode(string code) =>
        _requirementReceiver.Replace(_fieldReceiver.Replace(_typeReceiver.Replace(code, string.Empty), string.Empty), string.Empty);

    // The names a field for a type can carry: the first letter lowered, and a leading run of capitals lowered up to its last letter
    // when a lower-case letter follows (AITarget: aITarget and aiTarget).
    private static IEnumerable<string> CamelNames(string name)
    {
        if (name.Length == 0)
            yield break;

        yield return char.ToLowerInvariant(name[0]) + name[1..];

        var run = 0;
        while (run < name.Length && char.IsUpper(name[run]))
            run++;

        if (run > 1)
        {
            var lowered = run < name.Length ? run - 1 : run;
            yield return name[..lowered].ToLowerInvariant() + name[lowered..];
        }
    }

    // The literals and comments of a text, in text order.
    private static IEnumerable<Microsoft.CodeAnalysis.Text.TextSpan> NotCode(string text)
    {
        foreach (var token in CSharpSyntaxTree.ParseText(text).GetRoot().DescendantTokens())
        {
            foreach (var trivia in token.LeadingTrivia.Where(IsComment))
                yield return trivia.FullSpan;
            if (IsLiteral(token))
                yield return token.Span;
            foreach (var trivia in token.TrailingTrivia.Where(IsComment))
                yield return trivia.FullSpan;
        }
    }

    private static bool IsComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) ||
        trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);

    private static bool IsLiteral(SyntaxToken token) =>
        token.IsKind(SyntaxKind.StringLiteralToken) || token.IsKind(SyntaxKind.CharacterLiteralToken) ||
        token.IsKind(SyntaxKind.InterpolatedStringTextToken) || token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken) ||
        token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken) || token.IsKind(SyntaxKind.Utf8StringLiteralToken) ||
        token.IsKind(SyntaxKind.Utf8SingleLineRawStringLiteralToken) || token.IsKind(SyntaxKind.Utf8MultiLineRawStringLiteralToken);

    private string FullPath(string relative) => Path.GetFullPath(Path.Combine(_root, ServerFolder, relative));

    private string Relative(string fullPath) =>
        Path.GetRelativePath(Path.Combine(_root, ServerFolder), fullPath).Replace('\\', '/');

    private List<(string Path, SyntaxNode Node)> Declarations(string fileName, string name)
    {
        var found = new List<(string Path, SyntaxNode Node)>();
        foreach (var path in PathsOf(fileName))
        {
            foreach (var node in NormalisedTree(path).GetRoot().DescendantNodes())
            {
                if (Declares(node, name))
                    found.Add((path, node));
            }
        }

        if (found.Count == 0)
        {
            throw new InvalidOperationException(
                $"No home of {fileName} declares {name}; homes read: " +
                string.Join(", ", PathsOf(fileName).Select(Relative)) + ".");
        }

        return found;
    }

    private static bool Declares(SyntaxNode node, string name) => node switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText == name,
        ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText == name,
        PropertyDeclarationSyntax property => property.Identifier.ValueText == name,
        FieldDeclarationSyntax field => field.Declaration.Variables.Any(variable => variable.Identifier.ValueText == name),
        _ => false
    };

    private SyntaxTree NormalisedTree(string path)
    {
        if (!_normalisedTrees.TryGetValue(path, out var tree))
            _normalisedTrees[path] = tree = CSharpSyntaxTree.ParseText(Normalise(File.ReadAllText(path)), path: path);

        return tree;
    }
}
