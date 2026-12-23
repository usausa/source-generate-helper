namespace SourceGenerateHelper;

using System;
using System.Threading;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

internal static class IncrementalGeneratorInitializationContextExtensions
{
    public static IncrementalValuesProvider<T> ForAttributeWithMetadataNameWithOptions<T>(
        this IncrementalGeneratorInitializationContext context,
        string fullyQualifiedMetadataName,
        Func<SyntaxNode, CancellationToken, bool> predicate,
        Func<GeneratorAttributeSyntaxContext, AnalyzerConfigOptions, CancellationToken, T> transform)
    {
        var syntaxContext = context.SyntaxProvider.ForAttributeWithMetadataName(
            fullyQualifiedMetadataName,
            predicate,
            static (context, _) => context);

        var configOptions = context.AnalyzerConfigOptionsProvider.Select(static (provider, _) => provider.GlobalOptions);

        return syntaxContext.Combine(configOptions).Select((input, token) => transform(input.Left, input.Right, token));
    }

    public static void ReportDiagnostics(this IncrementalGeneratorInitializationContext context, IncrementalValuesProvider<DiagnosticInfo> diagnostics) =>
        context.RegisterSourceOutput(
            diagnostics
                .Combine(context.CompilationProvider)
                .Select(static (input, _) => (Info: input.Left, Tree: input.Left.Location?.FindTree(input.Right))),
            static (context, input) => context.ReportDiagnostic(input.Info.ToDiagnostic(input.Tree)));
}
