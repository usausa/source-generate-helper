namespace SourceGenerateHelper.Testing;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

public sealed class GeneratorTestRunner
{
    private static readonly Lazy<Dictionary<string, MetadataReference>> PlatformReferences = new(static () =>
        ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? string.Empty)
            .Split(Path.PathSeparator)
            .Where(static x => x.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static x => x, static x => (MetadataReference)MetadataReference.CreateFromFile(x), StringComparer.OrdinalIgnoreCase));

    private readonly List<IIncrementalGenerator> generators = [];

    private readonly List<Assembly> referenceAssemblies = [];

    private readonly List<MetadataReference> references = [];

    private readonly List<string> diagnosticPrefixes = [];

    private readonly Dictionary<string, string> globalOptions = [];

    private readonly List<AdditionalText> additionalTexts = [];

    private LanguageVersion languageVersion = LanguageVersion.CSharp14;

    private string assemblyName = "GeneratorTestAssembly";

    private NullableContextOptions nullableContextOptions = NullableContextOptions.Enable;

    private OutputKind outputKind = OutputKind.DynamicallyLinkedLibrary;

    private bool allowUnsafe;

    private bool verifyCompiles;

    private bool trackSteps;

    private IncrementalGeneratorOutputKind disabledOutputs;

    public GeneratorTestRunner(params IIncrementalGenerator[] generators)
    {
        ArgumentNullException.ThrowIfNull(generators);

        this.generators.AddRange(generators);
    }

    public static GeneratorTestRunner For<TGenerator>()
        where TGenerator : IIncrementalGenerator, new()
        => new(new TGenerator());

    // ------------------------------------------------------------
    // Configuration
    // ------------------------------------------------------------

    public GeneratorTestRunner Add(IIncrementalGenerator generator)
    {
        generators.Add(generator);
        return this;
    }

    public GeneratorTestRunner WithReference(Assembly assembly)
    {
        if (String.IsNullOrEmpty(assembly.Location))
        {
            throw new ArgumentException($"The assembly has no file. Use {nameof(GeneratorTestResult.CreateReference)}() of the result.", nameof(assembly));
        }

        referenceAssemblies.Add(assembly);
        return this;
    }

    public GeneratorTestRunner WithReference(MetadataReference reference)
    {
        references.Add(reference);
        return this;
    }

    public GeneratorTestRunner WithGeneratedSource(string source) =>
        Add(new GeneratedSourceGenerator($"Generated{generators.Count}.g.cs", source));

    public GeneratorTestRunner WithDiagnosticPrefix(params string[] prefixes)
    {
        ArgumentNullException.ThrowIfNull(prefixes);

        diagnosticPrefixes.AddRange(prefixes);
        return this;
    }

    public GeneratorTestRunner WithGlobalOption(string key, string value)
    {
        globalOptions[key] = value;
        return this;
    }

    public GeneratorTestRunner WithAdditionalText(string path, string content)
    {
        additionalTexts.Add(new InMemoryAdditionalText(path, content));
        return this;
    }

    public GeneratorTestRunner WithLanguageVersion(LanguageVersion version)
    {
        languageVersion = version;
        return this;
    }

    public GeneratorTestRunner WithAssemblyName(string name)
    {
        assemblyName = name;
        return this;
    }

    public GeneratorTestRunner WithNullableContext(NullableContextOptions options)
    {
        nullableContextOptions = options;
        return this;
    }

    public GeneratorTestRunner WithOutputKind(OutputKind kind)
    {
        outputKind = kind;
        return this;
    }

    public GeneratorTestRunner WithAllowUnsafe(bool enabled = true)
    {
        allowUnsafe = enabled;
        return this;
    }

    public GeneratorTestRunner VerifyCompiles(bool enabled = true)
    {
        verifyCompiles = enabled;
        return this;
    }

    public GeneratorTestRunner WithTracking(bool enabled = true)
    {
        trackSteps = enabled;
        return this;
    }

    public GeneratorTestRunner WithDisabledOutputs(IncrementalGeneratorOutputKind outputs)
    {
        disabledOutputs = outputs;
        return this;
    }

    // ------------------------------------------------------------
    // Execution
    // ------------------------------------------------------------

    public GeneratorTestResult Run(string source)
    {
        var (driver, compilation) = CreateDriver(source);

        var updated = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _);
        var runResult = GetRunResult(updated);

        var generated = new Dictionary<string, string>(StringComparer.Ordinal);
        var all = new StringBuilder();
        foreach (var generatedSource in SelectResults(runResult).SelectMany(static x => x.GeneratedSources))
        {
            var text = generatedSource.SourceText.ToString();
            if (!generated.TryAdd(generatedSource.HintName, text) && (generated[generatedSource.HintName] != text))
            {
                throw new InvalidOperationException($"Different sources are generated with the same hint name '{generatedSource.HintName}'.");
            }

            all.Append(text).AppendLine();
        }

        var compilationErrors = CollectErrors(outputCompilation.GetDiagnostics());
        if (compilationErrors.Count == 0)
        {
            compilationErrors = CollectErrors(outputCompilation.Emit(Stream.Null).Diagnostics);
        }

        if (verifyCompiles &&
            !runResult.Diagnostics.Any(static x => x.Severity == DiagnosticSeverity.Error) &&
            (compilationErrors.Count > 0))
        {
            throw new InvalidOperationException(BuildCompileFailureMessage(compilationErrors));
        }

        return new GeneratorTestResult(runResult, updated, outputCompilation, generated, all.ToString(), compilationErrors);
    }

    public IncrementalRunResult RunIncremental(string source, string addedSource)
    {
        if (!trackSteps)
        {
            throw new InvalidOperationException($"{nameof(RunIncremental)} requires {nameof(WithTracking)}().");
        }

        var (driver, compilation) = CreateDriver(source);

        driver = driver.RunGenerators(compilation);
        var first = GetRunResult(driver);

        var added = CSharpSyntaxTree.ParseText(addedSource, new CSharpParseOptions(languageVersion), "Added.cs");
        driver = driver.RunGenerators(compilation.AddSyntaxTrees(added));
        var second = GetRunResult(driver);

        return new IncrementalRunResult(
            first,
            second,
            CollectGeneratedText(first),
            CollectGeneratedText(second),
            CollectOutputReasons(second));
    }

    public IncrementalRunResult RunIncrementalEdit(string source, string editedSource)
    {
        if (!trackSteps)
        {
            throw new InvalidOperationException($"{nameof(RunIncrementalEdit)} requires {nameof(WithTracking)}().");
        }

        var (driver, compilation) = CreateDriver(source);

        driver = driver.RunGenerators(compilation);
        var first = GetRunResult(driver);

        var tree = compilation.SyntaxTrees.First();
        var edited = tree.WithChangedText(SourceText.From(editedSource, Encoding.UTF8));
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, edited));
        var second = GetRunResult(driver);

        return new IncrementalRunResult(
            first,
            second,
            CollectGeneratedText(first),
            CollectGeneratedText(second),
            CollectOutputReasons(second));
    }

    public (GeneratorDriver Driver, Compilation Compilation) CreateDriver(string source)
    {
        var parseOptions = new CSharpParseOptions(languageVersion);
        var compilation = CSharpCompilation.Create(
            assemblyName: assemblyName,
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, parseOptions, "Source.cs")],
            references: BuildReferences(),
            options: new CSharpCompilationOptions(outputKind, allowUnsafe: allowUnsafe, nullableContextOptions: nullableContextOptions, warningLevel: 9999));

        var driver = CSharpGeneratorDriver.Create(
            generators: generators.Select(static x => x.AsSourceGenerator()).ToImmutableArray(),
            additionalTexts: additionalTexts.ToImmutableArray(),
            parseOptions: parseOptions,
            optionsProvider: globalOptions.Count > 0 ? new DictionaryAnalyzerConfigOptionsProvider(globalOptions) : null,
            driverOptions: new GeneratorDriverOptions(disabledOutputs, trackIncrementalGeneratorSteps: trackSteps));

        return (driver, compilation);
    }

    // ------------------------------------------------------------
    // Results
    // ------------------------------------------------------------

    public string GetGeneratedSource(string source) => Run(source).SingleGeneratedSource;

    public IReadOnlyList<Diagnostic> GetDiagnostics(string source) => Run(source).Diagnostics(diagnosticPrefixes);

    public IReadOnlyList<Diagnostic> GetProblems(string source) => Run(source).Problems;

    public IReadOnlyList<Diagnostic> GetDiagnosticsAll(string source)
    {
        var result = Run(source);
        return [.. result.GeneratorDiagnostics, .. result.OutputCompilation.GetDiagnostics()];
    }

    // ------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------

    private static GeneratorDriverRunResult GetRunResult(GeneratorDriver driver)
    {
        var result = driver.GetRunResult();
        foreach (var generatorResult in result.Results)
        {
            if (generatorResult.Exception is { } exception)
            {
                throw new InvalidOperationException($"Generator '{generatorResult.Generator.GetGeneratorType().Name}' threw an exception: {exception.Message}", exception);
            }
        }

        return result;
    }

    internal static IEnumerable<GeneratorRunResult> SelectResults(GeneratorDriverRunResult result) =>
        result.Results.Where(static x => x.Generator.GetGeneratorType() != typeof(GeneratedSourceGenerator));

    private static List<Diagnostic> CollectErrors(ImmutableArray<Diagnostic> diagnostics) =>
        diagnostics.Where(static x => x.Severity == DiagnosticSeverity.Error).ToList();

    private static string CollectGeneratedText(GeneratorDriverRunResult result)
    {
        var builder = new StringBuilder();
        foreach (var generatedSource in SelectResults(result).SelectMany(static x => x.GeneratedSources))
        {
            builder.Append(generatedSource.SourceText).AppendLine();
        }

        return builder.ToString();
    }

    private static List<IncrementalStepRunReason> CollectOutputReasons(GeneratorDriverRunResult result) =>
        SelectResults(result)
            .SelectMany(static x => x.TrackedOutputSteps)
            .SelectMany(static x => x.Value)
            .SelectMany(static x => x.Outputs)
            .Select(static x => x.Reason).ToList();

    private IEnumerable<MetadataReference> BuildReferences()
    {
        var platformReferences = PlatformReferences.Value;
        return platformReferences.Values.Concat(referenceAssemblies
            .Select(static x => x.Location)
            .Where(x => !platformReferences.ContainsKey(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(static x => MetadataReference.CreateFromFile(x)))
            .Concat(references);
    }

    private static string BuildCompileFailureMessage(IEnumerable<Diagnostic> errors)
    {
        var message = new StringBuilder();
        message.AppendLine("Generated code does not compile:");
        foreach (var error in errors)
        {
            message.Append("  ")
                .Append(error.Id)
                .Append(": ")
                .Append(error.GetMessage(System.Globalization.CultureInfo.InvariantCulture))
                .Append(" @ ")
                .Append(error.Location.GetLineSpan().ToString())
                .AppendLine();
        }

        return message.ToString();
    }

    private sealed class GeneratedSourceGenerator(string hintName, string source) : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, (output, _) => output.AddSource(hintName, source));
    }
}
