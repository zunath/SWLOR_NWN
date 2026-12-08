using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// Reads the code of <c>SpaceService</c> from a repository folder and a table of homes (<see cref="SpaceSource"/> holds the real one),
/// so the reader's own tests can show each rule on a small folder. A <i>home</i> is a file that holds the code of a member of
/// <c>SpaceService</c>: the file it is declared in today, then the part files the split moves it to, in reading order. A home that
/// does not exist (yet, or any more) is skipped.
/// </summary>
public sealed class SpaceReader
{
    private const string ServerFolder = "SWLOR.Game.Server";

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);

    private static readonly Regex LeadingModifiers = new(
        @"^\s*(?:(?:public|private|protected|internal|static|sealed|readonly|override|virtual|abstract|unsafe|partial|async|new)\s+)+",
        RegexOptions.CultureInvariant);

    // GameServices. on its own: the static lookups of content and engine tests keep the property and lose the class that holds it.
    private static readonly Regex GameServicesReceiver = new(@"(?<![\w.@])GameServices\.(?=[A-Za-z_])", RegexOptions.CultureInvariant);

    private readonly string _root;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _homes;
    private readonly Regex _propertyReceiver;
    private readonly Regex _fieldReceiver;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SyntaxTree> _normalisedTrees = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="repositoryRoot">The folder that holds <c>SWLOR.Game.Server</c>.</param>
    /// <param name="homes">For each member name of <c>SpaceService</c>, its homes (relative to <c>SWLOR.Game.Server</c>), in reading order.</param>
    /// <param name="propertyReceivers">The <c>GameServices</c> property names of the parts: <c>SpaceDamage.</c> and <c>GameServices.SpaceDamage.</c> are dropped.</param>
    /// <param name="fieldReceivers">The fields a part holds the stay-part or another part in, without the underscore: <c>_space.</c> is dropped for <c>space</c>.</param>
    public SpaceReader(
        string repositoryRoot,
        IReadOnlyDictionary<string, IReadOnlyList<string>> homes,
        IEnumerable<string> propertyReceivers,
        IEnumerable<string> fieldReceivers)
    {
        _root = repositoryRoot;
        _homes = homes;

        // A file name (SpaceDamage.cs) keeps its text; a longer name is tried before a shorter one it starts with.
        _propertyReceiver = new Regex(
            @"(?<![\w.@])(?:GameServices\.)?(?:" + Alternatives(propertyReceivers) + @")\.(?=(?!cs\b)[A-Za-z_])",
            RegexOptions.CultureInvariant);
        _fieldReceiver = new Regex(
            @"(?<![\w.@])_(?:" + Alternatives(fieldReceivers) + @")\.(?=[A-Za-z_])",
            RegexOptions.CultureInvariant);
    }

    /// <summary>The names of the members the table has a key for, in table order.</summary>
    public IReadOnlyList<string> Keys => _homes.Keys.ToArray();

    /// <summary>The server-relative homes of a member, in reading order (existing or not).</summary>
    public IReadOnlyList<string> HomesOf(string member) =>
        _homes.TryGetValue(member, out var homes)
            ? homes
            : throw new ArgumentException($"{member} is not a member of SpaceService; add it to SpaceSource.Homes.", nameof(member));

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
            var text = NormalisedTree(path).GetText().ToString();
            builder.Append(text);
            if (!text.EndsWith('\n'))
                builder.Append(Environment.NewLine);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The text of the member of this name (a method, constructor, property, field or constant) in whichever home of its key
    /// declares it, receivers dropped. Overloads read together, and a member the split cuts across two homes reads as its pieces
    /// in the order of the homes.
    /// </summary>
    public string Member(string member) =>
        string.Join("\n", Declarations(member).Select(declaration => declaration.Node.ToString()));

    /// <summary>The text of each of these members, in the order given, one per line break.</summary>
    public string Members(params string[] members) =>
        string.Join("\n", members.Select(Member));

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
                    $"The needle \"{needle}\" matches nothing in SpaceService; homes read: " +
                    string.Join(", ", Paths().Select(Relative)) + ".");
            }
        }

        return text;
    }

    /// <summary>
    /// Drops the receivers the split changes from a text: <c>_space.</c> and the other part fields, <c>SpaceDamage.</c> and the other
    /// part properties (with or without <c>GameServices.</c>), and <c>GameServices.</c> itself. Only code is rewritten: string and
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

    /// <summary>A declaration needle without its leading modifiers: a move raises <c>private</c> to <c>public</c>.</summary>
    public static string WithoutModifiers(string declaration) => LeadingModifiers.Replace(declaration, string.Empty);

    private static string Alternatives(IEnumerable<string> names) =>
        string.Join("|", names
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(name => name.Length)
            .ThenBy(name => name, StringComparer.Ordinal)
            .Select(Regex.Escape));

    private string NormaliseCode(string code) =>
        GameServicesReceiver.Replace(_fieldReceiver.Replace(_propertyReceiver.Replace(code, string.Empty), string.Empty), string.Empty);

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
            // Members sit in a type, a namespace or the file itself; the walk never enters a member, so it stays small on a large file.
            foreach (var node in NormalisedTree(path).GetRoot().DescendantNodes(HoldsMembers))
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

    private static bool HoldsMembers(SyntaxNode node) =>
        node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax;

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
