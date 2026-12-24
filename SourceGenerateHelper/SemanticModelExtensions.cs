namespace SourceGenerateHelper;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class SemanticModelExtensions
{
    public static bool IsImplicitlyConvertible(this SemanticModel semanticModel, int position, string expression, ITypeSymbol type) =>
        semanticModel.ClassifyConversion(position, SyntaxFactory.ParseExpression(expression), type).IsImplicit;

    public static ISymbol? LookupMember(this SemanticModel semanticModel, int position, ITypeSymbol type, string name)
    {
        var symbols = semanticModel.LookupSymbols(position, type, name);
        return symbols.Length == 1 ? symbols[0] : null;
    }

    public static IReadOnlyList<IPropertySymbol> LookupInstanceProperties(this SemanticModel semanticModel, int position, ITypeSymbol type)
    {
        var properties = new List<IPropertySymbol>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var symbol in semanticModel.LookupSymbols(position, type))
        {
            if ((symbol is IPropertySymbol { IsStatic: false, IsIndexer: false }) &&
                names.Add(symbol.Name) &&
                (semanticModel.LookupMember(position, type, symbol.Name) is IPropertySymbol { IsStatic: false } property))
            {
                properties.Add(property);
            }
        }

        return properties;
    }

    public static EquatableArray<UsingInfo> GetUsings(this SemanticModel semanticModel, SyntaxNode node, bool includeAliases = false)
    {
        UsingInfo[] usings = [];
        var count = 0;
        for (var current = node; current is not null; current = current.Parent)
        {
            var directives = current switch
            {
                CompilationUnitSyntax unit => unit.Usings,
                BaseNamespaceDeclarationSyntax ns => ns.Usings,
                _ => default
            };
            Array.Resize(ref usings, count + directives.Count);
            foreach (var directive in directives)
            {
                if (directive.GlobalKeyword.IsKind(SyntaxKind.None) && (includeAliases || (directive.Alias is null)) &&
                    (GetUsingText(semanticModel, directive) is { } text))
                {
                    usings[count] = new UsingInfo(text, current is BaseNamespaceDeclarationSyntax);
                    count++;
                }
            }
        }

        Array.Resize(ref usings, count);
        return usings;
    }

    private static string? GetUsingText(SemanticModel semanticModel, UsingDirectiveSyntax directive)
    {
        var target = directive.Alias is null
            ? semanticModel.GetSymbolInfo(directive.NamespaceOrType).Symbol
            : semanticModel.GetDeclaredSymbol(directive)?.Target;
        if (IsExternName(semanticModel, directive.NamespaceOrType) ||
            ((target is ITypeSymbol type) && type.ContainsType(static x => x is INamedTypeSymbol { IsFileLocal: true })))
        {
            return null;
        }

        var name = target is null or IErrorTypeSymbol
            ? directive.NamespaceOrType.ToString()
            : GetUsingTarget(target, directive.NamespaceOrType);
        var keywords = (directive.StaticKeyword.IsKind(SyntaxKind.None) ? string.Empty : "static ") + (directive.UnsafeKeyword.IsKind(SyntaxKind.None) ? string.Empty : "unsafe ");
        return directive.Alias is { } alias ? $"using {keywords}{alias.Name.Identifier.Text} = {name};" : $"using {keywords}{name};";
    }

    private static bool IsExternName(SemanticModel semanticModel, TypeSyntax syntax)
    {
        while (syntax is QualifiedNameSyntax qualified)
        {
            syntax = qualified.Left;
        }

        return (syntax is AliasQualifiedNameSyntax name) && (semanticModel.GetAliasInfo(name.Alias) is { IsExtern: true });
    }

    private static string GetUsingTarget(ISymbol target, TypeSyntax syntax)
    {
        var name = target.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable);
        if ((syntax is not NameSyntax) || (target is not INamedTypeSymbol type) || name.StartsWith("global::", StringComparison.Ordinal) || (name == syntax.ToString()))
        {
            return name;
        }

        var arguments = String.Join(", ", type.TypeArguments.Select(static x => x.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable)));
        return arguments.Length > 0 ? $"global::System.{type.Name}<{arguments}>" : $"global::System.{type.Name}";
    }
}
