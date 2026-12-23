namespace SourceGenerateHelper;

using System;
using System.Linq;

using Microsoft.CodeAnalysis.CSharp;

internal static class CSharpIdentifier
{
    public static string Escape(string name) =>
        (SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None) && (name is not ("await" or "field")) ? name : "@" + name;

    public static string EscapeTypeName(string name) =>
        SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None ? Escape(name) : "@" + name;

    public static string EscapeQualifiedName(string name) =>
        name.IndexOf('.') < 0 ? Escape(name) : String.Join(".", name.Split('.').Select(Escape));

    public static bool IsValid(string name) =>
        SyntaxFacts.IsValidIdentifier(name);
}
