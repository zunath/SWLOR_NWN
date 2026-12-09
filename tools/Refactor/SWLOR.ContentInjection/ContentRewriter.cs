using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// The forward conversion of one file (MaintainabilityRefactorContentInjection.md, "Singleton content", "Made content", "Creation
/// sites that change"). Works on the syntax tree and changes only the text it must, so it can run again on every sync:
/// <list type="bullet">
/// <item>a converted class gets a private get-only property per service it reaches, named like the old <c>GameServices</c> property
/// (<c>&lt;Name&gt;Service</c> when the class has a member of that name), a constructor that sets them (or each existing constructor
/// gains them, forwarding a converted base's), and loses <c>GameServices.</c>; a singleton also loses <c>static</c> on the class and on
/// every member that reaches a service, and its self-qualified calls to them;</item>
/// <item><c>new X(values)</c> of a made type with services becomes <c>Content.Create&lt;X, A...&gt;(values)</c> with the arguments as
/// written; a class copying itself passes its own services; the creator gets <c>Content</c>: injected in converted content, the
/// temporary <c>GameServices.Content</c> in code not converted yet, a fixture property from its own container in a unit test;</item>
/// <item>a unit test that calls a member of a converted singleton gets a fixture property of the singleton from its container.</item>
/// </list>
/// What needs a person is refused, and a file with a refusal is left as it was.
/// </summary>
internal static class ContentRewriter
{
    public const string AccessorNamespace = "SWLOR.Game.Server.Composition";
    public const string UsingStatic = "using static " + AccessorNamespace + ".GameServices;";
    public const string ContainerType = "FacadeContainer";
    public const string TestContentNamespace = "SWLOR.Game.Server.Tests.Support";
    public const string TestContentProject = "SWLOR.Game.Server.Tests/";
    public const string WithoutServices = "WithoutServices";

    /// <summary>The project <c>MasterCopy.ps1</c> reverses (<see cref="ReverseRewriter"/>) to compile it against master.</summary>
    public const string CharacterizationProject = "SWLOR.Game.Server.CharacterizationTests/";

    // new followed by its argument list: a target-typed creation (new(), new (1)), which names no type.
    private static readonly Regex ImplicitNew = new(@"\bnew\s*\(", RegexOptions.Compiled);

    public static FileRewrite Apply(TreeFile file, ContentAnalysis analysis, bool converted, Func<TypeDirectory> types, Func<DeclarationIndex> declarations)
    {
        var text = file.Text;
        var eol = file.Source.LineEnding;
        var edits = new List<TextEdit>();
        var refusals = new List<Refusal>();
        var usings = new SortedSet<string>(StringComparer.Ordinal);
        var fixtureLines = new Dictionary<ClassDeclarationSyntax, List<string>>();
        var needsAccessorImport = false;
        var untaken = new List<(string Singleton, Refusal Caller)>();
        var classes = converted ? analysis.Classes.Where(type => type.InFile(file)).ToArray() : Array.Empty<ContentClass>();

        foreach (var type in classes)
        {
            refusals.AddRange(type.Refusals);
            if (type.Refusals.Count == 0)
                Convert(type, file, analysis, edits, usings, refusals, eol);
        }

        var made = analysis.MadeWithServices;
        if (made.Count > 0 && text.Contains("CreateInstance", StringComparison.Ordinal))
            RefuseCreationByType(file, made, refusals, declarations);
        if (made.Count > 0)
            RefuseNewConstrained(file, made, refusals, declarations);
        // Every factory call of the syntax is checked, however it is spaced (Content. Create<X>), as the reverse reads them all.
        if (file.RelativePath.StartsWith(CharacterizationProject, StringComparison.Ordinal))
            RefuseIrreversibleCreates(file, made, types, refusals);
        var fixtureCallers = new List<(string Singleton, MemberAccessExpressionSyntax Access)>();
        if (made.Count > 0 || analysis.Singletons.Any())
            RewriteUses(file, analysis, made, classes, edits, refusals, usings, fixtureLines, ref needsAccessorImport, types, declarations, untaken, fixtureCallers);

        // A file that another project compiles too (a Compile item links it) is rewritten for the project the tool reads it with, and the
        // other may not build what that writes (it lacks the services, or the fixture lines a test project gets). Each other converted
        // project reads it again with its own kind and usings: what that reading would change or refuse refuses the file here.
        foreach (var view in file.Views)
        {
            var other = Apply(view, analysis, converted, types, declarations);
            refusals.AddRange(other.Refusals);
            untaken.AddRange(other.Untaken);
        }

        if (file.SharedWith.Count > 0 && (edits.Count > 0 || fixtureLines.Count > 0 || needsAccessorImport || usings.Count > 0))
        {
            refusals.Add(file.Refuse(file.Root, $"{string.Join(", ", file.SharedWith)} compile(s) this file too, and the tool rewrites it for one project only: " +
                                                "convert it by hand, or give each project its own file."));
        }

        // The fixture property that lets such a caller take the singleton is written only with the rest of the file; a refused file is
        // left as it is, so those callers are untaken too.
        if (refusals.Count > 0)
        {
            foreach (var (singletonName, access) in fixtureCallers)
            {
                var caller = file.Refuse(access, $"{access.Expression}.{access.Name.Identifier.ValueText} becomes an instance member, and this file is left unchanged because it is refused: convert the caller in the same wave.");
                refusals.Add(caller);
                untaken.Add((singletonName, caller));
            }
        }

        foreach (var (classSyntax, lines) in fixtureLines)
        {
            var indent = MemberIndent(text, classSyntax);
            var at = SyntaxHelpers.NextLineStart(text, classSyntax.OpenBraceToken.SpanStart);
            edits.Add(new TextEdit(at, 0, string.Concat(lines.Select(line => indent + line + eol + eol))));
        }

        // What the file sees is read as one set (usings it adds, names it writes bare or qualified), so a file whose namespace bodies see
        // different usings is not written.
        if ((refusals.Count > 0 || edits.Count > 0 || needsAccessorImport || usings.Count > 0) && TypeDirectory.ScopeBreak(file) is { } scopeBreak)
        {
            refusals.Add(file.Refuse(scopeBreak, "The file declares types in more than one namespace body (sibling namespaces, or a type outside the innermost one), so what each " +
                                                 "sees depends on where it is, and the tool reads a file's usings as one set: split the file first."));
        }

        if (refusals.Count > 0 || edits.Count == 0 && !needsAccessorImport && usings.Count == 0)
            return new FileRewrite(text, refusals, 0, untaken);

        var visible = TypeDirectory.VisibleNamespaces(file);
        var usingLines = usings.Where(space => !visible.Contains(space)).Select(space => "using " + space + ";").ToList();
        var hasAccessorImport = file.ImportsGameServicesGlobally || text.Contains(UsingStatic, StringComparison.Ordinal);
        if (needsAccessorImport && !hasAccessorImport)
            usingLines.Add(UsingStatic);

        if (classes.Any(Converts) && !StillNeedsAccessor(file, analysis, classes))
            RemoveAccessorImport(file, edits);

        if (usingLines.Count > 0)
        {
            var at = UsingInsertPoint(file);
            edits.Add(new TextEdit(at, 0, string.Concat(usingLines.Select(line => line + eol)) + (at == 0 ? eol : string.Empty)));
        }

        return new FileRewrite(TextEdit.Apply(text, edits), refusals, edits.Count, untaken);
    }

    /// <summary>
    /// The edits that convert the part of one class in <paramref name="file"/>: <c>static</c> and the <c>GameServices</c> prefix go in
    /// every part; the properties and a new constructor go in the primary part, and each constructor gains its services where it is.
    /// </summary>
    private static void Convert(ContentClass type, TreeFile file, ContentAnalysis analysis, List<TextEdit> edits, SortedSet<string> usings, List<Refusal> refusals, string eol)
    {
        var text = file.Text;
        var members = type.Members.Where(member => ContentClass.IsIn(member.Node, file)).ToList();
        if (type.IsSingleton)
        {
            foreach (var part in type.Parts.Where(part => part.File == file))
            {
                RemoveStatic(part.Syntax.Modifiers, edits, text);

                // A public class takes the singleton through its public constructor, which the factory calls: the singleton is public too.
                var internalModifier = part.Syntax.Modifiers.FirstOrDefault(modifier => modifier.IsKind(SyntaxKind.InternalKeyword));
                var takenByPublic = analysis.Classes.Any(other => other != type && other.Needed.Contains(type.Name) && other.Refusals.Count == 0 && IsPublic(other));
                if (internalModifier.RawKind != 0 && !part.Syntax.Modifiers.Any(SyntaxKind.ProtectedKeyword) && takenByPublic)
                {
                    edits.Add(new TextEdit(internalModifier.SpanStart, internalModifier.Span.Length, "public"));
                }
                else if (takenByPublic && SyntaxHelpers.IsTopLevel(part.Syntax) &&
                         !part.Syntax.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword) || modifier.IsKind(SyntaxKind.InternalKeyword) ||
                                                                modifier.IsKind(SyntaxKind.PrivateKeyword) || modifier.IsKind(SyntaxKind.ProtectedKeyword)))
                {
                    // Internal by default: the public constructor that takes it needs it public.
                    var first = part.Syntax.Modifiers.Count > 0 ? part.Syntax.Modifiers[0].SpanStart : part.Syntax.Keyword.SpanStart;
                    edits.Add(new TextEdit(first, 0, "public "));
                }
            }

            foreach (var member in members.Where(member => member.IsStatic && type.InstanceMembers.Contains(member.Name)))
                RemoveStatic(member.Node.Modifiers, edits, text);
        }
        else
        {
            foreach (var member in members.Where(member => member.IsStatic && type.StaticToInstance.Contains(member.Name)))
                RemoveStatic(member.Node.Modifiers, edits, text);
        }

        var becomeInstance = type.IsSingleton ? type.InstanceMembers : type.StaticToInstance;
        foreach (var member in members)
        {
            foreach (var access in member.ExplicitAccesses)
            {
                if (analysis.Names.TryGet(access.Name.Identifier.ValueText, out var service))
                    edits.Add(new TextEdit(access.SpanStart, access.Span.Length, type.PropertyName(service)));
            }

            foreach (var reference in member.OwnReferences.Where(reference => reference.Qualified && becomeInstance.Contains(reference.Member)))
                edits.Add(new TextEdit(reference.Node.SpanStart, reference.Node.Span.Length, reference.Member));

            // A static local function or lambda that declares a local named like a service: which reads are the service and which the local
            // depends on scope, which the tool does not resolve.
            var shadowing = member.Node.DescendantNodes().Where(node => node is LocalFunctionStatementSyntax local && local.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                                                                       node is AnonymousFunctionExpressionSyntax lambda && lambda.Modifiers.Any(SyntaxKind.StaticKeyword))
                .FirstOrDefault(node => SyntaxHelpers.DeclaredLocals(node).Any(type.Needed.Contains));
            if (shadowing != null)
            {
                refusals.Add(file.Refuse(shadowing, $"A static local function or lambda in {type.Name} declares a local named like a service it reads: rename the local first."));
                continue;
            }

            if (!member.IsStatic || becomeInstance.Contains(member.Name))
                RemoveStaticFromLocalFunctions(member.Node, type.Needed, becomeInstance, edits, text);
        }

        if (!type.IsSingleton && !type.IsMadeWithServices)
            return;

        var desired = type.IsSingleton
            ? type.Needed.Select(name => analysis.Names.TryGet(name, out var service) ? service : null).OfType<ServiceName>().ToList()
            : type.CtorServices;
        var own = desired.Where(service => type.Needed.Contains(service.Name)).ToList();
        var baseServices = type.Base?.CtorServices ?? new List<ServiceName>();
        var newProperties = own.Where(service => type.Injected.Values.All(held => held.Name != service.Name)).ToList();
        var primary = type.File == file;
        if (primary)
        {
            // The properties go in the primary part only; another part names the services through them.
            foreach (var service in newProperties)
                usings.Add(service.Namespace);
        }

        var indent = primary ? MemberIndent(text, type.Syntax) : string.Empty;
        var propertyLines = primary ? newProperties.Select(service => $"{indent}private {service.Type} {type.PropertyName(service)} {{ get; }}{eol}").ToList() : new List<string>();
        var constructors = type.AllMembers.OfType<ConstructorDeclarationSyntax>().Where(constructor => !constructor.Modifiers.Any(SyntaxKind.StaticKeyword)).ToArray();

        if (constructors.Length == 0)
        {
            if (!primary)
                return;

            var block = new System.Text.StringBuilder();
            foreach (var line in propertyLines)
                block.Append(line);
            if (propertyLines.Count > 0)
                block.Append(eol);

            var access = type.Parts.Any(part => part.Syntax.Modifiers.Any(SyntaxKind.AbstractKeyword)) ? "protected" : "public";
            var parameters = string.Join(", ", desired.Select(service => $"{service.Type} {Parameter(type, service)}"));
            foreach (var service in desired)
                usings.Add(service.Namespace);
            block.Append($"{indent}{access} {type.Name}({parameters}){eol}");
            if (baseServices.Count > 0)
                block.Append($"{indent}    : base({string.Join(", ", baseServices.Select(service => Parameter(type, service)))}){eol}");
            block.Append($"{indent}{{{eol}");
            foreach (var service in own)
                block.Append($"{indent}    {type.PropertyName(service)} = {Parameter(type, service)};{eol}");
            block.Append($"{indent}}}{eol}{eol}");
            block.Append(CopyOverrides(type, indent, eol, usings));
            edits.Add(new TextEdit(PropertyInsertPoint(type, text), 0, block.ToString()));
            return;
        }

        // Once the conversion adds the services each constructor lacks, every one takes all of them ahead of its values, so two that take
        // the same values after different services become one signature, or two the content factory cannot tell apart.
        var serviceTypes = new HashSet<string>(desired.Select(service => service.Type), StringComparer.Ordinal) { ServiceName.ContentType };
        string Values(ConstructorDeclarationSyntax constructor) => string.Join(", ", constructor.ParameterList.Parameters
            .SkipWhile(parameter => parameter.Type != null && SyntaxHelpers.SimpleName(parameter.Type) is { } name && serviceTypes.Contains(name))
            .Select(parameter => (parameter.Modifiers.ToString() + " " + parameter.Type).Trim()));
        if (constructors.GroupBy(Values, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } clash)
        {
            var at = clash.FirstOrDefault(constructor => ContentClass.IsIn(constructor, file)) ?? (SyntaxNode)type.Parts.First(part => part.File == file).Syntax;
            refusals.Add(file.Refuse(at, $"Constructors of {type.Name} take the same values ({(clash.Key.Length == 0 ? "none" : clash.Key)}) after different services, and with the services " +
                                         "the conversion adds each would take them all: one signature, or two the content factory cannot tell apart. Merge them by hand."));
            return;
        }

        if (propertyLines.Count > 0)
            edits.Add(new TextEdit(PropertyInsertPoint(type, text), 0, string.Concat(propertyLines) + (type.Injected.Count == 0 ? eol : string.Empty)));

        foreach (var constructor in constructors.Where(constructor => ContentClass.IsIn(constructor, file)))
            ExtendConstructor(type, file, analysis, constructor, desired, own, baseServices, edits, refusals, usings, eol);

        if (primary && type.Copies.Count > 0)
        {
            // After the last constructor of the primary part: a blank line, then each override.
            var last = constructors.Where(constructor => ContentClass.IsIn(constructor, file)).OrderBy(constructor => constructor.SpanStart).LastOrDefault();
            var overrides = CopyOverrides(type, indent, eol, usings);
            edits.Add(last != null
                ? new TextEdit(SyntaxHelpers.NextLineStart(text, last.Span.End), 0, eol + overrides[..^eol.Length])
                : new TextEdit(PropertyInsertPoint(type, text), 0, overrides));
        }
    }

    /// <summary>The overrides of the copy methods <paramref name="type"/> gains, each building the type with the services it holds.</summary>
    private static string CopyOverrides(ContentClass type, string indent, string eol, SortedSet<string> usings)
    {
        var block = new System.Text.StringBuilder();
        var services = string.Join(", ", type.CtorServices.Select(type.PropertyName));
        foreach (var copy in type.Copies)
        {
            if (copy.Namespace != type.Namespace)
                usings.Add(copy.Namespace);
            block.Append($"{indent}{copy.Access} override {copy.ReturnType} {copy.Name}(){eol}{indent}{{{eol}{indent}    return new {type.Name}({services});{eol}{indent}}}{eol}{eol}");
        }

        return block.ToString();
    }

    /// <summary>
    /// True when a statement of the constructor itself (or its expression body) assigns <paramref name="parameter"/> to one of
    /// <paramref name="properties"/>: <c>Item = item;</c> or <c>this.Item = item;</c>. One inside a branch, a nested block, a lambda or a
    /// local function may not run, and an assignment to another member leaves the property unset.
    /// </summary>
    private static bool AssignsProperty(ConstructorDeclarationSyntax constructor, IReadOnlySet<string> properties, string parameter)
    {
        var expressions = constructor.ExpressionBody != null
            ? new[] { constructor.ExpressionBody.Expression }
            : constructor.Body?.Statements.OfType<ExpressionStatementSyntax>().Select(statement => statement.Expression) ?? Enumerable.Empty<ExpressionSyntax>();
        return expressions.OfType<AssignmentExpressionSyntax>().Any(assignment =>
            assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && assignment.Right is IdentifierNameSyntax right && right.Identifier.ValueText == parameter &&
            assignment.Left switch
            {
                IdentifierNameSyntax left => properties.Contains(left.Identifier.ValueText),
                MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax member } => properties.Contains(member.Identifier.ValueText),
                _ => false
            });
    }

    /// <summary>True when the class is declared <c>public</c>, so its constructors are reachable from anywhere.</summary>
    private static bool IsPublic(ContentClass type) => type.Parts.Any(part => part.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword));

    /// <summary>Adds the services a constructor lacks: parameters after those it has, forwarded to <c>this</c> or the base, assigned to the properties.</summary>
    private static void ExtendConstructor(ContentClass type, TreeFile file, ContentAnalysis analysis, ConstructorDeclarationSyntax constructor, IReadOnlyList<ServiceName> desired,
        IReadOnlyList<ServiceName> own, IReadOnlyList<ServiceName> baseServices, List<TextEdit> edits, List<Refusal> refusals, SortedSet<string> usings, string eol)
    {
        var text = file.Text;
        var parameters = constructor.ParameterList.Parameters;
        var serviceTypes = analysis.Names.Names.Values.Select(service => service.Type).ToHashSet(StringComparer.Ordinal);
        var existing = parameters.TakeWhile(parameter => parameter.Type != null && SyntaxHelpers.SimpleName(parameter.Type) is { } name && serviceTypes.Contains(name)).ToList();
        var existingTypes = existing.Select(parameter => SyntaxHelpers.SimpleName(parameter.Type!)).ToHashSet(StringComparer.Ordinal);

        // The content factory injects only the leading parameters of a registered type (written nullable or not): one after a value is a
        // value to it (the content check refuses that shape at startup), and the conversion would add the service ahead of the values a
        // second time. A nullable one ahead of them is injected, but the tool does not read it as the service it holds.
        bool Registered(ParameterSyntax parameter) =>
            parameter.Type is { } written && SyntaxHelpers.SimpleName(written is NullableTypeSyntax nullable ? nullable.ElementType : written) is { } name && serviceTypes.Contains(name);
        var firstValue = parameters.IndexOf(parameter => !Registered(parameter));
        if (firstValue >= 0 && parameters.Skip(firstValue).FirstOrDefault(Registered) is { } trailing)
        {
            refusals.Add(file.Refuse(constructor, $"A constructor of {type.Name} takes {trailing.Type} {trailing.Identifier.ValueText} after its values, a registered type the content factory " +
                                                  "injects only ahead of them: move it before the values by hand."));
            return;
        }

        if (parameters.FirstOrDefault(parameter => parameter.Type is NullableTypeSyntax && Registered(parameter)) is { } annotated)
        {
            refusals.Add(file.Refuse(constructor, $"A constructor of {type.Name} takes {annotated.Type} {annotated.Identifier.ValueText}, a registered type written nullable, which the tool " +
                                                  "does not read as its service: write it without ? by hand."));
            return;
        }

        // The content factory injects every leading parameter of a registered type, while the creations the tool writes pass whatever
        // follows the services the class takes as values: a registered type the class does not take would be both.
        if (type.IsMadeWithServices && existing.FirstOrDefault(parameter => desired.All(service => service.Type != SyntaxHelpers.SimpleName(parameter.Type!))) is { } stray)
        {
            refusals.Add(file.Refuse(constructor, $"A constructor of {type.Name} takes {stray.Type} {stray.Identifier.ValueText} before its values, a registered type {type.Name} does not take as a service: " +
                                                  "the content factory would inject it, so remove it or move it after the values by hand."));
            return;
        }

        foreach (var parameter in existing)
        {
            var held = own.FirstOrDefault(service => service.Type == SyntaxHelpers.SimpleName(parameter.Type!));
            if (held != null && type.Injected.Values.All(injected => injected.Name != held.Name))
            {
                refusals.Add(file.Refuse(constructor, $"A constructor of {type.Name} takes {held.Type} but never assigns it to a property, and the conversion adds one: assign {parameter.Identifier.ValueText} by hand."));
                return;
            }

            // The property exists, but this constructor has to put the parameter in it (or hand it to another constructor that does).
            if (held != null && constructor.Initializer?.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword) != true &&
                !AssignsProperty(constructor, type.Injected.Where(entry => entry.Value.Name == held.Name).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal), parameter.Identifier.ValueText))
            {
                refusals.Add(file.Refuse(constructor, $"A constructor of {type.Name} takes {held.Type} but does not assign it to its property: assign {parameter.Identifier.ValueText} by hand."));
                return;
            }
        }

        var missing = desired.Where(service => !existingTypes.Contains(service.Type)).ToList();

        // A base constructor that gains services takes them ahead of its values, so every service of the base has to reach base(...):
        // passed there already, among the leading arguments, by the parameter that holds it; or one this constructor gains, which the
        // conversion adds to base(...) (to the base(...) it writes when there is none, which names a parameter this constructor already
        // has by its usual name). base(), base(id) and no initializer pass none of those this constructor already has.
        if (baseServices.Count > 0 && constructor.Initializer?.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword) != true)
        {
            var reaching = (constructor.Initializer?.ArgumentList.Arguments.AsEnumerable() ?? Enumerable.Empty<ArgumentSyntax>())
                .Select(argument => argument.Expression is IdentifierNameSyntax identifier
                    ? existing.FirstOrDefault(parameter => parameter.Identifier.ValueText == identifier.Identifier.ValueText)
                    : null)
                .TakeWhile(parameter => parameter != null)
                .Select(parameter => SyntaxHelpers.SimpleName(parameter!.Type!)!)
                .Concat(missing.Select(service => service.Type))
                .ToHashSet(StringComparer.Ordinal);
            if (constructor.Initializer == null && baseServices.Any(service => missing.Any(gained => gained.Name == service.Name)))
            {
                reaching.UnionWith(baseServices.Where(service => existing.Any(parameter =>
                    SyntaxHelpers.SimpleName(parameter.Type!) == service.Type && parameter.Identifier.Text == Parameter(type, service))).Select(service => service.Type));
            }

            if (baseServices.FirstOrDefault(service => !reaching.Contains(service.Type)) is { } unpassed)
            {
                refusals.Add(file.Refuse(constructor, $"A constructor of {type.Name} does not pass {unpassed.Type} among the first arguments of base(...), and its base takes it as a service " +
                                                      "ahead of its values: pass them through base(...) by hand."));
                return;
            }
        }

        if (missing.Count == 0)
        {
            // Chained to a constructor that gains services: pass the ones this constructor already holds.
            if (constructor.Initializer is { } chain && chain.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword))
            {
                var passedNames = chain.ArgumentList.Arguments
                    .TakeWhile(argument => argument.Expression is IdentifierNameSyntax identifier && existing.Any(parameter => parameter.Identifier.ValueText == identifier.Identifier.ValueText))
                    .Select(argument => ((IdentifierNameSyntax)argument.Expression).Identifier.ValueText).ToList();
                var notPassed = existing.Where(parameter => !passedNames.Contains(parameter.Identifier.ValueText)).Select(parameter => parameter.Identifier.ValueText).ToList();
                if (notPassed.Count > 0)
                    InsertArguments(chain.ArgumentList, passedNames.Count, notPassed, edits);
            }

            return;
        }

        foreach (var service in missing)
        {
            var name = Parameter(type, service);
            if (parameters.Any(parameter => parameter.Identifier.ValueText == name.TrimStart('@')))
            {
                refusals.Add(file.Refuse(constructor, $"A constructor of {type.Name} already has a parameter named {name}: rename it first."));
                return;
            }
        }

        var added = string.Join(", ", missing.Select(service => $"{service.Type} {Parameter(type, service)}"));
        foreach (var service in missing)
            usings.Add(service.Namespace);
        if (existing.Count > 0)
            edits.Add(new TextEdit(existing[^1].Span.End, 0, ", " + added));
        else if (parameters.Count > 0)
            edits.Add(new TextEdit(parameters[0].SpanStart, 0, added + ", "));
        else
            edits.Add(new TextEdit(constructor.ParameterList.OpenParenToken.Span.End, 0, added));

        var initializer = constructor.Initializer;
        if (initializer != null && initializer.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword))
        {
            InsertArguments(initializer.ArgumentList, existing.Count, missing.Select(service => Parameter(type, service)), edits);
            return;
        }

        var baseMissing = missing.Where(service => baseServices.Any(baseService => baseService.Name == service.Name)).ToList();
        if (baseMissing.Count > 0)
        {
            if (initializer != null)
            {
                var passed = initializer.ArgumentList.Arguments.TakeWhile(argument =>
                    argument.Expression is IdentifierNameSyntax identifier && existing.Any(parameter => parameter.Identifier.ValueText == identifier.Identifier.ValueText)).Count();
                InsertArguments(initializer.ArgumentList, passed, baseMissing.Select(service => Parameter(type, service)), edits);
            }
            else
            {
                edits.Add(new TextEdit(constructor.ParameterList.Span.End, 0,
                    $" : base({string.Join(", ", baseServices.Select(service => Parameter(type, service)))})"));
            }
        }

        var assigned = missing.Where(service => own.Any(ownService => ownService.Name == service.Name)).ToList();
        if (assigned.Count > 0 && constructor.ExpressionBody != null)
        {
            // `X(...) => expression;` becomes a body that sets the services, then runs the expression.
            var indentation = SyntaxHelpers.IndentAt(text, constructor.SpanStart);
            var from = (SyntaxNode?)constructor.Initializer ?? constructor.ParameterList;
            var block = new System.Text.StringBuilder();
            block.Append($"{eol}{indentation}{{{eol}");
            foreach (var service in assigned)
                block.Append($"{indentation}    {type.PropertyName(service)} = {Parameter(type, service)};{eol}");
            block.Append($"{indentation}    ");

            // Only the text before the expression and after its semicolon change, so an edit inside the expression still applies.
            edits.Add(new TextEdit(from.Span.End, constructor.ExpressionBody.Expression.SpanStart - from.Span.End, block.ToString()));
            edits.Add(new TextEdit(constructor.SemicolonToken.Span.End, 0, $"{eol}{indentation}}}"));
            return;
        }

        if (assigned.Count == 0 || constructor.Body == null)
            return;

        var body = constructor.Body;
        var bodyIndent = SyntaxHelpers.IndentAt(text, body.OpenBraceToken.SpanStart) + "    ";
        var lastAssignment = body.Statements.TakeWhile(statement => statement is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { Left: IdentifierNameSyntax left } } &&
                                                                    type.Injected.ContainsKey(left.Identifier.ValueText)).LastOrDefault();
        var at = SyntaxHelpers.NextLineStart(text, lastAssignment?.Span.End ?? body.OpenBraceToken.SpanStart);
        edits.Add(new TextEdit(at, 0, string.Concat(assigned.Select(service => $"{bodyIndent}{type.PropertyName(service)} = {Parameter(type, service)};{eol}"))));
    }

    private static void InsertArguments(ArgumentListSyntax list, int after, IEnumerable<string> names, List<TextEdit> edits)
    {
        var text = string.Join(", ", names);
        var arguments = list.Arguments;
        if (after > 0)
            edits.Add(new TextEdit(arguments[after - 1].Span.End, 0, ", " + text));
        else if (arguments.Count > 0)
            edits.Add(new TextEdit(arguments[0].SpanStart, 0, text + ", "));
        else
            edits.Add(new TextEdit(list.OpenParenToken.Span.End, 0, text));
    }

    /// <summary>Creation sites, Activator sites, singleton callers and subclasses of converted made types anywhere in the file.</summary>
    private static void RewriteUses(TreeFile file, ContentAnalysis analysis, IReadOnlyDictionary<string, ContentClass> made, IReadOnlyList<ContentClass> converted,
        List<TextEdit> edits, List<Refusal> refusals, SortedSet<string> usings, Dictionary<ClassDeclarationSyntax, List<string>> fixtureLines,
        ref bool needsAccessorImport, Func<TypeDirectory> types, Func<DeclarationIndex> declarations, List<(string Singleton, Refusal Caller)> untaken,
        List<(string Singleton, MemberAccessExpressionSyntax Access)> fixtureCallers)
    {
        var text = file.Text;
        var rewritten = made.Keys.Concat(analysis.Singletons.Select(type => type.Name)).ToList();

        // A global using alias of the project (in another file, or a Using item) names made content or a singleton without its name.
        var aliasNames = SyntaxHelpers.ProjectAliases.TryGetValue(file.Root.SyntaxTree, out var aliases)
            ? aliases.Where(directive => directive.Alias != null && rewritten.Any(name => directive.NamespaceOrType.ToString().Contains(name, StringComparison.Ordinal)))
                .Select(directive => directive.Alias!.Name.Identifier.ValueText)
            : Enumerable.Empty<string>();
        var mentions = rewritten.Concat(aliasNames).Any(name => text.Contains(name, StringComparison.Ordinal));

        // A using static of a singleton that converts (the file's own, or a global one of its project) imports its members by simple name.
        var imports = file.Root.DescendantNodes().OfType<UsingDirectiveSyntax>().Where(directive => directive.StaticKeyword.ValueText.Length > 0)
            .Concat(SyntaxHelpers.ProjectStaticUsings.TryGetValue(file.Root.SyntaxTree, out var projectStatics) ? projectStatics : Enumerable.Empty<UsingDirectiveSyntax>())
            .Select(directive => (Directive: directive,
                                  Singleton: SyntaxHelpers.SimpleName(directive.NamespaceOrType) is { } importedName && analysis.ByName.TryGetValue(importedName, out var importedType) &&
                                             importedType.IsSingleton && importedType.Refusals.Count == 0 ? importedType : null))
            .Where(import => import.Singleton != null)
            .ToList();

        // A target-typed new() names no type, so a file that names no made content may still build it (Use(new()) for a Use declared
        // in another file, or reached through using static).
        if (!mentions && imports.Count == 0 && !(made.Count > 0 && ImplicitNew.IsMatch(text)))
            return;

        // A bare use of a member such an import brings in, which becomes an instance member, is a caller the rewrite does not reach: once
        // the member is an instance member the import no longer brings it, and the name may bind another overload that stays static. It
        // is refused, and the singleton stays static until the caller converts.
        foreach (var (directive, imported) in imports)
        {
            var parts = imported!.Parts.Select(part => part.Syntax).ToHashSet();
            foreach (var identifier in file.Root.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                var name = identifier.Identifier.ValueText;
                if (!imported.InstanceMembers.Contains(name) || !ImportedUse(identifier) || identifier.Ancestors().OfType<ClassDeclarationSyntax>().Any(parts.Contains))
                    continue;

                var refusal = file.Refuse(identifier, $"{imported.Name}.{name} becomes an instance member, and this caller reaches it through using static {directive.NamespaceOrType}: " +
                                                      "convert the caller in the same wave.");
                refusals.Add(refusal);
                untaken.Add((imported.FullName, refusal));
            }
        }

        // A name used on its own (a call, a read, the start of a member access), not the member of another receiver, a qualified name or a label.
        static bool ImportedUse(IdentifierNameSyntax identifier) =>
            !identifier.Ancestors().OfType<UsingDirectiveSyntax>().Any() &&
            identifier.Parent switch
            {
                MemberAccessExpressionSyntax access => access.Expression == identifier,
                QualifiedNameSyntax or AliasQualifiedNameSyntax or MemberBindingExpressionSyntax or NameColonSyntax or NameEqualsSyntax => false,
                _ => true
            };

        var declaredHere = file.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Select(type => type.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
        var convertedHere = converted.Where(Converts).SelectMany(type => type.Parts).Where(part => part.File == file).Select(part => part.Syntax).ToHashSet();

        foreach (var declaration in file.Root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            // A class of the converted list that is refused says why itself; this is for one the list leaves out.
            var baseName = declaration.BaseList?.Types.Select(baseType => SyntaxHelpers.BaseClassName(baseType.Type)).FirstOrDefault();
            if (baseName != null && made.TryGetValue(baseName, out var baseType) && !converted.Any(type => type.Parts.Any(part => part.Syntax == declaration)) && !baseType.InFile(file))
                refusals.Add(file.Refuse(declaration, $"{declaration.Identifier.ValueText} derives from {baseName}, which takes services: convert it in the same wave (list its file in tools/Refactor/ContentInjection.json)."));
        }

        foreach (var creation in file.Root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
        {
            var type = creation switch
            {
                ObjectCreationExpressionSyntax explicitCreation => explicitCreation.Type,
                ImplicitObjectCreationExpressionSyntax implicitCreation => TargetTyping.TargetType(implicitCreation),
                _ => null
            };

            if (type == null)
            {
                // A new() the tool cannot type builds made content only where it may get a made type (MayReachMade). A creation it misses
                // never compiles: made content has no constructor without its services.
                if (creation is ImplicitObjectCreationExpressionSyntax untyped && MayReachMade(untyped, file, made, declarations) && MayBuildMade(untyped, made, declarations))
                    refusals.Add(file.Refuse(creation, "A target-typed new() whose type the tool cannot tell: if it builds made content with services, write Content.Create by hand."));
                continue;
            }

            // A generic, array, tuple or predefined type is never made content.
            var typeName = SyntaxHelpers.SimpleName(type);
            if (typeName == null)
                continue;
            var typeText = type.ToString();

            // A using alias of the name binds where it is written, before a type the file imports: one of made content builds it under
            // an alias, which the rewrite does not follow, and one named like made content may stand for another type or be hidden by
            // a type of an enclosing namespace, which the tool does not resolve. Any other builds a type that is not made content.
            if (type is IdentifierNameSyntax && SyntaxHelpers.AliasDirective(type, typeName) is { } alias)
            {
                if (SyntaxHelpers.AliasTarget(type, typeName) is { } aliasTarget && made.ContainsKey(aliasTarget))
                    refusals.Add(file.Refuse(creation, $"{typeName} is a using alias of {aliasTarget}, which takes services, and the tool does not rewrite a creation through an alias: write Content.Create by hand."));
                else if (made.ContainsKey(typeName))
                    refusals.Add(file.Refuse(creation, $"{typeName} is also a using alias of {alias.NamespaceOrType} here, and the tool cannot tell which one this call binds: write Content.Create by hand if it is the made one."));
                continue;
            }

            if (!made.TryGetValue(typeName, out var target) || declaredHere.Contains(typeName) && !target.InFile(file))
                continue;

            // A type of the same name nested in this file (a partial part's file too) may be the one the call binds.
            if (file.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Any(declaration => declaration.Identifier.ValueText == typeName && !target.Parts.Any(part => part.Syntax == declaration)))
            {
                refusals.Add(file.Refuse(creation, $"{typeName} is also the name of a type declared in this file, and the tool cannot tell which one this call binds: write Content.Create by hand."));
                continue;
            }

            var binding = BindsMade(type, target, file, types(), declarations());
            if (binding == false)
                continue;
            if (binding == null)
            {
                refusals.Add(file.Refuse(creation, $"new {typeText}(...): the tool cannot tell whether {typeText} is {target.FullName}, which takes services (another type of the tree is named {typeName}, " +
                                                   "or the name is qualified relative to its file): write Content.Create by hand if it is."));
                continue;
            }

            var owner = creation.Ancestors().OfType<ClassDeclarationSyntax>().LastOrDefault();
            if (owner != null && owner.Identifier.ValueText == target.Name && target.InFile(file))
            {
                // A nested type holds none of the outer class's services (it has no implicit outer instance).
                if (creation.Ancestors().OfType<TypeDeclarationSyntax>().First() != owner)
                {
                    refusals.Add(file.Refuse(creation, $"{typeName} is created from a type nested in {owner.Identifier.ValueText}, which holds none of its services: build it with the content factory by hand."));
                    continue;
                }

                SelfCopy(target, owner, creation, edits, refusals);
                continue;
            }

            if (creation.ArgumentList?.Arguments.Any(argument => argument.NameColon != null) == true)
            {
                refusals.Add(file.Refuse(creation, $"new {typeName}(...) with named arguments: write Content.Create by hand."));
                continue;
            }

            if (creation.Initializer != null || creation.ArgumentList == null)
            {
                refusals.Add(file.Refuse(creation, $"new {typeName} with an object initializer: write Content.Create by hand."));
                continue;
            }

            if (PassesServices(target, creation.ArgumentList))
                continue;

            var values = ValueTypes(target, creation.ArgumentList.Arguments.Count, file, types, out var problem);
            if (values == null)
            {
                refusals.Add(file.Refuse(creation, $"new {typeName}(...): {problem}"));
                continue;
            }

            // A value type written here names what the creation's place binds first: a type parameter or a nested type of that name, or
            // in a project beside the server, a type that project declares (the directory holds the server's only).
            if (values.SelectMany(value => SyntaxHelpers.LeadingNames(SyntaxFactory.ParseTypeName(value)))
                    .FirstOrDefault(name => declarations().MayBindType(creation, name) || file.Kind != ProjectKind.Server && declarations().DeclaresOutsideServer(name)) is { } shadowed)
            {
                refusals.Add(file.Refuse(creation, $"new {typeName}(...): its value type {string.Join(", ", values.Where(value => SyntaxHelpers.LeadingNames(SyntaxFactory.ParseTypeName(value)).Contains(shadowed)))} " +
                                                   $"may name another type {shadowed} here (a type parameter, a nested type or a type of this project): write Content.Create by hand."));
                continue;
            }

            var factory = ProvideContent(file, analysis, creation, convertedHere, fixtureLines, refusals, ref needsAccessorImport);
            if (factory == null)
                continue;

            // Only `new X` changes: the argument list keeps its text, so a creation inside the arguments is rewritten on its own.
            var end = creation is ObjectCreationExpressionSyntax withType ? withType.Type.Span.End : creation.NewKeyword.Span.End;
            var generic = string.Join(", ", new[] { typeText! }.Concat(values));
            edits.Add(new TextEdit(creation.SpanStart, end - creation.SpanStart, $"{factory}.Create<{generic}>"));
        }

        foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax activator || !SyntaxHelpers.IsActivatorType(activator.Expression) ||
                activator.Name.Identifier.ValueText != "CreateInstance")
            {
                continue;
            }

            var createdType = activator.Name is GenericNameSyntax { TypeArgumentList.Arguments: [var argument] } ? argument
                : invocation.ArgumentList.Arguments is [{ Expression: TypeOfExpressionSyntax typeOf }, ..] ? typeOf.Type : null;
            var createdName = createdType == null ? null : SyntaxHelpers.BaseClassName(createdType);
            if (createdName != null && made.ContainsKey(createdName) && createdType is GenericNameSyntax or QualifiedNameSyntax { Right: GenericNameSyntax })
            {
                refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance of the generic type {createdType}, whose class takes services: build it with the content factory by hand."));
                continue;
            }

            // A using alias of the name binds as it does for new (above).
            if (createdName != null && createdType is IdentifierNameSyntax && SyntaxHelpers.AliasDirective(createdType, createdName) is { } aliasDirective)
            {
                if (SyntaxHelpers.SimpleName(SyntaxFactory.ParseTypeName(aliasDirective.NamespaceOrType.ToString())) is { } aliasTarget && made.ContainsKey(aliasTarget))
                    refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance of {createdName}, a using alias of {aliasTarget}, which takes services: build it with the content factory by hand."));
                else if (made.ContainsKey(createdName))
                    refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance of {createdName}, which is also a using alias of {aliasDirective.NamespaceOrType} here: the tool cannot tell which one it builds, so build it with the content factory by hand if it is the made one."));
                continue;
            }

            if (createdName == null || !made.TryGetValue(createdName, out var createdTarget))
                continue;

            var createdBinding = BindsMade(createdType!, createdTarget, file, types(), declarations());
            if (createdBinding == false)
                continue;
            if (createdBinding == null)
            {
                refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance of {createdType}: the tool cannot tell whether it is {createdTarget.FullName}, which takes services (another type of the tree is named " +
                                                     $"{createdName}, or the name is qualified relative to its file): build it with the content factory by hand if it is."));
                continue;
            }

            // A local, parameter or member named like the receiver's first name binds before the type, so the call may not be Activator's.
            if (declarations().ActivatorMayBeValue(activator.Expression))
            {
                refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance of {createdName}: {SyntaxHelpers.ActivatorLeadingName(activator.Expression)} here may be a local, parameter or member " +
                                                     "of that name rather than the framework type, so the tool cannot tell which CreateInstance it calls. Rename it, or build the content with the content factory by hand."));
                continue;
            }

            if (invocation.ArgumentList.Arguments.Count > (activator.Name is GenericNameSyntax ? 0 : 1))
            {
                refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance of {createdName} with extra arguments: only the form without them is rewritten, and {createdName} takes services. " +
                                                     "Build it with the content factory by hand."));
                continue;
            }

            if (file.Kind == ProjectKind.UnitTests)
            {
                refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance of {createdName}: a test builds it with Content.Create by hand (the characterization project through its support helper)."));
                continue;
            }

            var factory = ProvideContent(file, analysis, invocation, convertedHere, fixtureLines, refusals, ref needsAccessorImport);
            if (factory == null)
                continue;

            var typeText = activator.Name is GenericNameSyntax generic2 ? generic2.TypeArgumentList.Arguments[0].ToString()
                : ((TypeOfExpressionSyntax)invocation.ArgumentList.Arguments[0].Expression).Type.ToString();
            edits.Add(new TextEdit(invocation.SpanStart, invocation.Span.Length, $"{factory}.Create<{typeText}>()"));
        }

        foreach (var access in file.Root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            var receiverName = access.Expression switch
            {
                IdentifierNameSyntax receiver => receiver.Identifier.ValueText,
                MemberAccessExpressionSyntax { Name: IdentifierNameSyntax last } => last.Identifier.ValueText,
                AliasQualifiedNameSyntax { Name: IdentifierNameSyntax rooted } => rooted.Identifier.ValueText,
                _ => null
            };
            // A using alias stands for another type: a caller that reaches a singleton through one is not rewritten, so it is refused.
            if (receiverName != null && access.Expression is IdentifierNameSyntax &&
                SyntaxHelpers.AliasDirective(access.Expression, receiverName) is { } aliasDirective &&
                SyntaxHelpers.SimpleName(aliasDirective.NamespaceOrType as TypeSyntax ?? SyntaxFactory.ParseTypeName(aliasDirective.NamespaceOrType.ToString())) is { } aliasTarget &&
                analysis.ByName.TryGetValue(aliasTarget, out var aliased) && aliased.IsSingleton && aliased.Refusals.Count == 0 && aliased.InstanceMembers.Contains(access.Name.Identifier.ValueText) &&
                !access.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }))
            {
                var aliasRefusal = file.Refuse(access, $"{aliased.Name}.{access.Name.Identifier.ValueText} becomes an instance member, and this caller reaches it through the using alias {receiverName}: convert the caller in the same wave.");
                refusals.Add(aliasRefusal);
                untaken.Add((aliased.FullName, aliasRefusal));
                continue;
            }

            if (receiverName == null || !analysis.ByName.TryGetValue(receiverName, out var singleton) ||
                !singleton.IsSingleton || singleton.Refusals.Count > 0 || !singleton.InstanceMembers.Contains(access.Name.Identifier.ValueText))
            {
                continue;
            }

            // nameof(Type.Member) names the member and calls nothing, so it needs no instance.
            if (access.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }))
                continue;

            var qualifiedReceiver = access.Expression is not IdentifierNameSyntax;
            if (qualifiedReceiver)
            {
                var (names, rooted, path) = ReceiverPath(access.Expression);

                // A receiver that starts with an expression (this.Buy, holder.Buy) reads a member, not the type.
                if (!names)
                    continue;

                if (path == null)
                {
                    var unresolved = file.Refuse(access, $"{singleton.Name}.{access.Name.Identifier.ValueText} becomes an instance member, and this caller names {access.Expression}, " +
                                                         $"which the tool does not resolve to {singleton.FullName} or another type (it starts with an alias or holds a generic name): convert the caller in the same wave.");
                    refusals.Add(unresolved);
                    untaken.Add((singleton.FullName, unresolved));
                    continue;
                }

                // A path of names is the singleton when it spells its full name: rooted at global::, the whole of it; else the whole or the
                // end of it (Scripts.Buy inside SWLOR.Game.Server.Feature), which is all a path that starts with no alias can bind.
                if (rooted ? path != singleton.FullName : !(singleton.FullName == path || singleton.FullName.EndsWith("." + path, StringComparison.Ordinal)))
                    continue;
            }

            // A member of an enclosing type or a local of the singleton's name holds it where the caller names it bare. A path of names
            // binds the type whatever the caller declares, and a caller outside a class (a struct, a record) takes nothing, so both are
            // refused below.
            var owner = access.Ancestors().OfType<ClassDeclarationSyntax>().LastOrDefault();
            if (!qualifiedReceiver && (owner != null && convertedHere.Contains(owner) ||
                                       access.Ancestors().OfType<TypeDeclarationSyntax>().Any(type => type.Members.SelectMany(SyntaxHelpers.MemberNames).Contains(singleton.Name))))
            {
                continue;
            }

            if (!qualifiedReceiver && access.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() is { } member && SyntaxHelpers.DeclaredLocals(member).Contains(singleton.Name) &&
                SyntaxHelpers.LocalInScope(member, access.Expression, singleton.Name) == true)
            {
                continue;
            }

            // The tool reads only this part of a partial fixture, which may not be the one that holds its container. A fixture property
            // serves only code of the fixture class itself, not of a type nested in it.
            if (!qualifiedReceiver && owner != null && file.Kind == ProjectKind.UnitTests && !owner.Modifiers.Any(SyntaxKind.PartialKeyword) &&
                access.Ancestors().OfType<TypeDeclarationSyntax>().First() == owner && ContainerField(owner) is { } container && !InStaticContext(access, owner))
            {
                var typeName = TypeDirectory.VisibleNamespaces(file).Contains(singleton.Namespace) ? singleton.Name : singleton.FullName;
                AddFixtureLine(fixtureLines, owner, $"private {typeName} {singleton.Name} => {container}.Get<{typeName}>();");
                fixtureCallers.Add((singleton.FullName, access));
                continue;
            }

            var refusal = file.Refuse(access, $"{singleton.Name}.{access.Name.Identifier.ValueText} becomes an instance member, and this caller cannot take {singleton.Name}: convert the caller in the same wave.");
            refusals.Add(refusal);
            untaken.Add((singleton.FullName, refusal));
        }
    }

    /// <summary>
    /// A qualified receiver as a path of names (<c>SWLOR.Game.Server.Feature.Buy</c>). Names is false when it starts with an expression
    /// (<c>this.Buy</c>, <c>Make().Buy</c>) rather than a name; Rooted when it starts with <c>global::</c>, which the path drops. Path is
    /// null when the tool does not resolve it: it starts with a using alias, an extern alias or a generic name, or holds a generic name.
    /// </summary>
    private static (bool Names, bool Rooted, string? Path) ReceiverPath(ExpressionSyntax receiver)
    {
        var names = new List<string>();
        var generic = false;
        var leftmost = receiver;
        while (leftmost is MemberAccessExpressionSyntax part)
        {
            generic |= part.Name is not IdentifierNameSyntax;
            names.Insert(0, part.Name.Identifier.ValueText);
            leftmost = part.Expression;
        }

        switch (leftmost)
        {
            case AliasQualifiedNameSyntax { Alias.Identifier.ValueText: "global", Name: IdentifierNameSyntax root }:
                names.Insert(0, root.Identifier.ValueText);
                return (true, true, generic ? null : string.Join(".", names));
            case AliasQualifiedNameSyntax or GenericNameSyntax:
                return (true, false, null);
            case IdentifierNameSyntax first:
                names.Insert(0, first.Identifier.ValueText);
                return (true, false, generic || SyntaxHelpers.AliasDirective(first, first.Identifier.ValueText) != null ? null : string.Join(".", names));
            default:
                return (false, false, null);
        }
    }

    /// <summary>A class copying itself passes its own services first; one creating itself in a static member has none to pass and is refused.</summary>
    private static void SelfCopy(ContentClass type, ClassDeclarationSyntax owner, BaseObjectCreationExpressionSyntax creation, List<TextEdit> edits, List<Refusal> refusals)
    {
        if (InStaticContext(creation, owner))
        {
            refusals.Add(type.Refuse(creation, $"{type.Name} creates itself in a static member, which holds no services to pass: build it with the content factory " +
                                               "by hand (a static instance of it becomes a content singleton)."));
            return;
        }

        if (type.Base?.CtorServices.Count > 0)
        {
            refusals.Add(type.Refuse(creation, $"{type.Name} copies itself, but its base takes services it does not hold: write the copy by hand."));
            return;
        }

        if (creation.ArgumentList == null)
            return;

        // The leading arguments that pass a service already (its property, bare or through this), in the order the constructor takes them.
        // One that names a service property past them could be a service or a value, and inserting the services would shift the values.
        var properties = type.CtorServices.Select(type.PropertyName).ToList();
        var arguments = creation.ArgumentList.Arguments;
        var passed = 0;
        while (passed < arguments.Count && passed < properties.Count && arguments[passed].NameColon == null && Passes(arguments[passed].Expression) == properties[passed])
            passed++;
        if (arguments.Skip(passed).FirstOrDefault(argument => Passes(argument.Expression) is { } name && properties.Contains(name)) is { } stray)
        {
            refusals.Add(type.Refuse(stray, $"{type.Name} copies itself passing {stray.Expression} where the tool does not take it for the service it writes there " +
                                            "(after a value, or out of the services' order): write the copy by hand."));
            return;
        }

        var missing = properties.Skip(passed).ToList();
        if (missing.Count > 0)
            InsertArguments(creation.ArgumentList, passed, missing, edits);

        static string? Passes(ExpressionSyntax expression) => expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax name } => name.Identifier.ValueText,
            _ => null
        };
    }

    /// <summary>
    /// The factory a creation at <paramref name="site"/> calls, or null when it is refused: <c>Content</c>, which converted content has
    /// injected, a unit test gets as a fixture property from its container, and code that is not converted reaches as the temporary
    /// <c>GameServices.Content</c>; or, in a static member of a unit test without a container, <c>TestContent.WithoutServices</c>, the
    /// factory such a fixture's <c>Content</c> would be.
    /// </summary>
    private static string? ProvideContent(TreeFile file, ContentAnalysis analysis, SyntaxNode site, HashSet<ClassDeclarationSyntax> converted,
        Dictionary<ClassDeclarationSyntax, List<string>> fixtureLines, List<Refusal> refusals, ref bool needsAccessorImport)
    {
        var owner = site.Ancestors().OfType<ClassDeclarationSyntax>().LastOrDefault();
        if (owner != null && converted.Contains(owner))
        {
            // A nested type has no implicit outer instance, so the outer class's Content property is out of its reach.
            if (site.Ancestors().OfType<TypeDeclarationSyntax>().First() != owner)
            {
                refusals.Add(file.Refuse(site, $"Made content is created in a type nested in {owner.Identifier.ValueText}, which holds none of its Content: build it with the content factory by hand."));
                return null;
            }

            // Content is an instance property: a static member that stays static has none to read.
            if (InStaticContext(site, owner) && site.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() is { } enclosing &&
                analysis.Classes.FirstOrDefault(type => type.Parts.Any(part => part.Syntax == owner)) is { } ownerType &&
                !SyntaxHelpers.MemberNames(enclosing).Any(name => (ownerType.IsSingleton ? ownerType.InstanceMembers : ownerType.StaticToInstance).Contains(name)))
            {
                refusals.Add(file.Refuse(site, $"Made content is created in a static member of {owner.Identifier.ValueText}, which holds no Content to read: make the member an instance member or build it with the content factory by hand."));
                return null;
            }

            // The injected factory takes another name when the class already has a member named Content.
            return analysis.Classes.FirstOrDefault(type => type.Parts.Any(part => part.Syntax == owner))?.PropertyName(ServiceName.Content) ?? ServiceName.ContentName;
        }

        // The tool reads only this part of a partial class, so its container, or a member named Content, may be in another.
        if (owner != null && owner.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            refusals.Add(file.Refuse(site, $"Made content is created in the partial class {owner.Identifier.ValueText}, whose other parts may hold its container or a member named Content: give it Content by hand."));
            return null;
        }

        if (owner != null && owner.Members.FirstOrDefault(member => SyntaxHelpers.MemberNames(member).Contains(ServiceName.ContentName)) is { } named && !InStaticContext(site, owner))
        {
            var namedType = named switch
            {
                PropertyDeclarationSyntax property => property.Type,
                FieldDeclarationSyntax field => field.Declaration.Type,
                _ => null
            };
            if (namedType != null && SyntaxHelpers.SimpleName(namedType) == ServiceName.ContentType)
                return ServiceName.ContentName;

            refusals.Add(file.Refuse(site, $"{owner.Identifier.ValueText} has a member named Content that is no {ServiceName.ContentType}, so a creation cannot reach the content factory by that name: give it Content by hand."));
            return null;
        }

        switch (file.Kind)
        {
            case ProjectKind.UnitTests:
                var containers = owner == null ? Array.Empty<VariableDeclaratorSyntax>() : Containers(owner);
                var testContent = TypeDirectory.VisibleNamespaces(file).Contains(TestContentNamespace) ? "TestContent" : TestContentNamespace + ".TestContent";
                if (owner == null || InStaticContext(site, owner))
                {
                    if (owner != null && containers.Length == 0 && file.RelativePath.StartsWith(TestContentProject, StringComparison.Ordinal))
                        return testContent + "." + WithoutServices;

                    refusals.Add(file.Refuse(site, containers.Length > 0
                        ? "Made content is created in a static member of a test that has a container: Content comes from the container, an instance field, so make the member an instance member or choose the factory by hand."
                        : "Made content is created in a static context of a test outside a fixture that can hold Content: convert this by hand."));
                    return null;
                }

                var factory = TypeDirectory.VisibleNamespaces(file).Contains(ServiceName.ContentNamespace)
                    ? ServiceName.ContentType
                    : ServiceName.ContentNamespace + "." + ServiceName.ContentType;
                if (containers.Length > 1)
                {
                    refusals.Add(file.Refuse(owner, $"{owner.Identifier.ValueText} has {containers.Length} containers: choose the one Content comes from by hand."));
                    return null;
                }

                if (containers.Length == 1)
                {
                    AddFixtureLine(fixtureLines, owner, $"private {factory} {ServiceName.ContentName} => {containers[0].Identifier.ValueText}.Content;");
                    return ServiceName.ContentName;
                }

                if (!file.RelativePath.StartsWith(TestContentProject, StringComparison.Ordinal))
                {
                    refusals.Add(file.Refuse(owner, $"{owner.Identifier.ValueText} has no container and its project has no TestContent: give it Content by hand."));
                    return null;
                }

                // A fixture with a base class may inherit the container: its declaration is not read here, so the no-services factory could replace it.
                if (owner.BaseList?.Types.Any(baseType => SyntaxHelpers.BaseClassName(baseType.Type) is { } baseName && !(baseName.Length > 1 && baseName[0] == 'I' && char.IsUpper(baseName[1]))) == true)
                {
                    refusals.Add(file.Refuse(owner, $"{owner.Identifier.ValueText} derives from a class that may hold its container: give it Content by hand."));
                    return null;
                }

                AddFixtureLine(fixtureLines, owner, $"private {factory} {ServiceName.ContentName} {{ get; }} = {testContent}.{WithoutServices};");
                return ServiceName.ContentName;

            case ProjectKind.Tool:
                refusals.Add(file.Refuse(site, "A tool creates made content with services: it takes IContentFactory once at its entry, by hand."));
                return null;

            default:
                if (file.IsServiceCode)
                {
                    refusals.Add(file.Refuse(site, "A class the container builds creates made content: it takes IContentFactory as _content through its constructor, by hand."));
                    return null;
                }

                needsAccessorImport = true;
                return ServiceName.ContentName;
        }
    }

    /// <summary>
    /// A type parameter constrained to <c>new()</c> takes only a type with a public constructor without parameters, which made content
    /// with services no longer has, so the call would not compile: a made type (by simple name or through a using alias) written as the
    /// type argument of a generic the name may bind that has <c>new()</c> at that place (<c>AIScore.SelfBuff&lt;BolsterAttack1StatusEffect&gt;(1)</c>,
    /// <see cref="DeclarationIndex.NewConstrained"/>), and a generic method or local function whose <c>new()</c> type parameter a caller
    /// may give through an argument (it appears in a parameter's type) while its constraints let made content in, are refused.
    /// </summary>
    private static void RefuseNewConstrained(TreeFile file, IReadOnlyDictionary<string, ContentClass> made, List<Refusal> refusals, Func<DeclarationIndex> declarations)
    {
        foreach (var generic in file.Root.DescendantNodes().OfType<GenericNameSyntax>())
        {
            var arguments = generic.TypeArgumentList.Arguments;
            for (var position = 0; position < arguments.Count; position++)
            {
                var argument = arguments[position];
                if (SyntaxHelpers.SimpleName(argument) is not { } name)
                    continue;
                var madeName = made.ContainsKey(name) ? name
                    : argument is IdentifierNameSyntax && SyntaxHelpers.AliasTarget(argument, name) is { } aliased && made.ContainsKey(aliased) ? aliased
                    : null;
                if (madeName == null || !declarations().NewConstrained(generic, file, position))
                    continue;

                refusals.Add(file.Refuse(generic, $"{argument} is the type argument of {generic.Identifier.ValueText}<...> where it must meet new(), and {madeName} takes services, " +
                                                  "so it has no constructor without parameters: build it with the content factory by hand."));
            }
        }

        foreach (var declaration in file.Root.DescendantNodes().Where(node => node is MethodDeclarationSyntax or LocalFunctionStatementSyntax))
        {
            var (list, clauses, parameters) = declaration switch
            {
                MethodDeclarationSyntax method => (method.TypeParameterList, method.ConstraintClauses, method.ParameterList),
                LocalFunctionStatementSyntax local => (local.TypeParameterList, local.ConstraintClauses, local.ParameterList),
                _ => throw new InvalidOperationException()
            };
            if (list == null)
                continue;

            foreach (var typeParameter in list.Parameters)
            {
                var parameterName = typeParameter.Identifier.ValueText;
                if (!clauses.Any(clause => clause.Name.Identifier.ValueText == parameterName && clause.Constraints.Any(constraint => constraint is ConstructorConstraintSyntax)) ||
                    !parameters.Parameters.Any(parameter => parameter.Type?.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(identifier => identifier.Identifier.ValueText == parameterName) == true) ||
                    MadeTypesAllowed(parameters, parameterName, made, declarations) is not { Count: > 0 } allowed)
                {
                    continue;
                }

                var passable = string.Join(", ", allowed.Take(3)) + (allowed.Count > 3 ? $" and {allowed.Count - 3} more" : string.Empty);
                refusals.Add(file.Refuse(typeParameter, $"{parameterName} must meet new() and a caller may give it through an argument, and nothing it is constrained to rules out made content " +
                                                        $"with services ({passable}), which has no constructor without parameters: rule made content out of the constraint or build it with the content factory."));
            }
        }
    }

    /// <summary>
    /// <c>Activator.CreateInstance</c> of a type held in a variable, cast to a type that made content with services derives from or
    /// implements (the discovery loops of the catalogs, a test that builds every definition): it fails at run time once the type takes
    /// services, and the build cannot tell, so the tool lists it. A literal type is rewritten (or refused) with the creation sites, and
    /// <c>Activator.CreateInstance(GetType())</c>, a base class copying whatever it is, is left to the types that override the copy.
    /// </summary>
    private static void RefuseCreationByType(TreeFile file, IReadOnlyDictionary<string, ContentClass> made, List<Refusal> refusals, Func<DeclarationIndex> declarations)
    {
        foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            // Through a using alias of the Activator type itself (using A = System.Activator;) or a bare call under using static
            // System.Activator, the checks below apply alike.
            if (SyntaxHelpers.ActivatorCreateInstance(invocation, out var through) is not { } createInstance)
                continue;

            var literalType = createInstance is GenericNameSyntax { TypeArgumentList.Arguments: [var argument] } ? argument
                : invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression is TypeOfExpressionSyntax typeOf ? typeOf.Type : null;
            var literal = literalType == null ? null : SyntaxHelpers.BaseClassName(literalType);
            if (literal != null && (made.ContainsKey(literal) || literalType is IdentifierNameSyntax && SyntaxHelpers.AliasTarget(literalType, literal) is { } aliased && made.ContainsKey(aliased)))
            {
                // Through the Activator name, the creation sites rewrite (or refuse) a made type; they read no other way to the type.
                if (through != null)
                {
                    refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance through {through} builds {literal}, which takes services: " +
                                                         "build it with the content factory by hand."));
                }

                continue;
            }

            // Activator.CreateInstance<T>() or Activator.CreateInstance(typeof(T)) of a type parameter: a caller may pass made content,
            // unless the constraints rule every made type out (struct, or a type no made content is or derives from).
            if (literal != null && MadeTypesAllowed(invocation, literal, made, declarations) is { } allowed)
            {
                if (allowed.Count > 0)
                {
                    var form = createInstance is GenericNameSyntax ? $"Activator.CreateInstance<{literal}>()" : $"Activator.CreateInstance(typeof({literal}))";
                    var passable = string.Join(", ", allowed.Take(3)) + (allowed.Count > 3 ? $" and {allowed.Count - 3} more" : string.Empty);
                    refusals.Add(file.Refuse(invocation, $"{form} builds a {literal} by type, and {literal} may be made content with services (nothing it is constrained to rules out {passable}): " +
                                                         "build it with the content factory by hand."));
                }

                continue;
            }

            if (invocation.ArgumentList.Arguments is [{ Expression: var copiedType }] && SyntaxHelpers.IsOwnGetType(copiedType))
            {
                // The inherited copy method is the one place a base class copies whatever it is; the same call inside made content
                // itself, or anywhere else a made type reaches, builds the type without its services.
                var owner = invocation.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                if (owner != null && made.ContainsKey(owner.Identifier.ValueText))
                {
                    refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance(GetType()) in {owner.Identifier.ValueText}, which takes services, builds it without them (only a base class outside made content copies by type): " +
                                                         "build it with the content factory by hand."));
                }
                else if (owner != null && !declarations().InCopyMethod(invocation) &&
                         made.Values.Where(type => declarations().Ancestors(type.Name).Contains(owner.Identifier.ValueText)).Select(type => type.Name)
                             .OrderBy(name => name, StringComparer.Ordinal).ToList() is { Count: > 0 } derived)
                {
                    // Only a copy method of the one shape the analysis knows gets an override in each made type; any other copy by type
                    // would build made content without its services.
                    var copied = string.Join(", ", derived.Take(3)) + (derived.Count > 3 ? $" and {derived.Count - 3} more" : string.Empty);
                    refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance(GetType()) in {owner.Identifier.ValueText} copies by type outside a copy method the tool overrides " +
                                                         $"(virtual T M() => (T)Activator.CreateInstance(GetType())), and made content with services derives from it ({copied}): override the copy by hand."));
                }

                continue;
            }

            if (invocation.ArgumentList.Arguments is [{ Expression: var copiedWithArguments }, _, ..] && SyntaxHelpers.IsOwnGetType(copiedWithArguments))
            {
                refusals.Add(file.Refuse(invocation, "Activator.CreateInstance(GetType(), ...) with extra arguments copies an object by type, and made content with services has no matching constructor: " +
                                                     "build it with the content factory by hand."));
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
            if (target == null || SyntaxHelpers.SimpleName(target) is not { } targetName)
                continue;

            var builds = made.Values.Where(type => type.Name == targetName || declarations().Ancestors(type.Name).Contains(targetName))
                .Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
            if (builds.Count == 0)
                continue;

            var examples = string.Join(", ", builds.Take(3)) + (builds.Count > 3 ? $" and {builds.Count - 3} more" : string.Empty);
            refusals.Add(file.Refuse(invocation, $"Activator.CreateInstance builds a {targetName} by type, and made content with services is one ({examples}): " +
                                                 $"build it with the content factory by hand (_content.Create<{targetName}>(type) in a service, Content.Create<{targetName}>(type) elsewhere)."));
        }
    }

    /// <summary>
    /// A factory call of the characterization project whose value types are not the ones the tool writes for its type. The reverse run
    /// (<see cref="ReverseRewriter"/>) needs nothing of the tree and turns <c>Content.Create&lt;X, A...&gt;(args)</c> into <c>new X(args)</c>,
    /// which binds by the arguments: that picks the constructor the factory call names only when the value types are the ones every
    /// constructor of that arity takes, which is what the forward run writes. A hand-written call with other types (an <c>object</c> where
    /// the constructor takes a <c>string</c>) could bind another constructor once reversed.
    /// </summary>
    private static void RefuseIrreversibleCreates(TreeFile file, IReadOnlyDictionary<string, ContentClass> made, Func<TypeDirectory> types, List<Refusal> refusals)
    {
        foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "Create" } create } access ||
                !ReverseRewriter.IsFactory(access.Expression))
            {
                continue;
            }

            // A call whose type arguments do not match its arguments is left as written by the reverse, which lists it.
            var typeArguments = create.TypeArgumentList.Arguments;
            if (typeArguments.Count == 0 || invocation.ArgumentList.Arguments.Count != typeArguments.Count - 1)
                continue;

            var written = typeArguments.Skip(1).Select(argument => argument.ToString()).ToList();
            var expected = SyntaxHelpers.SimpleName(typeArguments[0]) is { } name && made.TryGetValue(name, out var target) && target.Refusals.Count == 0
                ? ValueTypes(target, written.Count, file, types, out _)
                : null;
            if (expected != null && expected.Select(Spelled).SequenceEqual(written.Select(Spelled), StringComparer.Ordinal))
                continue;

            refusals.Add(file.Refuse(invocation, $"{access.Expression}.Create<{typeArguments}> is not the form the tool writes for {typeArguments[0]}" +
                                                 (expected == null ? string.Empty : $" (value types {string.Join(", ", expected)})") +
                                                 $": the reverse run turns it into new {typeArguments[0]}(...), which could bind another constructor. Write new {typeArguments[0]}(...) and let the tool convert it."));
        }

        // A type as the comparison reads it: its whole text, whitespace aside. The value types come back spelled as the forward run writes
        // them in this file (a simple name it sees, else qualified), so a call that spells one another way (Other.Cell for Cell) may name
        // another type of the same simple name, which the content factory matches against the constructor's exactly.
        static string Spelled(string type) => SyntaxFactory.ParseTypeName(type).NormalizeWhitespace().ToString();
    }

    /// <summary>
    /// For a type parameter named <paramref name="parameter"/> that the innermost enclosing method, local function or type declares, the
    /// made types with services its constraints let a caller pass: not after <c>struct</c> or <c>unmanaged</c>, and each type it is
    /// constrained to is the made type, a base or interface of it, or another type parameter. Null when no enclosing declaration
    /// declares a type parameter of that name.
    /// </summary>
    internal static List<string>? MadeTypesAllowed(SyntaxNode site, string parameter, IReadOnlyDictionary<string, ContentClass> made, Func<DeclarationIndex> declarations)
    {
        var typeParameters = new HashSet<string>(StringComparer.Ordinal);
        (TypeParameterListSyntax? List, SyntaxList<TypeParameterConstraintClauseSyntax> Clauses)? declaring = null;
        foreach (var ancestor in site.Ancestors())
        {
            var (list, clauses) = ancestor switch
            {
                MethodDeclarationSyntax method => (method.TypeParameterList, method.ConstraintClauses),
                LocalFunctionStatementSyntax local => (local.TypeParameterList, local.ConstraintClauses),
                TypeDeclarationSyntax type => (type.TypeParameterList, type.ConstraintClauses),
                _ => (null, default)
            };
            if (list == null)
                continue;

            typeParameters.UnionWith(list.Parameters.Select(candidate => candidate.Identifier.ValueText));
            if (declaring == null && list.Parameters.Any(candidate => candidate.Identifier.ValueText == parameter))
                declaring = (list, clauses);
        }

        if (declaring is not { } found)
            return null;

        var constraints = found.Clauses.Where(clause => clause.Name.Identifier.ValueText == parameter).SelectMany(clause => clause.Constraints).ToList();
        if (constraints.Any(constraint => constraint.IsKind(SyntaxKind.StructConstraint) || constraint is TypeConstraintSyntax { Type: IdentifierNameSyntax { Identifier.ValueText: "unmanaged" } }))
            return new List<string>();

        var required = constraints.OfType<TypeConstraintSyntax>().Select(constraint => SyntaxHelpers.BaseClassName(constraint.Type))
            .Where(name => name is not null and not "notnull" && !typeParameters.Contains(name)).Select(name => name!).ToList();
        return made.Values.Where(type => required.All(name => name == type.Name || declarations().Ancestors(type.Name).Contains(name)))
            .Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// True when a target-typed <paramref name="creation"/> the tool cannot type may get a made type from where it is: its file names
    /// made content in code (a name in a string or a comment does not count), or a name where its type comes from
    /// (<see cref="CreationAnchors"/>) reaches made content (<see cref="DeclarationIndex.NamesReaching"/>: <c>Use</c> in <c>Use(new())</c>
    /// for a <c>Use</c> declared elsewhere that takes it, reached through <c>using static</c>), or, when the tool cannot tell where its type
    /// comes from, any name its file uses does.
    /// </summary>
    internal static bool MayReachMade(ImplicitObjectCreationExpressionSyntax creation, TreeFile file, IReadOnlyDictionary<string, ContentClass> made, Func<DeclarationIndex> declarations)
    {
        var tokens = IdentifierTokens.GetValue(file.Root, root => root.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken)).Select(token => token.ValueText)
            .ToHashSet(StringComparer.Ordinal));
        if (made.Keys.Any(tokens.Contains))
            return true;

        var reaching = declarations().NamesReaching(made);
        return CreationAnchors.Of(creation) is { } anchors ? anchors.Overlaps(reaching) : tokens.Overlaps(reaching);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SyntaxNode, HashSet<string>> IdentifierTokens = new();

    /// <summary>
    /// False when a target-typed <c>new()</c> the syntax cannot type still cannot build made content: no made type takes that many
    /// values, or it is assigned to a member, or passed to a method or constructor, that the tree declares and never with a made type.
    /// </summary>
    internal static bool MayBuildMade(ImplicitObjectCreationExpressionSyntax creation, IReadOnlyDictionary<string, ContentClass> made, Func<DeclarationIndex> declarations)
    {
        var count = creation.ArgumentList.Arguments.Count;
        if (!made.Values.Any(type => ValueShapes(type).Any(shape => Fits(shape, count))))
            return false;

        SyntaxNode outer = creation;
        while (outer.Parent is ParenthesizedExpressionSyntax)
            outer = outer.Parent;
        switch (outer.Parent)
        {
            case AssignmentExpressionSyntax assignment when assignment.Right == outer:
                var member = assignment.Left switch
                {
                    MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
                    IdentifierNameSyntax identifier when assignment.Parent is InitializerExpressionSyntax => identifier.Identifier.ValueText,
                    _ => null
                };
                return member == null || !declarations().DeclaresMember(member) || declarations().MemberMayHold(member, made);

            case ArgumentSyntax { NameColon: null } argument when argument.Parent is ArgumentListSyntax list:
                var name = list.Parent switch
                {
                    InvocationExpressionSyntax { Expression: IdentifierNameSyntax identifier } => identifier.Identifier.ValueText,
                    InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } => access.Name.Identifier.ValueText,
                    ObjectCreationExpressionSyntax created => SyntaxHelpers.SimpleName(created.Type),
                    _ => null
                };
                return name == null || !declarations().DeclaresMethod(name) ||
                       declarations().ParameterMayTake(name, list.Arguments.IndexOf(argument), list.Arguments.Count, made);

            default:
                return true;
        }
    }

    private static void AddFixtureLine(Dictionary<ClassDeclarationSyntax, List<string>> fixtureLines, ClassDeclarationSyntax owner, string line)
    {
        if (!fixtureLines.TryGetValue(owner, out var lines))
            fixtureLines[owner] = lines = new List<string>();
        if (!lines.Contains(line))
            lines.Add(line);
    }

    private static string? ContainerField(ClassDeclarationSyntax owner)
    {
        var containers = Containers(owner);
        return containers.Length == 1 ? containers[0].Identifier.ValueText : null;
    }

    private static VariableDeclaratorSyntax[] Containers(ClassDeclarationSyntax owner) =>
        owner.Members.OfType<FieldDeclarationSyntax>().Where(field => SyntaxHelpers.SimpleName(field.Declaration.Type) == ContainerType)
            .SelectMany(field => field.Declaration.Variables).ToArray();

    private static bool InStaticContext(SyntaxNode site, ClassDeclarationSyntax owner) =>
        owner.Modifiers.Any(SyntaxKind.StaticKeyword) ||
        site.Ancestors().OfType<MemberDeclarationSyntax>().TakeWhile(member => member != owner).Any(member => member.Modifiers.Any(SyntaxKind.StaticKeyword)) ||
        site.Ancestors().TakeWhile(node => node != owner).Any(node => node is LocalFunctionStatementSyntax local && local.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                                                                      node is AnonymousFunctionExpressionSyntax function && function.Modifiers.Any(SyntaxKind.StaticKeyword));

    /// <summary>
    /// Whether <paramref name="type"/>, written in <paramref name="file"/> with the simple name of made content <paramref name="target"/>, is
    /// that type: true when it is, false when it is another type, null when the tool cannot tell. A simple name is the made type when no
    /// other type of the tree has its name, else when the file sees only its namespace; a qualified name is the made type when it is its full
    /// name (with or without <c>global::</c>) and another type when it is the full name of that one. Anything else (a name qualified relative
    /// to its file, a nested type of the name, a simple name taken from a declaration in another file, a simple name in a file of a project
    /// beside the server that declares a type of the name, a type nested in an enclosing type or a base of one) is not resolved. A simple
    /// name an enclosing type parameter takes is that type parameter, another type.
    /// </summary>
    private static bool? BindsMade(TypeSyntax type, ContentClass target, TreeFile file, TypeDirectory types, DeclarationIndex declarations)
    {
        var written = type.ToString();
        if (written.StartsWith("global::", StringComparison.Ordinal))
            written = written["global::".Length..];

        if (type is IdentifierNameSyntax)
        {
            // A type parameter of an enclosing method, local function or type binds the name before any type, so the creation builds
            // whatever type the caller gives it; a type nested in an enclosing type or a base of one may take the name too.
            if (DeclarationIndex.NamesTypeParameter(type, target.Name))
                return false;
            if (declarations.MayBindType(type, target.Name))
                return null;

            // A file of a project beside the server may see a type of the name its own project declares, which the directory does not hold.
            if (file.Kind != ProjectKind.Server && declarations.DeclaresOutsideServer(target.Name))
                return null;

            if (!types.DeclaresOther(target.Name, target.Namespace))
                return true;
            if (types.DeclaresNested(target.Name) || type.SyntaxTree != file.Root.SyntaxTree)
                return null;

            var full = types.FullName(target.Name, file);
            return full == null ? null : full == target.FullName;
        }

        if (written == target.FullName)
            return true;
        return types.DeclaresTopLevel(written) && !types.DeclaresNested(target.Name) ? false : null;
    }

    /// <summary>
    /// The value types of a creation with <paramref name="count"/> arguments: the types of the first values of the constructors that take
    /// that many (the rest optional), which must agree.
    /// </summary>
    private static IReadOnlyList<string>? ValueTypes(ContentClass target, int count, TreeFile creator, Func<TypeDirectory> types, out string problem)
    {
        problem = string.Empty;
        var hidden = target.AllMembers.OfType<ConstructorDeclarationSyntax>()
            .Where(constructor => !constructor.Modifiers.Any(SyntaxKind.StaticKeyword) && !constructor.Modifiers.Any(SyntaxKind.PublicKeyword))
            .Any(constructor => Fits(constructor.ParameterList.Parameters.ToList(), count));
        if (hidden)
        {
            problem = $"a non-public constructor of {target.Name} also takes {count} value(s), and the content factory builds through public constructors only, so the tool cannot tell which one this call binds: write Content.Create by hand.";
            return null;
        }

        var fitting = ValueShapes(target).Where(shape => Fits(shape, count)).ToList();
        var candidates = fitting.Select(shape => shape.Take(count).Select(parameter => parameter.Type!.ToString()).ToList())
            .GroupBy(values => string.Join(",", values), StringComparer.Ordinal).ToList();
        if (candidates.Count == 0)
        {
            problem = $"no constructor of {target.Name} takes {count} value(s).";
            return null;
        }

        if (candidates.Count > 1)
        {
            problem = $"constructors of {target.Name} take {count} value(s) of different types ({string.Join("; ", candidates.Select(group => group.Key))}): write Content.Create by hand.";
            return null;
        }

        // Each constructor's parameter types are spelled where that constructor is declared, so a part of a partial class that sees
        // another type of the same simple name resolves its own; the parts must agree on the type.
        var shapes = fitting.Where(shape => string.Join(",", shape.Take(count).Select(parameter => parameter.Type!.ToString())) == candidates[0].Key).ToList();

        // The content factory matches each value by its type and fills the rest with their declared defaults: a value taken by reference
        // (its type is int&) or as params matches nothing, and an omitted one with an attribute (caller information) gets another value
        // than the call site would give it.
        if (shapes.SelectMany(shape => shape).FirstOrDefault(parameter => parameter.Modifiers.Any(modifier =>
                modifier.Kind() is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword or SyntaxKind.InKeyword or SyntaxKind.ParamsKeyword)) is { } byReference)
        {
            problem = $"a constructor value of {target.Name} is declared {byReference.Modifiers} ({byReference}), which the content factory does not match: write Content.Create by hand.";
            return null;
        }

        if (shapes.SelectMany(shape => shape.Skip(count)).FirstOrDefault(parameter => parameter.AttributeLists.Count > 0) is { } attributed)
        {
            problem = $"an omitted constructor value of {target.Name} carries an attribute ({attributed}), and the content factory passes its declared default: pass it or write Content.Create by hand.";
            return null;
        }

        // The content factory takes the constructor with the fewest parameters among those that fit, and every one takes all the services.
        var fewest = shapes.Min(shape => shape.Count);
        if (shapes.Count(shape => shape.Count == fewest) > 1)
        {
            problem = $"more than one public constructor of {target.Name} takes these values after its services with as many parameters, so the content factory cannot tell them apart: write Content.Create by hand.";
            return null;
        }

        List<string>? qualified = null;
        foreach (var shape in shapes)
        {
            var declaring = shape.Count > 0 ? target.Parts.FirstOrDefault(part => part.Syntax.SyntaxTree == shape[0].SyntaxTree)?.File ?? target.File : target.File;
            var resolved = new List<string>();
            foreach (var value in shape.Take(count).Select(parameter => parameter.Type!.ToString()))
            {
                if (value.Contains('<'))
                {
                    problem = $"a constructor value of {target.Name} has the generic type {value}, which the tool neither binds across files nor records as a signature: write Content.Create by hand.";
                    return null;
                }

                var text = SyntaxHelpers.IsPredefined(value) ? value : types().Qualify(value, declaring, creator);
                if (text == null)
                {
                    problem = $"the tool cannot tell which type {value} is: write Content.Create by hand.";
                    return null;
                }

                resolved.Add(text);
            }

            if (qualified != null && !qualified.SequenceEqual(resolved, StringComparer.Ordinal))
            {
                problem = $"the parts of {target.Name} spell a constructor value type two ways ({string.Join(", ", qualified)} and {string.Join(", ", resolved)}): write Content.Create by hand.";
                return null;
            }

            qualified = resolved;
        }

        qualified ??= new List<string>();
        return qualified;
    }

    /// <summary>
    /// True when <paramref name="arguments"/> already pass the services of a constructor of <paramref name="target"/> as leading names
    /// (<c>new DisguiseSoundSetPicker(Cache, this)</c>): a private collaborator that its creator hands the services it holds, which
    /// stays as written.
    /// </summary>
    internal static bool PassesServices(ContentClass target, ArgumentListSyntax arguments)
    {
        var serviceTypes = new HashSet<string>(target.CtorServices.Select(service => service.Type), StringComparer.Ordinal) { ServiceName.ContentType };
        var constructors = target.AllMembers.OfType<ConstructorDeclarationSyntax>().Where(constructor => !constructor.Modifiers.Any(SyntaxKind.StaticKeyword)).ToArray();
        int Leading(ConstructorDeclarationSyntax constructor) => constructor.ParameterList.Parameters
            .TakeWhile(parameter => parameter.Type != null && SyntaxHelpers.SimpleName(parameter.Type) is { } name && serviceTypes.Contains(name)).Count();

        // A constructor without leading services that the same arguments fit may be the one the call binds: the creation is rewritten
        // (or refused as ambiguous) rather than left as written.
        if (constructors.Any(constructor => Leading(constructor) == 0 && Fits(constructor.ParameterList.Parameters.ToList(), arguments.Arguments.Count)))
            return false;

        foreach (var constructor in constructors)
        {
            var parameters = constructor.ParameterList.Parameters.ToList();
            var leading = Leading(constructor);
            var passedTypes = parameters.Take(leading).Select(parameter => SyntaxHelpers.SimpleName(parameter.Type!)).ToHashSet(StringComparer.Ordinal);
            if (leading > 0 && target.CtorServices.All(service => passedTypes.Contains(service.Type)) && Fits(parameters, arguments.Arguments.Count) &&
                arguments.Arguments.Take(leading).All(argument => argument.NameColon == null &&
                                                                 argument.Expression is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax }))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The value parameters of each instance constructor of <paramref name="target"/> (what follows its services); one empty shape when it declares none.</summary>
    internal static IReadOnlyList<IReadOnlyList<ParameterSyntax>> ValueShapes(ContentClass target)
    {
        var serviceTypes = new HashSet<string>(target.CtorServices.Select(service => service.Type), StringComparer.Ordinal) { ServiceName.ContentType };
        var all = target.AllMembers.OfType<ConstructorDeclarationSyntax>().Where(constructor => !constructor.Modifiers.Any(SyntaxKind.StaticKeyword)).ToArray();
        // The content factory builds through public constructors only, so a creation that needs another one is refused.
        var constructors = all.Where(constructor => constructor.Modifiers.Any(SyntaxKind.PublicKeyword)).ToArray();
        return all.Length == 0
            ? new List<IReadOnlyList<ParameterSyntax>> { Array.Empty<ParameterSyntax>() }
            : constructors.Select(constructor => (IReadOnlyList<ParameterSyntax>)constructor.ParameterList.Parameters
                .SkipWhile(parameter => parameter.Type != null && SyntaxHelpers.SimpleName(parameter.Type) is { } name && serviceTypes.Contains(name)).ToList()).ToList();
    }

    /// <summary>True when a constructor whose values are <paramref name="shape"/> takes <paramref name="count"/> arguments (the rest optional).</summary>
    internal static bool Fits(IReadOnlyList<ParameterSyntax> shape, int count) => shape.Count >= count && shape.Skip(count).All(parameter => parameter.Default != null);

    /// <summary>True when a lookup the conversion does not serve is left in the file, so the <c>GameServices</c> import stays.</summary>
    private static bool StillNeedsAccessor(TreeFile file, ContentAnalysis analysis, IReadOnlyList<ContentClass> converted)
    {
        var convertedSyntax = converted.Where(Converts).SelectMany(type => type.Parts).Where(part => part.File == file).Select(part => part.Syntax).ToArray();
        foreach (var identifier in file.Root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (convertedSyntax.Any(syntax => syntax.Span.Contains(identifier.Span)))
                continue;
            if (SyntaxHelpers.IsReceiver(identifier) && analysis.Names.TryGet(identifier.Identifier.ValueText, out var service) && !service.IsSingleton &&
                !SyntaxHelpers.IsAliased(identifier))
                return true;
        }

        return false;
    }

    private static void RemoveAccessorImport(TreeFile file, List<TextEdit> edits)
    {
        foreach (var directive in file.Root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            if (directive.GlobalKeyword.ValueText.Length > 0 || directive.StaticKeyword.ValueText.Length == 0 || directive.Name?.ToString() != AccessorNamespace + ".GameServices")
                continue;

            var start = SyntaxHelpers.LineStart(file.Text, directive.SpanStart);
            edits.Add(new TextEdit(start, SyntaxHelpers.NextLineStart(file.Text, directive.Span.End) - start, string.Empty));
        }
    }

    private static int UsingInsertPoint(TreeFile file)
    {
        var last = file.Root.DescendantNodes().OfType<UsingDirectiveSyntax>().LastOrDefault(directive => directive.GlobalKeyword.ValueText.Length == 0);
        return last == null ? 0 : SyntaxHelpers.NextLineStart(file.Text, last.Span.End);
    }

    private static int PropertyInsertPoint(ContentClass type, string text)
    {
        var lastInjected = type.Syntax.Members.OfType<PropertyDeclarationSyntax>().LastOrDefault(property => type.Injected.ContainsKey(property.Identifier.ValueText));
        return SyntaxHelpers.NextLineStart(text, lastInjected?.Span.End ?? type.Syntax.OpenBraceToken.SpanStart);
    }

    private static string MemberIndent(string text, ClassDeclarationSyntax type)
    {
        var first = type.Members.FirstOrDefault();
        return first != null ? SyntaxHelpers.IndentAt(text, first.SpanStart) : SyntaxHelpers.IndentAt(text, type.SpanStart) + "    ";
    }

    /// <summary>True when a class of a converted file changes: a singleton, or made content that takes services.</summary>
    private static bool Converts(ContentClass type) => type.Refusals.Count == 0 && (type.IsSingleton || type.IsMadeWithServices);

    private static string Parameter(ContentClass type, ServiceName service) => SyntaxHelpers.ParameterName(type.PropertyName(service));

    /// <summary>
    /// A static local function or lambda reaches no instance member: one in an instance member that names a service or a member that
    /// becomes an instance member (and declares no local of the name) loses <c>static</c>.
    /// </summary>
    private static void RemoveStaticFromLocalFunctions(SyntaxNode member, IReadOnlySet<string> services, IReadOnlySet<string> becomeInstance, List<TextEdit> edits, string text)
    {
        var statics = member.DescendantNodes().Where(node => node switch
        {
            LocalFunctionStatementSyntax local => local.Modifiers.Any(SyntaxKind.StaticKeyword),
            AnonymousFunctionExpressionSyntax lambda => lambda.Modifiers.Any(SyntaxKind.StaticKeyword),
            _ => false
        }).ToList();
        var losing = new HashSet<SyntaxNode>();
        var losingNames = new HashSet<string>(StringComparer.Ordinal);
        bool changed;
        do
        {
            changed = false;
            foreach (var node in statics.Where(node => !losing.Contains(node)))
            {
                var locals = SyntaxHelpers.DeclaredLocals(node);
                if (!node.DescendantNodes().OfType<IdentifierNameSyntax>().Any(identifier =>
                        !(locals.Contains(identifier.Identifier.ValueText) && SyntaxHelpers.LocalInScope(node, identifier, identifier.Identifier.ValueText) == true) &&
                        (SyntaxHelpers.IsReceiver(identifier) && services.Contains(identifier.Identifier.ValueText) && !SyntaxHelpers.IsAliased(identifier) ||
                         identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier && SyntaxHelpers.IsAccessor(access.Expression) ||
                         becomeInstance.Contains(identifier.Identifier.ValueText) && SyntaxHelpers.IsInvoked(identifier) ||
                         losingNames.Contains(identifier.Identifier.ValueText) && SyntaxHelpers.IsInvoked(identifier))))
                {
                    continue;
                }

                losing.Add(node);
                if (node is LocalFunctionStatementSyntax function)
                    losingNames.Add(function.Identifier.ValueText);
                changed = true;
            }
        }
        while (changed);

        foreach (var node in statics.Where(losing.Contains))
            RemoveStatic(node is LocalFunctionStatementSyntax local ? local.Modifiers : ((AnonymousFunctionExpressionSyntax)node).Modifiers, edits, text);
    }

    private static void RemoveStatic(SyntaxTokenList modifiers, List<TextEdit> edits, string text)
    {
        var token = modifiers.FirstOrDefault(modifier => modifier.IsKind(SyntaxKind.StaticKeyword));
        if (token.RawKind == 0)
            return;

        var end = token.Span.End;
        while (end < text.Length && text[end] == ' ')
            end++;
        edits.Add(new TextEdit(token.SpanStart, end - token.SpanStart, string.Empty));
    }
}
