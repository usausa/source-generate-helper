namespace SourceGenerateHelper.Tests;

using System.Reflection;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

using SourceGenerateHelper.Testing;

public sealed class GeneratorTestRunnerTests
{
    // ------------------------------------------------------------
    // Source
    // ------------------------------------------------------------

    [Fact]
    public void WhenTargetExistsThenSourceIsGenerated()
    {
        var generated = GeneratorTestRunner.For<MarkerGenerator>().GetGeneratedSource(TargetSource);

        Assert.Contains("// generated for Target", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenDriverIsRunAgainThenSourceIsGenerated()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>().Run(AttributeOnly);

        var (_, compilation) = GeneratorTestRunner.For<MarkerGenerator>().CreateDriver(TargetSource);
        var driver = result.Driver.RunGenerators(compilation, TestContext.Current.CancellationToken);

        Assert.Single(driver.GetRunResult().GeneratedTrees);
    }

    [Fact]
    public void WhenNoTargetThenGeneratedSourceIsEmpty()
    {
        var generated = GeneratorTestRunner.For<MarkerGenerator>().GetGeneratedSource(AttributeOnly);

        Assert.Equal(string.Empty, generated);
    }

    [Fact]
    public void WhenMultipleTargetsThenEachHintNameIsAvailable()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>().Run(
            AttributeOnly + "[Marker] public class A { }\n[Marker] public class B { }");

        Assert.Equal(2, result.GeneratedSources.Count);
        Assert.Contains("// generated for A", result.GeneratedSource("A.g.cs"), StringComparison.Ordinal);
        Assert.Contains("// generated for B", result.GeneratedSource("B.g.cs"), StringComparison.Ordinal);
        Assert.Contains("// generated for A", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains("// generated for B", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenMultipleSourcesAreGeneratedThenSingleSourceThrows()
    {
        const string source = AttributeOnly + "[Marker] public class A { }\n[Marker] public class B { }";
        var result = GeneratorTestRunner.For<MarkerGenerator>().Run(source);

        var exception = Assert.Throws<InvalidOperationException>(() => result.SingleGeneratedSource);
        Assert.Contains("'A.g.cs', 'B.g.cs'", exception.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => GeneratorTestRunner.For<MarkerGenerator>().GetGeneratedSource(source));
    }

    // ------------------------------------------------------------
    // Diagnostics
    // ------------------------------------------------------------

    [Fact]
    public void WhenPrefixIsSetThenOnlyMatchingDiagnosticsAreReturned()
    {
        var diagnostics = GeneratorTestRunner.For<MarkerGenerator>()
            .WithDiagnosticPrefix("TST")
            .GetDiagnostics(AttributeOnly + "[Marker] public class Invalid { }");

        Assert.Equal("TST0001", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public void WhenPrefixDoesNotMatchThenDiagnosticsAreEmpty()
    {
        var diagnostics = GeneratorTestRunner.For<MarkerGenerator>()
            .WithDiagnosticPrefix("XXX")
            .GetDiagnostics(AttributeOnly + "[Marker] public class Invalid { }");

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void WhenNoPrefixIsSetThenAllGeneratorDiagnosticsAreReturned()
    {
        var diagnostics = GeneratorTestRunner.For<MarkerGenerator>()
            .GetDiagnostics(AttributeOnly + "[Marker] public class Invalid { }");

        Assert.Equal("TST0001", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public void WhenGetDiagnosticsAllThenCompilationDiagnosticsAreIncluded()
    {
        var diagnostics = GeneratorTestRunner.For<MarkerGenerator>()
            .GetDiagnosticsAll(AttributeOnly + "[Marker] public class Target { } public class Broken { int x = ; }");

        Assert.Contains(diagnostics, static x => x.Severity == DiagnosticSeverity.Error);
    }

    // ------------------------------------------------------------
    // Compile
    // ------------------------------------------------------------

    [Fact]
    public void WhenVerifyCompilesAndOutputIsBrokenThenThrows()
    {
        var runner = new GeneratorTestRunner(new BrokenGenerator()).VerifyCompiles();

        var exception = Assert.Throws<InvalidOperationException>(() => runner.Run(AttributeOnly + "[Marker] public class Target { }"));

        Assert.Contains("Generated code does not compile", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenOnlyEmitFailsThenErrorIsReported()
    {
        var runner = new GeneratorTestRunner(new EmitErrorGenerator());

        var result = runner.Run(TargetSource);
        var exception = Assert.Throws<InvalidOperationException>(() => runner.VerifyCompiles().Run(TargetSource));

        Assert.Equal(["CS4007"], result.CompilationErrors.Select(static x => x.Id));
        Assert.Equal(["CS4007"], result.Problems.Select(static x => x.Id));
        Assert.Contains($"  CS4007: {result.CompilationErrors[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture)} @ ", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Async.g.cs", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenGeneratorReportsErrorThenVerifyCompilesDoesNotThrow()
    {
        var result = new GeneratorTestRunner(new DiagnosticReportTests.ReportingGenerator(), new BrokenGenerator())
            .VerifyCompiles()
            .Run(AttributeOnly + "[Marker] public class Target { public int Value; }");

        Assert.Contains(result.GeneratorDiagnostics, static x => x.Severity == DiagnosticSeverity.Error);
        Assert.NotEmpty(result.CompilationErrors);
    }

    [Fact]
    public void WhenGeneratorReportsWarningThenVerifyCompilesThrows()
    {
        var runner = new GeneratorTestRunner(new MarkerGenerator(), new BrokenGenerator()).VerifyCompiles();

        Assert.Throws<InvalidOperationException>(() => runner.Run(AttributeOnly + "[Marker] public class Invalid { }"));
    }

    [Fact]
    public void WhenVerifyCompilesIsOffThenBrokenOutputIsReported()
    {
        var result = new GeneratorTestRunner(new BrokenGenerator()).Run(AttributeOnly + "[Marker] public class Target { }");

        Assert.NotEmpty(result.CompilationErrors);
    }

    [Fact]
    public void WhenVerifyCompilesAndOutputIsValidThenNoThrow()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .VerifyCompiles()
            .Run(TargetSource);

        Assert.Empty(result.CompilationErrors);
        Assert.Empty(result.GeneratorExceptions);
    }

    // ------------------------------------------------------------
    // Options
    // ------------------------------------------------------------

    [Fact]
    public void WhenGlobalOptionIsSuppliedThenGeneratorReadsIt()
    {
        var generated = new GeneratorTestRunner(new OptionGenerator())
            .WithGlobalOption("build_property.TestValue", "configured")
            .GetGeneratedSource("public class Any { }");

        Assert.Contains("// value=configured", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenGlobalOptionIsMissingThenGeneratorSeesDefault()
    {
        var generated = new GeneratorTestRunner(new OptionGenerator()).GetGeneratedSource("public class Any { }");

        Assert.Contains("// value=none", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenOtherGlobalOptionIsSuppliedThenGeneratorSeesDefault()
    {
        var generated = new GeneratorTestRunner(new OptionGenerator())
            .WithGlobalOption("build_property.Other", "configured")
            .GetGeneratedSource("public class Any { }");

        Assert.Contains("// value=none", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenOutputNeedsNewerLanguageThenDefaultVersionReportsError()
    {
        var runner = new GeneratorTestRunner(new NewerLanguageGenerator());

        Assert.NotEmpty(runner.Run(TargetSource).CompilationErrors);
        Assert.Empty(runner.WithLanguageVersion(LanguageVersion.Preview).Run(TargetSource).CompilationErrors);
    }

    [Fact]
    public void WhenCompilationIsConfiguredThenOptionsAreUsed()
    {
        var runner = GeneratorTestRunner.For<MarkerGenerator>();

        var (_, defaults) = runner.CreateDriver(TargetSource);
        var (_, configured) = runner.WithAssemblyName("Named").WithNullableContext(NullableContextOptions.Disable).CreateDriver(TargetSource);

        Assert.Equal("GeneratorTestAssembly", defaults.AssemblyName);
        Assert.Equal(NullableContextOptions.Enable, defaults.Options.NullableContextOptions);
        Assert.Equal("Named", configured.AssemblyName);
        Assert.Equal(NullableContextOptions.Disable, configured.Options.NullableContextOptions);
    }

    [Fact]
    public void WhenUnsafeCodeIsAllowedThenItCompiles()
    {
        const string source = "public unsafe struct Block { public int* Address; }";
        var runner = GeneratorTestRunner.For<MarkerGenerator>();

        Assert.Equal(["CS0227"], runner.Run(source).CompilationErrors.Select(static x => x.Id));
        Assert.Empty(runner.WithAllowUnsafe().Run(source).CompilationErrors);
        Assert.NotEmpty(runner.WithAllowUnsafe(false).Run(source).CompilationErrors);
    }

    // ------------------------------------------------------------
    // Reference
    // ------------------------------------------------------------

    [Fact]
    public void WhenDriverIsCreatedAgainThenPlatformReferencesAreReused()
    {
        var (_, first) = GeneratorTestRunner.For<MarkerGenerator>().CreateDriver(TargetSource);
        var (_, second) = GeneratorTestRunner.For<MarkerGenerator>().CreateDriver(TargetSource);

        Assert.NotEmpty(first.References);
        Assert.Equal(first.References, second.References, ReferenceEqualityComparer.Instance);
    }

    [Fact]
    public void WhenReferenceIsAddedThenSourceUsesItsType()
    {
        var directory = Directory.CreateTempSubdirectory(nameof(GeneratorTestRunnerTests));
        try
        {
            var path = Path.Combine(directory.FullName, "Referenced.dll");
            Assert.True(TestCompilation.Create("public class Referenced { }").Emit(path, cancellationToken: TestContext.Current.CancellationToken).Success);
            var runner = GeneratorTestRunner.For<MarkerGenerator>();
            var (_, defaults) = runner.CreateDriver(TargetSource);

            var (_, compilation) = runner
                .WithReference(new LocatedAssembly(path))
                .WithReference(new LocatedAssembly(path))
                .WithReference(new LocatedAssembly(string.Empty))
                .WithReference(typeof(object).Assembly)
                .CreateDriver(TargetSource);

            Assert.Null(defaults.GetTypeByMetadataName("Referenced"));
            Assert.NotNull(compilation.GetTypeByMetadataName("Referenced"));
            Assert.Equal(defaults.References.Count() + 1, compilation.References.Count());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // ------------------------------------------------------------
    // Text
    // ------------------------------------------------------------

    [Fact]
    public void WhenAdditionalTextIsSuppliedThenGeneratorReadsIt()
    {
        var generated = new GeneratorTestRunner(new AdditionalTextGenerator())
            .WithAdditionalText("/proj/Data/sample.txt", "payload")
            .GetGeneratedSource("public class Any { }");

        Assert.Contains("// sample.txt=payload", generated, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------
    // Multiple
    // ------------------------------------------------------------

    [Fact]
    public void WhenTwoGeneratorsAreRegisteredThenBothRun()
    {
        var result = new GeneratorTestRunner(new MarkerGenerator())
            .Add(new OptionGenerator())
            .Run(TargetSource);

        Assert.Contains("// generated for Target", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains("// value=none", result.AllGeneratedText, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------
    // Output
    // ------------------------------------------------------------

    [Fact]
    public void WhenConsoleApplicationAndEntryPointExistsThenNoCompilationError()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithOutputKind(OutputKind.ConsoleApplication)
            .Run(AttributeOnly + "[Marker] public class Target { }\npublic static class Program { public static void Main() { } }");

        Assert.Empty(result.CompilationErrors);
    }

    [Fact]
    public void WhenConsoleApplicationAndNoEntryPointThenCompilationError()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithOutputKind(OutputKind.ConsoleApplication)
            .Run(TargetSource);

        Assert.Contains(result.CompilationErrors, static x => x.Id == "CS5001");
    }

    // ------------------------------------------------------------
    // Hint name
    // ------------------------------------------------------------

    [Fact]
    public void WhenHintNameIsMissingThenFindReturnsNull()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>().Run(TargetSource);

        Assert.Null(result.FindGeneratedSource("Missing.g.cs"));
    }

    [Theory]
    [InlineData(TargetSource, "'Target.g.cs'")]
    [InlineData(AttributeOnly, "none")]
    public void WhenHintNameIsMissingThenGeneratedSourceThrows(string source, string generated)
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>().Run(source);

        var exception = Assert.Throws<InvalidOperationException>(() => result.GeneratedSource("Missing.g.cs"));
        Assert.Contains("'Missing.g.cs'", exception.Message, StringComparison.Ordinal);
        Assert.EndsWith(generated, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenGeneratorsAddSameTextWithSameHintNameThenSourceIsSingle()
    {
        var result = new GeneratorTestRunner(new MarkerGenerator(), new SameTextGenerator()).Run(TargetSource);

        Assert.Contains("// generated for Target", result.SingleGeneratedSource, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenGeneratorsAddOtherTextWithSameHintNameThenRunThrows()
    {
        var runner = new GeneratorTestRunner(new MarkerGenerator(), new BrokenGenerator());

        var exception = Assert.Throws<InvalidOperationException>(() => runner.Run(TargetSource));
        Assert.Contains("'Target.g.cs'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenHintNameExistsThenFindReturnsText()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>().Run(TargetSource);

        Assert.Contains("// generated for Target", result.FindGeneratedSource("Target.g.cs"), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------
    // Tracking
    // ------------------------------------------------------------

    [Fact]
    public void WhenTrackingIsEnabledThenStepsAreRecorded()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithTracking()
            .Run(TargetSource);

        Assert.NotEmpty(result.DriverResult.Results[0].TrackedSteps);
    }

    [Fact]
    public void WhenTrackingIsDisabledThenStepsAreEmpty()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>().Run(TargetSource);

        Assert.Empty(result.DriverResult.Results[0].TrackedSteps);
    }

    // ------------------------------------------------------------
    // Incremental
    // ------------------------------------------------------------

    [Fact]
    public void WhenAddedSourceIsUnrelatedThenOutputIsNotChanged()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithTracking()
            .RunIncremental(TargetSource, UnrelatedSource);

        Assert.Equal(result.FirstGeneratedText, result.SecondGeneratedText);
        Assert.NotEmpty(result.OutputReasons);
        Assert.DoesNotContain(result.OutputReasons, static x => x.IsChanged());
    }

    [Fact]
    public void WhenAddedSourceIsTargetThenOutputIsChanged()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithTracking()
            .RunIncremental(TargetSource, "[Marker] public class Added { }");

        Assert.NotEqual(result.FirstGeneratedText, result.SecondGeneratedText);
        Assert.Contains(result.OutputReasons, static x => x.IsChanged());
        Assert.Single(result.FirstResult.GeneratedTrees);
        Assert.Equal(2, result.SecondResult.GeneratedTrees.Length);
    }

    [Fact]
    public void WhenTrackingIsDisabledThenRunIncrementalThrows()
    {
        var runner = GeneratorTestRunner.For<MarkerGenerator>();

        Assert.Throws<InvalidOperationException>(() => runner.RunIncremental(TargetSource, UnrelatedSource));
    }

    [Theory]
    [InlineData(IncrementalStepRunReason.New, true)]
    [InlineData(IncrementalStepRunReason.Modified, true)]
    [InlineData(IncrementalStepRunReason.Removed, true)]
    [InlineData(IncrementalStepRunReason.Cached, false)]
    [InlineData(IncrementalStepRunReason.Unchanged, false)]
    public void WhenReasonIsGivenThenIsChangedReflectsIt(IncrementalStepRunReason reason, bool expected)
    {
        Assert.Equal(expected, reason.IsChanged());
    }

    [Fact]
    public void WhenEditIsUnrelatedThenOutputIsNotChanged()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithTracking()
            .RunIncrementalEdit(TargetSource, TargetSource + "\npublic class Unrelated { }");

        Assert.Equal(result.FirstGeneratedText, result.SecondGeneratedText);
        Assert.DoesNotContain(result.OutputReasons, static x => x.IsChanged());
        Assert.NotEmpty(result.StepReasons("MarkerTarget"));
        Assert.DoesNotContain(result.StepReasons("MarkerTarget"), static x => x.IsChanged());
    }

    [Fact]
    public void WhenEditRenamesTargetThenOutputIsChanged()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithTracking()
            .RunIncrementalEdit(TargetSource, AttributeOnly + "[Marker] public class Renamed { }");

        Assert.Contains("// generated for Renamed", result.SecondGeneratedText, StringComparison.Ordinal);
        Assert.Contains(result.OutputReasons, static x => x.IsChanged());
        Assert.Contains(result.StepReasons("MarkerTarget"), static x => x.IsChanged());
    }

    [Fact]
    public void WhenTrackingIsDisabledThenRunIncrementalEditThrows()
    {
        var runner = GeneratorTestRunner.For<MarkerGenerator>();

        Assert.Throws<InvalidOperationException>(() => runner.RunIncrementalEdit(TargetSource, TargetSource));
    }

    [Fact]
    public void WhenEditRemovesTargetThenStepIsRemoved()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithTracking()
            .RunIncrementalEdit(TargetSource, AttributeOnly);

        Assert.Equal([IncrementalStepRunReason.Removed], result.StepReasons("MarkerTarget"));
    }

    [Fact]
    public void WhenStepIsNotTrackedThenStepReasonsThrows()
    {
        var result = GeneratorTestRunner.For<MarkerGenerator>()
            .WithTracking()
            .RunIncrementalEdit(TargetSource, TargetSource);

        var exception = Assert.Throws<InvalidOperationException>(() => result.StepReasons("Missing"));
        Assert.Contains("'Missing'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'MarkerTarget'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenNoStepIsTrackedThenStepReasonsThrows()
    {
        var result = new GeneratorTestRunner(new WarningGenerator())
            .WithTracking()
            .RunIncrementalEdit(TargetSource, TargetSource);

        var exception = Assert.Throws<InvalidOperationException>(() => result.StepReasons("Missing"));
        Assert.EndsWith("none", exception.Message, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------
    // Exception
    // ------------------------------------------------------------

    [Fact]
    public void WhenGeneratorThrowsThenRunThrows()
    {
        var runner = new GeneratorTestRunner(new MarkerGenerator(), new ThrowingGenerator()).WithDiagnosticPrefix("TST").VerifyCompiles();

        var exception = Assert.Throws<InvalidOperationException>(() => runner.Run(TargetSource));

        Assert.Contains("'ThrowingGenerator'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Broken generator", exception.Message, StringComparison.Ordinal);
        Assert.IsType<NotSupportedException>(exception.InnerException);
        Assert.Throws<InvalidOperationException>(() => runner.GetGeneratedSource(TargetSource));
        Assert.Throws<InvalidOperationException>(() => runner.GetDiagnostics(TargetSource));
        Assert.Throws<InvalidOperationException>(() => runner.GetProblems(TargetSource));
    }

    [Fact]
    public void WhenGeneratorThrowsInInitializeThenRunThrows()
    {
        var runner = new GeneratorTestRunner(new InitializeThrowingGenerator());

        var exception = Assert.Throws<InvalidOperationException>(() => runner.Run(TargetSource));

        Assert.Contains("'InitializeThrowingGenerator'", exception.Message, StringComparison.Ordinal);
        Assert.IsType<NotSupportedException>(exception.InnerException);
    }

    [Theory]
    [InlineData(TargetSource, "[Marker] public class Added { }")]
    [InlineData(AttributeOnly, "[Marker] public class Added { }")]
    public void WhenGeneratorThrowsInEitherRunThenRunIncrementalThrows(string source, string addedSource)
    {
        var runner = new GeneratorTestRunner(new ThrowingGenerator()).WithTracking();

        var exception = Assert.Throws<InvalidOperationException>(() => runner.RunIncremental(source, addedSource));

        Assert.IsType<NotSupportedException>(exception.InnerException);
    }

    [Theory]
    [InlineData(TargetSource, AttributeOnly)]
    [InlineData(AttributeOnly, TargetSource)]
    public void WhenGeneratorThrowsInEitherRunThenRunIncrementalEditThrows(string source, string editedSource)
    {
        var runner = new GeneratorTestRunner(new ThrowingGenerator()).WithTracking();

        var exception = Assert.Throws<InvalidOperationException>(() => runner.RunIncrementalEdit(source, editedSource));

        Assert.IsType<NotSupportedException>(exception.InnerException);
    }

    // ------------------------------------------------------------
    // Problems
    // ------------------------------------------------------------

    [Fact]
    public void WhenOutputIsValidThenProblemsAreEmpty()
    {
        Assert.Empty(GeneratorTestRunner.For<MarkerGenerator>().GetProblems(TargetSource));
    }

    [Fact]
    public void WhenGeneratorReportsThenDiagnosticIsProblem()
    {
        var problems = GeneratorTestRunner.For<MarkerGenerator>().GetProblems(AttributeOnly + "[Marker] public class Invalid { }");

        Assert.Equal(["TST0001"], problems.Select(static x => x.Id));
    }

    [Fact]
    public void WhenGeneratedFileWarnsThenWarningIsProblem()
    {
        var problems = new GeneratorTestRunner(new WarningGenerator()).GetProblems(TargetSource + "\npublic class User { public void M() { int unused; } }");

        var warning = Assert.Single(problems);
        Assert.Equal("CS0168", warning.Id);
        Assert.EndsWith("Warning.g.cs", warning.Location.SourceTree!.FilePath, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenGeneratedFileWarnsAtNewerLevelThenWarningIsProblem()
    {
        var problems = new GeneratorTestRunner(new NewerWarningGenerator()).GetProblems(TargetSource);

        Assert.Equal(["CS8981"], problems.Select(static x => x.Id));
    }

    [Fact]
    public void WhenGeneratedFileHasErrorThenProblemIsNotRepeated()
    {
        var result = new GeneratorTestRunner(new BrokenGenerator()).Run(TargetSource);

        Assert.Equal(result.CompilationErrors, result.Problems.Where(static x => x.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void WhenSourceHasErrorThenErrorIsProblem()
    {
        var problems = GeneratorTestRunner.For<MarkerGenerator>().GetProblems(TargetSource + "\npublic class Broken { int x = ; }");

        Assert.Contains(problems, static x => x.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void WhenMessageIsNotFormattedThenProblemIsAdded()
    {
        var problems = new GeneratorTestRunner(new UnformattedGenerator()).GetProblems(TargetSource);

        Assert.Equal(["TST0003", GeneratorTestResult.UnformattedMessageId], problems.Select(static x => x.Id));
    }

    [Theory]
    [InlineData("Value {0}", true)]
    [InlineData("{0} is a value", true)]
    [InlineData("Value {{{0}}}", true)]
    [InlineData("Value {{0}}", false)]
    [InlineData("Value {name}", false)]
    [InlineData("Value {", false)]
    public void WhenArgumentsAreMissingThenOnlyPlaceholderIsProblem(string format, bool expected)
    {
        var problems = new GeneratorTestRunner(new FormatGenerator(format, DiagnosticSeverity.Warning)).GetProblems(TargetSource);

        Assert.Equal(expected, problems.Any(static x => x.Id == GeneratorTestResult.UnformattedMessageId));
        Assert.Single(problems, static x => x.Id == "TST0004");
    }

    [Fact]
    public void WhenHiddenDiagnosticIsReportedThenProblemsAreEmpty()
    {
        var result = new GeneratorTestRunner(new FormatGenerator("Value", DiagnosticSeverity.Hidden)).Run(TargetSource);

        Assert.Single(result.GeneratorDiagnostics);
        Assert.Empty(result.Problems);
    }

    // ------------------------------------------------------------
    // Fixtures
    // ------------------------------------------------------------

    private const string AttributeOnly = "public sealed class MarkerAttribute : System.Attribute { }\n";

    private const string TargetSource = AttributeOnly + "[Marker] public class Target { }";

    private const string UnrelatedSource = "public class Unrelated { }";

    internal sealed class MarkerGenerator : IIncrementalGenerator
    {
        private static DiagnosticDescriptor InvalidName { get; } = new(
            id: "TST0001",
            title: "Invalid name",
            messageFormat: "Type must not be named Invalid: {0}",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var provider = context.SyntaxProvider
                .ForAttributeWithMetadataName(
                    "MarkerAttribute",
                    static (_, _) => true,
                    static (syntaxContext, _) => syntaxContext.TargetSymbol.Name)
                .WithTrackingName("MarkerTarget");

            context.RegisterSourceOutput(provider, static (production, name) =>
            {
                if (name == "Invalid")
                {
                    production.ReportDiagnostic(Diagnostic.Create(InvalidName, Location.None, name));
                    return;
                }

                production.AddSource($"{name}.g.cs", SourceText.From($"// generated for {name}", Encoding.UTF8));
            });
        }
    }

    internal sealed class SameTextGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var provider = context.SyntaxProvider
                .ForAttributeWithMetadataName(
                    "MarkerAttribute",
                    static (_, _) => true,
                    static (syntaxContext, _) => syntaxContext.TargetSymbol.Name);

            context.RegisterSourceOutput(provider, static (production, name) =>
                production.AddSource($"{name}.g.cs", SourceText.From($"// generated for {name}", Encoding.UTF8)));
        }
    }

    internal sealed class NewerLanguageGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterPostInitializationOutput(static production =>
                production.AddSource("Newer.g.cs", SourceText.From("public class Newer { public System.Collections.Generic.List<int> Values { get; } = [with(capacity: 4), 1, 2]; }", Encoding.UTF8)));
        }
    }

    internal sealed class ThrowingGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var provider = context.SyntaxProvider
                .ForAttributeWithMetadataName(
                    "MarkerAttribute",
                    static (_, _) => true,
                    static (syntaxContext, _) => syntaxContext.TargetSymbol.Name);

            context.RegisterSourceOutput(provider.Collect(), static (_, names) =>
            {
                if (names.Length == 1)
                {
                    throw new NotSupportedException("Broken generator");
                }
            });
        }
    }

    internal sealed class InitializeThrowingGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            throw new NotSupportedException("Broken generator");
    }

    internal sealed class WarningGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterPostInitializationOutput(static production =>
                production.AddSource("Warning.g.cs", SourceText.From("public class Generated { public void M() { int unused; } }", Encoding.UTF8)));
        }
    }

    internal sealed class NewerWarningGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterPostInitializationOutput(static production =>
                production.AddSource("Warning.g.cs", SourceText.From("public class generated { }", Encoding.UTF8)));
        }
    }

    internal sealed class EmitErrorGenerator : IIncrementalGenerator
    {
        private const string Source =
            """
            public class Async
            {
                public async System.Threading.Tasks.Task M()
                {
                    System.Span<int> values = new int[1];
                    await System.Threading.Tasks.Task.Yield();
                    values[0] = 1;
                }
            }
            """;

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterPostInitializationOutput(static production => production.AddSource("Async.g.cs", SourceText.From(Source, Encoding.UTF8)));
        }
    }

    internal sealed class FormatGenerator(string format, DiagnosticSeverity severity) : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var descriptor = new DiagnosticDescriptor("TST0004", "Format", format, "Usage", severity, isEnabledByDefault: true);

            context.RegisterSourceOutput(context.CompilationProvider, (production, _) => production.ReportDiagnostic(Diagnostic.Create(descriptor, Location.None)));
        }
    }

    internal sealed class UnformattedGenerator : IIncrementalGenerator
    {
        private static DiagnosticDescriptor TwoArguments { get; } = new(
            id: "TST0003",
            title: "Two arguments",
            messageFormat: "Value {0} and {1}",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var provider = context.SyntaxProvider
                .ForAttributeWithMetadataName(
                    "MarkerAttribute",
                    static (_, _) => true,
                    static (syntaxContext, _) => syntaxContext.TargetSymbol.Name);

            context.RegisterSourceOutput(provider, static (production, name) =>
                production.ReportDiagnostic(Diagnostic.Create(TwoArguments, Location.None, name)));
        }
    }

    internal sealed class BrokenGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var provider = context.SyntaxProvider
                .ForAttributeWithMetadataName(
                    "MarkerAttribute",
                    static (_, _) => true,
                    static (syntaxContext, _) => syntaxContext.TargetSymbol.Name);

            context.RegisterSourceOutput(provider, static (production, name) =>
                production.AddSource($"{name}.g.cs", SourceText.From("public class Broken { this is not C# }", Encoding.UTF8)));
        }
    }

    internal sealed class OptionGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var provider = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
                options.GlobalOptions.TryGetValue("build_property.TestValue", out var value) ? value : "none");

            context.RegisterSourceOutput(provider, static (production, value) =>
                production.AddSource("Option.g.cs", SourceText.From($"// value={value}", Encoding.UTF8)));
        }
    }

    private sealed class LocatedAssembly(string location) : Assembly
    {
        public override string Location => location;
    }

    internal sealed class AdditionalTextGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var provider = context.AdditionalTextsProvider.Select(static (text, token) =>
                (Name: Path.GetFileName(text.Path), Content: text.GetText(token)?.ToString() ?? string.Empty));

            context.RegisterSourceOutput(provider, static (production, item) =>
                production.AddSource($"{item.Name}.g.cs", SourceText.From($"// {item.Name}={item.Content}", Encoding.UTF8)));
        }
    }
}
