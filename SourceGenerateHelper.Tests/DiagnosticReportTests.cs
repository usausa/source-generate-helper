namespace SourceGenerateHelper.Tests;

using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using SourceGenerateHelper.Testing;

public sealed class DiagnosticReportTests
{
    private static DiagnosticDescriptor Warning { get; } = new(
        id: "TST0101",
        title: "Warning",
        messageFormat: "Warning at {0}",
        category: "Test",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static DiagnosticDescriptor Error { get; } = new(
        id: "TST0102",
        title: "Error",
        messageFormat: "Error at {0}",
        category: "Test",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    private const string AttributeSource = "public sealed class MarkerAttribute : System.Attribute { }\n";

    private const string TargetSource = AttributeSource + "[Marker] public partial class Target { }";

    private const string SuppressedSource =
        AttributeSource +
        """
        #pragma warning disable TST0101, TST0102
        [Marker] public class Target { public int First; }
        #pragma warning restore TST0101, TST0102
        """;

    private const string MemberSource = "public partial class Target { public int First; }";

    private const string SuppressedMemberSource =
        """
        #pragma warning disable TST0101, TST0102
        public partial class Target { public int First; }
        #pragma warning restore TST0101, TST0102
        """;

    // ------------------------------------------------------------
    // Location
    // ------------------------------------------------------------

    [Fact]
    public void LocationInCompilationIsInSource()
    {
        var compilation = TestCompilation.Create("class Other { }", "public class Foo { }");
        var tree = compilation.SyntaxTrees[1];
        var info = LocationInfo.CreateFrom(tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<ClassDeclarationSyntax>().First())!;

        var location = info.ToLocation(info.FindTree(compilation));

        Assert.Equal(LocationKind.SourceFile, location.Kind);
        Assert.Same(tree, location.SourceTree);
        Assert.Equal(info.TextSpan, location.SourceSpan);
    }

    [Fact]
    public void LocationOutsideCompilationIsExternal()
    {
        var tree = TestCompilation.Parse("public class Foo { }", "Text.txt");
        var info = LocationInfo.CreateFrom(tree.GetRoot(TestContext.Current.CancellationToken))!;

        var location = info.ToLocation(info.FindTree(TestCompilation.Create("class Other { }")));

        Assert.Equal(LocationKind.ExternalFile, location.Kind);
        Assert.Equal("Text.txt", location.GetLineSpan().Path);
    }

    [Fact]
    public void DiagnosticKeepsArgumentsAndProperties()
    {
        var properties = ImmutableDictionary<string, string?>.Empty.Add("key", "value");

        var diagnostic = new DiagnosticInfo(Warning, null, properties, "x").ToDiagnostic(null);

        Assert.Equal(Location.None, diagnostic.Location);
        Assert.Equal("Warning at x", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("value", diagnostic.Properties["key"]);
    }

    // ------------------------------------------------------------
    // Suppression
    // ------------------------------------------------------------

    [Fact]
    public void PragmaSuppressesWarningButNotError()
    {
        var diagnostics = Run(SuppressedSource);

        Assert.True(diagnostics.Single(static x => x.Id == "TST0101").IsSuppressed);
        Assert.False(diagnostics.Single(static x => x.Id == "TST0102").IsSuppressed);
    }

    [Fact]
    public void PragmaInFileWithoutAttributeSuppressesWarning()
    {
        var diagnostics = Run(TargetSource, SuppressedMemberSource);

        Assert.True(diagnostics.Single(static x => x.Id == "TST0101").IsSuppressed);
        Assert.False(diagnostics.Single(static x => x.Id == "TST0102").IsSuppressed);
    }

    [Fact]
    public void SuppressMessageInFileWithoutAttributeSuppressesWarning()
    {
        var diagnostics = Run(TargetSource, "[System.Diagnostics.CodeAnalysis.SuppressMessage(\"Test\", \"TST0101\")] public partial class Target { public int First; }");

        Assert.True(diagnostics.Single(static x => x.Id == "TST0101").IsSuppressed);
        Assert.False(diagnostics.Single(static x => x.Id == "TST0102").IsSuppressed);
    }

    [Fact]
    public void FileSeverityAppliesToWarningOnly()
    {
        var (driver, compilation) = CreateDriver(TargetSource, MemberSource);
        var options = compilation.Options.WithSyntaxTreeOptionsProvider(new FileSeverityProvider("Source1.cs"));

        var diagnostics = driver.RunGenerators(compilation.WithOptions(options), TestContext.Current.CancellationToken).GetRunResult().Diagnostics;

        Assert.Equal(["TST0102"], diagnostics.Select(static x => x.Id));
    }

    [Fact]
    public void ProjectSeverityAppliesToWarningOnly()
    {
        var (driver, compilation) = CreateDriver(TargetSource, MemberSource);
        var options = compilation.Options.WithSpecificDiagnosticOptions(new Dictionary<string, ReportDiagnostic>
        {
            ["TST0101"] = ReportDiagnostic.Suppress,
            ["TST0102"] = ReportDiagnostic.Suppress
        });

        var diagnostics = driver.RunGenerators(compilation.WithOptions(options), TestContext.Current.CancellationToken).GetRunResult().Diagnostics;

        Assert.Equal(["TST0102"], diagnostics.Select(static x => x.Id));
    }

    [Fact]
    public void ProblemsLeaveOutSuppressedWarning()
    {
        var problems = new GeneratorTestRunner(new ReportingGenerator()).GetProblems(SuppressedSource);

        Assert.Equal(["TST0102"], problems.Select(static x => x.Id));
    }

    // ------------------------------------------------------------
    // Incremental
    // ------------------------------------------------------------

    [Fact]
    public void ReportDoesNotRunWithoutDiagnostics()
    {
        var result = new GeneratorTestRunner(new ReportingGenerator())
            .WithTracking()
            .RunIncremental(TargetSource, "public class Unrelated { }");

        Assert.Empty(result.OutputReasons);
    }

    [Fact]
    public void ReportStaysCachedWhenOtherFileIsAdded()
    {
        var result = new GeneratorTestRunner(new ReportingGenerator())
            .WithTracking()
            .RunIncremental(SuppressedSource, "public class Unrelated { }");

        Assert.NotEmpty(result.OutputReasons);
        Assert.DoesNotContain(result.OutputReasons, static x => x.IsChanged());
        Assert.True(result.SecondResult.Diagnostics.Single(static x => x.Id == "TST0101").IsSuppressed);
    }

    [Fact]
    public void ReportInAddedSourceIsInAddedTree()
    {
        var result = new GeneratorTestRunner(new ReportingGenerator())
            .WithTracking()
            .RunIncremental(TargetSource, $"public class {new string('A', TargetSource.Length)} {{ }}\n[Marker] public class Added {{ public int Value; }}");

        var location = result.SecondResult.Diagnostics.Single(static x => x.Id == "TST0101").Location;
        Assert.Equal("Value", location.SourceTree!.ToString().Substring(location.SourceSpan.Start, location.SourceSpan.Length));
    }

    [Fact]
    public void ReportFollowsLocationInEditedFile()
    {
        var (driver, compilation) = CreateDriver(TargetSource, MemberSource);
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);

        var tree = compilation.SyntaxTrees.Last();
        var edited = CSharpSyntaxTree.ParseText("\n\n" + SuppressedMemberSource, (CSharpParseOptions)tree.Options, tree.FilePath, cancellationToken: TestContext.Current.CancellationToken);
        var diagnostics = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, edited), TestContext.Current.CancellationToken).GetRunResult().Diagnostics;

        var warning = diagnostics.Single(static x => x.Id == "TST0101");
        Assert.True(warning.IsSuppressed);
        Assert.Same(edited, warning.Location.SourceTree);
        Assert.Equal(3, warning.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void ReportKeepsOrder()
    {
        var diagnostics = Run(AttributeSource + "[Marker] public class Target { public int Third; public int First; public int Second; }");

        Assert.Equal(
            ["TST0101 Third", "TST0102 Third", "TST0101 First", "TST0102 First", "TST0101 Second", "TST0102 Second"],
            diagnostics.Select(static x => $"{x.Id} {x.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Split(' ')[^1]}"));
    }

    // ------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------

    private static (GeneratorDriver Driver, Compilation Compilation) CreateDriver(params string[] sources)
    {
        var compilation = TestCompilation.Create(sources);
        var driver = CSharpGeneratorDriver.Create([new ReportingGenerator().AsSourceGenerator()], parseOptions: TestCompilation.ParseOptions);
        return (driver, compilation);
    }

    private static ImmutableArray<Diagnostic> Run(params string[] sources)
    {
        var (driver, compilation) = CreateDriver(sources);
        return driver.RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult().Diagnostics;
    }

    private sealed class FileSeverityProvider(string path) : SyntaxTreeOptionsProvider
    {
        public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken) => GeneratedKind.Unknown;

        public override bool TryGetDiagnosticValue(SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
        {
            severity = ReportDiagnostic.Suppress;
            return tree.FilePath == path;
        }

        public override bool TryGetGlobalDiagnosticValue(string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
        {
            severity = ReportDiagnostic.Default;
            return false;
        }
    }

    internal sealed class ReportingGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var diagnostics = context.SyntaxProvider
                .ForAttributeWithMetadataName(
                    "MarkerAttribute",
                    static (_, _) => true,
                    static (syntaxContext, _) => new EquatableArray<DiagnosticInfo>(((INamedTypeSymbol)syntaxContext.TargetSymbol)
                        .GetMembers()
                        .OfType<IFieldSymbol>()
                        .SelectMany(static x => new[]
                        {
                            new DiagnosticInfo(Warning, x.Locations[0], x.Name),
                            new DiagnosticInfo(Error, x.Locations[0], x.Name)
                        })))
                .SelectMany(static (x, _) => x);

            context.ReportDiagnostics(diagnostics);
        }
    }
}
