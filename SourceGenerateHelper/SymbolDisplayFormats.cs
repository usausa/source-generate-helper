namespace SourceGenerateHelper;

using Microsoft.CodeAnalysis;

internal static class SymbolDisplayFormats
{
    public static SymbolDisplayFormat FullyQualifiedNullable { get; } =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
}
