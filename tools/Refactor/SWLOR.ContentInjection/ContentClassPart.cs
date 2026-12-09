using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>One declaration of a converted class: the whole class, or one part of a partial class.</summary>
internal sealed record ContentClassPart(TreeFile File, ClassDeclarationSyntax Syntax);
