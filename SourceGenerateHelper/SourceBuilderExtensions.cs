namespace SourceGenerateHelper;

using System;
using System.Collections.Generic;

using Microsoft.CodeAnalysis;

internal static class SourceBuilderExtensions
{
    // ------------------------------------------------------------
    // Condition
    // ------------------------------------------------------------

    public static SourceBuilder AppendIf(this SourceBuilder builder, bool condition, string value) =>
        condition ? builder.Append(value) : builder;

    public static SourceBuilder AppendIf<T>(this SourceBuilder builder, bool condition, T? value) =>
        (condition && (value is not null)) ? builder.Append(value) : builder;

    public static SourceBuilder AppendFormatIf(this SourceBuilder builder, bool condition, string format, params object[] args) =>
        condition ? builder.AppendFormat(format, args) : builder;

    public static SourceBuilder AppendJoinIf<T>(this SourceBuilder builder, bool condition, IEnumerable<T> source, string separator) =>
        condition ? builder.AppendJoin(source, separator) : builder;

    // ------------------------------------------------------------
    // Apply
    // ------------------------------------------------------------

    public static SourceBuilder AppendBy(this SourceBuilder builder, Action<SourceBuilder> action)
    {
        action(builder);
        return builder;
    }

    public static SourceBuilder AppendBy<T1>(this SourceBuilder builder, T1 p1, Action<SourceBuilder, T1> action)
    {
        action(builder, p1);
        return builder;
    }

    public static SourceBuilder AppendBy<T1, T2>(this SourceBuilder builder, T1 p1, T2 p2, Action<SourceBuilder, T1, T2> action)
    {
        action(builder, p1, p2);
        return builder;
    }

    public static SourceBuilder AppendBy<T1, T2, T3>(this SourceBuilder builder, T1 p1, T2 p2, T3 p3, Action<SourceBuilder, T1, T2, T3> action)
    {
        action(builder, p1, p2, p3);
        return builder;
    }

    // ------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------

    public static SourceBuilder BeginScope(this SourceBuilder builder)
    {
        builder.Indent().Append('{').NewLine();
        builder.IndentLevel++;
        return builder;
    }

    public static SourceBuilder EndScope(this SourceBuilder builder)
    {
        builder.IndentLevel--;
        builder.Indent().Append('}').NewLine();
        return builder;
    }

    public static SourceBuilder EndScope(this SourceBuilder builder, bool semicolon)
    {
        builder.IndentLevel--;
        builder.Indent().Append(semicolon ? "};" : "}").NewLine();
        return builder;
    }

    public static SourceBuilder AppendLine(this SourceBuilder builder, string value) =>
        builder.Indent().Append(value).NewLine();

    public static SourceBuilder Accessibility(this SourceBuilder builder, Accessibility accessibility) =>
        builder.Append(accessibility.ToText());

    public static SourceBuilder Type(this SourceBuilder builder, ITypeSymbol type) =>
        builder.Append(type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable));

    public static SourceBuilder Argument(this SourceBuilder builder, ITypeSymbol type, string name) =>
        builder.Type(type).Append(' ').Append(CSharpIdentifier.Escape(name));

    public static SourceBuilder Argument(this SourceBuilder builder, string type, string name) =>
        builder.Append(type).Append(' ').Append(CSharpIdentifier.Escape(name));

    public static SourceBuilder Arguments(this SourceBuilder builder, IEnumerable<(ITypeSymbol Type, string Name)> source)
    {
        var append = false;
        foreach (var (type, name) in source)
        {
            builder.Type(type).Append(' ').Append(CSharpIdentifier.Escape(name)).Append(", ");
            append = true;
        }

        if (append)
        {
            builder.Length -= 2;
        }

        return builder;
    }

    public static SourceBuilder Arguments(this SourceBuilder builder, IEnumerable<(string Type, string Name)> source)
    {
        var append = false;
        foreach (var (type, name) in source)
        {
            builder.Append(type).Append(' ').Append(CSharpIdentifier.Escape(name)).Append(", ");
            append = true;
        }

        if (append)
        {
            builder.Length -= 2;
        }

        return builder;
    }

    public static SourceBuilder Generics(this SourceBuilder builder, ITypeSymbol type) =>
        builder.Append('<').Type(type).Append('>');

    public static SourceBuilder Generics(this SourceBuilder builder, string type) =>
        builder.Append('<').Append(type).Append('>');

    public static SourceBuilder Generics(this SourceBuilder builder, params ITypeSymbol[] types)
    {
        if (types.Length == 0)
        {
            return builder;
        }

        builder.Append('<');
        foreach (var type in types)
        {
            builder.Type(type).Append(", ");
        }
        builder.Length -= 2;
        builder.Append('>');

        return builder;
    }

    public static SourceBuilder Generics(this SourceBuilder builder, params string[] types)
    {
        if (types.Length == 0)
        {
            return builder;
        }

        builder.Append('<');
        foreach (var type in types)
        {
            builder.Append(type).Append(", ");
        }
        builder.Length -= 2;
        builder.Append('>');

        return builder;
    }

    public static SourceBuilder Return(this SourceBuilder builder, string name) =>
        builder.Indent().Append("return ").Append(name).Append(';').NewLine();

    public static SourceBuilder YieldReturn(this SourceBuilder builder, string name) =>
        builder.Indent().Append("yield return ").Append(name).Append(';').NewLine();

    public static SourceBuilder Var(this SourceBuilder builder, string name, string value) =>
        builder.Local("var", name, value);

    public static SourceBuilder Local(this SourceBuilder builder, string type, string name, string? value = null)
    {
        builder.Indent().Append(type).Append(' ').Append(CSharpIdentifier.Escape(name));
        if (value is not null)
        {
            builder.Append(" = ").Append(value);
        }
        builder.Append(';').NewLine();
        return builder;
    }

    public static SourceBuilder AutoGenerated(this SourceBuilder builder) =>
        builder.Indent().Append("// <auto-generated />").NewLine();

    public static SourceBuilder EnableNullable(this SourceBuilder builder) =>
        builder.Indent().Append("#nullable enable").NewLine();

    public static SourceBuilder Disable(this SourceBuilder builder, string id) =>
        builder.Indent().Append("#pragma warning disable ").Append(id).NewLine();

    public static SourceBuilder Namespace(this SourceBuilder builder, string ns) =>
        String.IsNullOrEmpty(ns) ? builder : builder.Indent().Append("namespace ").Append(CSharpIdentifier.EscapeQualifiedName(ns)).Append(';').NewLine();

    public static SourceBuilder Using(this SourceBuilder builder, string ns) =>
        builder.Indent().Append("using ").Append(CSharpIdentifier.EscapeQualifiedName(ns)).Append(';').NewLine();

    public static SourceBuilder Usings(this SourceBuilder builder, EquatableArray<UsingInfo> usings, bool isInNamespace)
    {
        UsingInfo[] items = usings;
        var any = false;
        for (var i = 0; i < items.Length; i++)
        {
            if ((items[i].IsInNamespace == isInNamespace) && !IsWritten(items, i))
            {
                builder.AppendLine(items[i].Text);
                any = true;
            }
        }

        return any ? builder.NewLine() : builder;
    }

    private static bool IsWritten(UsingInfo[] items, int index)
    {
        var (text, isInNamespace) = items[index];
        for (var i = 0; i < index; i++)
        {
            if ((items[i].Text == text) && (items[i].IsInNamespace == isInNamespace))
            {
                return true;
            }
        }

        return false;
    }

    public static SourceBuilder Comment(this SourceBuilder builder, string comment) =>
        builder.Indent().Append("// ").Append(comment).NewLine();

    public static SourceBuilder If(this SourceBuilder builder, string condition) =>
        builder.Indent().Append("if (").Append(condition).Append(')').NewLine().BeginScope();

    public static SourceBuilder Else(this SourceBuilder builder) =>
        builder.EndScope().Indent().Append("else").NewLine().BeginScope();

    public static SourceBuilder ElseIf(this SourceBuilder builder, string condition) =>
        builder.EndScope().Indent().Append("else if (").Append(condition).Append(')').NewLine().BeginScope();

    public static SourceBuilder EndIf(this SourceBuilder builder) =>
        builder.EndScope();

    public static SourceBuilder For(this SourceBuilder builder, string initializer, string condition, string iterator) =>
        builder.Indent().Append("for (var ").Append(initializer).Append("; ").Append(condition).Append("; ").Append(iterator).Append(')').NewLine().BeginScope();

    public static SourceBuilder EndFor(this SourceBuilder builder) =>
        builder.EndScope();

    public static SourceBuilder ForEach(this SourceBuilder builder, string name, string source) =>
        builder.Indent().Append("foreach (var ").Append(CSharpIdentifier.Escape(name)).Append(" in ").Append(source).Append(')').NewLine().BeginScope();

    public static SourceBuilder EndForEach(this SourceBuilder builder) =>
        builder.EndScope();

    public static SourceBuilder While(this SourceBuilder builder, string condition) =>
        builder.Indent().Append("while (").Append(condition).Append(')').NewLine().BeginScope();

    public static SourceBuilder EndWhile(this SourceBuilder builder) =>
        builder.EndScope();

    public static SourceBuilder Property(this SourceBuilder builder, ITypeSymbol type, string name, string? initializer = null)
    {
        builder.Indent().Append("public ").Type(type).Append(' ').Append(CSharpIdentifier.Escape(name)).Append(" { get; set; }");
        if (initializer is not null)
        {
            builder.Append(" = ").Append(initializer).Append(';');
        }
        builder.NewLine();
        return builder;
    }

    public static SourceBuilder Property(this SourceBuilder builder, string type, string name, string? initializer = null)
    {
        builder.Indent().Append("public ").Append(type).Append(' ').Append(CSharpIdentifier.Escape(name)).Append(" { get; set; }");
        if (initializer is not null)
        {
            builder.Append(" = ").Append(initializer).Append(';');
        }
        builder.NewLine();
        return builder;
    }

    public static SourceBuilder Field(this SourceBuilder builder, ITypeSymbol type, string name, string? initializer = null)
    {
        builder.Indent().Append("private ").Type(type).Append(' ').Append(CSharpIdentifier.Escape(name));
        if (initializer is not null)
        {
            builder.Append(" = ").Append(initializer);
        }
        builder.Append(';').NewLine();
        return builder;
    }

    public static SourceBuilder Field(this SourceBuilder builder, string type, string name, string? initializer = null)
    {
        builder.Indent().Append("private ").Append(type).Append(' ').Append(CSharpIdentifier.Escape(name));
        if (initializer is not null)
        {
            builder.Append(" = ").Append(initializer);
        }
        builder.Append(';').NewLine();
        return builder;
    }
}
