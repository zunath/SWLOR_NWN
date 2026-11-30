using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// Reads the native combat hooks from a repository folder and a table of homes (<see cref="NativeCombatSource"/> holds the real one),
/// so the reader's own tests can show each rule on a small folder. A <i>home</i> is a file that holds the code of a file the hooks
/// started in: the file itself, then the part files the native hooks split moves its code to, in reading order. A home that does
/// not exist (yet, or any more) is skipped.
/// </summary>
public sealed class NativeCombatReader
{
    private const string ServerFolder = "SWLOR.Game.Server";

    // The members the movement part exposes as properties, which read as the fields they were.
    private static readonly (string Property, string Field)[] RenamedProperties =
    [
        ("CreatureAttackDelays", "_creatureAttackDelays"),
        ("RangedRepositionDirections", "_rangedRepositionDirections")
    ];

    // The static classes whose members the moves turn into calls on a part, and the alias a sink uses for one of them.
    private static readonly string[] DissolvedStaticClasses =
    [
        "AttackRollAccuracy", "AttackRollCritical", "AttackRollDefense", "AttackRollFeedback", "AttackRollSettlement",
        "ResolveAttackRoll", "NativeResolveAttackRoll", "GetDamageRoll", "NativeGetDamageRoll",
        "DamageRollCreature", "DamageRollHitEffects", "DamageRollMitigation", "DamageRollWeapon",
        "PairedRangedAttackCycle", "WeaponAttackCycle", "ResolvedCombatDamage", "RangedWeaponAttackContext",
        "PairedRangedPresentation", "WeaponAttackAnimation", "CombatRecorderEffectHooks"
    ];

    private static readonly Regex InjectedField = new(
        @"^\s*(?:private|protected|internal|public)\s+readonly\s+I[A-Z]\w*\s+(?<name>_\w+)\s*(?:;|=)",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static readonly Regex DissolvedReceiver = new(
        @"(?<![\w.@])(?:" + string.Join("|", DissolvedStaticClasses) + @")\.(?=(?!cs\b)[A-Za-z_])",
        RegexOptions.CultureInvariant);

    // Every property of GameServices is a receiver the moves change: GameServices.Stat.GetFoo( and, under
    // "using static GameServices", Stat.GetFoo(. The lookahead keeps a file name (Native/GetDamageRoll.cs) intact.
    private static readonly Lazy<Regex> ServiceReceiver = new(() =>
    {
        var names = typeof(ICombatService).Assembly.GetType("SWLOR.Game.Server.Composition.GameServices", throwOnError: true)!
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Select(property => Regex.Escape(property.Name))
            .OrderByDescending(name => name.Length);
        return new Regex(
            @"(?<![\w.@])(?:GameServices\.)?(?:" + string.Join("|", names) + @")\.(?=(?!cs\b)[A-Za-z_])",
            RegexOptions.CultureInvariant);
    });

    private readonly string _root;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _homes;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SyntaxTree> _normalisedTrees = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SyntaxTree> _trees = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="repositoryRoot">The folder that holds <c>SWLOR.Game.Server</c>.</param>
    /// <param name="homes">For each file name the hooks started in, its homes (relative to <c>SWLOR.Game.Server</c>), the file itself first.</param>
    public NativeCombatReader(string repositoryRoot, IReadOnlyDictionary<string, IReadOnlyList<string>> homes)
    {
        _root = repositoryRoot;
        _homes = homes;
    }

    /// <summary>The server-relative homes of a file name, in reading order (existing or not).</summary>
    public IReadOnlyList<string> HomesOf(string fileName) =>
        _homes.TryGetValue(fileName, out var homes)
            ? homes
            : throw new ArgumentException($"{fileName} is not a file the native hooks started in; add it to NativeCombatSource.Homes.", nameof(fileName));

    /// <summary>The full paths of the homes of these files that exist, in reading order, without repeats.</summary>
    public IReadOnlyList<string> PathsOf(IEnumerable<string> fileNames) =>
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
    /// The text of the member of this name (a method, constructor, property or field) in whichever home declares it. Where one home
    /// only forwards (a sink member that hands its arguments to a handler) and another holds the code, the one that holds the code.
    /// </summary>
    public string Member(string name) => Choose(name).Node.ToString();

    /// <summary>The text of each of these members, in the order given, one per line break.</summary>
    public string Members(params string[] names) => string.Join("\n", names.Select(Member));

    /// <summary>The home, relative to <c>SWLOR.Game.Server</c>, that <see cref="Member"/> reads for a name.</summary>
    public string HomeOf(string name) =>
        Path.GetRelativePath(Path.Combine(_root, ServerFolder), Choose(name).Path).Replace('\\', '/');

    /// <summary>One syntax tree per existing home of these files, as the files hold their text (receivers kept).</summary>
    public IReadOnlyList<SyntaxTree> TreesOf(params string[] fileNames) =>
        PathsOf(fileNames).Select(Tree).ToArray();

    /// <summary>Every node of a type across the homes of these files, as the files hold their text.</summary>
    public IEnumerable<TNode> NodesOf<TNode>(params string[] fileNames)
        where TNode : SyntaxNode =>
        TreesOf(fileNames).SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<TNode>());

    /// <summary>The name a call goes by: the member name of <c>receiver.Name(</c>, or the identifier of <c>Name(</c>.</summary>
    public static string CalledName(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        GenericNameSyntax generic => generic.Identifier.ValueText,
        _ => string.Empty
    };

    /// <summary>
    /// Drops the receivers the moves change from a file's text: <c>GameServices.X.</c> and <c>X.</c> for a <c>GameServices</c> property,
    /// a dissolved static class's name, and an injected field of the same file (<c>private readonly I...</c>); a call on such a field
    /// to one of the two attack delay tables reads as the static field it was. Everything else stays as it is.
    /// </summary>
    public static string Normalise(string text)
    {
        var result = text;
        foreach (var field in InjectedField.Matches(text).Select(match => match.Groups["name"].Value).Distinct())
        {
            foreach (var (property, original) in RenamedProperties)
                result = Regex.Replace(
                    result,
                    $@"(?<![\w.@]){Regex.Escape(field)}\.{property}\b",
                    original,
                    RegexOptions.CultureInvariant);

            result = Regex.Replace(
                result,
                $@"(?<![\w.@]){Regex.Escape(field)}\.(?=[A-Za-z_])",
                string.Empty,
                RegexOptions.CultureInvariant);
        }

        return ServiceReceiver.Value.Replace(DissolvedReceiver.Replace(result, string.Empty), string.Empty);
    }

    private string FullPath(string relative) => Path.GetFullPath(Path.Combine(_root, ServerFolder, relative));

    private (string Path, SyntaxNode Node) Choose(string name)
    {
        var declarations = Declarations(name).ToArray();
        return declarations.FirstOrDefault(declaration => !IsForwarder(declaration.Node)) is { Node: not null } holder
            ? holder
            : declarations.Length > 0
                ? declarations[0]
                : throw new InvalidOperationException($"No home of the native combat hooks declares {name}.");
    }

    private IEnumerable<(string Path, SyntaxNode Node)> Declarations(string name)
    {
        var paths = _homes.Values
            .SelectMany(homes => homes)
            .Select(FullPath)
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            foreach (var node in NormalisedTree(path).GetRoot().DescendantNodes())
            {
                if (Declares(node, name))
                    yield return (path, node);
            }
        }
    }

    private static bool Declares(SyntaxNode node, string name) => node switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText == name,
        ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText == name,
        PropertyDeclarationSyntax property => property.Identifier.ValueText == name,
        FieldDeclarationSyntax field => field.Declaration.Variables.Any(variable => variable.Identifier.ValueText == name),
        _ => false
    };

    // A member that only hands its arguments on: an expression body without a lambda, or a block of one short statement.
    private static bool IsForwarder(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax { ExpressionBody: not null } method =>
            !method.ExpressionBody!.Expression.DescendantNodesAndSelf().OfType<LambdaExpressionSyntax>().Any() &&
            method.ExpressionBody.Expression.ToString().Length < 160,
        MethodDeclarationSyntax { Body: not null } method =>
            method.Body!.Statements.Count == 1 && method.Body.ToString().Length < 160,
        _ => false
    };

    private SyntaxTree NormalisedTree(string path)
    {
        if (!_normalisedTrees.TryGetValue(path, out var tree))
            _normalisedTrees[path] = tree = CSharpSyntaxTree.ParseText(Normalise(File.ReadAllText(path)), path: path);

        return tree;
    }

    private SyntaxTree Tree(string path)
    {
        if (!_trees.TryGetValue(path, out var tree))
            _trees[path] = tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path);

        return tree;
    }
}
