namespace SourceGenerateHelper;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class GeneratorAttributeSyntaxContextExtensions
{
    public static bool CanAddPartialDeclaration(this in GeneratorAttributeSyntaxContext context)
    {
        for (var node = context.TargetNode; node is not null; node = node.Parent)
        {
            if ((node is DelegateDeclarationSyntax) ||
                ((node is BaseTypeDeclarationSyntax declaration) && (declaration.Identifier.IsMissing || !IsPartial(declaration.Modifiers))))
            {
                return false;
            }
        }

        var outermost = context.TargetSymbol;
        while (outermost.ContainingType is { } containingType)
        {
            outermost = containingType;
        }

        return outermost is INamedTypeSymbol { IsFileLocal: false, IsImplicitClass: false };
    }

    private static bool IsPartial(SyntaxTokenList modifiers)
    {
        for (var i = modifiers.Count - 1; i >= 0; i--)
        {
            if (modifiers[i].IsKind(SyntaxKind.PartialKeyword))
            {
                return true;
            }
        }

        return false;
    }
}
