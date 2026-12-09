using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// Where the type of a target-typed <c>new(...)</c> the syntax cannot type comes from, as the names written there: the method and
/// receiver it is passed to (<c>Use</c> in <c>Use(new())</c>), the member it is assigned to, the type of a creation or array it is an
/// element of, the declared type of a variable, parameter or function it initializes or returns. The walk goes outward through what
/// passes a type on unchanged (parentheses, <c>!</c>, a conditional or switch arm, <c>??</c>, a tuple, a collection initializer or
/// expression of an untyped creation, a lambda) and takes the names of each such step's other operands too, from which C# may infer
/// the type. Null when the creation sits anywhere else, and its type may come from anything the file names.
/// </summary>
internal static class CreationAnchors
{
    public static IReadOnlySet<string>? Of(ImplicitObjectCreationExpressionSyntax creation)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        SyntaxNode node = creation;
        while (true)
        {
            var parent = node.Parent;
            switch (parent)
            {
                case ParenthesizedExpressionSyntax:
                case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                case CheckedExpressionSyntax:
                    node = parent;
                    continue;

                case ConditionalExpressionSyntax conditional when node != conditional.Condition:
                    Add(names, node == conditional.WhenTrue ? conditional.WhenFalse : conditional.WhenTrue);
                    node = parent;
                    continue;

                case BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression) && node == coalesce.Right:
                    Add(names, coalesce.Left);
                    node = parent;
                    continue;

                case SwitchExpressionArmSyntax arm when node == arm.Expression && arm.Parent is SwitchExpressionSyntax switchExpression:
                    foreach (var other in switchExpression.Arms.Where(other => other != arm))
                        Add(names, other.Expression);
                    node = switchExpression;
                    continue;

                case ParenthesizedLambdaExpressionSyntax or SimpleLambdaExpressionSyntax when node == ((LambdaExpressionSyntax)parent).ExpressionBody:
                    node = parent;
                    continue;

                case ExpressionElementSyntax { Parent: CollectionExpressionSyntax collection }:
                    AddOthers(names, collection.Elements, parent);
                    node = collection;
                    continue;

                case InitializerExpressionSyntax initializer:
                    // An element of a collection or array initializer, or the key or value of a dictionary element ({ key, value }).
                    var owner = initializer.IsKind(SyntaxKind.ComplexElementInitializerExpression) ? initializer.Parent?.Parent : initializer.Parent;
                    foreach (var other in initializer.Expressions.Where(other => other != node))
                        Add(names, other);
                    switch (owner)
                    {
                        case ImplicitObjectCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax or ImplicitStackAllocArrayCreationExpressionSyntax:
                            node = owner;
                            continue;
                        case ObjectCreationExpressionSyntax explicitCreation:
                            Add(names, explicitCreation.Type);
                            return names;
                        case ArrayCreationExpressionSyntax array:
                            Add(names, array.Type);
                            return names;
                        case EqualsValueClauseSyntax equals:
                            return Declared(equals, names);
                        default:
                            return null;
                    }

                case AssignmentExpressionSyntax assignment when node == assignment.Right:
                    Add(names, assignment.Left);
                    // An indexer in an object initializer ([key] = new()) is one of the created type's.
                    if (assignment.Left is ImplicitElementAccessSyntax && assignment.Parent is InitializerExpressionSyntax { Parent: { } created })
                    {
                        if (created is ObjectCreationExpressionSyntax explicitOwner)
                        {
                            Add(names, explicitOwner.Type);
                            return names;
                        }

                        if (created is not ImplicitObjectCreationExpressionSyntax)
                            return null;
                        node = created;
                        continue;
                    }

                    return names;

                case EqualsValueClauseSyntax equals:
                    return Declared(equals, names);

                case ArgumentSyntax argument:
                    switch (argument.Parent)
                    {
                        case ArgumentListSyntax { Parent: InvocationExpressionSyntax invocation } list:
                            AddOthers(names, list.Arguments, argument);
                            Add(names, invocation.Expression);
                            return names;
                        case ArgumentListSyntax { Parent: ObjectCreationExpressionSyntax explicitCreation } list:
                            AddOthers(names, list.Arguments, argument);
                            Add(names, explicitCreation.Type);
                            return names;
                        case ArgumentListSyntax { Parent: ImplicitObjectCreationExpressionSyntax implicitCreation } list:
                            AddOthers(names, list.Arguments, argument);
                            node = implicitCreation;
                            continue;
                        case ArgumentListSyntax { Parent: ConstructorInitializerSyntax initializer } list when initializer.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() is { } declaring:
                            AddOthers(names, list.Arguments, argument);
                            names.Add(declaring.Identifier.ValueText);
                            foreach (var baseType in declaring.BaseList?.Types ?? default)
                                Add(names, baseType.Type);
                            return names;
                        case ArgumentListSyntax { Parent: PrimaryConstructorBaseTypeSyntax baseType } list:
                            AddOthers(names, list.Arguments, argument);
                            Add(names, baseType.Type);
                            return names;
                        case BracketedArgumentListSyntax { Parent: ElementAccessExpressionSyntax access } list:
                            AddOthers(names, list.Arguments, argument);
                            Add(names, access.Expression);
                            return names;
                        case TupleExpressionSyntax tuple:
                            AddOthers(names, tuple.Arguments, argument);
                            node = tuple;
                            continue;
                        default:
                            return null;
                    }

                case CastExpressionSyntax cast:
                    Add(names, cast.Type);
                    return names;

                case ArrowExpressionClauseSyntax:
                case ReturnStatementSyntax:
                case YieldStatementSyntax:
                    switch (parent.Ancestors().FirstOrDefault(ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or BaseMethodDeclarationSyntax or
                                BasePropertyDeclarationSyntax))
                    {
                        case AnonymousFunctionExpressionSyntax function:
                            node = function;
                            continue;
                        case LocalFunctionStatementSyntax local:
                            Add(names, local.ReturnType);
                            return names;
                        case MethodDeclarationSyntax method:
                            Add(names, method.ReturnType);
                            return names;
                        case OperatorDeclarationSyntax declaredOperator:
                            Add(names, declaredOperator.ReturnType);
                            return names;
                        case ConversionOperatorDeclarationSyntax conversion:
                            Add(names, conversion.Type);
                            return names;
                        case BasePropertyDeclarationSyntax property:
                            Add(names, property.Type);
                            return names;
                        default:
                            return null;
                    }

                default:
                    return null;
            }
        }
    }

    // A field, property, local or parameter initialized with the creation: its declared type.
    private static IReadOnlySet<string>? Declared(EqualsValueClauseSyntax equals, HashSet<string> names)
    {
        var type = equals.Parent switch
        {
            VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } => declaration.Type,
            PropertyDeclarationSyntax property => property.Type,
            ParameterSyntax parameter => parameter.Type,
            _ => null
        };
        if (type == null || type is IdentifierNameSyntax { IsVar: true })
            return null;
        Add(names, type);
        return names;
    }

    private static void AddOthers<T>(HashSet<string> names, SeparatedSyntaxList<T> items, SyntaxNode except) where T : SyntaxNode
    {
        foreach (var item in items.Where(item => item != except))
            Add(names, item);
    }

    private static void Add(HashSet<string> names, SyntaxNode? node)
    {
        if (node != null)
            names.UnionWith(node.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Select(simple => simple.Identifier.ValueText));
    }
}
