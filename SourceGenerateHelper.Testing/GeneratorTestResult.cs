namespace SourceGenerateHelper.Testing;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

using Microsoft.CodeAnalysis;

public sealed class GeneratorTestResult
{
    public const string UnformattedMessageId = "SGHT0001";

    internal GeneratorTestResult(
        GeneratorDriverRunResult driverResult,
        GeneratorDriver driver,
        Compilation outputCompilation,
        IReadOnlyDictionary<string, string> generatedSources,
        string allGeneratedText,
        IReadOnlyList<Diagnostic> compilationErrors)
    {
        DriverResult = driverResult;
        Driver = driver;
        OutputCompilation = outputCompilation;
        GeneratedSources = generatedSources;
        AllGeneratedText = allGeneratedText;
        CompilationErrors = compilationErrors;
    }

    public GeneratorDriverRunResult DriverResult { get; }

    public GeneratorDriver Driver { get; }

    public Compilation OutputCompilation { get; }

    public IReadOnlyDictionary<string, string> GeneratedSources { get; }

    public string AllGeneratedText { get; }

    public IReadOnlyList<Diagnostic> CompilationErrors { get; }

    public IReadOnlyList<Diagnostic> GeneratorDiagnostics => DriverResult.Diagnostics;

    public IReadOnlyList<Exception> GeneratorExceptions =>
        DriverResult.Results.Where(static x => x.Exception is not null).Select(static x => x.Exception!).ToArray();

    public IReadOnlyList<Diagnostic> Problems => field ??= CollectProblems();

    public string SingleGeneratedSource =>
        GeneratedSources.Count switch
        {
            0 => string.Empty,
            1 => GeneratedSources.Values.First(),
            _ => throw new InvalidOperationException($"Multiple sources are generated: {FormatHintNames()}")
        };

    public string GeneratedSource(string hintName) =>
        FindGeneratedSource(hintName) ?? throw new InvalidOperationException($"Source '{hintName}' is not generated. Generated sources: {FormatHintNames()}");

    private string FormatHintNames() =>
        GeneratedSources.Count > 0 ? String.Join(", ", GeneratedSources.Keys.Select(static x => $"'{x}'")) : "none";

    public string? FindGeneratedSource(string hintName) =>
        GeneratedSources.GetValueOrDefault(hintName);

    public IReadOnlyList<Diagnostic> Diagnostics(IReadOnlyList<string> prefixes)
    {
        ArgumentNullException.ThrowIfNull(prefixes);

        if (prefixes.Count == 0)
        {
            return GeneratorDiagnostics.ToArray();
        }

        return GeneratorDiagnostics.Where(x => prefixes.Any(prefix => x.Id.StartsWith(prefix, StringComparison.Ordinal))).ToArray();
    }

    public MetadataReference CreateReference()
    {
        using var stream = Emit();
        return MetadataReference.CreateFromStream(stream);
    }

    public Assembly LoadAssembly(AssemblyLoadContext? context = null)
    {
        using var stream = Emit();
        return (context ?? new AssemblyLoadContext(null, isCollectible: true)).LoadFromStream(stream);
    }

    private MemoryStream Emit()
    {
        if (Problems.Count > 0)
        {
            throw new InvalidOperationException($"The compilation has problems:{Environment.NewLine}{String.Join(Environment.NewLine, Problems)}");
        }

        var stream = new MemoryStream();
        OutputCompilation.Emit(stream);
        stream.Position = 0;
        return stream;
    }

    private static bool HasPlaceholder(string format)
    {
        for (var i = 0; i < format.Length - 1; i++)
        {
            if (format[i] != '{')
            {
                continue;
            }

            if (format[i + 1] == '{')
            {
                i++;
            }
            else if (Char.IsAsciiDigit(format[i + 1]))
            {
                return true;
            }
        }

        return false;
    }

    private List<Diagnostic> CollectProblems()
    {
        var list = new List<Diagnostic>();
        foreach (var diagnostic in GeneratorDiagnostics)
        {
            if (diagnostic.IsSuppressed || (diagnostic.Severity == DiagnosticSeverity.Hidden))
            {
                continue;
            }

            list.Add(diagnostic);

            var format = diagnostic.Descriptor.MessageFormat.ToString(CultureInfo.InvariantCulture);
            var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
            if (HasPlaceholder(format) && String.Equals(format, message, StringComparison.Ordinal))
            {
                list.Add(Diagnostic.Create(
                    UnformattedMessageId,
                    "Testing",
                    $"The message of {diagnostic.Id} is not formatted, as the arguments do not match its format: {message}",
                    DiagnosticSeverity.Error,
                    DiagnosticSeverity.Error,
                    isEnabledByDefault: true,
                    warningLevel: 0,
                    location: diagnostic.Location));
            }
        }

        list.AddRange(CompilationErrors);

        var generatedPaths = GeneratorTestRunner.SelectResults(DriverResult).SelectMany(static x => x.GeneratedSources).Select(static x => x.SyntaxTree.FilePath).ToHashSet(StringComparer.Ordinal);
        list.AddRange(OutputCompilation.GetDiagnostics()
            .Where(x => (x.Severity == DiagnosticSeverity.Warning) && (x.Location.SourceTree is { } tree) && generatedPaths.Contains(tree.FilePath)));

        return list;
    }
}
