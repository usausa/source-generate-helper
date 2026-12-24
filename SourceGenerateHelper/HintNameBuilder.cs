namespace SourceGenerateHelper;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Microsoft.CodeAnalysis;

internal static class HintNameBuilder
{
    public const string DefaultExtension = ".g.cs";

    public static string Build(string? ns, params string[] parts) =>
        BuildWithExtension(ns, DefaultExtension, parts);

    public static string BuildFromType(INamedTypeSymbol type, params string[] parts) =>
        BuildFromTypeWithExtension(type, DefaultExtension, parts);

    public static string BuildFromTypeWithExtension(INamedTypeSymbol type, string extension, params string[] parts)
    {
        var ns = type.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : null;
        return BuildWithExtension(ns, extension, [GetTypePart(type), .. parts]);
    }

    public static string BuildWithExtension(string? ns, string extension, params string[] parts)
    {
        var buffer = new StringBuilder();
        var first = true;

        if (!String.IsNullOrEmpty(ns))
        {
            AppendEscaped(buffer, ns!);
            first = false;
        }

        foreach (var part in parts)
        {
            if (String.IsNullOrEmpty(part))
            {
                continue;
            }

            if (!first)
            {
                buffer.Append('_');
            }

            AppendEscaped(buffer, part);
            first = false;
        }

        buffer.Append(extension);

        return buffer.ToString();
    }

    public static IReadOnlyDictionary<string, (T Item, T Other)> FindCollisions<T>(IEnumerable<T> items, Func<T, string> hintNameSelector)
    {
        var firsts = new Dictionary<string, (string HintName, T Item)>((items as ICollection<T>)?.Count ?? 0, StringComparer.OrdinalIgnoreCase);
        var others = new List<(string HintName, T Item)>();
        foreach (var item in items)
        {
            var entry = (HintName: hintNameSelector(item), Item: item);
            if (!firsts.TryGetValue(entry.HintName, out var first))
            {
                firsts.Add(entry.HintName, entry);
            }
            else if (first.HintName != entry.HintName)
            {
                if (String.CompareOrdinal(entry.HintName, first.HintName) < 0)
                {
                    firsts[entry.HintName] = entry;
                    entry = first;
                }

                others.Add(entry);
            }
        }

        var collisions = new Dictionary<string, (T Item, T Other)>(StringComparer.Ordinal);
        if (others.Count == 0)
        {
            return collisions;
        }

        foreach (var (hintName, item) in others.OrderBy(static x => x.HintName, StringComparer.Ordinal))
        {
            if (!collisions.ContainsKey(hintName))
            {
                collisions.Add(hintName, (item, firsts[hintName].Item));
            }
        }

        return collisions;
    }

    private static string GetTypePart(INamedTypeSymbol type) =>
        type.ContainingType is null ? type.MetadataName : GetTypePart(type.ContainingType) + "+" + type.MetadataName;

    private static void AppendEscaped(StringBuilder buffer, string value)
    {
        foreach (var c in value)
        {
            // The @ of a keyword is not taken in a hint name (ArgumentException)
            if (c == '@')
            {
                continue;
            }

            buffer.Append(c switch
            {
                '.' => '_',
                '_' => '-',
                '<' => '[',
                '>' => ']',
                _ => c
            });
        }
    }
}
