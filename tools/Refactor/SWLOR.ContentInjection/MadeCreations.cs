using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// The made types with services a file creates, in every form the rewriter changes or refuses: <c>new X(...)</c>; a target-typed
/// <c>new(...)</c> (the type the syntax gives it, or each made type an untyped one may build); <c>Activator.CreateInstance</c> of a literal
/// type, also through a using alias of the Activator type; <c>Activator.CreateInstance&lt;T&gt;()</c> of a type parameter constrained to made
/// content or a type it derives from; and an Activator call by type cast to such a type. A using alias of a made type is that type. A refused
/// file keeps each of these as written, so the runner holds the types they name.
/// </summary>
internal static class MadeCreations
{
    public static IReadOnlySet<string> Names(TreeFile file, IReadOnlyDictionary<string, ContentClass> made, Func<DeclarationIndex> declarations)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (made.Count == 0)
            return names;

        void AddNamed(TypeSyntax? type)
        {
            var name = type == null ? null : SyntaxHelpers.BaseClassName(type);
            if (name != null && !made.ContainsKey(name) && type is IdentifierNameSyntax && SyntaxHelpers.AliasTarget(file.Root, name) is { } aliased)
                name = aliased;
            if (name != null && made.ContainsKey(name))
                names.Add(name);
        }

        // Each made type that is the named type or derives from it.
        void AddBuilding(string target)
        {
            foreach (var type in made.Values.Where(type => type.Name == target || declarations().Ancestors(type.Name).Contains(target)))
                names.Add(type.Name);
        }

        bool? namesMade = null;
        foreach (var creation in file.Root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
        {
            switch (creation)
            {
                case ObjectCreationExpressionSyntax explicitCreation:
                    AddNamed(explicitCreation.Type);
                    break;
                case ImplicitObjectCreationExpressionSyntax implicitCreation when TargetTyping.TargetType(implicitCreation) is { } targetType:
                    AddNamed(targetType);
                    break;
                case ImplicitObjectCreationExpressionSyntax untyped:
                    // The rewriter refuses one the syntax cannot type only in a file that names made content in code (ContentRewriter.RewriteUses).
                    namesMade ??= file.Root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && made.ContainsKey(token.ValueText));
                    if (!namesMade.Value)
                        break;
                    foreach (var type in made.Values.Where(type => ContentRewriter.MayBuildMade(untyped, new Dictionary<string, ContentClass> { [type.Name] = type }, declarations)))
                        names.Add(type.Name);
                    break;
            }
        }

        foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "CreateInstance" } activator ||
                !SyntaxHelpers.IsActivatorType(activator.Expression) &&
                !(activator.Expression is IdentifierNameSyntax alias && SyntaxHelpers.IsActivatorAlias(file.Root, alias.Identifier.ValueText)))
            {
                continue;
            }

            var literal = activator.Name is GenericNameSyntax { TypeArgumentList.Arguments: [var argument] } ? argument
                : invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression is TypeOfExpressionSyntax typeOf ? typeOf.Type : null;
            if (literal != null)
            {
                AddNamed(literal);
                if (activator.Name is GenericNameSyntax && SyntaxHelpers.SimpleName(literal) is { } parameter)
                {
                    foreach (var constraint in Constraints(invocation, parameter))
                        AddBuilding(constraint);
                }

                continue;
            }

            SyntaxNode outer = invocation;
            while (outer.Parent is ParenthesizedExpressionSyntax || outer.Parent is PostfixUnaryExpressionSyntax postfix && postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression))
                outer = outer.Parent;
            var target = outer.Parent switch
            {
                CastExpressionSyntax cast => cast.Type,
                BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression) && binary.Left == outer => binary.Right as TypeSyntax,
                _ => null
            };
            if (target != null && SyntaxHelpers.SimpleName(target) is { } targetName)
                AddBuilding(targetName);
        }

        return names;
    }

    /// <summary>The types the constraints of the type parameter <paramref name="parameter"/> name, on the method, local function or type that declares it.</summary>
    private static IEnumerable<string> Constraints(SyntaxNode site, string parameter)
    {
        foreach (var ancestor in site.Ancestors())
        {
            var (parameters, clauses) = ancestor switch
            {
                MethodDeclarationSyntax method => (method.TypeParameterList, method.ConstraintClauses),
                LocalFunctionStatementSyntax local => (local.TypeParameterList, local.ConstraintClauses),
                TypeDeclarationSyntax type => (type.TypeParameterList, type.ConstraintClauses),
                _ => (null, default)
            };
            if (parameters == null || parameters.Parameters.All(candidate => candidate.Identifier.ValueText != parameter))
                continue;

            return clauses.Where(clause => clause.Name.Identifier.ValueText == parameter).SelectMany(clause => clause.Constraints).OfType<TypeConstraintSyntax>()
                .Select(constraint => SyntaxHelpers.BaseClassName(constraint.Type)).OfType<string>().ToList();
        }

        return Array.Empty<string>();
    }
}
