namespace SourceGenerateHelper;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;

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

    public static bool HasFullyQualifiedMetadataName(this ITypeSymbol? type, string fullyQualifiedMetadataName) =>
        HasFullName(type, fullyQualifiedMetadataName, true);

    public static bool CanBeNamedWithin(this ITypeSymbol type, ISymbol within, Compilation compilation)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                return array.ElementType.CanBeNamedWithin(within, compilation);
            case INamedTypeSymbol named:
                for (var current = named; current is not null; current = current.ContainingType)
                {
                    if (!HasName(current) || !IsAccessibleWithin(current, within, compilation))
                    {
                        return false;
                    }

                    foreach (var argument in current.TypeArguments)
                    {
                        if (!argument.CanBeNamedWithin(within, compilation) && !current.IsUnboundGenericType &&
                            ((current.TypeKind != TypeKind.Error) || (argument is not IErrorTypeSymbol { Name.Length: 0 })))
                        {
                            return false;
                        }
                    }
                }

                return true;
            default:
                return type.TypeKind is not (TypeKind.Pointer or TypeKind.FunctionPointer);
        }
    }

    private static bool HasName(INamedTypeSymbol type)
    {
        var name = type.Name;
        for (var i = 0; i < name.Length; i++)
        {
            if ((name[i] is not ((>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_')) && ((i == 0) || (name[i] is not (>= '0' and <= '9'))))
            {
                return type.CanBeReferencedByName;
            }
        }

        return name.Length > 0;
    }

    private static bool IsAccessibleWithin(INamedTypeSymbol type, ISymbol within, Compilation compilation) =>
        type.DeclaredAccessibility switch
        {
            Accessibility.Public => true,
            Accessibility.Internal or Accessibility.ProtectedOrInternal when SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly) => !type.IsFileLocal,
            Accessibility.NotApplicable when type.TypeKind == TypeKind.Error => !IsFromMissingAssembly(type),
            _ => (SymbolEqualityComparer.Default.Equals(type.ContainingType, within) || compilation.IsSymbolAccessibleWithin(type, within)) &&
                 !type.MetadataName.StartsWith("<", StringComparison.Ordinal)
        };

    private static bool IsFromMissingAssembly(INamedTypeSymbol type) =>
        type is { ContainingAssembly: not ISourceAssemblySymbol, ContainingModule.Locations.IsEmpty: true };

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

    public static string ToTypeOfExpression(this ITypeSymbol type)
    {
        var name = type.ToTypeOfName();
        return (name.Length > 0) && (name[name.Length - 1] == '?') && (type is INamedTypeSymbol nullable) && (nullable.TypeArguments[0].TypeKind == TypeKind.Error)
            ? $"typeof({name}[]).GetElementType()!"
            : $"typeof({name})";
    }

    public static bool ContainsType(this ITypeSymbol type, Func<ITypeSymbol, bool> predicate)
    {
        if (predicate(type))
        {
            return true;
        }

        switch (type)
        {
            case INamedTypeSymbol named:
                if ((named.Arity > 0) && !named.IsUnboundGenericType)
                {
                    foreach (var argument in named.TypeArguments)
                    {
                        if (argument.ContainsType(predicate))
                        {
                            return true;
                        }
                    }
                }

                return (named.ContainingType is { } containingType) && containingType.ContainsType(predicate);
            case IArrayTypeSymbol array:
                return array.ElementType.ContainsType(predicate);
            case IPointerTypeSymbol pointer:
                return pointer.PointedAtType.ContainsType(predicate);
            case IFunctionPointerTypeSymbol functionPointer:
                foreach (var parameter in functionPointer.Signature.Parameters)
                {
                    if (parameter.Type.ContainsType(predicate))
                    {
                        return true;
                    }
                }

                return functionPointer.Signature.ReturnType.ContainsType(predicate);
            default:
                return false;
        }
    }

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
                : HasFullName(current, name, false) ||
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
                ? HasFullName(definition, name, false) ||
                  (display && ((definition.ToDisplayString() == name) ||
                               (definition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == $"global::{name}")))
                : IndexOfTypeName(name, name.Length, definition, true) == 0)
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
                    !IsHiddenOrAmbiguous(types, i, property.Name, true))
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
        for (var current = type; (current is not null) && (current.SpecialType != SpecialType.System_Object); current = current.BaseType)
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

    public static IReadOnlyList<IPropertySymbol> GetInstanceProperties(this ITypeSymbol type, bool includeStatic = false)
    {
        var types = type.TypeKind == TypeKind.Interface ? GetInterfaceAndBases(type) : GetTypeAndBases(type);
        var properties = new List<IPropertySymbol>();
        for (var i = types.Count - 1; i >= 0; i--)
        {
            foreach (var member in types[i].GetMembers())
            {
                if ((member is IPropertySymbol { CanBeReferencedByName: true } property) && (includeStatic || !property.IsStatic) &&
                    !IsHiddenOrAmbiguous(types, i, property.Name, false))
                {
                    properties.Add(property);
                }
            }
        }

        return properties;
    }

    private static List<ITypeSymbol> GetInterfaceAndBases(ITypeSymbol type)
    {
        var types = new List<ITypeSymbol>();
        AddInterface(types, type);
        return types;
    }

    private static void AddInterface(List<ITypeSymbol> types, ITypeSymbol type)
    {
        foreach (var baseInterface in type.Interfaces)
        {
            if (!types.Contains(baseInterface, SymbolEqualityComparer.Default))
            {
                AddInterface(types, baseInterface);
            }
        }

        types.Insert(0, type);
    }

    private static bool IsHiddenOrAmbiguous(List<ITypeSymbol> types, int index, string name, bool publicOnly)
    {
        var count = types[index].TypeKind == TypeKind.Interface ? types.Count : index;
        for (var i = 0; i < count; i++)
        {
            if ((i != index) && HasMember(types[i], name, publicOnly) &&
                ((i < index) || !types[index].AllInterfaces.Contains((INamedTypeSymbol)types[i], SymbolEqualityComparer.Default)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasMember(ITypeSymbol type, string name, bool publicOnly)
    {
        foreach (var member in type.GetMembers(name))
        {
            if ((member.DeclaredAccessibility == Accessibility.Public) ||
                (!publicOnly && (member.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedOrInternal)))
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasRequiredMembers(this ITypeSymbol type)
    {
        for (var current = type; current is { SpecialType: SpecialType.None }; current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true })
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

    public static ImmutableArray<AttributeData> GetAttributes(this ISymbol symbol, bool inherit)
    {
        var attributes = symbol.GetAttributes();
        for (var current = inherit ? GetInherited(symbol) : null; current is not null; current = GetInherited(current))
        {
            attributes = AddInheritedAttributes(attributes, current.GetAttributes());
        }

        return attributes;
    }

    private static ISymbol? GetInherited(ISymbol symbol) =>
        symbol.Kind switch
        {
            SymbolKind.NamedType => ((INamedTypeSymbol)symbol).BaseType,
            SymbolKind.Parameter => (GetOverridden(symbol.ContainingSymbol) as IMethodSymbol)?.Parameters[((IParameterSymbol)symbol).Ordinal],
            _ => symbol.IsOverride ? GetOverridden(symbol) : null
        };

    private static ImmutableArray<AttributeData> AddInheritedAttributes(ImmutableArray<AttributeData> attributes, ImmutableArray<AttributeData> inherited)
    {
        foreach (var attribute in inherited)
        {
            var usage = GetAttributeUsage(attribute);
            if (GetUsageValue(usage, "Inherited", true) &&
                (GetUsageValue(usage, "AllowMultiple", false) || !attributes.Any(x => SymbolEqualityComparer.Default.Equals(x.AttributeClass, attribute.AttributeClass))))
            {
                attributes = attributes.Add(attribute);
            }
        }

        return attributes;
    }

    private static AttributeData? GetAttributeUsage(AttributeData attribute) =>
        attribute.AttributeClass?.FindAttribute("System.AttributeUsageAttribute");

    private static bool GetUsageValue(AttributeData? usage, string name, bool defaultValue) =>
        (usage is not null) && usage.TryGetNamedArgument<bool>(name, out var value) ? value : defaultValue;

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

    public static AttributeData? FindAttribute(this ISymbol symbol, string fullyQualifiedMetadataName, bool inherit) =>
        symbol.FindAttribute(fullyQualifiedMetadataName) ??
        (inherit && (GetInherited(symbol) is { } inherited) ? FindInheritedAttribute(inherited, fullyQualifiedMetadataName) : null);

    private static AttributeData? FindInheritedAttribute(ISymbol inherited, string fullyQualifiedMetadataName)
    {
        for (var current = inherited; current is not null; current = GetInherited(current))
        {
            if (current.FindAttribute(fullyQualifiedMetadataName) is { } attribute)
            {
                return GetUsageValue(GetAttributeUsage(attribute), "Inherited", true) ? attribute : null;
            }
        }

        return null;
    }

    public static bool HasAttribute(this ISymbol symbol, string fullyQualifiedMetadataName) =>
        symbol.FindAttribute(fullyQualifiedMetadataName) is not null;

    public static bool HasAttribute(this ISymbol symbol, string fullyQualifiedMetadataName, bool inherit) =>
        symbol.FindAttribute(fullyQualifiedMetadataName, inherit) is not null;

    public static bool IsObsolete(this ISymbol symbol) =>
        symbol.IsObsolete(out _);

    public static bool IsObsolete(this ISymbol symbol, out bool isError)
    {
        var isObsolete = HasObsoleteAttribute(symbol, out isError);

        if (!isError && symbol.IsOverride && (GetFirstDeclaration(symbol) is { } declaration))
        {
            isObsolete |= HasObsoleteAttribute(declaration, out isError);
        }

        if (!isError && (GetObsoleteContainer(symbol) is { } container))
        {
            isObsolete |= container.IsObsolete(out isError);
        }

        return isObsolete;
    }

    private static bool HasObsoleteAttribute(ISymbol symbol, out bool isError)
    {
        var attribute = symbol.FindAttribute("System.ObsoleteAttribute");
        isError = (attribute is not null) && attribute.TryGetConstructorArgument<bool>(1, out var error) && error;
        return attribute is not null;
    }

    private static ISymbol? GetFirstDeclaration(ISymbol symbol)
    {
        var declaration = GetOverridden(symbol);
        while ((declaration is not null) && declaration.IsOverride)
        {
            declaration = GetOverridden(declaration);
        }

        return declaration;
    }

    private static ISymbol? GetOverridden(ISymbol symbol) =>
        symbol.Kind switch
        {
            SymbolKind.Property => ((IPropertySymbol)symbol).OverriddenProperty,
            SymbolKind.Method => ((IMethodSymbol)symbol).OverriddenMethod,
            SymbolKind.Event => ((IEventSymbol)symbol).OverriddenEvent,
            _ => null
        };

    private static ISymbol? GetObsoleteContainer(ISymbol symbol) =>
        symbol.Kind switch
        {
            SymbolKind.Method => ((IMethodSymbol)symbol).AssociatedSymbol,
            SymbolKind.NamedType => symbol.ContainingType,
            _ => null
        };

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

    private static bool HasFullName(ITypeSymbol? type, string name, bool isMetadataName)
    {
        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        var end = name.Length;
        var current = named;
        while (true)
        {
            end = IndexOfTypeName(name, end, current, isMetadataName);
            if (end < 0)
            {
                return false;
            }

            if (current.ContainingType is not { } containingType)
            {
                return EndsWithNamespace(name, end, current.ContainingNamespace) && (named.TypeKind != TypeKind.Error);
            }

            if ((end == 0) || ((name[end - 1] != '+') && (isMetadataName || (name[end - 1] != '.'))))
            {
                return false;
            }

            end--;
            current = containingType;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int IndexOfTypeName(string text, int end, INamedTypeSymbol type, bool isMetadataName)
    {
        var nameEnd = (end > 0) && (text[end - 1] is >= '0' and <= '9') ? IndexOfArity(text, end, type.Arity) : end;
        if (nameEnd < 0)
        {
            return -1;
        }

        var name = type.Name;
        if (((nameEnd > 0) && (name.Length > 0) && (text[nameEnd - 1] != name[name.Length - 1])) || !EndsWith(text, nameEnd, name))
        {
            return -1;
        }

        if (nameEnd == end)
        {
            if (type.Arity > 0)
            {
                return -1;
            }

            if (!isMetadataName)
            {
                return end - name.Length;
            }
        }

        var metadataName = type.MetadataName;
        return (metadataName.Length == end - nameEnd + name.Length) || EndsWith(text, end, metadataName) ? end - metadataName.Length : -1;
    }

    private static int IndexOfArity(string text, int end, int arity)
    {
        if (arity == 0)
        {
            return end;
        }

        for (; arity > 0; arity /= 10)
        {
            if ((end == 0) || (text[end - 1] != '0' + (arity % 10)))
            {
                return -1;
            }

            end--;
        }

        return (end > 0) && (text[end - 1] == '`') ? end - 1 : -1;
    }

    private static bool EndsWith(string text, int end, string value) =>
        (end >= value.Length) && (String.CompareOrdinal(text, end - value.Length, value, 0, value.Length) == 0);

    private static bool EndsWithNamespace(string text, int end, INamespaceSymbol? ns)
    {
        for (var current = ns; current is { Name: { Length: > 0 } name }; current = current.ContainingNamespace)
        {
            if ((end == 0) || (text[end - 1] != '.') || !EndsWith(text, end - 1, name))
            {
                return false;
            }

            end -= name.Length + 1;
        }

        return end == 0;
    }
}
