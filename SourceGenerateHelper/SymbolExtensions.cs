namespace SourceGenerateHelper;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class SymbolExtensions
{
    // ------------------------------------------------------------
    // Namespace
    // ------------------------------------------------------------

    public static IEnumerable<INamedTypeSymbol> GetTypeMembersRecursive(this INamespaceSymbol namespaceSymbol) =>
        namespaceSymbol.GetTypeMembersRecursive(static _ => true);

    public static IEnumerable<INamedTypeSymbol> GetTypeMembersRecursive(this INamespaceSymbol namespaceSymbol, Func<INamedTypeSymbol, bool> predicate)
    {
        var types = new List<INamedTypeSymbol>();
        CollectTypeMembers(namespaceSymbol, predicate, types);
        return types;
    }

    private static void CollectTypeMembers(INamespaceOrTypeSymbol container, Func<INamedTypeSymbol, bool> predicate, List<INamedTypeSymbol> types)
    {
        foreach (var type in container.GetTypeMembers())
        {
            if (type.TypeKind == TypeKind.Extension)
            {
                continue;
            }

            if (predicate(type))
            {
                types.Add(type);
            }

            CollectTypeMembers(type, predicate, types);
        }

        if (container is INamespaceSymbol namespaceSymbol)
        {
            foreach (var nestedNamespace in namespaceSymbol.GetNamespaceMembers())
            {
                CollectTypeMembers(nestedNamespace, predicate, types);
            }
        }
    }

    // ------------------------------------------------------------
    // Type
    // ------------------------------------------------------------

    public static string GetDeclarationName(this INamedTypeSymbol symbol) =>
        symbol.Arity > 0
            ? $"{CSharpIdentifier.EscapeTypeName(symbol.Name)}<{String.Join(", ", symbol.TypeParameters.Select(static x => CSharpIdentifier.EscapeTypeName(x.Name)))}>"
            : CSharpIdentifier.EscapeTypeName(symbol.Name);

    public static bool IsGenericType(this ITypeSymbol symbol) =>
        symbol is INamedTypeSymbol { IsGenericType: true } or ITypeParameterSymbol;

    public static string GetDeclarationKeyword(this INamedTypeSymbol symbol) =>
        symbol.TypeKind switch
        {
            TypeKind.Interface => "interface",
            TypeKind.Struct or TypeKind.Enum => symbol.IsRecord ? "record struct" : IsUnionDeclaration(symbol) ? "union" : "struct",
            _ => symbol.IsRecord ? "record" : "class"
        };

    private static bool IsUnionDeclaration(INamedTypeSymbol symbol) =>
        symbol.IsUnion && symbol.DeclaringSyntaxReferences.Any(static x => x.GetSyntax() is UnionDeclarationSyntax);

    // Every part repeats the variance of the type parameters (CS1067)
    public static string GetPartialDeclaration(this INamedTypeSymbol symbol) =>
        symbol.Arity > 0
            ? $"partial {symbol.GetDeclarationKeyword()} {CSharpIdentifier.EscapeTypeName(symbol.Name)}<{String.Join(", ", symbol.TypeParameters.Select(static x => GetVarianceKeyword(x.Variance) + CSharpIdentifier.EscapeTypeName(x.Name)))}>"
            : "partial " + symbol.GetDeclarationKeyword() + " " + CSharpIdentifier.EscapeTypeName(symbol.Name);

    public static IReadOnlyList<INamedTypeSymbol> GetContainingTypes(this INamedTypeSymbol symbol)
    {
        var types = new List<INamedTypeSymbol>();
        for (var type = symbol.ContainingType; type is not null; type = type.ContainingType)
        {
            types.Insert(0, type);
        }

        return types;
    }

    public static bool HasFullyQualifiedMetadataName(this ITypeSymbol? type, string fullyQualifiedMetadataName)
    {
        if ((type is not INamedTypeSymbol named) || (named.TypeKind == TypeKind.Error))
        {
            return false;
        }

        var end = fullyQualifiedMetadataName.Length;
        var current = named;
        while (true)
        {
            if (!EndsWith(fullyQualifiedMetadataName, end, current.MetadataName))
            {
                return false;
            }

            end -= current.MetadataName.Length;
            if (current.ContainingType is null)
            {
                break;
            }

            if ((end == 0) || (fullyQualifiedMetadataName[end - 1] != '+'))
            {
                return false;
            }

            end--;
            current = current.ContainingType;
        }

        return EndsWithNamespace(fullyQualifiedMetadataName, end, current.ContainingNamespace);
    }

    public static bool CanBeNamedWithin(this ITypeSymbol type, ISymbol within, Compilation compilation) =>
        type.HasGlobalName() && compilation.IsSymbolAccessibleWithin(type, within);

    internal static bool HasGlobalName(this ITypeSymbol type)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                return array.ElementType.HasGlobalName();
            case INamedTypeSymbol named:
                for (var current = named; current is not null; current = current.ContainingType)
                {
                    if ((current.TypeKind == TypeKind.Error) || !current.CanBeReferencedByName ||
                        current.MetadataName.StartsWith("<", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    if (!current.IsUnboundGenericType)
                    {
                        foreach (var argument in current.TypeArguments)
                        {
                            if (!argument.HasGlobalName())
                            {
                                return false;
                            }
                        }
                    }
                }

                return true;
            default:
                return type.TypeKind is not (TypeKind.Error or TypeKind.Pointer or TypeKind.FunctionPointer);
        }
    }

    // typeof refuses dynamic and a nullable reference type at its top level
    public static string ToTypeOfName(this ITypeSymbol type) =>
        type switch
        {
            { TypeKind: TypeKind.Dynamic } => "object",
            INamedTypeSymbol { IsUnboundGenericType: true, OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } => "global::System.Nullable<>",
            _ => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
        };

    // ------------------------------------------------------------
    // Nullable
    // ------------------------------------------------------------

    public static bool IsNullableType(this ITypeSymbol type)
    {
        if (type.NullableAnnotation == NullableAnnotation.Annotated)
        {
            return true;
        }

        if (type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return true;
        }

        return false;
    }

    public static ITypeSymbol GetUnderlyingType(this ITypeSymbol type)
    {
        if ((type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T) &&
            (type is INamedTypeSymbol namedType) &&
            (namedType.TypeArguments.Length == 1))
        {
            return namedType.TypeArguments[0];
        }

        if ((type.NullableAnnotation == NullableAnnotation.Annotated) &&
            (type is INamedTypeSymbol refType))
        {
            return refType.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        }

        return type;
    }

    public static bool CanBeNull(this ITypeSymbol type) =>
        type switch
        {
            ITypeParameterSymbol parameter => !parameter.HasValueTypeConstraint && !parameter.HasUnmanagedTypeConstraint,
            { TypeKind: TypeKind.Pointer or TypeKind.FunctionPointer } => false,
            _ => !type.IsValueType || (type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        };

    // ------------------------------------------------------------
    // Base
    // ------------------------------------------------------------

    public static bool InheritsFrom(this ITypeSymbol typeSymbol, string baseTypeFullName)
    {
        var name = RemoveGlobalPrefix(baseTypeFullName);
        var constructed = name.IndexOf('<') >= 0;
        var qualified = name.IndexOf('.') >= 0;
        for (var current = typeSymbol; current is not null; current = current.BaseType)
        {
            if (constructed
                ? (current.ToDisplayString() == name) ||
                  (current.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == $"global::{name}")
                : HasFullName(current, name) ||
                  (!qualified && (current.ToDisplayString() == name)))
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------
    // Interface
    // ------------------------------------------------------------

    public static bool IsImplementGenericInterface(this ITypeSymbol typeSymbol, INamedTypeSymbol genericInterfaceDefinition) =>
        typeSymbol.AllInterfaces.Any(i =>
            SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, genericInterfaceDefinition));

    public static bool IsImplementsInterfaceByName(this ITypeSymbol typeSymbol, string metadataName)
    {
        var name = RemoveGlobalPrefix(metadataName);
        var qualified = (name.IndexOf('.') >= 0) || (name.Length != metadataName.Length);
        var display = name.IndexOf('<') >= 0;
        foreach (var iface in typeSymbol.AllInterfaces)
        {
            var definition = iface.OriginalDefinition;
            if (qualified
                ? HasFullName(definition, name) ||
                  (display && ((definition.ToDisplayString() == name) ||
                               (definition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == $"global::{name}")))
                : definition.MetadataName == name)
            {
                return true;
            }
        }

        return false;
    }

    // -------------------------------------------------------
    // Collection
    // -------------------------------------------------------

    public static ITypeSymbol? GetCollectionElementType(this ITypeSymbol collectionType)
    {
        if (collectionType is IArrayTypeSymbol arrayType)
        {
            return arrayType.ElementType;
        }

        if ((collectionType is INamedTypeSymbol namedType) && (namedType.IsGenericType || (namedType.SpecialType == SpecialType.None)))
        {
            if (namedType.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            {
                return namedType.TypeArguments[0];
            }

            foreach (var iface in namedType.AllInterfaces)
            {
                if (iface.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
                {
                    return iface.TypeArguments[0];
                }
            }
        }

        return null;
    }

    // -------------------------------------------------------
    // Property
    // -------------------------------------------------------

    public static IReadOnlyList<IPropertySymbol> GetAllPublicProperties(this ITypeSymbol type)
    {
        var types = GetTypeAndBases(type);
        var properties = new List<IPropertySymbol>();
        for (var i = 0; i < types.Count; i++)
        {
            foreach (var member in types[i].GetMembers())
            {
                if ((member is IPropertySymbol { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public } property) &&
                    !HasPublicMember(types, i, property.Name))
                {
                    properties.Add(property);
                }
            }
        }

        return properties;
    }

    private static List<ITypeSymbol> GetTypeAndBases(ITypeSymbol type)
    {
        var types = new List<ITypeSymbol>();
        for (var current = type; current is not null; current = current.BaseType)
        {
            types.Add(current);
        }

        if (type.TypeKind == TypeKind.Interface)
        {
            foreach (var baseInterface in type.AllInterfaces)
            {
                types.Add(baseInterface);
            }
        }

        return types;
    }

    private static bool HasPublicMember(List<ITypeSymbol> types, int count, string name)
    {
        for (var i = 0; i < count; i++)
        {
            foreach (var member in types[i].GetMembers(name))
            {
                if (member.DeclaredAccessibility == Accessibility.Public)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static IMethodSymbol? GetOwnOrInheritedGetMethod(this IPropertySymbol property)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if (current.GetMethod is { } getter)
            {
                return getter;
            }
        }

        return null;
    }

    public static IMethodSymbol? GetOwnOrInheritedSetMethod(this IPropertySymbol property)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if (current.SetMethod is { } setter)
            {
                return setter;
            }
        }

        return null;
    }

    // ------------------------------------------------------------
    // Attribute
    // ------------------------------------------------------------

    public static AttributeData? FindAttribute(this ISymbol symbol, string fullyQualifiedMetadataName)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass.HasFullyQualifiedMetadataName(fullyQualifiedMetadataName))
            {
                return attribute;
            }
        }

        return null;
    }

    public static bool HasAttribute(this ISymbol symbol, string fullyQualifiedMetadataName) =>
        symbol.FindAttribute(fullyQualifiedMetadataName) is not null;

    public static bool IsObsolete(this ISymbol symbol) =>
        symbol.IsObsolete(out _);

    public static bool IsObsolete(this ISymbol symbol, out bool isError)
    {
        var attribute = symbol.FindAttribute("System.ObsoleteAttribute");
        isError = (attribute is not null) && attribute.TryGetConstructorArgument<bool>(1, out var error) && error;
        return attribute is not null;
    }

    // ------------------------------------------------------------
    // Parameter
    // ------------------------------------------------------------

    public static string? GetDefaultValueExpression(this IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue)
        {
            return null;
        }

        var type = parameter.Type;
        var value = parameter.ExplicitDefaultValue;
        if (value is null)
        {
            var canBeNull = type.CanBeNull();
            var expression = canBeNull && (type is not ITypeParameterSymbol { IsReferenceType: false })
                ? "null"
                : "default(" + type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable) + ")";
            return canBeNull && !type.IsNullableType() ? expression + "!" : expression;
        }

        var valueType = type.GetUnderlyingType();
        return valueType.TypeKind == TypeKind.Enum ? CSharpLiteral.FormatEnum(valueType, value) : CSharpLiteral.Format(value);
    }

    // ------------------------------------------------------------
    // Numeric
    // ------------------------------------------------------------

    public static bool IsIntegralType(this ITypeSymbol type) =>
        type.SpecialType is
            SpecialType.System_Byte or
            SpecialType.System_SByte or
            SpecialType.System_Int16 or
            SpecialType.System_UInt16 or
            SpecialType.System_Int32 or
            SpecialType.System_UInt32 or
            SpecialType.System_Int64 or
            SpecialType.System_UInt64;

    // ------------------------------------------------------------
    // Enum
    // ------------------------------------------------------------

    public static ITypeSymbol? GetEnumUnderlyingType(this ITypeSymbol type)
    {
        if ((type is INamedTypeSymbol { IsGenericType: true } nullableType) &&
            (nullableType.ConstructedFrom.SpecialType == SpecialType.System_Nullable_T) &&
            (nullableType.TypeArguments[0] is INamedTypeSymbol { TypeKind: TypeKind.Enum } innerEnum))
        {
            return innerEnum.EnumUnderlyingType;
        }

        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } namedEnum)
        {
            return namedEnum.EnumUnderlyingType;
        }

        return null;
    }

    // ------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------

    private static string GetVarianceKeyword(VarianceKind variance) =>
        variance switch
        {
            VarianceKind.In => "in ",
            VarianceKind.Out => "out ",
            _ => string.Empty
        };

    private static string RemoveGlobalPrefix(string name) =>
        name.StartsWith("global::", StringComparison.Ordinal) ? name.Substring("global::".Length) : name;

    private static bool EndsWith(string text, int end, string value) =>
        (end >= value.Length) && (String.CompareOrdinal(text, end - value.Length, value, 0, value.Length) == 0);

    private static bool EndsWithNamespace(string text, int end, INamespaceSymbol? ns)
    {
        for (var current = ns; (current is not null) && !current.IsGlobalNamespace; current = current.ContainingNamespace)
        {
            if ((end == 0) || (text[end - 1] != '.') || !EndsWith(text, end - 1, current.Name))
            {
                return false;
            }

            end -= current.Name.Length + 1;
        }

        return end == 0;
    }

    private static bool HasFullName(ITypeSymbol type, string name)
    {
        if ((type is not INamedTypeSymbol named) || (named.TypeKind == TypeKind.Error))
        {
            return false;
        }

        var end = name.Length;
        var current = named;
        while (true)
        {
            var generic = current.Arity > 0;
            if (generic && ((end == 0) || (name[end - 1] is not (>= '0' and <= '9'))))
            {
                return false;
            }

            var text = generic ? current.MetadataName : current.Name;
            if (!EndsWith(name, end, text))
            {
                return false;
            }

            end -= text.Length;
            if (current.ContainingType is null)
            {
                break;
            }

            if ((end == 0) || (name[end - 1] is not ('.' or '+')))
            {
                return false;
            }

            end--;
            current = current.ContainingType;
        }

        return EndsWithNamespace(name, end, current.ContainingNamespace);
    }
}
