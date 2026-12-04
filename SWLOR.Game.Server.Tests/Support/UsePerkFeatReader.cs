using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// Reads the code of <c>UsePerkFeat</c> from a repository folder and a table of homes (<see cref="UsePerkFeatSource"/> holds the real
/// one), so the reader's own tests can show each rule on a small folder. A <i>home</i> is a file that holds the code of a member of
/// <c>UsePerkFeat</c>: the file it is declared in today, then the files the split moves it to, in reading order. A home that does not
/// exist (yet, or any more) is skipped.
/// </summary>
public sealed class UsePerkFeatReader
{
    private const string ServerFolder = "SWLOR.Game.Server";

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);

    private static readonly Regex LeadingModifiers = new(
        @"^\s*(?:(?:public|private|protected|internal|static|sealed|readonly|override|virtual|abstract|unsafe|partial|async|new)\s+)+",
        RegexOptions.CultureInvariant);

    private readonly string _root;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _homes;
    private readonly Regex _typeReceiver;
    private readonly Regex _fieldReceiver;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SyntaxTree> _normalisedTrees = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="repositoryRoot">The folder that holds <c>SWLOR.Game.Server</c>.</param>
    /// <param name="homes">For each member name (a member of <c>UsePerkFeat</c> or a local function of <c>ActivateAbility</c>), its homes (relative to <c>SWLOR.Game.Server</c>), in reading order.</param>
    /// <param name="receiverNames">The names whose receivers the moves change: <c>UsePerkFeat</c> and the <c>GameServices</c> properties.</param>
    public UsePerkFeatReader(
        string repositoryRoot,
        IReadOnlyDictionary<string, IReadOnlyList<string>> homes,
        IEnumerable<string> receiverNames)
    {
        _root = repositoryRoot;
        _homes = homes;

        var names = receiverNames
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(name => name.Length)
            .ThenBy(name => name, StringComparer.Ordinal)
            .ToArray();

        // <Name>. and <Name>Service. (the class the conversion renames it to), with or without the GameServices that held the
        // property. The lookahead keeps a file name (UsePerkFeat.cs) intact.
        _typeReceiver = new Regex(
            @"(?<![\w.@])(?:GameServices\.)?(?:" + string.Join("|", names.Select(Regex.Escape)) + @")(?:Service)?\.(?=(?!cs\b)[A-Za-z_])",
            RegexOptions.CultureInvariant);

        // _<camelName>. (the field a container-built part takes the service in), with or without the domain word the part
        // leaves out of the field name (AbilityImpactState is held as _impactState, CombatQueuedWeaponAbility as _queuedWeaponAbility).
        _fieldReceiver = new Regex(
            @"(?<![\w.@])_(?:" + string.Join("|", names.SelectMany(FieldNames).Distinct(StringComparer.Ordinal).Select(Regex.Escape)) + @")\.(?=[A-Za-z_])",
            RegexOptions.CultureInvariant);
    }

    /// <summary>The names of the members the table has a key for, in table order.</summary>
    public IReadOnlyList<string> Keys => _homes.Keys.ToArray();

    /// <summary>The server-relative homes of a member, in reading order (existing or not).</summary>
    public IReadOnlyList<string> HomesOf(string member) =>
        _homes.TryGetValue(member, out var homes)
            ? homes
            : throw new ArgumentException($"{member} is not a member of UsePerkFeat; add it to UsePerkFeatSource.Homes.", nameof(member));

    /// <summary>The full paths of the homes of every member that exist, in table order, without repeats.</summary>
    public IReadOnlyList<string> Paths() =>
        _homes.Values
            .SelectMany(homes => homes)
            .Select(FullPath)
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>The text of every home, combined in table order, receivers dropped (<see cref="Normalise"/>).</summary>
    public string Read()
    {
        var builder = new StringBuilder();
        foreach (var path in Paths())
        {
            var text = Normalise(File.ReadAllText(path));
            builder.Append(text);
            if (!text.EndsWith('\n'))
                builder.Append(Environment.NewLine);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The text of the member of this name (a method, local function, constructor, property, field or enum) in whichever home of
    /// its key declares it, receivers dropped. Overloads read together, and a member the split cuts across two homes reads as its
    /// pieces in the order of the homes.
    /// </summary>
    public string Member(string member) =>
        string.Join("\n", Declarations(member).Select(declaration => declaration.Node.ToString()));

    /// <summary>The declarations <see cref="Member"/> reads for a name, as syntax nodes of the receiver-free text, for a test that looks at the calls inside.</summary>
    public IReadOnlyList<SyntaxNode> DeclarationsOf(string member) =>
        Declarations(member).Select(declaration => declaration.Node).ToArray();

    /// <summary>The text of each of these members, in the order given, one per line break.</summary>
    public string Members(params string[] members) =>
        string.Join("\n", members.Select(Member));

    /// <summary>
    /// The text of the one overload of a member whose declaration starts with <paramref name="declaration"/> (its modifiers left out,
    /// receivers dropped), for a needle that guards one overload of a name that has several (<c>TryGetQueuedWeaponAbility</c>).
    /// </summary>
    public string Overload(string member, string declaration)
    {
        var matches = Declarations(member)
            .Select(found => found.Node.ToString())
            .Where(text => WithoutModifiers(text).StartsWith(declaration, StringComparison.Ordinal))
            .ToArray();
        return matches.Length switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException($"No overload of {member} starts with \"{declaration}\"."),
            _ => throw new InvalidOperationException($"More than one overload of {member} starts with \"{declaration}\".")
        };
    }

    /// <summary>The home, relative to <c>SWLOR.Game.Server</c>, of the first declaration <see cref="Member"/> reads for a name.</summary>
    public string HomeOf(string member) => Relative(Declarations(member)[0].Path);

    /// <summary>The text of every home when it holds every needle, or an error that names the first needle that matches nothing.</summary>
    public string Require(params string[] needles)
    {
        var text = Read();
        foreach (var needle in needles)
        {
            if (!text.Contains(needle, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The needle \"{needle}\" matches nothing in UsePerkFeat; homes read: " +
                    string.Join(", ", Paths().Select(Relative)) + ".");
            }
        }

        return text;
    }

    /// <summary>Every node of a type across the homes, receivers dropped.</summary>
    public IEnumerable<TNode> NodesOf<TNode>()
        where TNode : SyntaxNode =>
        Paths().SelectMany(path => NormalisedTree(path).GetRoot().DescendantNodes().OfType<TNode>());

    /// <summary>
    /// Drops the receivers the split changes from a text: <c>UsePerkFeat.</c>, <c>GameServices.X.</c> and <c>X.</c> for a
    /// <c>GameServices</c> property, and <c>_x.</c> for the field a part holds the service in. Only code is rewritten: string and
    /// character literals and comments keep their text. Everything else stays.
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

    /// <summary>A text with every run of whitespace read as one space, for a needle that spans lines (the moves change the indentation).</summary>
    public static string Flatten(string text) => Whitespace.Replace(text, " ");

    /// <summary>A declaration needle without its leading modifiers: a move drops <c>static</c> or raises <c>private</c>.</summary>
    public static string WithoutModifiers(string declaration) => LeadingModifiers.Replace(declaration, string.Empty);

    private string NormaliseCode(string code) =>
        _fieldReceiver.Replace(_typeReceiver.Replace(code, string.Empty), string.Empty);

    // The names a field for a type can carry: the first letter lowered, and a leading run of capitals lowered up to its last letter
    // when a lower-case letter follows (AIAttackResume: aIAttackResume and aiAttackResume), each also without its first word.
    private static IEnumerable<string> FieldNames(string name)
    {
        foreach (var camel in CamelNames(name))
            yield return camel;

        var firstWord = FirstWordLength(name);
        if (firstWord > 0 && firstWord < name.Length)
        {
            foreach (var camel in CamelNames(name[firstWord..]))
                yield return camel;
        }
    }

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

    // The length of the first word of a PascalCase name; a leading run of capitals before a lower-case letter is a word of its own
    // (AIAttackResume: AI).
    private static int FirstWordLength(string name)
    {
        var run = 0;
        while (run < name.Length && char.IsUpper(name[run]))
            run++;

        if (run > 1 && run < name.Length)
            return run - 1;

        var index = Math.Max(run, 1);
        while (index < name.Length && !char.IsUpper(name[index]))
            index++;

        return index;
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

    // A home is a path, or a path with "#Name" for a part that holds the member under another name (a cut moved into its own method).
    private string FullPath(string home) => Path.GetFullPath(Path.Combine(_root, ServerFolder, home.Split('#')[0]));

    private static string[] NamesIn(string home, string member) =>
        [member, .. home.Split('#').Skip(1)];

    private string Relative(string fullPath) =>
        Path.GetRelativePath(Path.Combine(_root, ServerFolder), fullPath).Replace('\\', '/');

    private List<(string Path, SyntaxNode Node)> Declarations(string member)
    {
        var found = new List<(string Path, SyntaxNode Node)>();
        var homes = HomesOf(member).Where(home => File.Exists(FullPath(home))).ToArray();
        var paths = homes.Select(FullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var home in homes)
        {
            var path = FullPath(home);
            var names = NamesIn(home, member);
            foreach (var node in NormalisedTree(path).GetRoot().DescendantNodes())
            {
                if (names.Any(name => Declares(node, name)) && !found.Any(entry => entry.Node == node))
                    found.Add((path, node));
            }
        }

        if (found.Count == 0)
        {
            throw new InvalidOperationException(
                $"No home of {member} declares it; homes read: " + string.Join(", ", paths.Select(Relative)) + ".");
        }

        return found;
    }

    private static bool Declares(SyntaxNode node, string name) => node switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText == name,
        LocalFunctionStatementSyntax local => local.Identifier.ValueText == name,
        ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText == name,
        PropertyDeclarationSyntax property => property.Identifier.ValueText == name,
        EnumDeclarationSyntax enumeration => enumeration.Identifier.ValueText == name,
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
