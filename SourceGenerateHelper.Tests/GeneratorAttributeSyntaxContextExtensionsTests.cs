namespace SourceGenerateHelper.Tests;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

public sealed class GeneratorAttributeSyntaxContextExtensionsTests
{
    [Theory]
    [InlineData("[Mark] public partial class Target { }", true)]
    [InlineData("[Mark] public partial struct Target { }", true)]
    [InlineData("[Mark] public partial interface Target { }", true)]
    [InlineData("[Mark] public partial record Target;", true)]
    [InlineData("[Mark] public readonly partial record struct Target;", true)]
    [InlineData("[Mark] public partial union Target(int, string) { }", true)]
    [InlineData("namespace MyNs { public partial class Outer<T> { [Mark] public partial class Target { } } }", true)]
    [InlineData("public partial class Target { [Mark] public int Value { get; set; } }", true)]
    [InlineData("public partial class Target { [Mark] public int value; }", true)]
    [InlineData("public partial class Outer { public partial class Target { [Mark] public void Run() { } } }", true)]
    [InlineData("public partial class Target { public void Run([Mark] int value) { } }", true)]
    [InlineData("public partial class Target<[Mark] T> { }", true)]
    [InlineData("[Mark] public class Target { }", false)]
    [InlineData("[Mark] class Target { }", false)]
    [InlineData("[Mark] public struct Target { }", false)]
    [InlineData("[Mark] public interface Target { }", false)]
    [InlineData("[Mark] public record Target;", false)]
    [InlineData("[Mark] public record struct Target;", false)]
    [InlineData("[Mark] public union Target(int, string) { }", false)]
    [InlineData("[Mark] public enum Target { None }", false)]
    [InlineData("[Mark] public delegate void Target();", false)]
    [InlineData("public partial class Outer { [Mark] public delegate void Target(); }", false)]
    [InlineData("public delegate void Target([Mark] int value);", false)]
    [InlineData("public delegate void Target<[Mark] T>();", false)]
    [InlineData("public enum Target { [Mark] None }", false)]
    [InlineData("public class Target { [Mark] public int Value { get; set; } }", false)]
    [InlineData("public class Outer { [Mark] public partial class Target { } }", false)]
    [InlineData("public class Outer { public partial class Target { [Mark] public int Value { get; set; } } }", false)]
    [InlineData("public partial class Outer { public class Middle { [Mark] public partial class Target { } } }", false)]
    [InlineData("public class Outer { public partial class Middle { [Mark] public partial class Target { } } }", false)]
    [InlineData("[Mark] file partial class Target { }", false)]
    [InlineData("file partial class Target { [Mark] public int Value { get; set; } }", false)]
    [InlineData("file partial class Target { } [Mark] partial class Target { }", false)]
    [InlineData("file partial class Outer { [Mark] public partial class Target { } }", false)]
    [InlineData("file partial class Outer { public partial class Middle { [Mark] public partial class Target { } } }", false)]
    [InlineData("file partial class Outer { } partial class Outer { [Mark] public partial class Target { } }", false)]
    public void CanAddPartialDeclarationMatchesCompiler(string source, bool expected)
    {
        var compilation = CreateMarked(source);

        Assert.Equal(expected, CanAddPartialDeclaration(compilation));
        Assert.Equal(expected, CanBeAdded(compilation));
    }

    [Theory]
    [InlineData("System.Console.WriteLine(); public partial class Program { [Mark] public partial class Target { } }")]
    [InlineData("System.Console.WriteLine(); public partial class Program { public partial class Target { [Mark] public int Value { get; set; } } }")]
    public void CanAddPartialDeclarationTakesProgramOfTopLevelStatements(string source)
    {
        var compilation = CreateMarked(source);
        var program = compilation.WithOptions(compilation.Options.WithOutputKind(OutputKind.ConsoleApplication));

        Assert.True(CanAddPartialDeclaration(program));
        Assert.True(CanBeAdded(program));
    }

    [Fact]
    public void CanAddPartialDeclarationTakesMisplacedPartial()
    {
        Assert.True(CanAddPartialDeclaration(CreateMarked("[Mark] partial public class Target { }")));
    }

    [Theory]
    [InlineData("[assembly: Mark]")]
    [InlineData("[Mark] public partial void Run();")]
    [InlineData("[Mark] public partial int Value { get; set; }")]
    [InlineData("namespace MyNs { [Mark] public partial void Run(); }")]
    [InlineData("[Mark] public partial class { }")]
    [InlineData("public partial class { [Mark] public int Value { get; set; } }")]
    [InlineData("public static partial class Target { extension(int value) { [Mark] public int Twice() => value * 2; } }")]
    public void CanAddPartialDeclarationIsFalseWithoutTargetType(string source)
    {
        Assert.False(CanAddPartialDeclaration(CreateMarked(source)));
    }

    private static CSharpCompilation CreateMarked(string source) =>
        TestCompilation.Create(source + " public class MarkAttribute : System.Attribute { }");

    private static bool CanAddPartialDeclaration(CSharpCompilation compilation)
    {
        var generator = new MarkGenerator();
        CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: TestCompilation.ParseOptions)
            .RunGenerators(compilation, TestContext.Current.CancellationToken);
        return Assert.Single(generator.Results);
    }

    private static bool CanBeAdded(CSharpCompilation compilation)
    {
        var target = compilation.GetSymbolsWithName("Target", SymbolFilter.Type).OfType<INamedTypeSymbol>().Single();
        var source = $"{target.GetPartialDeclaration()} {{ private static int added; }}";
        foreach (var type in target.GetContainingTypes().Reverse())
        {
            source = $"{type.GetPartialDeclaration()} {{ {source} }}";
        }

        var added = TestCompilation.AddSource(compilation, target.ContainingNamespace.IsGlobalNamespace ? source : $"namespace {target.ContainingNamespace.ToDisplayString()} {{ {source} }}", "Added.cs");
        return !added.GetDiagnostics().Any(static x => x.Severity == DiagnosticSeverity.Error) &&
               added.GetSymbolsWithName("Target", SymbolFilter.Type).OfType<INamedTypeSymbol>().Any(static x => !x.GetMembers("added").IsEmpty && (x.DeclaringSyntaxReferences.Length > 1));
    }

    internal sealed class MarkGenerator : IIncrementalGenerator
    {
        public List<bool> Results { get; } = [];

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var results = context.SyntaxProvider.ForAttributeWithMetadataName(
                "MarkAttribute",
                static (_, _) => true,
                static (x, _) => x.CanAddPartialDeclaration());
            context.RegisterSourceOutput(results, (_, result) => Results.Add(result));
        }
    }
}
