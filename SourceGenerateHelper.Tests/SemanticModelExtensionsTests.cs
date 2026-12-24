namespace SourceGenerateHelper.Tests;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

public sealed class SemanticModelExtensionsTests
{
    private const string Source =
        """
        public enum Sample { A, B }

        public class Base
        {
            public int X { get; set; }
            public int Y { get; set; }
            public int Z { get; set; }
            public int M { get; set; }
            public int S { get; set; }
            private int P { get; set; }
            protected int Q { get; set; }
            public int this[int index] => index;
            public virtual int V { get; set; }
        }

        public class Derived : Base
        {
            public new string X { get; set; } = "";
            public new int Z;
            public new void M() { }
            public static new int S { get; set; }
            public override int V { get; set; }
            public int Own { get; set; }
        }

        public interface IA { int A { get; } }
        public interface IB { int A { get; } }
        public interface IC : IA, IB { }
        public interface ID : IA { new int A { get; } }

        public class Holder
        {
            public void Run(Derived d) { /*here*/ }
        }

        public class Constrained<T> where T : Base
        {
            public void Run(T t) { /*constrained*/ }
        }
        """;

    private static (SemanticModel Model, int Position, Compilation Compilation) Create(string marker = "/*here*/")
    {
        var compilation = TestCompilation.Create(Source);
        var tree = compilation.SyntaxTrees[0];
        return (compilation.GetSemanticModel(tree), TestCompilation.PositionOf(tree, marker), compilation);
    }

    // ------------------------------------------------------------
    // Conversion
    // ------------------------------------------------------------

    [Theory]
    [InlineData("5", SpecialType.System_Byte, true)]
    [InlineData("300", SpecialType.System_Byte, false)]
    [InlineData("1.5d", SpecialType.System_Int32, false)]
    [InlineData("1", SpecialType.System_Double, true)]
    [InlineData("null", SpecialType.System_Int32, false)]
    [InlineData("null", SpecialType.System_String, true)]
    [InlineData("\"x\"", SpecialType.System_Object, true)]
    [InlineData("\"x\"", SpecialType.System_Int32, false)]
    public void IsImplicitlyConvertibleToSpecialType(string expression, SpecialType type, bool expected)
    {
        var (model, position, compilation) = Create();

        Assert.Equal(expected, model.IsImplicitlyConvertible(position, expression, compilation.GetSpecialType(type)));
    }

    [Fact]
    public void IsImplicitlyConvertibleToEnum()
    {
        var (model, position, compilation) = Create();
        var sample = compilation.GetTypeByMetadataName("Sample")!;

        Assert.True(model.IsImplicitlyConvertible(position, "global::Sample.B", sample));
        Assert.True(model.IsImplicitlyConvertible(position, "0", sample));
        Assert.False(model.IsImplicitlyConvertible(position, "1", sample));
    }

    // ------------------------------------------------------------
    // Lookup
    // ------------------------------------------------------------

    [Fact]
    public void LookupInstancePropertiesTakesWhatNamesBindTo()
    {
        var (model, position, compilation) = Create();
        var derived = compilation.GetTypeByMetadataName("Derived")!;

        var properties = model.LookupInstanceProperties(position, derived);

        Assert.Equal(["Own", "V", "X", "Y"], properties.Select(static x => x.Name).OrderBy(static x => x, StringComparer.Ordinal));
        Assert.Equal("Derived", properties.Single(static x => x.Name == "X").ContainingType.Name);
        Assert.Equal("Derived", properties.Single(static x => x.Name == "V").ContainingType.Name);
        Assert.Equal("Base", properties.Single(static x => x.Name == "Y").ContainingType.Name);
    }

    [Fact]
    public void LookupInstancePropertiesOfTypeParameterTakesThoseOfConstraint()
    {
        var (model, position, compilation) = Create("/*constrained*/");
        var typeParameter = compilation.GetTypeByMetadataName("Constrained`1")!.TypeParameters[0];

        var properties = model.LookupInstanceProperties(position, typeParameter);

        Assert.Contains(properties, static x => x.Name == "X");
        Assert.DoesNotContain(properties, static x => x.Name == "P");
    }

    [Fact]
    public void LookupMemberTakesDerivedMember()
    {
        var (model, position, compilation) = Create();
        var derived = compilation.GetTypeByMetadataName("Derived")!;

        Assert.IsAssignableFrom<IFieldSymbol>(model.LookupMember(position, derived, "Z"));
        Assert.Equal("Derived", model.LookupMember(position, derived, "X")!.ContainingType.Name);
        Assert.Null(model.LookupMember(position, derived, "P"));
        Assert.Null(model.LookupMember(position, derived, "Missing"));
    }

    [Fact]
    public void LookupMemberOfAmbiguousNameIsNull()
    {
        var (model, position, compilation) = Create();

        Assert.Null(model.LookupMember(position, compilation.GetTypeByMetadataName("IC")!, "A"));
        Assert.Empty(model.LookupInstanceProperties(position, compilation.GetTypeByMetadataName("IC")!));
        Assert.Equal("ID", model.LookupMember(position, compilation.GetTypeByMetadataName("ID")!, "A")!.ContainingType.Name);
    }

    // ------------------------------------------------------------
    // Using
    // ------------------------------------------------------------

    private const string UsingSource =
        """
        global using System.IO;
        using System;
        using Missing.Space;
        using static System.Math;
        using Alias = System.Collections.Generic.List<string?>;
        using @class = System.String;
        using Lost = Missing.Space.Type;
        using Rooted = global::Missing.Space.Type;
        using unsafe Pointer = int*;
        using static unsafe System.Collections.Generic.List<int*[]>;

        namespace App.Data
        {
            using Models;
            using @event;

            namespace Inner
            {
                using System.Text;

                public class Target { public Made Value; }
            }
        }

        namespace App.Data.Models { public class Any { } }
        namespace App.Data.@event { public class Any { } }
        """;

    [Fact]
    public void UsingsOfPlaceAreWrittenInFull()
    {
        var compilation = TestCompilation.Create(UsingSource);
        var node = compilation.GetTypeByMetadataName("App.Data.Inner.Target")!.GetMembers("Value").Single().DeclaringSyntaxReferences[0].GetSyntax(TestContext.Current.CancellationToken);

        var usings = compilation.GetSemanticModel(node.SyntaxTree).GetUsings(node, true);

        Assert.Equal(
            [
                "True using global::System.Text;",
                "True using global::App.Data.Models;",
                "True using global::App.Data.@event;",
                "False using global::System;",
                "False using Missing.Space;",
                "False using static global::System.Math;",
                "False using Alias = global::System.Collections.Generic.List<string?>;",
                "False using @class = global::System.String;",
                "False using Lost = Missing.Space.Type;",
                "False using Rooted = global::Missing.Space.Type;",
                "False using unsafe Pointer = int*;",
                "False using static unsafe global::System.Collections.Generic.List<int*[]>;"
            ],
            usings.Select(static x => $"{x.IsInNamespace} {x.Text}"));
    }

    [Theory]
    [InlineData("using static System.String;", "using static global::System.String;")]
    [InlineData("using static System.IntPtr;", "using static global::System.IntPtr;")]
    [InlineData("using static System.Nullable;", "using static global::System.Nullable;")]
    [InlineData("using static System.Nullable<int>;", "using static global::System.Nullable<int>;")]
    [InlineData("using static System.ValueTuple<int, string>;", "using static global::System.ValueTuple<int, string>;")]
    [InlineData("using A = System.Int32;", "using A = global::System.Int32;")]
    [InlineData("using A = System.Nullable<(int X, int Y)>;", "using A = global::System.Nullable<(int X, int Y)>;")]
    [InlineData("using A = System.ValueTuple<int, (int X, int Y)>;", "using A = global::System.ValueTuple<int, (int X, int Y)>;")]
    [InlineData("using A = System.ValueTuple<string?, int>;", "using A = global::System.ValueTuple<string?, int>;")]
    [InlineData("using A = System.Collections.Generic.List<(System.Int32 X, nint Y)>;", "using A = global::System.Collections.Generic.List<(int X, nint Y)>;")]
    public void UsingOfNameIsWrittenAsName(string directive, string expected)
    {
        Assert.Equal([new UsingInfo(expected, false)], GetUsingsOfTarget(directive + " public class Target { }"));
        Assert.Empty(TestCompilation.GetProblems(TestCompilation.Create().AddSyntaxTrees(
            CSharpSyntaxTree.ParseText(expected, new CSharpParseOptions(LanguageVersion.CSharp9), cancellationToken: TestContext.Current.CancellationToken))));
    }

    private static EquatableArray<UsingInfo> GetUsingsOfTarget(string source, bool includeAliases = true)
    {
        var compilation = TestCompilation.Create(source).AddReferences(
            TestCompilation.Create("namespace Far { public class Thing { } } namespace Far.Inner { public class Any { } }").WithAssemblyName("Library").ToMetadataReference(["X"]));
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static x => (x.Severity == DiagnosticSeverity.Error) && (x.Id != "CS0246"));
        var node = compilation.GetSymbolsWithName("Target", SymbolFilter.Type, TestContext.Current.CancellationToken).Single().DeclaringSyntaxReferences[0].GetSyntax(TestContext.Current.CancellationToken);
        return compilation.GetSemanticModel(node.SyntaxTree).GetUsings(node, includeAliases);
    }

    [Theory]
    [InlineData("using A = int;", "using A = int;")]
    [InlineData("using A = nint;", "using A = nint;")]
    [InlineData("using A = int?;", "using A = int?;")]
    [InlineData("using A = int[];", "using A = int[];")]
    [InlineData("using A = (int X, int Y);", "using A = (int X, int Y);")]
    [InlineData("using A = (System.Int32 X, System.String Y);", "using A = (int X, string Y);")]
    public void UsingOfTypeIsWrittenAsType(string directive, string expected)
    {
        Assert.Equal([new UsingInfo(expected, false)], GetUsingsOfTarget(directive + " public class Target { }"));
    }

    [Fact]
    public void AliasIsTakenOnlyWhenIncluded()
    {
        const string source = "using System; using A = System.Int32; using static System.Math; public class Target { }";

        Assert.Equal(["using global::System;", "using static global::System.Math;"], GetUsingsOfTarget(source, false).Select(static x => x.Text));
        Assert.Equal(["using global::System;", "using A = global::System.Int32;", "using static global::System.Math;"], GetUsingsOfTarget(source).Select(static x => x.Text));
    }

    [Theory]
    [InlineData("using static Local;")]
    [InlineData("using static Local.Nested;")]
    [InlineData("using A = Local;")]
    [InlineData("using A = System.Collections.Generic.List<Local[]>;")]
    [InlineData("using X::Far;")]
    [InlineData("using X::Far.Inner;")]
    [InlineData("using static X::Far.Thing;")]
    [InlineData("using A = X::Far.Thing;")]
    public void UsingThatOtherFileCannotHaveIsNotTaken(string directive)
    {
        Assert.Equal(
            [new UsingInfo("using global::System;", false)],
            GetUsingsOfTarget($$"""extern alias X; using System; {{directive}} file class Local { public class Nested { } } public class Target { }"""));
    }

    [Theory]
    [InlineData("using System.Text;")]
    [InlineData("using global::System.Text;")]
    [InlineData("using S::Text;")]
    public void UsingThroughOtherAliasIsTaken(string directive)
    {
        Assert.Equal(
            [new UsingInfo("using global::System.Text;", true)],
            GetUsingsOfTarget($$"""using S = System; namespace App { {{directive}} public class Target { } }""", false));
    }

    [Fact]
    public void UsingsOfOuterNamespaceAreInNamespace()
    {
        Assert.Equal(
            [new UsingInfo("using global::System.Text;", true), new UsingInfo("using Models;", true), new UsingInfo("using global::System;", false)],
            GetUsingsOfTarget("using System; namespace App { using Models; namespace Inner { using System.Text; public class Target { } } }"));
    }

    [Fact]
    public void UsingsOfFileScopedNamespaceAreInNamespace()
    {
        Assert.Equal(
            [new UsingInfo("using global::System.Text;", true), new UsingInfo("using global::System;", false)],
            GetUsingsOfTarget("using System;\nnamespace App;\nusing System.Text;\npublic class Target { }"));
    }

    [Fact]
    public void UsingsOfGlobalNamespaceAreOutside()
    {
        Assert.Equal([new UsingInfo("using global::System;", false)], GetUsingsOfTarget("using System;\npublic class Target { }"));
    }
}
