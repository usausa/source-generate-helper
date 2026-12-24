namespace SourceGenerateHelper.Tests;

using System.Reflection;
using System.Reflection.Emit;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

public sealed class SymbolExtensionsTests
{
    // ------------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------------

    private const string TestSource =
        """
        namespace MyNs
        {
            public class BaseClass
            {
                public int PublicProp { get; set; }
                public static int StaticProp { get; set; }
                internal string InternalProp { get; set; } = string.Empty;
            }

            public class DerivedClass : BaseClass
            {
                public string DerivedProp { get; set; } = string.Empty;
            }

            public class UnrelatedClass { }

            public class MyClass<T> { }

            public interface IMyInterface { }

            public class ImplementsMyInterface : IMyInterface { }

            namespace Nested
            {
                public class NestedType { }
            }
        }
        """;

    private const string NullableSource =
        """
        #nullable enable
        namespace MyNs
        {
            public class NullableHolder
            {
                public string? NullableStringProp { get; set; }
                public string NonNullableStringProp { get; set; } = string.Empty;
            }
        }
        """;

    private const string EnumSource =
        """
        namespace MyNs
        {
            public enum MyEnum { A, B }
            public enum MyByteEnum : byte { X, Y }
        }
        """;

    private const string DeclarationSource =
        """
        namespace MyNs
        {
            public class ClassType { }
            public struct StructType { }
            public record RecordType;
            public record class RecordClassType;
            public record struct RecordStructType;
            public interface IInterfaceType { }

            public class Outer
            {
                public struct Middle
                {
                    public class Inner { }
                }
            }
        }
        """;

    private static CSharpCompilation CreateCompilation(params string[] sources)
    {
        var coreLib = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        var trees = sources.Select(s => CSharpSyntaxTree.ParseText(s)).ToArray();
        return CSharpCompilation.Create(
            "TestAssembly",
            trees,
            [coreLib],
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));
    }

    // ------------------------------------------------------------------
    // GetTypeMembersRecursive
    // ------------------------------------------------------------------

    [Fact]
    public void GetTypeMembersRecursiveIncludesNestedNamespaceTypes()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);

        // Act
        var types = compilation.Assembly.GlobalNamespace
            .GetTypeMembersRecursive()
            .Select(static t => t.Name)
            .ToList();

        // Assert
        Assert.Contains("BaseClass", types);
        Assert.Contains("NestedType", types);
    }

    [Fact]
    public void GetTypeMembersRecursiveWithPredicateFilters()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);

        // Act
        var types = compilation.Assembly.GlobalNamespace
            .GetTypeMembersRecursive(static t => t.Name.StartsWith("My", StringComparison.Ordinal))
            .Select(static t => t.Name)
            .ToList();

        // Assert
        Assert.Contains("MyClass", types);
        Assert.DoesNotContain("BaseClass", types);
    }

    private const string NestedTypeSource =
        """
        namespace MyNs
        {
            public class First { public class Inner { private struct Deep { } } }
            public class Second { }

            namespace Nested
            {
                public static class Third { internal class Last { } }
            }
        }
        """;

    [Fact]
    public void GetTypeMembersRecursiveIncludesNestedTypesAfterTheirContainer()
    {
        var types = TestCompilation.Create(NestedTypeSource).Assembly.GlobalNamespace.GetTypeMembersRecursive();

        Assert.Equal(["First", "Inner", "Deep", "Second", "Third", "Last"], types.Select(static x => x.Name));
    }

    [Fact]
    public void GetTypeMembersRecursiveIncludesNestedTypesOfExcludedContainer()
    {
        var types = TestCompilation.Create(NestedTypeSource).Assembly.GlobalNamespace
            .GetTypeMembersRecursive(static x => x.Name is "Deep" or "Last");

        Assert.Equal(["Deep", "Last"], types.Select(static x => x.Name));
    }

    [Fact]
    public void GetTypeMembersRecursiveExcludesExtensionBlock()
    {
        var types = TestCompilation.Create(
            """
            public static class Extensions
            {
                extension(string text)
                {
                    public int Size => text.Length;
                }

                private static class Inner { }
            }
            """).Assembly.GlobalNamespace.GetTypeMembersRecursive();

        Assert.Equal(["Extensions", "Inner"], types.Select(static x => x.Name));
    }

    // ------------------------------------------------------------------
    // GetDeclarationName
    // ------------------------------------------------------------------

    [Fact]
    public void GetDeclarationNameNonGeneric()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var type = compilation.GetTypeByMetadataName("MyNs.BaseClass")!;

        // Act & Assert
        Assert.Equal("BaseClass", type.GetDeclarationName());
    }

    [Fact]
    public void GetDeclarationNameGenericDefinition()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var type = compilation.GetTypeByMetadataName("MyNs.MyClass`1")!;

        // Act & Assert
        Assert.Equal("MyClass<T>", type.GetDeclarationName());
    }

    [Fact]
    public void GetDeclarationNameConstructedType()
    {
        var compilation = TestCompilation.Create(NameSource);
        var definition = compilation.GetTypeByMetadataName("MyNs.Generic`2")!;
        var intType = compilation.GetSpecialType(SpecialType.System_Int32);

        Assert.Equal("Generic<T, U>", definition.Construct(intType, compilation.CreateArrayTypeSymbol(intType)).GetDeclarationName());
        Assert.Equal("Generic<T, U>", definition.ConstructUnboundGenericType().GetDeclarationName());
    }

    // ------------------------------------------------------------------
    // IsGenericType
    // ------------------------------------------------------------------

    [Fact]
    public void IsGenericTypeTrueForGenericClass()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var type = compilation.GetTypeByMetadataName("MyNs.MyClass`1")!;

        // Act & Assert
        Assert.True(type.IsGenericType());
    }

    [Fact]
    public void IsGenericTypeTrueForTypeParameter()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var type = compilation.GetTypeByMetadataName("MyNs.MyClass`1")!;
        var typeParam = type.TypeParameters[0];

        // Act & Assert
        Assert.True(typeParam.IsGenericType());
    }

    [Fact]
    public void IsGenericTypeFalseForNonGeneric()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var type = compilation.GetTypeByMetadataName("MyNs.BaseClass")!;

        // Act & Assert
        Assert.False(type.IsGenericType());
    }

    // ------------------------------------------------------------------
    // GetDeclarationKeyword
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("MyNs.ClassType", "class")]
    [InlineData("MyNs.StructType", "struct")]
    [InlineData("MyNs.RecordType", "record")]
    [InlineData("MyNs.RecordClassType", "record")]
    [InlineData("MyNs.RecordStructType", "record struct")]
    [InlineData("MyNs.IInterfaceType", "interface")]
    public void GetDeclarationKeywordMatchesDeclaration(string metadataName, string keyword)
    {
        // Arrange
        var compilation = CreateCompilation(DeclarationSource);
        var type = compilation.GetTypeByMetadataName(metadataName)!;

        // Act & Assert
        Assert.Equal(keyword, type.GetDeclarationKeyword());
    }

    // ------------------------------------------------------------------
    // GetContainingTypes
    // ------------------------------------------------------------------

    [Fact]
    public void GetContainingTypesOrdersFromOutermost()
    {
        // Arrange
        var compilation = CreateCompilation(DeclarationSource);
        var type = compilation.GetTypeByMetadataName("MyNs.Outer+Middle+Inner")!;

        // Act
        var types = type.GetContainingTypes();

        // Assert
        Assert.Equal(2, types.Count);
        Assert.Equal("Outer", types[0].Name);
        Assert.Equal("Middle", types[1].Name);
    }

    [Fact]
    public void GetContainingTypesEmptyForTopLevelType()
    {
        // Arrange
        var compilation = CreateCompilation(DeclarationSource);
        var type = compilation.GetTypeByMetadataName("MyNs.ClassType")!;

        // Act & Assert
        Assert.Empty(type.GetContainingTypes());
    }

    // ------------------------------------------------------------------
    // IsNullableType / GetUnderlyingType
    // ------------------------------------------------------------------

    [Fact]
    public void IsNullableTypeTrueForNullableInt()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var nullableInt = compilation.GetTypeByMetadataName("System.Nullable`1")!.Construct(intSymbol);

        // Act & Assert
        Assert.True(nullableInt.IsNullableType());
    }

    [Fact]
    public void GetUnderlyingTypeForNullableInt()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var nullableInt = compilation.GetTypeByMetadataName("System.Nullable`1")!.Construct(intSymbol);

        // Act
        var underlying = nullableInt.GetUnderlyingType();

        // Assert
        Assert.Equal(SpecialType.System_Int32, underlying.SpecialType);
    }

    [Fact]
    public void IsNullableTypeTrueForAnnotatedString()
    {
        // Arrange
        var compilation = CreateCompilation(NullableSource);
        var holderType = compilation.GetTypeByMetadataName("MyNs.NullableHolder")!;
        var prop = holderType.GetMembers("NullableStringProp").OfType<IPropertySymbol>().Single();

        // Act & Assert
        Assert.True(prop.Type.IsNullableType());
    }

    [Fact]
    public void GetUnderlyingTypeForAnnotatedString()
    {
        // Arrange
        var compilation = CreateCompilation(NullableSource);
        var holderType = compilation.GetTypeByMetadataName("MyNs.NullableHolder")!;
        var prop = holderType.GetMembers("NullableStringProp").OfType<IPropertySymbol>().Single();

        // Act
        var underlying = prop.Type.GetUnderlyingType();

        // Assert
        Assert.Equal(NullableAnnotation.NotAnnotated, underlying.NullableAnnotation);
        Assert.Equal(SpecialType.System_String, underlying.SpecialType);
    }

    [Fact]
    public void IsNullableTypeFalseForNonNullable()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var type = compilation.GetTypeByMetadataName("System.Int32")!;

        // Act & Assert
        Assert.False(type.IsNullableType());
    }

    [Fact]
    public void GetUnderlyingTypeNonNullableReturnsSelf()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;

        // Act
        var underlying = intSymbol.GetUnderlyingType();

        // Assert
        Assert.Equal(intSymbol, underlying, SymbolEqualityComparer.Default);
    }

    [Fact]
    public void GetUnderlyingTypeOfGenericReturnsSelf()
    {
        var compilation = CreateCompilation(TestSource);
        var list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!.Construct(compilation.GetSpecialType(SpecialType.System_Int32));

        Assert.Same(list, list.GetUnderlyingType());
    }

    // ------------------------------------------------------------------
    // InheritsFrom
    // ------------------------------------------------------------------

    [Fact]
    public void InheritsFromTrueForDirectBase()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var derived = compilation.GetTypeByMetadataName("MyNs.DerivedClass")!;

        // Act & Assert
        Assert.True(derived.InheritsFrom("MyNs.BaseClass"));
    }

    [Fact]
    public void InheritsFromFalseForUnrelated()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var derived = compilation.GetTypeByMetadataName("MyNs.DerivedClass")!;

        // Act & Assert
        Assert.False(derived.InheritsFrom("MyNs.UnrelatedClass"));
    }

    // ------------------------------------------------------------------
    // IsImplementGenericInterface
    // ------------------------------------------------------------------

    [Fact]
    public void IsImplementGenericInterfaceTrueForListInt()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var listDef = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!;
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var listInt = listDef.Construct(intSymbol);
        var iEnumerableDef = compilation.GetTypeByMetadataName("System.Collections.Generic.IEnumerable`1")!;

        // Act & Assert
        Assert.True(listInt.IsImplementGenericInterface(iEnumerableDef));
    }

    [Fact]
    public void IsImplementGenericInterfaceFalseForInt()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var iEnumerableDef = compilation.GetTypeByMetadataName("System.Collections.Generic.IEnumerable`1")!;

        // Act & Assert
        Assert.False(intSymbol.IsImplementGenericInterface(iEnumerableDef));
    }

    // ------------------------------------------------------------------
    // IsImplementsInterfaceByName
    // ------------------------------------------------------------------

    [Fact]
    public void IsImplementsInterfaceByNameTrueForKnownInterface()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var impl = compilation.GetTypeByMetadataName("MyNs.ImplementsMyInterface")!;

        // Act & Assert
        Assert.True(impl.IsImplementsInterfaceByName("MyNs.IMyInterface"));
    }

    [Fact]
    public void IsImplementsInterfaceByNameFalseForUnknownName()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var impl = compilation.GetTypeByMetadataName("MyNs.ImplementsMyInterface")!;

        // Act & Assert
        Assert.False(impl.IsImplementsInterfaceByName("MyNs.IDoesNotExist"));
    }

    // ------------------------------------------------------------------
    // GetCollectionElementType
    // ------------------------------------------------------------------

    [Fact]
    public void GetCollectionElementTypeForArray()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var arrayType = compilation.CreateArrayTypeSymbol(intSymbol);

        // Act
        var elementType = arrayType.GetCollectionElementType();

        // Assert
        Assert.Equal(SpecialType.System_Int32, elementType!.SpecialType);
    }

    [Fact]
    public void GetCollectionElementTypeForListInt()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var listDef = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!;
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var listInt = listDef.Construct(intSymbol);

        // Act
        var elementType = listInt.GetCollectionElementType();

        // Assert
        Assert.Equal(SpecialType.System_Int32, elementType!.SpecialType);
    }

    [Fact]
    public void GetCollectionElementTypeNullForNonCollection()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;

        // Act & Assert
        Assert.Null(intSymbol.GetCollectionElementType());
    }

    [Fact]
    public void GetCollectionElementTypeForEnumerableItself()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var enumerableInt = compilation.GetTypeByMetadataName("System.Collections.Generic.IEnumerable`1")!.Construct(intSymbol);

        // Act
        var elementType = enumerableInt.GetCollectionElementType();

        // Assert
        Assert.Equal(SpecialType.System_Int32, elementType!.SpecialType);
    }

    [Fact]
    public void GetCollectionElementTypeNullForNullable()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var nullableInt = compilation.GetTypeByMetadataName("System.Nullable`1")!.Construct(intSymbol);

        // Act & Assert
        Assert.Null(nullableInt.GetCollectionElementType());
    }

    [Fact]
    public void GetCollectionElementTypeNullForGenericNonCollection()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;
        var myClassInt = compilation.GetTypeByMetadataName("MyNs.MyClass`1")!.Construct(intSymbol);

        // Act & Assert
        Assert.Null(myClassInt.GetCollectionElementType());
    }

    private const string CollectionSource =
        """
        using System.Collections;
        using System.Collections.Generic;

        public class NameList : List<string> { }
        public class IntSet : HashSet<int> { }
        public class Map : Dictionary<int, string> { }

        public struct IntSequence : IEnumerable<int>
        {
            public IEnumerator<int> GetEnumerator() => throw new System.NotImplementedException();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
        """;

    [Theory]
    [InlineData("NameList", "string")]
    [InlineData("IntSet", "int")]
    [InlineData("Map", "System.Collections.Generic.KeyValuePair<int, string>")]
    [InlineData("IntSequence", "int")]
    [InlineData("System.String", null)]
    [InlineData("System.Collections.ArrayList", null)]
    public void GetCollectionElementTypeForNonGenericType(string metadataName, string? expected)
    {
        var type = TestCompilation.Create(CollectionSource).GetTypeByMetadataName(metadataName)!;

        Assert.Equal(expected, type.GetCollectionElementType()?.ToDisplayString());
    }

    // ------------------------------------------------------------------
    // GetAllPublicProperties
    // ------------------------------------------------------------------

    [Fact]
    public void GetAllPublicPropertiesReturnsPublicInstanceOnly()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var derived = compilation.GetTypeByMetadataName("MyNs.DerivedClass")!;

        // Act
        var props = derived.GetAllPublicProperties();
        var names = props.Select(static p => p.Name).ToList();

        // Assert
        Assert.Contains("PublicProp", names);
        Assert.Contains("DerivedProp", names);
        Assert.DoesNotContain("StaticProp", names);
        Assert.DoesNotContain("InternalProp", names);
        Assert.Equal(2, names.Count);
    }

    private const string PropertySource =
        """
        public class Base
        {
            public virtual int GetOverridden { get; set; }
            public virtual int SetOverridden { get; set; }
            public int Hidden { get; set; }
            public int Narrowed { get; set; }
            public int Inherited { get; set; }
            public int this[int index] => index;
        }

        public class Derived : Base
        {
            public override int GetOverridden { get => 1; }
            public override int SetOverridden { set { } }
            public new string Hidden { get; set; } = string.Empty;
            protected new int Narrowed { get; set; }
            public int ReadOnly => 1;
            public int WriteOnly { set { } }
        }

        public class Leaf : Derived
        {
            public override int GetOverridden { get => 2; }
        }
        """;

    [Fact]
    public void GetAllPublicPropertiesReturnsOneForEachName()
    {
        var properties = TestCompilation.Create(PropertySource).GetTypeByMetadataName("Derived")!.GetAllPublicProperties();

        Assert.Equal(
            ["Derived.GetOverridden", "Derived.SetOverridden", "Derived.Hidden", "Derived.ReadOnly", "Derived.WriteOnly", "Base.Narrowed", "Base.Inherited"],
            properties.Select(static x => $"{x.ContainingType.Name}.{x.Name}"));
    }

    private const string HidingSource =
        """
        public class Hidden
        {
            public int ByMethod { get; set; }
            public int ByStatic { get; set; }
            public int ByField { get; set; }
            public int ByEvent { get; set; }
            public int ByType { get; set; }
            public int ByInternal { get; set; }
            public int ByPrivate { get; set; }
        }

        public class Hiding : Hidden
        {
            public new int ByMethod() => 1;
            public static new int ByStatic { get; set; }
            public new int ByField;
            public new event System.Action? ByEvent;
            public new class ByType { }
            internal new int ByInternal { get; set; }
            private new int ByPrivate { get; set; }
        }

        public interface IRoot
        {
            int Id { get; }
            int Replaced { get; }
            int ByMethod { get; }
        }

        public interface IOther
        {
            int Id { get; }
            int Count { get; }
        }

        public interface ILeaf : IRoot, IOther
        {
            string Name { get; }
            new string Replaced { get; }
            new void ByMethod();
        }

        public class Other : IOther
        {
            int IOther.Id => 1;
            int IOther.Count => 2;
            public int Own { get; set; }
        }
        """;

    [Theory]
    [InlineData("Hiding", "Hidden.ByInternal, Hidden.ByPrivate")]
    [InlineData("ILeaf", "ILeaf.Name, ILeaf.Replaced, IOther.Count")]
    [InlineData("Other", "Other.Own")]
    public void GetAllPublicPropertiesExcludesHiddenByPublicMember(string metadataName, string expected)
    {
        var properties = TestCompilation.Create(HidingSource).GetTypeByMetadataName(metadataName)!.GetAllPublicProperties();

        Assert.Equal(expected, String.Join(", ", properties.Select(static x => $"{x.ContainingType.Name}.{x.Name}")));
    }

    // ------------------------------------------------------------------
    // GetOwnOrInheritedGetMethod / GetOwnOrInheritedSetMethod
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("Derived", "GetOverridden", "Derived", "Base")]
    [InlineData("Derived", "SetOverridden", "Base", "Derived")]
    [InlineData("Leaf", "GetOverridden", "Leaf", "Base")]
    [InlineData("Derived", "Hidden", "Derived", "Derived")]
    [InlineData("Derived", "ReadOnly", "Derived", null)]
    [InlineData("Derived", "WriteOnly", null, "Derived")]
    public void AccessorIsTakenFromOverriddenProperty(string typeName, string name, string? getter, string? setter)
    {
        var property = TestCompilation.Create(PropertySource).GetTypeByMetadataName(typeName)!.GetMembers(name).OfType<IPropertySymbol>().Single();

        Assert.Equal(getter, property.GetOwnOrInheritedGetMethod()?.ContainingType.Name);
        Assert.Equal(setter, property.GetOwnOrInheritedSetMethod()?.ContainingType.Name);
    }

    // ------------------------------------------------------------------
    // IsIntegralType
    // ------------------------------------------------------------------

    [Fact]
    public void IsIntegralTypeTrueForInt()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;

        // Act & Assert
        Assert.True(intSymbol.IsIntegralType());
    }

    [Fact]
    public void IsIntegralTypeTrueForByte()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var byteSymbol = compilation.GetTypeByMetadataName("System.Byte")!;

        // Act & Assert
        Assert.True(byteSymbol.IsIntegralType());
    }

    [Fact]
    public void IsIntegralTypeTrueForUlong()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var ulongSymbol = compilation.GetTypeByMetadataName("System.UInt64")!;

        // Act & Assert
        Assert.True(ulongSymbol.IsIntegralType());
    }

    [Fact]
    public void IsIntegralTypeFalseForDouble()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var doubleSymbol = compilation.GetTypeByMetadataName("System.Double")!;

        // Act & Assert
        Assert.False(doubleSymbol.IsIntegralType());
    }

    [Fact]
    public void IsIntegralTypeFalseForString()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var stringSymbol = compilation.GetTypeByMetadataName("System.String")!;

        // Act & Assert
        Assert.False(stringSymbol.IsIntegralType());
    }

    [Theory]
    [InlineData(SpecialType.System_SByte, true)]
    [InlineData(SpecialType.System_Int16, true)]
    [InlineData(SpecialType.System_UInt16, true)]
    [InlineData(SpecialType.System_UInt32, true)]
    [InlineData(SpecialType.System_Int64, true)]
    [InlineData(SpecialType.System_Char, false)]
    [InlineData(SpecialType.System_Decimal, false)]
    [InlineData(SpecialType.System_IntPtr, false)]
    public void IsIntegralTypeTakesIntegers(SpecialType type, bool expected)
    {
        Assert.Equal(expected, CreateCompilation(TestSource).GetSpecialType(type).IsIntegralType());
    }

    // ------------------------------------------------------------------
    // ToText
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(Accessibility.Public, "public")]
    [InlineData(Accessibility.Protected, "protected")]
    [InlineData(Accessibility.Private, "private")]
    [InlineData(Accessibility.Internal, "internal")]
    [InlineData(Accessibility.ProtectedOrInternal, "protected internal")]
    [InlineData(Accessibility.ProtectedAndInternal, "private protected")]
    public void ToTextWritesKeywords(Accessibility accessibility, string expected)
    {
        Assert.Equal(expected, accessibility.ToText());
    }

    [Fact]
    public void ToTextOfNoAccessibilityThrows()
    {
        Assert.Throws<NotSupportedException>(static () => Accessibility.NotApplicable.ToText());
    }

    // ------------------------------------------------------------------
    // GetEnumUnderlyingType
    // ------------------------------------------------------------------

    [Fact]
    public void GetEnumUnderlyingTypeForDefaultEnum()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource, EnumSource);
        var enumType = compilation.GetTypeByMetadataName("MyNs.MyEnum")!;

        // Act
        var underlying = enumType.GetEnumUnderlyingType();

        // Assert
        Assert.Equal(SpecialType.System_Int32, underlying!.SpecialType);
    }

    [Fact]
    public void GetEnumUnderlyingTypeForByteEnum()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource, EnumSource);
        var enumType = compilation.GetTypeByMetadataName("MyNs.MyByteEnum")!;

        // Act
        var underlying = enumType.GetEnumUnderlyingType();

        // Assert
        Assert.Equal(SpecialType.System_Byte, underlying!.SpecialType);
    }

    [Fact]
    public void GetEnumUnderlyingTypeForNullableEnum()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource, EnumSource);
        var enumType = compilation.GetTypeByMetadataName("MyNs.MyEnum")!;
        var nullableDef = compilation.GetTypeByMetadataName("System.Nullable`1")!;
        var nullableEnum = nullableDef.Construct(enumType);

        // Act
        var underlying = nullableEnum.GetEnumUnderlyingType();

        // Assert
        Assert.Equal(SpecialType.System_Int32, underlying!.SpecialType);
    }

    [Fact]
    public void GetEnumUnderlyingTypeNullForInt()
    {
        // Arrange
        var compilation = CreateCompilation(TestSource);
        var intSymbol = compilation.GetTypeByMetadataName("System.Int32")!;

        // Act & Assert
        Assert.Null(intSymbol.GetEnumUnderlyingType());
    }

    [Fact]
    public void GetEnumUnderlyingTypeNullForCollectionOfEnum()
    {
        var compilation = CreateCompilation(TestSource);
        var list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!.Construct(compilation.GetTypeByMetadataName("System.DayOfWeek")!);

        Assert.Null(list.GetEnumUnderlyingType());
    }

    // ------------------------------------------------------------------
    // Names
    // ------------------------------------------------------------------

    private const string NameSource =
        """
        using System;
        using System.Collections.Generic;

        namespace MyNs
        {
            public class Outer
            {
                public class Inner { }
                public class Generic<T> { }
                public class @struct { }
                public interface IInner { }
            }

            public class Generic<T, U> { }
            public class Container<T> { public class Inner { } public interface IInner { } }
            public class DerivedFromContained : Container<int>.Inner, Container<int>.IInner { }
            public class @class { }
            public class Keyworded<@event> { }
            public record Rec;
            public record struct RecStruct;
            public readonly partial struct ReadOnly { }
            public interface IItem { }
            public partial interface IVariant<in TIn, out TOut, T> { }
            public class BaseWithGeneric<T> { }
            public class DerivedFromGeneric : BaseWithGeneric<int> { }
            public class DerivedFromInner : Outer.Inner { }
            public class DerivedFromKeyword : @class { }
            public class DerivedFromInnerKeyword : Outer.@struct { }
            public class DerivedFromNullable : BaseWithGeneric<string?> { }
            public class Item : IItem, IComparable<Item> { public int CompareTo(Item? other) => 0; }
            public class InnerItem : Outer.IInner { }
            public partial interface IIn<in T> { }
        }

        namespace OtherNs
        {
            public interface IItem { }
            public class OtherItem : IItem { }
        }

        public interface IRoot { }
        public class Root : IRoot { }
        public class DerivedFromRoot : Root { }
        public class GenericRoot<T> { }
        public class DerivedFromGenericRoot : GenericRoot<int> { }
        """;

    [Theory]
    [InlineData("MyNs.Outer", "MyNs.Outer", true)]
    [InlineData("MyNs.Outer+Inner", "MyNs.Outer+Inner", true)]
    [InlineData("MyNs.Outer+Inner", "MyNs.Outer.Inner", false)]
    [InlineData("MyNs.Outer+Generic`1", "MyNs.Outer+Generic`1", true)]
    [InlineData("MyNs.Generic`2", "MyNs.Generic`2", true)]
    [InlineData("MyNs.Generic`2", "MyNs.Generic", false)]
    [InlineData("MyNs.Outer", "Outer", false)]
    [InlineData("MyNs.Outer", "OtherNs.Outer", false)]
    [InlineData("MyNs.Outer", "XMyNs.Outer", false)]
    [InlineData("MyNs.Outer", "Ns.Outer", false)]
    [InlineData("MyNs.Outer", "NsMy.Outer", false)]
    [InlineData("MyNs.Outer", "MyNs+Outer", false)]
    [InlineData("System.Collections.Generic.List`1", "System.Collections.Generic.List`1", true)]
    [InlineData("System.Collections.Generic.List`1", "Collections.Generic.List`1", false)]
    [InlineData("MyNs.Outer", "MyNs.Other", false)]
    [InlineData("MyNs.Outer+Inner", "MyNs.Outer+Other", false)]
    [InlineData("MyNs.Outer+Inner", "MyNs.Other+Inner", false)]
    [InlineData("MyNs.Outer+Inner", "+Inner", false)]
    [InlineData("MyNs.Outer+Inner", "Inner", false)]
    [InlineData("MyNs.Container`1+Inner", "MyNs.Container`1+Inner", true)]
    [InlineData("MyNs.Container`1+Inner", "MyNs.Container+Inner", false)]
    [InlineData("MyNs.Container`1+Inner", "MyNs.Container`2+Inner", false)]
    [InlineData("System.Collections.Generic.List`1", "System.Collections.Generic.List", false)]
    [InlineData("System.Collections.Generic.List`1", "System.Collections.Generic.List1", false)]
    [InlineData("System.Collections.Generic.List`1", "System.Collections.Generic.List+1", false)]
    [InlineData("System.Collections.Generic.List`1", "System.Collections.Generic.List`2", false)]
    [InlineData("System.Collections.Generic.List`1", "System.Collections.Generic.List`01", false)]
    [InlineData("System.Func`1", "System.Func`11", false)]
    [InlineData("System.Func`11", "System.Func`1", false)]
    [InlineData("System.Func`11", "System.Func`11", true)]
    [InlineData("System.Func`11", "System.Func`12", false)]
    [InlineData("System.IComparable", "System.IComparable`1", false)]
    [InlineData("System.IComparable`1", "System.IComparable", false)]
    [InlineData("System.Numerics.Vector2", "System.Numerics.Vector2", true)]
    [InlineData("System.Numerics.Vector2", "System.Numerics.Vector`2", false)]
    [InlineData("System.Numerics.Vector2", "System.Numerics.Vector3", false)]
    [InlineData("MyNs.Outer", "MyNs.Outer`", false)]
    [InlineData("MyNs.Outer", "MyNs.Outer`0", false)]
    [InlineData("MyNs.Outer", "10", false)]
    [InlineData("System.Collections.Generic.List`1", "1", false)]
    [InlineData("System.Func`11", "1", false)]
    [InlineData("MyNs.Outer", "", false)]
    public void HasFullyQualifiedMetadataNameComparesNames(string metadataName, string name, bool expected)
    {
        var compilation = TestCompilation.Create(NameSource);

        Assert.Equal(expected, compilation.GetTypeByMetadataName(metadataName).HasFullyQualifiedMetadataName(name));
    }

    [Theory]
    [InlineData("Plain", "Plain")]
    [InlineData("Plain", "Plain`1")]
    [InlineData("Plain`2", "Plain`2")]
    [InlineData("Plain`2", "Plain`2`1")]
    [InlineData("Plain`2", "Plain`1")]
    [InlineData("Plain`2", "Plain")]
    public void HasFullyQualifiedMetadataNameIgnoresGenericTypeWithoutArityInName(string metadataName, string name)
    {
        var reference = CreateReferenceOfType(metadataName, "T");
        var library = (IAssemblySymbol)TestCompilation.Create("class Own { }").AddReferences(reference).GetAssemblyOrModuleSymbol(reference)!;
        var type = library.GlobalNamespace.GetTypeMembers().Single(x => x.MetadataName == metadataName);

        Assert.Equal(1, type.Arity);
        Assert.False(type.HasFullyQualifiedMetadataName(name));
    }

    [Theory]
    [InlineData("file class Local { }", "Local")]
    [InlineData("file class Local<T> { }", "Local`1")]
    public void HasFullyQualifiedMetadataNameTakesPrefixOfFileLocalType(string source, string name)
    {
        var type = TestCompilation.Create(source).Assembly.GlobalNamespace.GetTypeMembers("Local").Single();

        Assert.True(type.HasFullyQualifiedMetadataName(type.MetadataName));
        Assert.False(type.HasFullyQualifiedMetadataName(name));
        Assert.False(type.HasFullyQualifiedMetadataName($"X{type.MetadataName[1..]}"));
    }

    [Fact]
    public void HasFullyQualifiedMetadataNameTakesExtensionBlock()
    {
        var compilation = TestCompilation.Create("public static class Extensions { extension(string value) { public int Size => value.Length; } }");
        var type = compilation.GetTypeByMetadataName("Extensions")!.GetTypeMembers().Single();

        Assert.Empty(type.Name);
        Assert.True(type.HasFullyQualifiedMetadataName($"Extensions+{type.MetadataName}"));
        Assert.False(type.HasFullyQualifiedMetadataName("Extensions+"));
    }

    [Fact]
    public void HasFullyQualifiedMetadataNameIgnoresTypeArgumentsAndAnnotations()
    {
        var compilation = TestCompilation.Create(NameSource);
        var list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!
            .Construct(compilation.GetSpecialType(SpecialType.System_String))
            .WithNullableAnnotation(NullableAnnotation.Annotated);

        Assert.True(list.HasFullyQualifiedMetadataName("System.Collections.Generic.List`1"));
        Assert.False(((ITypeSymbol?)null).HasFullyQualifiedMetadataName("System.Object"));
        Assert.False(compilation.CreateErrorTypeSymbol(null, "Missing", 0).HasFullyQualifiedMetadataName("Missing"));
    }

    [Fact]
    public void GetDeclarationNameEscapesKeyword()
    {
        var compilation = TestCompilation.Create(NameSource);

        Assert.Equal("@class", compilation.GetTypeByMetadataName("MyNs.class")!.GetDeclarationName());
        Assert.Equal("Keyworded<@event>", compilation.GetTypeByMetadataName("MyNs.Keyworded`1")!.GetDeclarationName());
    }

    [Theory]
    [InlineData("MyNs.Outer", "partial class Outer")]
    [InlineData("MyNs.Generic`2", "partial class Generic<T, U>")]
    [InlineData("MyNs.Rec", "partial record Rec")]
    [InlineData("MyNs.RecStruct", "partial record struct RecStruct")]
    [InlineData("MyNs.ReadOnly", "partial struct ReadOnly")]
    [InlineData("MyNs.IItem", "partial interface IItem")]
    [InlineData("MyNs.IVariant`3", "partial interface IVariant<in TIn, out TOut, T>")]
    [InlineData("MyNs.IIn`1", "partial interface IIn<in T>")]
    [InlineData("MyNs.class", "partial class @class")]
    public void GetPartialDeclarationWritesKindAndName(string metadataName, string expected)
    {
        var compilation = TestCompilation.Create(NameSource);

        Assert.Equal(expected, compilation.GetTypeByMetadataName(metadataName)!.GetPartialDeclaration());
    }

    [Fact]
    public void PartialDeclarationOfVariantInterfaceCompiles()
    {
        var compilation = TestCompilation.Create(NameSource);
        var declaration = compilation.GetTypeByMetadataName("MyNs.IVariant`3")!.GetPartialDeclaration();

        Assert.Empty(TestCompilation.GetProblems(TestCompilation.AddSource(compilation, $"namespace MyNs {{ {declaration} {{ }} }}")));
    }

    private const string UnionSource =
        """
        namespace MyNs
        {
            public partial union Shape(int, string) { }
            public partial union Choice<T>(T, string) { }

            [System.Runtime.CompilerServices.Union]
            public partial struct Marked : System.Runtime.CompilerServices.IUnion
            {
                public Marked(int value) { Value = value; }
                public Marked(string value) { Value = value; }
                public object? Value { get; }
            }
        }
        """;

    [Theory]
    [InlineData("MyNs.Shape", "partial union Shape")]
    [InlineData("MyNs.Choice`1", "partial union Choice<T>")]
    [InlineData("MyNs.Marked", "partial struct Marked")]
    public void PartialDeclarationOfUnionCompiles(string metadataName, string expected)
    {
        var compilation = TestCompilation.Create(UnionSource);
        var declaration = compilation.GetTypeByMetadataName(metadataName)!.GetPartialDeclaration();

        Assert.Equal(expected, declaration);
        Assert.Empty(TestCompilation.GetProblems(TestCompilation.AddSource(compilation, $"namespace MyNs {{ {declaration} {{ }} }}")));
    }

    [Fact]
    public void InheritsFromNestedTypeByName()
    {
        var compilation = TestCompilation.Create(NameSource);

        Assert.True(compilation.GetTypeByMetadataName("MyNs.DerivedFromInner")!.InheritsFrom("MyNs.Outer.Inner"));
    }

    [Fact]
    public void InheritsFromGenericTypeByDisplayString()
    {
        var derived = TestCompilation.Create(NameSource).GetTypeByMetadataName("MyNs.DerivedFromGeneric")!;

        Assert.True(derived.InheritsFrom("MyNs.BaseWithGeneric<int>"));
        Assert.False(derived.InheritsFrom("MyNs.BaseWithGeneric"));
        Assert.True(derived.InheritsFrom("object"));
    }

    [Theory]
    [InlineData("MyNs.DerivedFromKeyword", "MyNs.class", true)]
    [InlineData("MyNs.DerivedFromInnerKeyword", "MyNs.Outer.struct", true)]
    [InlineData("MyNs.DerivedFromNullable", "MyNs.BaseWithGeneric<string?>", true)]
    [InlineData("MyNs.DerivedFromNullable", "MyNs.BaseWithGeneric<string>", true)]
    [InlineData("MyNs.DerivedFromGeneric", "MyNs.BaseWithGeneric<string>", false)]
    [InlineData("MyNs.DerivedFromInner", "MyNs.Outer.Other", false)]
    [InlineData("MyNs.DerivedFromInner", "MyNs.Outer/Inner", false)]
    [InlineData("DerivedFromRoot", "Root", true)]
    [InlineData("DerivedFromRoot", "Boot", false)]
    [InlineData("MyNs.DerivedFromInner", "string", false)]
    public void InheritsFromComparesNames(string metadataName, string name, bool expected)
    {
        Assert.Equal(expected, TestCompilation.Create(NameSource).GetTypeByMetadataName(metadataName)!.InheritsFrom(name));
    }

    [Fact]
    public void InheritsFromOfNullableReferenceTakesName()
    {
        var compilation = TestCompilation.Create(NameSource);
        var root = compilation.GetTypeByMetadataName("Root")!.WithNullableAnnotation(NullableAnnotation.Annotated);
        var inner = compilation.GetTypeByMetadataName("MyNs.DerivedFromInner")!.WithNullableAnnotation(NullableAnnotation.Annotated);

        Assert.True(root.InheritsFrom("Root"));
        Assert.True(inner.InheritsFrom("MyNs.DerivedFromInner"));
        Assert.True(inner.InheritsFrom("MyNs.Outer.Inner"));
    }

    [Fact]
    public void InheritsFromOfArrayTakesBaseOnly()
    {
        var compilation = TestCompilation.Create(NameSource);
        var array = compilation.CreateArrayTypeSymbol(compilation.GetTypeByMetadataName("MyNs.Outer")!);

        Assert.True(array.InheritsFrom("System.Array"));
        Assert.False(array.InheritsFrom("MyNs.Outer"));
    }

    [Theory]
    [InlineData("MyNs.DerivedFromInner", "global::MyNs.Outer.Inner", true)]
    [InlineData("MyNs.DerivedFromGeneric", "global::MyNs.BaseWithGeneric<int>", true)]
    [InlineData("DerivedFromRoot", "global::Root", true)]
    [InlineData("MyNs.DerivedFromInner", "global::Inner", false)]
    public void InheritsFromNameWithGlobalPrefix(string metadataName, string name, bool expected)
    {
        Assert.Equal(expected, TestCompilation.Create(NameSource).GetTypeByMetadataName(metadataName)!.InheritsFrom(name));
    }

    [Theory]
    [InlineData("MyNs.DerivedFromInner", "MyNs.Outer+Inner", true)]
    [InlineData("MyNs.DerivedFromInner", "global::MyNs.Outer+Inner", true)]
    [InlineData("MyNs.DerivedFromGeneric", "MyNs.BaseWithGeneric`1", true)]
    [InlineData("MyNs.DerivedFromGeneric", "MyNs.BaseWithGeneric`2", false)]
    [InlineData("DerivedFromGenericRoot", "GenericRoot`1", true)]
    [InlineData("DerivedFromGenericRoot", "GenericRoot", false)]
    [InlineData("DerivedFromGenericRoot", "GenericRoot1", false)]
    [InlineData("DerivedFromRoot", "Root`", false)]
    [InlineData("DerivedFromRoot", "Root`0", false)]
    [InlineData("MyNs.DerivedFromInner", "MyNs.Outer+Inner`0", false)]
    [InlineData("MyNs.DerivedFromContained", "MyNs.Container`1+Inner", true)]
    [InlineData("MyNs.DerivedFromContained", "MyNs.Container`2+Inner", false)]
    [InlineData("MyNs.DerivedFromContained", "MyNs.Container+Inner", false)]
    [InlineData("MyNs.DerivedFromContained", "MyNs.Container.Inner", false)]
    [InlineData("MyNs.DerivedFromContained", "+Inner", false)]
    public void InheritsFromMetadataName(string metadataName, string name, bool expected)
    {
        Assert.Equal(expected, TestCompilation.Create(NameSource).GetTypeByMetadataName(metadataName)!.InheritsFrom(name));
    }

    [Fact]
    public void InheritsFromFileLocalTypeByName()
    {
        var compilation = TestCompilation.Create("namespace MyNs { file class Local { } } file class Derived : MyNs.Local { }");

        Assert.True(compilation.Assembly.GlobalNamespace.GetTypeMembers("Derived").Single().InheritsFrom("MyNs.Local"));
    }

    [Fact]
    public void InterfaceOfOtherNamespaceIsNotTaken()
    {
        var compilation = TestCompilation.Create(NameSource);

        Assert.False(compilation.GetTypeByMetadataName("OtherNs.OtherItem")!.IsImplementsInterfaceByName("MyNs.IItem"));
        Assert.True(compilation.GetTypeByMetadataName("MyNs.Item")!.IsImplementsInterfaceByName("MyNs.IItem"));
        Assert.True(compilation.GetTypeByMetadataName("OtherNs.OtherItem")!.IsImplementsInterfaceByName("IItem"));
    }

    [Fact]
    public void GenericInterfaceIsTakenByEachForm()
    {
        var item = TestCompilation.Create(NameSource).GetTypeByMetadataName("MyNs.Item")!;

        Assert.True(item.IsImplementsInterfaceByName("System.IComparable`1"));
        Assert.True(item.IsImplementsInterfaceByName("System.IComparable<T>"));
        Assert.True(item.IsImplementsInterfaceByName("IComparable`1"));
        Assert.False(item.IsImplementsInterfaceByName("System.Collections.IComparable`1"));
        Assert.False(item.IsImplementsInterfaceByName("System.IComparable`2"));
        Assert.False(item.IsImplementsInterfaceByName("XIComparable`1"));
        Assert.False(item.IsImplementsInterfaceByName("IComparable`2"));
        Assert.False(item.IsImplementsInterfaceByName("IComparable"));
    }

    [Theory]
    [InlineData("MyNs.Item", "global::MyNs.IItem", true)]
    [InlineData("MyNs.Item", "global::System.IComparable`1", true)]
    [InlineData("MyNs.Item", "global::System.IComparable<T>", true)]
    [InlineData("DerivedFromRoot", "global::IRoot", true)]
    [InlineData("MyNs.Item", "global::IItem", false)]
    [InlineData("MyNs.Item", "global::System.IEquatable<T>", false)]
    [InlineData("MyNs.InnerItem", "global::MyNs.Outer.IInner", true)]
    [InlineData("MyNs.InnerItem", "global::MyNs.Outer+IInner", true)]
    [InlineData("MyNs.InnerItem", "global::IInner", false)]
    [InlineData("MyNs.DerivedFromContained", "MyNs.Container`1+IInner", true)]
    [InlineData("MyNs.DerivedFromContained", "MyNs.Container<T>.IInner", true)]
    [InlineData("MyNs.DerivedFromContained", "MyNs.Container+IInner", false)]
    public void InterfaceIsTakenByNameWithGlobalPrefix(string metadataName, string name, bool expected)
    {
        Assert.Equal(expected, TestCompilation.Create(NameSource).GetTypeByMetadataName(metadataName)!.IsImplementsInterfaceByName(name));
    }

    // ------------------------------------------------------------------
    // CanBeNamedWithin
    // ------------------------------------------------------------------

    private const string NamingSource =
        """
        using System.Collections.Generic;

        public partial class Outer<T>
        {
            private class Hidden { public class Inner { } internal class Closed { protected internal class Deep { } } }
            protected class Inherited { }
            internal class Shared { }
            protected internal class Guarded { }
            private protected class Restricted { }

            private Shared FieldOfInternal;
            private Guarded FieldOfProtectedInternal;
            private Restricted FieldOfPrivateProtected;
            private Hidden.Closed.Deep FieldOfPrivateChain;
            private Hidden FieldOfPrivate;
            private Hidden.Inner FieldOfPrivateInner;
            private Inherited FieldOfProtected;
            private List<Hidden> FieldOfPrivateArgument;
            private Dictionary<int, List<Hidden[]>> FieldOfPrivateDeepArgument;
            private Hidden[] FieldOfPrivateElement;
            private (int, Hidden) FieldOfPrivateTuple;
            private Outer<Hidden>.Shared FieldOfPrivateContainerArgument;
            private dynamic FieldOfDynamic;
            private T[] FieldOfTypeParameter;
        }

        file class Local { public class Inner { } }

        file class LocalHolder
        {
            private Local FieldOfFile;
            private Local.Inner FieldOfFileInner;
            private List<Local> FieldOfFileArgument;
            private Local[] FieldOfFileElement;
        }
        """;

    [Theory]
    [InlineData("FieldOfInternal", true, true)]
    [InlineData("FieldOfPrivate", false, true)]
    [InlineData("FieldOfPrivateInner", false, true)]
    [InlineData("FieldOfPrivateChain", false, true)]
    [InlineData("FieldOfProtectedInternal", true, true)]
    [InlineData("FieldOfPrivateProtected", false, true)]
    [InlineData("FieldOfProtected", false, true)]
    [InlineData("FieldOfPrivateArgument", false, true)]
    [InlineData("FieldOfPrivateDeepArgument", false, true)]
    [InlineData("FieldOfPrivateElement", false, true)]
    [InlineData("FieldOfPrivateTuple", false, true)]
    [InlineData("FieldOfPrivateContainerArgument", false, true)]
    [InlineData("FieldOfDynamic", true, true)]
    [InlineData("FieldOfTypeParameter", true, true)]
    [InlineData("FieldOfFile", false, false)]
    [InlineData("FieldOfFileInner", false, false)]
    [InlineData("FieldOfFileArgument", false, false)]
    [InlineData("FieldOfFileElement", false, false)]
    public void CanBeNamedWithinMatchesCompiler(string name, bool withinAssembly, bool withinType)
    {
        var compilation = TestCompilation.Create(NamingSource);
        var outer = compilation.GetTypeByMetadataName("Outer`1")!;
        var type = compilation.GetSymbolsWithName(name, SymbolFilter.Member, TestContext.Current.CancellationToken).OfType<IFieldSymbol>().Single().Type;

        Assert.Equal(withinAssembly, type.CanBeNamedWithin(compilation.Assembly, compilation));
        Assert.Equal(withinAssembly, CanBeCompiled(compilation, type, "class Generated<T>"));
        Assert.Equal(withinType, type.CanBeNamedWithin(outer, compilation));
        Assert.Equal(withinType, CanBeCompiled(compilation, type, "partial class Outer<T>"));
    }

    private static bool CanBeCompiled(Compilation compilation, ITypeSymbol type, string container)
    {
        var generated = TestCompilation.AddSource(compilation, $"{container} {{ private {type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)} generated; }}", "Generated.cs");
        return !generated.GetDiagnostics().Any(static x => (x.Severity == DiagnosticSeverity.Error) && (x.Location.SourceTree?.FilePath == "Generated.cs"));
    }

    [Theory]
    [InlineData("Shown", false, true)]
    [InlineData("Shared", false, false)]
    [InlineData("Local", false, false)]
    [InlineData("Shown", true, true)]
    [InlineData("Shared", true, true)]
    [InlineData("Local", true, false)]
    [InlineData("Guarded", false, false)]
    [InlineData("Guarded", true, true)]
    public void CanBeNamedWithinTellsTypeOfReferencedAssembly(string name, bool visible, bool expected)
    {
        var reference = CreateReference(
            "Library",
            (visible ? "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"TestAssembly\")]\n" : string.Empty) +
            "public class Shown { protected internal class Guarded { } } internal class Shared { } file class Local { }");
        var compilation = TestCompilation.Create("class Own { }").AddReferences(reference);
        var type = ((IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(reference)!).GlobalNamespace
            .GetTypeMembersRecursive(x => x.MetadataName.EndsWith(name, StringComparison.Ordinal))
            .Single();

        Assert.Equal(expected, type.CanBeNamedWithin(compilation.Assembly, compilation));
    }

    [Fact]
    public void CanBeNamedWithinIsFalseForTypeWithoutName()
    {
        var compilation = TestCompilation.Create("class Own { }");
        var intType = compilation.GetSpecialType(SpecialType.System_Int32);
        var list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!;
        ITypeSymbol[] types =
        [
            compilation.CreateAnonymousTypeSymbol([intType], ["Value"]),
            compilation.CreateErrorTypeSymbol(null, string.Empty, 0),
            compilation.CreatePointerTypeSymbol(intType),
            compilation.CreateFunctionPointerTypeSymbol(intType, RefKind.None, [], []),
            list.Construct(compilation.CreateErrorTypeSymbol(null, string.Empty, 0)),
            compilation.CreateArrayTypeSymbol(compilation.CreateAnonymousTypeSymbol([intType], ["Value"]))
        ];

        Assert.DoesNotContain(types, x => x.CanBeNamedWithin(compilation.Assembly, compilation));
        Assert.True(list.ConstructUnboundGenericType().CanBeNamedWithin(compilation.Assembly, compilation));
    }

    [Theory]
    [InlineData("Missing", true)]
    [InlineData("Missing.Inner", true)]
    [InlineData("Missing[]", true)]
    [InlineData("Missing?", true)]
    [InlineData("Missing<Shown>", true)]
    [InlineData("Missing<T>", true)]
    [InlineData("(int, Missing)", true)]
    [InlineData("Dictionary<int, List<Missing>>", true)]
    [InlineData("Shown.Added", true)]
    [InlineData("System.Text.Added.Missing", true)]
    [InlineData("Library.Missing", true)]
    [InlineData("Library.Added.Missing", true)]
    [InlineData("List<Library.Missing[]>", true)]
    [InlineData("Library.Missing<Shown>", true)]
    [InlineData("Dictionary<Missing, Hidden>", false)]
    [InlineData("Missing<Hidden>", false)]
    [InlineData("Missing<List<Hidden[]>>", false)]
    [InlineData("Missing<Hidden>.Inner", false)]
    [InlineData("Hidden.Added", false)]
    [InlineData("Missing<Hidden.Added>", false)]
    [InlineData("Library.Missing<Hidden>", false)]
    public void CanBeNamedWithinMatchesCompilerForTypeOfOtherGenerator(string name, bool expected)
    {
        var compilation = TestCompilation.Create(
            $$"""
            using System.Collections.Generic;

            public partial class Shown { }

            public partial class Outer<T>
            {
                private partial class Hidden { }

                private {{name}} Field;
            }
            """).AddReferences(CreateReference("Library", "namespace Library { public class Other { } }"));
        var type = compilation.GetSymbolsWithName("Field", SymbolFilter.Member, TestContext.Current.CancellationToken).OfType<IFieldSymbol>().Single().Type;
        var added = TestCompilation.AddSource(
            compilation,
            """
            public class Missing { public class Inner { } }

            public class Missing<T> { public class Inner { } }

            public partial class Shown { public class Added { } }

            public partial class Outer<T> { private partial class Hidden { public class Added { } } }

            namespace System.Text.Added { public class Missing { } }

            namespace Library { public class Missing { } public class Missing<T> { } }

            namespace Library.Added { public class Missing { } }
            """,
            "Added.cs");

        Assert.Equal(expected, type.CanBeNamedWithin(compilation.Assembly, compilation));
        Assert.Equal(expected, CanBeCompiled(added, type, "class Generated<T>"));
        Assert.True(type.CanBeNamedWithin(compilation.GetTypeByMetadataName("Outer`1")!, compilation));
        Assert.True(CanBeCompiled(added, type, "partial class Outer<T>"));
    }

    [Theory]
    [InlineData("Missing<>", true)]
    [InlineData("Missing<,>", true)]
    [InlineData("Missing<>.Inner", true)]
    [InlineData("Missing<int>", true)]
    [InlineData("Shown<>", true)]
    [InlineData("Shown<>.Added<>", true)]
    [InlineData("Hidden<>", false)]
    [InlineData("Hidden<>.Added<>", false)]
    [InlineData("Missing<Hidden<int>>", false)]
    public void CanBeNamedWithinMatchesCompilerForOpenTypeOfOtherGenerator(string name, bool expected)
    {
        var compilation = TestCompilation.Create(
            $$"""
            public class MarkAttribute(System.Type type) : System.Attribute { public System.Type Type => type; }

            public partial class Shown<T> { }

            public partial class Outer
            {
                private partial class Hidden<T> { }

                [Mark(typeof({{name}}))]
                private int Field;
            }
            """);
        var field = compilation.GetTypeByMetadataName("Outer")!.GetMembers("Field").Single();
        var type = (ITypeSymbol)field.GetAttributes()[0].ConstructorArguments[0].Value!;

        Assert.Equal(expected, type.CanBeNamedWithin(compilation.Assembly, compilation));
        Assert.Equal(expected, !TestCompilation.GetProblems(TestCompilation.AddSource(
            compilation,
            $$"""
            public class Missing<T> { public class Inner { } }

            public class Missing<T1, T2> { }

            public partial class Shown<T> { public class Added<TOther> { } }

            public partial class Outer { private partial class Hidden<T> { public class Added<TOther> { } } }

            public static class Generated { public static System.Type Type => {{type.ToTypeOfExpression()}}; }
            """)).Any(static x => x.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData("Direct", false)]
    [InlineData("Element", false)]
    [InlineData("Argument", false)]
    [InlineData("Nested", false)]
    [InlineData("Shown", true)]
    public void CanBeNamedWithinIsFalseForTypeOfAssemblyNotReferenced(string name, bool expected)
    {
        var library = CreateReference("Library", "public class Lost { public class Inner { } }");
        var holder = CreateReference(
            "Holder",
            "public class Holder { public Lost Direct; public Lost[] Element; public System.Collections.Generic.List<Lost> Argument; public Lost.Inner Nested; public Holder Shown; }",
            library);
        var compilation = TestCompilation.Create("class Own { }").AddReferences(holder);
        var type = compilation.GetTypeByMetadataName("Holder")!.GetMembers(name).OfType<IFieldSymbol>().Single().Type;

        Assert.Equal(expected, type.CanBeNamedWithin(compilation.Assembly, compilation));
        Assert.Equal(expected, CanBeCompiled(compilation, type, "class Generated<T>"));
    }

    [Theory]
    [InlineData("Shown1", true)]
    [InlineData("_Shown", true)]
    [InlineData("Größe", true)]
    [InlineData("Shown-1", false)]
    [InlineData("1Shown", false)]
    public void CanBeNamedWithinTellsNameThatCSharpCanWrite(string name, bool expected)
    {
        var compilation = TestCompilation.Create("class Own { }").AddReferences(CreateReferenceOfType(name));
        var type = compilation.GetTypeByMetadataName(name)!;

        Assert.Equal(expected, type.CanBeNamedWithin(compilation.Assembly, compilation));
        Assert.Equal(expected, CanBeCompiled(compilation, type, "class Generated<T>"));
    }

    [Fact]
    public void CanBeNamedWithinDoesNotAskNameOfUnboundArgument()
    {
        var compilation = TestCompilation.Create("class Own { }").AddReferences(CreateReferenceOfType("Shown", "T-1"));
        var type = compilation.GetTypeByMetadataName("Shown")!;

        Assert.True(type.ConstructUnboundGenericType().CanBeNamedWithin(compilation.Assembly, compilation));
    }

    private static PortableExecutableReference CreateReferenceOfType(string name, params string[] typeParameters)
    {
        using var stream = new MemoryStream();
        var library = new PersistedAssemblyBuilder(new AssemblyName("Library"), typeof(object).Assembly);
        var type = library.DefineDynamicModule("Library").DefineType(name, TypeAttributes.Public);
        if (typeParameters.Length > 0)
        {
            type.DefineGenericParameters(typeParameters);
        }

        type.CreateType();
        library.Save(stream);
        return MetadataReference.CreateFromImage(stream.ToArray());
    }

    private static PortableExecutableReference CreateReference(string name, string source, params MetadataReference[] references)
    {
        using var stream = new MemoryStream();
        Assert.True(TestCompilation.Create(source).AddReferences(references).WithAssemblyName(name).Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success);
        return MetadataReference.CreateFromImage(stream.ToArray());
    }

    // ------------------------------------------------------------------
    // CanBeNull / ToTypeOfName
    // ------------------------------------------------------------------

    private const string ConstraintSource =
        """
        using System.Collections.Generic;

        public class Constraints<TAny, TStruct, TClass, TUnmanaged, TNotNull>
            where TStruct : struct
            where TClass : class
            where TUnmanaged : unmanaged
            where TNotNull : notnull
        {
            public (int, int) Tuple { get; set; }
            public KeyValuePair<int, int> Pair { get; set; }
        }
        """;

    [Fact]
    public void CanBeNullByType()
    {
        var compilation = TestCompilation.Create(ConstraintSource);
        var type = compilation.GetTypeByMetadataName("Constraints`5")!;
        var intType = compilation.GetSpecialType(SpecialType.System_Int32);

        Assert.True(compilation.GetSpecialType(SpecialType.System_String).CanBeNull());
        Assert.False(intType.CanBeNull());
        Assert.True(compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(intType).CanBeNull());
        Assert.False(type.GetMembers("Tuple").OfType<IPropertySymbol>().Single().Type.CanBeNull());
        Assert.False(type.GetMembers("Pair").OfType<IPropertySymbol>().Single().Type.CanBeNull());
        Assert.Equal([true, false, true, false, true], type.TypeParameters.Select(static x => x.CanBeNull()));
        Assert.False(compilation.CreatePointerTypeSymbol(intType).CanBeNull());
        Assert.False(compilation.CreateFunctionPointerTypeSymbol(intType, RefKind.None, [], []).CanBeNull());
        Assert.True(compilation.DynamicType.CanBeNull());
        Assert.True(compilation.CreateArrayTypeSymbol(intType).CanBeNull());
    }

    [Fact]
    public void ToTypeOfNameCompiles()
    {
        var compilation = TestCompilation.Create("public static class Holder { }");
        var stringType = compilation.GetSpecialType(SpecialType.System_String);
        var list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!;
        var types = new[]
        {
            compilation.DynamicType,
            stringType.WithNullableAnnotation(NullableAnnotation.Annotated),
            list.Construct(stringType.WithNullableAnnotation(NullableAnnotation.Annotated)),
            list.Construct(compilation.DynamicType),
            compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(compilation.GetSpecialType(SpecialType.System_Int32)),
            compilation.GetSpecialType(SpecialType.System_Nullable_T).ConstructUnboundGenericType(),
            list.ConstructUnboundGenericType()
        };

        Assert.Equal("object", types[0].ToTypeOfName());
        Assert.Equal("string", types[1].ToTypeOfName());

        var source = $"public static class TypeOf {{ public static System.Type[] Get() => [{String.Join(", ", types.Select(static x => $"typeof({x.ToTypeOfName()})"))}]; }}";
        var assembly = TestCompilation.Load(TestCompilation.Create(source));
        Assert.Equal(
            [typeof(object), typeof(string), typeof(List<string>), typeof(List<object>), typeof(int?), typeof(Nullable<>), typeof(List<>)],
            (Type[])assembly.GetType("TypeOf")!.GetMethod("Get")!.Invoke(null, null)!);
    }

    // ------------------------------------------------------------------
    // ToTypeOfExpression
    // ------------------------------------------------------------------

    [Fact]
    public void ToTypeOfExpressionOfKnownTypeIsPlain()
    {
        var compilation = TestCompilation.Create("public static class Holder { }");
        var nullable = compilation.GetSpecialType(SpecialType.System_Nullable_T);

        Assert.Equal("typeof(string)", compilation.GetSpecialType(SpecialType.System_String).WithNullableAnnotation(NullableAnnotation.Annotated).ToTypeOfExpression());
        Assert.Equal("typeof(int?)", nullable.Construct(compilation.GetSpecialType(SpecialType.System_Int32)).ToTypeOfExpression());
        Assert.Equal("typeof(global::System.Nullable<>)", nullable.ConstructUnboundGenericType().ToTypeOfExpression());
        Assert.Equal("typeof(T?)", nullable.Construct(nullable.TypeParameters[0]).ToTypeOfExpression());
        Assert.Equal("typeof()", compilation.CreateErrorTypeSymbol(null, string.Empty, 0).ToTypeOfExpression());
    }

    [Theory]
    [InlineData("Made", "typeof(Made)")]
    [InlineData("Made[]", "typeof(Made[])")]
    [InlineData("Made?", "typeof(Made?[]).GetElementType()!")]
    [InlineData("Made?[]", "typeof(Made?[])")]
    [InlineData("System.Collections.Generic.List<Made?>", "typeof(global::System.Collections.Generic.List<Made?>)")]
    [InlineData("System.Collections.Generic.List<Made>?", "typeof(global::System.Collections.Generic.List<Made>)")]
    [InlineData("Made<int>?", "typeof(Made<int>?[]).GetElementType()!")]
    public void ToTypeOfExpressionCompilesForTypeOfOtherGenerator(string type, string expected)
    {
        var before = TestCompilation.Create($"public class Holder {{ public {type} Value; }}");
        var expression = before.GetTypeByMetadataName("Holder")!.GetMembers("Value").OfType<IFieldSymbol>().Single().Type.ToTypeOfExpression();
        Assert.Equal(expected, expression);

        foreach (var made in (string[])["public class Made { } public class Made<T> { }", "public struct Made { } public struct Made<T> { }"])
        {
            var after = TestCompilation.Create($"public class Holder {{ public {type} Value; public static System.Type Get() => {expression}; }} {made}");
            var holder = TestCompilation.Load(after).GetType("Holder")!;
            Assert.Equal(holder.GetField("Value")!.FieldType, holder.GetMethod("Get")!.Invoke(null, null));
        }
    }

    // ------------------------------------------------------------------
    // ContainsType
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("Found")]
    [InlineData("Found[]")]
    [InlineData("Found[,][]")]
    [InlineData("Found*")]
    [InlineData("Found*[]")]
    [InlineData("Found**")]
    [InlineData("Found?")]
    [InlineData("List<Found>")]
    [InlineData("List<List<Found[]>>")]
    [InlineData("(int, Found)")]
    [InlineData("Outer<Found>.Inner")]
    [InlineData("Outer<Found>.Inner[]")]
    [InlineData("Outer<Found[]>.Inner")]
    [InlineData("delegate*<Found, void>")]
    [InlineData("delegate*<int, Found, void>")]
    [InlineData("delegate*<Found[], void>")]
    [InlineData("delegate*<int, Found>")]
    [InlineData("delegate*<Found[]>")]
    [InlineData("Found.Nested")]
    public void ContainsTypeFindsPart(string type)
    {
        Assert.True(GetFieldType(type).ContainsType(static x => x.Name == "Found"));
        Assert.False(GetFieldType(type).ContainsType(static x => x.Name == "Other"));
    }

    [Theory]
    [InlineData("int")]
    [InlineData("List<int[]>")]
    [InlineData("Outer<int>.Inner")]
    [InlineData("int*")]
    [InlineData("delegate*<int, void>")]
    [InlineData("dynamic")]
    public void ContainsTypeDoesNotFindOther(string type)
    {
        Assert.False(GetFieldType(type).ContainsType(static x => x.Name == "Found"));
    }

    [Theory]
    [InlineData("List<>", false)]
    [InlineData("Dictionary<,>.Enumerator", false)]
    [InlineData("List<int>", false)]
    [InlineData("List<Missing>", true)]
    [InlineData("Missing<>", true)]
    public void ContainsTypeDoesNotLookInOpenArguments(string type, bool expected)
    {
        var holder = TestCompilation.Create($"using System.Collections.Generic; public class MarkAttribute(System.Type type) : System.Attribute; [Mark(typeof({type}))] public class Holder;").GetTypeByMetadataName("Holder")!;
        var argument = (ITypeSymbol)holder.GetAttributes()[0].ConstructorArguments[0].Value!;

        Assert.Equal(expected, argument.ContainsType(static x => x.TypeKind == TypeKind.Error));
    }

    [Fact]
    public void ContainsTypeDoesNotLookInConstraints()
    {
        var type = TestCompilation.Create("public class Found { } public class Holder<T> where T : Found { public T Value; }").GetTypeByMetadataName("Holder`1")!;

        Assert.False(type.GetMembers("Value").OfType<IFieldSymbol>().Single().Type.ContainsType(static x => x.Name == "Found"));
    }

    private static ITypeSymbol GetFieldType(string type) =>
        TestCompilation.Create($$"""
            using System.Collections.Generic;
            public struct Found { public struct Nested { } }
            public class Outer<T> { public struct Inner { } }
            public unsafe struct Holder { public {{type}} Value; }
            """).GetTypeByMetadataName("Holder")!.GetMembers("Value").OfType<IFieldSymbol>().Single().Type;

    // ------------------------------------------------------------------
    // GetInstanceProperties / HasRequiredMembers
    // ------------------------------------------------------------------

    private const string InstancePropertySource =
        """
        public class Root
        {
            public int A { get; set; }
            public int Hidden { get; set; }
            public virtual int Virtual { get; set; }
            public int Field { get; set; }
            public int Method { get; set; }
            public int ByPrivate { get; set; }
            public int ByInternal { get; set; }
            public int ByProtectedInternal { get; set; }
            public int ByProtected { get; set; }
            public int ByPrivateProtected { get; set; }
            private int Private { get; set; }
            protected int Protected { get; set; }
            public static int Static { get; set; }
            public int this[int index] => index;
        }

        public class Middle : Root
        {
            public int B { get; set; }
            public new string Hidden { get; set; } = "";
            public override int Virtual { get; set; }
            public new int Field;
            public new void Method() { }
            private new int ByPrivate { get; set; }
            internal new int ByInternal { get; set; }
            protected internal new int ByProtectedInternal { get; set; }
            protected new int ByProtected { get; set; }
            private protected new int ByPrivateProtected { get; set; }
        }

        public class Leaf : Middle
        {
            public int C { get; set; }
            public new int B { get; set; }
            public new static int A { get; set; }
        }

        public struct Value { public int X { get; set; } public int Y { get; } }

        public class Explicit : IBase, ISide { int IBase.P => 1; int ISide.S => 2; public int S { get; set; } public int @class { get; set; } }

        public interface IExplicit : IBase { int IBase.P => 1; int E { get; } }

        public interface IBase { int P { get; } }

        public interface IDerived : IBase { int Q { get; } }

        public interface ISide : IBase { int S { get; } }

        public interface IDiamond : IDerived, ISide { }

        public interface INew : IBase { new int P { get; } }

        public interface INewInOnePath : ISide, INew { }

        public interface IOther { int P { get; } int O { get; } }

        public interface IAmbiguous : IDerived, IOther { }

        public interface IAmbiguousInBase : IAmbiguous { int A { get; } }

        public interface IResolved : IDerived, IOther { new int P { get; } }

        public interface IMethod { int P(); int M { get; } }

        public interface IAmbiguousWithMethod : IBase, IMethod { }

        public interface IPrivate { private int P => 1; int V { get; } }

        public interface INotAmbiguousWithPrivate : IBase, IPrivate { }

        public interface IGeneric<T> { T G { get; } }

        public interface IAmbiguousInGeneric : IGeneric<int>, IGeneric<string> { int A { get; } }

        public interface IPair : ISide, IGeneric<int> { int R { get; } }

        public interface IMany : IDerived, IPair, IBase { int T { get; } }

        public interface ICycle : ICycleOther { int X { get; } }

        public interface ICycleOther : ICycle { int Y { get; } }

        public interface ICycleOfGeneric<T> : ICycleOfGeneric<ICycleOfGeneric<T>> { int Z { get; } }
        """;

    [Theory]
    [InlineData("Root", "A Hidden Virtual Field Method ByPrivate ByInternal ByProtectedInternal ByProtected ByPrivateProtected Private Protected")]
    [InlineData("Middle", "Root.A Root.ByPrivate Root.ByProtected Root.ByPrivateProtected Root.Private Root.Protected B Hidden Virtual ByPrivate ByInternal ByProtectedInternal ByProtected ByPrivateProtected")]
    [InlineData("Leaf", "Root.ByPrivate Root.ByProtected Root.ByPrivateProtected Root.Private Root.Protected Middle.Hidden Middle.Virtual Middle.ByPrivate Middle.ByInternal Middle.ByProtectedInternal Middle.ByProtected Middle.ByPrivateProtected C B")]
    [InlineData("Value", "X Y")]
    [InlineData("Explicit", "S class")]
    [InlineData("IExplicit", "IBase.P E")]
    [InlineData("IBase", "P")]
    [InlineData("IDerived", "IBase.P Q")]
    [InlineData("IDiamond", "IBase.P IDerived.Q ISide.S")]
    [InlineData("INewInOnePath", "ISide.S INew.P")]
    [InlineData("IAmbiguous", "IDerived.Q IOther.O")]
    [InlineData("IAmbiguousInBase", "IDerived.Q IOther.O A")]
    [InlineData("IResolved", "IDerived.Q IOther.O P")]
    [InlineData("IAmbiguousWithMethod", "IMethod.M")]
    [InlineData("INotAmbiguousWithPrivate", "IBase.P IPrivate.V")]
    [InlineData("IAmbiguousInGeneric", "A")]
    [InlineData("IPair", "IBase.P ISide.S IGeneric.G R")]
    [InlineData("IMany", "IBase.P IDerived.Q ISide.S IGeneric.G IPair.R T")]
    [InlineData("ICycle", "X")]
    [InlineData("ICycleOfGeneric`1", "Z")]
    public void InstancePropertiesOfBaseComeFirst(string typeName, string expected)
    {
        var type = TestCompilation.Create(InstancePropertySource).GetTypeByMetadataName(typeName)!;

        Assert.Equal(expected, GetNames(type, type.GetInstanceProperties()));
    }

    private static string GetNames(INamedTypeSymbol type, IEnumerable<IPropertySymbol> properties) =>
        String.Join(" ", properties.Select(x => (x.ContainingType.Name == type.Name ? string.Empty : x.ContainingType.Name + ".") + x.Name));

    [Theory]
    [InlineData("Root", "Static")]
    [InlineData("Middle", "Root.Static")]
    [InlineData("Leaf", "Root.Static A")]
    [InlineData("Value", "")]
    public void StaticPropertiesCanBeIncluded(string typeName, string expected)
    {
        var type = TestCompilation.Create(InstancePropertySource).GetTypeByMetadataName(typeName)!;

        var properties = type.GetInstanceProperties(includeStatic: true);

        Assert.Equal(expected, GetNames(type, properties.Where(static x => x.IsStatic)));
        Assert.Equal(type.GetInstanceProperties(), properties.Where(static x => !x.IsStatic), SymbolEqualityComparer.Default);
    }

    [Theory]
    [InlineData("public class Target { public int A { get; set; } public int B; }", false)]
    [InlineData("public class Target { public required int A { get; set; } }", true)]
    [InlineData("public class Target { public required int B; }", true)]
    [InlineData("public struct Target { public required int B; }", true)]
    [InlineData("public class Base { public required int A { get; set; } } public class Target : Base { }", true)]
    [InlineData("public class Base { public required int A { get; set; } } public class Middle : Base { } public class Target : Middle { public int B { get; set; } }", true)]
    [InlineData("public class Nested { public required int A { get; set; } } public class Target { public Nested N; }", false)]
    public void HasRequiredMembersLooksInBases(string source, bool expected)
    {
        Assert.Equal(expected, TestCompilation.Create(source).GetTypeByMetadataName("Target")!.HasRequiredMembers());
    }

    // ------------------------------------------------------------------
    // Attribute / Obsolete
    // ------------------------------------------------------------------

    private const string MarkedSource =
        """
        using System;

        public class Marked
        {
            [Obsolete] public int Warn { get; set; }
            [Obsolete("x", true)] public int Error { get; set; }
            [Obsolete("x", false)] public int NotError { get; set; }
            [CLSCompliant(false)] public int Plain { get; set; }
        }
        """;

    private static IPropertySymbol GetMarked(string name) =>
        TestCompilation.Create(MarkedSource).GetTypeByMetadataName("Marked")!.GetMembers(name).OfType<IPropertySymbol>().Single();

    [Fact]
    public void IsObsoleteTellsWarningFromError()
    {
        Assert.True(GetMarked("Warn").IsObsolete(out var warnIsError));
        Assert.False(warnIsError);
        Assert.True(GetMarked("Error").IsObsolete(out var errorIsError));
        Assert.True(errorIsError);
        Assert.True(GetMarked("NotError").IsObsolete(out var notErrorIsError));
        Assert.False(notErrorIsError);
        Assert.False(GetMarked("Plain").IsObsolete());
    }

    [Theory]
    [InlineData("[E] public virtual int A { get; set; }", "public override int A { get; set; }", "_ = x.A", "CS0619")]
    [InlineData("[E] public virtual int A { get; set; }", "public override int A { get; set; }", "x.A = 1", "CS0619")]
    [InlineData("[E] public virtual int A { get; set; }", "public override int A { get => 1; }", "_ = x.A", "CS0619")]
    [InlineData("[E] public virtual int A { get; set; }", "public override int A { get => 1; }", "x.A = 1", "CS0619")]
    [InlineData("[E] public virtual int A { get; set; }", "[W] public override int A { get; set; }", "_ = x.A", "CS0619")]
    [InlineData("[W] public virtual int A { get; set; }", "public override int A { get; set; }", "_ = x.A", "CS0618")]
    [InlineData("[E] public int A { get; set; }", "public new int A { get; set; }", "_ = x.A", null)]
    [InlineData("public virtual int A { [E] get; set; }", "public override int A { get; set; }", "_ = x.A", "CS0619")]
    [InlineData("public virtual int A { [E] get; set; }", "public override int A { get; set; }", "x.A = 1", null)]
    [InlineData("public virtual int A { get; [E] set; }", "public override int A { get => 1; }", "x.A = 1", "CS0619")]
    [InlineData("", "public int A { [E] get; set; }", "_ = x.A", "CS0619")]
    [InlineData("", "public int A { [E] get; set; }", "x.A = 1", null)]
    [InlineData("", "[E] public int A { get; set; }", "_ = x.A", "CS0619")]
    [InlineData("", "[E] public int A { [W] get; set; }", "_ = x.A", "CS0619")]
    [InlineData("", "[W] public int A { [E] get; set; }", "_ = x.A", "CS0619")]
    [InlineData("", "[W] public int A { get; set; }", "_ = x.A", "CS0618")]
    [InlineData("", "public int A { [W] get; set; }", "_ = x.A", "CS0618")]
    [InlineData("[E] public virtual void A() { }", "public override void A() { }", "x.A()", "CS0619")]
    [InlineData("[E] public virtual void A<T>() { }", "public override void A<T>() { }", "x.A<int>()", "CS0619")]
    [InlineData("[E] public virtual event System.Action A { add { } remove { } }", "public override event System.Action A { add { } remove { } }", "x.A += null", "CS0619")]
    [InlineData("", "[E] public int A;", "_ = x.A", "CS0619")]
    [InlineData("", "public int A;", "_ = x.A", null)]
    [InlineData("", "[E] public class A { }", "_ = typeof(Derived.A)", "CS0619")]
    [InlineData("", "public class A { }", "_ = typeof(Derived.A)", null)]
    public void IsObsoleteMatchesCompiler(string member, string overriding, string use, string? expected)
    {
        var compilation = CreateObsolete(member, string.Empty, overriding);

        var obsolete = GetUsed(compilation, use).IsObsolete(out var isError);

        var used = TestCompilation.AddSource(compilation, $"#nullable disable\npublic static class User {{ public static void Use(Derived x) {{ {use}; }} }}", "User.cs");
        var reported = used.GetDiagnostics(TestContext.Current.CancellationToken).Where(static x => x.Location.SourceTree?.FilePath == "User.cs").Select(static x => x.Id).ToList();
        Assert.Equal(expected is not null, obsolete);
        Assert.Equal(expected == "CS0619", isError);
        Assert.Equal(obsolete, reported.Count > 0);
        Assert.Equal(isError, reported.Contains("CS0619"));
    }

    [Theory]
    [InlineData("public virtual int A { get; set; }", "[E] public override int A { get; set; }", "_ = x.A", true)]
    [InlineData("public virtual int A { get; set; }", "[W] public override int A { get; set; }", "_ = x.A", false)]
    [InlineData("[W] public virtual int A { get; set; }", "[E] public override int A { get; set; }", "_ = x.A", true)]
    [InlineData("public virtual int A { get; set; }", "public override int A { [E] get; set; }", "_ = x.A", true)]
    [InlineData("public virtual void A() { }", "[E] public override void A() { }", "x.A()", true)]
    [InlineData("public virtual event System.Action A { add { } remove { } }", "[E] public override event System.Action A { add { } remove { } }", "x.A += null", true)]
    public void IsObsoleteTakesOwnAttributeOfOverridingMember(string member, string overriding, string use, bool expectedError)
    {
        Assert.True(GetUsed(CreateObsolete(member, string.Empty, overriding), use).IsObsolete(out var isError));
        Assert.Equal(expectedError, isError);
    }

    [Fact]
    public void IsObsoleteDoesNotTakeAttributeBetweenOwnAndFirstDeclaration()
    {
        var compilation = CreateObsolete("public virtual int A { get; set; }", "[E] public override int A { get; set; }", "public override int A { get; set; }");

        Assert.False(GetUsed(compilation, "_ = x.A").IsObsolete());
    }

    [Theory]
    [InlineData("[System.Obsolete(\"x\", true)] public class Outer { public class Middle { public class A { } } }", true)]
    [InlineData("public class Outer { [System.Obsolete(\"x\", true)] public class Middle { public class A { } } }", true)]
    [InlineData("public class Outer { public class Middle { public class A { } } }", false)]
    public void IsObsoleteTakesContainingTypeOfNestedType(string source, bool expected)
    {
        var compilation = TestCompilation.Create(source);

        var obsolete = compilation.GetTypeByMetadataName("Outer+Middle+A")!.IsObsolete(out var isError);

        var used = TestCompilation.AddSource(compilation, "public static class User { public static object Use() => new global::Outer.Middle.A(); }", "User.cs");
        Assert.Equal(expected, obsolete);
        Assert.Equal(expected, isError);
        Assert.Equal(expected, used.GetDiagnostics(TestContext.Current.CancellationToken).Any(static x => x.Id == "CS0619"));
    }

    private static CSharpCompilation CreateObsolete(string member, string between, string overriding) =>
        TestCompilation.Create($"public class Base {{ {member} }} public class Middle : Base {{ {between} }} public class Derived : Middle {{ {overriding} }}"
            .Replace("[E]", "[System.Obsolete(\"x\", true)]", StringComparison.Ordinal)
            .Replace("[W]", "[System.Obsolete(\"x\")]", StringComparison.Ordinal));

    private static ISymbol GetUsed(Compilation compilation, string use)
    {
        var symbol = compilation.GetTypeByMetadataName("Derived")!.GetMembers("A").Single();
        if (symbol is IPropertySymbol property)
        {
            return (use.EndsWith("= 1", StringComparison.Ordinal) ? property.GetOwnOrInheritedSetMethod() : property.GetOwnOrInheritedGetMethod())!;
        }

        return symbol;
    }

    [Fact]
    public void FindAttributeByMetadataName()
    {
        Assert.NotNull(GetMarked("Warn").FindAttribute("System.ObsoleteAttribute"));
        Assert.True(GetMarked("Plain").HasAttribute("System.CLSCompliantAttribute"));
        Assert.False(GetMarked("Plain").HasAttribute("System.ObsoleteAttribute"));
        Assert.Null(GetMarked("Plain").FindAttribute("Other.CLSCompliantAttribute"));
    }

    private const string InheritedAttributeSource =
        """
        using System;

        [AttributeUsage(AttributeTargets.All, AllowMultiple = false, Inherited = true)] public class OneAttribute(string name) : Attribute { public string Name => name; }
        [AttributeUsage(AttributeTargets.All, AllowMultiple = true)] public class ManyAttribute(string name) : Attribute { public string Name => name; }
        [AttributeUsage(AttributeTargets.All, Inherited = false)] public class OwnAttribute(string name) : Attribute { public string Name => name; }
        public class NoUsageAttribute(string name) : Attribute { public string Name => name; }
        public class DerivedManyAttribute(string name) : ManyAttribute(name);
        public class DerivedOwnAttribute(string name) : OwnAttribute(name);
        public class OptionAttribute<T>(string name) : Attribute { public string Name => name; }

        public interface IContract { [One("interface")] int FromInterface { get; set; } }

        [One("root")] [Many("root")] [Own("root")]
        public abstract class Root : IContract
        {
            [One("root")] [Many("root")] [Own("root")] [NoUsage("root")] public abstract int Abstract { get; set; }
            [One("root")] [Many("root")] [Own("root")] [NoUsage("root")] public virtual int Virtual { get; set; }
            [One("root")] [Many("root")] [NoUsage("root")] public virtual int Middle { get; set; }
            [DerivedMany("root")] [DerivedOwn("root")] public virtual int Usage { get; set; }
            [Option<int>("root")] public virtual int Generic { get; set; }
            [One("root")] public int Hidden { get; set; }
            [One("root")] public virtual int GetOnly { get; set; }
            [One("root")] [Many("root")] public virtual int Apart { get; set; }
            [One("root")] public virtual object Narrowed => "";
            [One("root")] [Many("root")] public virtual void Method([One("root")] [Many("root")] int first, [Own("root")] int second) { }
            [One("root")] [Many("root")] public virtual event EventHandler Event { add { } remove { } }
            [One("root")] public virtual int this[[One("root")] int index] => index;
            public abstract int FromInterface { get; set; }
            [One("root")] public int Field;
        }

        [Many("base")]
        public abstract class Base : Root
        {
            [One("base")] [Many("base")] public override int Middle { get; set; }
            [Option<string>("base")] public override int Generic { get; set; }
            [Many("base")] public override int Apart { get => 1; }
        }

        [Many("derived")]
        public class Derived : Base
        {
            public override int Abstract { get; set; }
            [One("derived")] [Many("derived")] [Own("derived")] [NoUsage("derived")] public override int Virtual { get; set; }
            public override int Middle { get; set; }
            [DerivedMany("derived")] public override int Usage { get; set; }
            [Option<int>("derived")] public override int Generic { get; set; }
            public new int Hidden { get; set; }
            public override int GetOnly { get => 1; }
            public override int Apart { set { } }
            public override string Narrowed => "";
            [Many("derived")] public override void Method(int first, int second) { }
            public override event EventHandler Event { add { } remove { } }
            public override int this[int index] => index;
            public override int FromInterface { get; set; }
            public new int Field;
        }
        """;

    [Theory]
    [InlineData("Abstract", "One:root,Many:root,NoUsage:root")]
    [InlineData("Virtual", "One:derived,Many:derived,Own:derived,NoUsage:derived,Many:root")]
    [InlineData("Middle", "One:base,Many:base,Many:root,NoUsage:root")]
    [InlineData("Usage", "DerivedMany:derived,DerivedOwn:root")]
    [InlineData("Generic", "Option:derived,Option:base")]
    [InlineData("Hidden", "")]
    [InlineData("GetOnly", "One:root")]
    [InlineData("Apart", "Many:base,One:root,Many:root")]
    [InlineData("Narrowed", "One:root")]
    [InlineData("Method", "Many:derived,One:root,Many:root")]
    [InlineData("Event", "One:root,Many:root")]
    [InlineData("this[]", "One:root")]
    [InlineData("FromInterface", "")]
    [InlineData("Field", "")]
    public void GetAttributesOfMemberWithInherited(string name, string expected)
    {
        var symbol = CreateCompilation(InheritedAttributeSource).GetTypeByMetadataName("Derived")!.GetMembers(name).Single();

        Assert.Equal(expected, GetAttributeNames(symbol.GetAttributes(inherit: true)));
        Assert.Equal(GetAttributeNames(symbol.GetAttributes()), GetAttributeNames(symbol.GetAttributes(inherit: false)));
    }

    [Fact]
    public void GetAttributesOfTypeAndParameterWithInherited()
    {
        var type = CreateCompilation(InheritedAttributeSource).GetTypeByMetadataName("Derived")!;
        var method = type.GetMembers("Method").OfType<IMethodSymbol>().Single();
        var indexer = type.GetMembers("this[]").OfType<IPropertySymbol>().Single();

        Assert.Equal("Many:derived,Many:base,One:root,Many:root", GetAttributeNames(type.GetAttributes(inherit: true)));
        Assert.Equal("Many:derived", GetAttributeNames(type.GetAttributes(inherit: false)));
        Assert.Equal("One:root,Many:root", GetAttributeNames(method.Parameters[0].GetAttributes(inherit: true)));
        Assert.Empty(method.Parameters[1].GetAttributes(inherit: true));
        Assert.Empty(indexer.Parameters[0].GetAttributes(inherit: true));
    }

    [Theory]
    [InlineData("Virtual", "OneAttribute", "derived", "derived")]
    [InlineData("Virtual", "OwnAttribute", "derived", "derived")]
    [InlineData("Abstract", "OwnAttribute", null, null)]
    [InlineData("Middle", "OneAttribute", null, "base")]
    [InlineData("Middle", "NoUsageAttribute", null, "root")]
    [InlineData("GetOnly", "OneAttribute", null, "root")]
    [InlineData("Hidden", "OneAttribute", null, null)]
    public void FindAttributeWithInherited(string name, string attributeName, string? own, string? inherited)
    {
        var symbol = CreateCompilation(InheritedAttributeSource).GetTypeByMetadataName("Derived")!.GetMembers(name).Single();

        Assert.Equal(own, symbol.FindAttribute(attributeName)?.ConstructorArguments[0].Value);
        Assert.Equal(own, symbol.FindAttribute(attributeName, inherit: false)?.ConstructorArguments[0].Value);
        Assert.Equal(inherited, symbol.FindAttribute(attributeName, inherit: true)?.ConstructorArguments[0].Value);
        Assert.Equal(own is not null, symbol.HasAttribute(attributeName));
        Assert.Equal(own is not null, symbol.HasAttribute(attributeName, inherit: false));
        Assert.Equal(inherited is not null, symbol.HasAttribute(attributeName, inherit: true));
    }

    private static string GetAttributeNames(IEnumerable<AttributeData> attributes) =>
        String.Join(",", attributes.Select(static x => $"{x.AttributeClass!.Name.Replace("Attribute", string.Empty, StringComparison.Ordinal)}:{x.ConstructorArguments[0].Value}"));

    // ------------------------------------------------------------------
    // GetDefaultValueExpression
    // ------------------------------------------------------------------

    private const string DefaultSource =
        """
        #nullable enable
        public enum Color { Red, Green }

        public struct Point { }

        public static class Defaults
        {
            public static void M(
                int a,
                int b = 5,
                string? c = null,
                string d = "x\n",
                Color e = Color.Green,
                Color f = (Color)5,
                Color? g = Color.Red,
                double h = 1,
                decimal i = 1.5m,
                Point j = default,
                int? k = null,
                System.Threading.CancellationToken l = default,
                float m = float.NaN,
                char n = 'q',
                byte o = 1,
                long p = -1)
            {
            }

            public static void G<T, TClass>(T x = default!, TClass? y = null) where TClass : class
            {
            }
        }
        """;

    [Fact]
    public void GetDefaultValueExpressionOfEachParameter()
    {
        var compilation = TestCompilation.Create(DefaultSource);
        var type = compilation.GetTypeByMetadataName("Defaults")!;
        var parameters = type.GetMembers("M").OfType<IMethodSymbol>().Single().Parameters;
        var generic = type.GetMembers("G").OfType<IMethodSymbol>().Single().Parameters;

        Assert.Equal(
            [
                null, "5", "null", "\"x\\n\"", "global::Color.Green", "(global::Color)(5)", "global::Color.Red", "1d", "1.5m",
                "default(global::Point)", "null", "default(global::System.Threading.CancellationToken)", "float.NaN", "'q'", "(byte)1", "-1L"
            ],
            parameters.Select(static x => x.GetDefaultValueExpression()));
        Assert.Equal(["default(T)!", "null"], generic.Select(static x => x.GetDefaultValueExpression()));
    }

    private const string NullDefaultSource =
        """
        public static class NullDefaults
        {
            public static void Aware<T, TClass, TNotNull>(
                string a = null!,
                string? b = null,
                string[] c = null!,
                T d = default!,
                T? e = default,
                TClass f = null!,
                TNotNull g = default!,
                int? h = null,
                System.Nullable<int> i = null,
                System.DateTime j = default)
                where TClass : class
                where TNotNull : notnull
            {
            }

        #nullable disable
            public static void Oblivious<T, TClass, TNotNull>(string a = null, T b = default, TClass c = null, TNotNull d = default, int? e = null)
                where TClass : class
            {
            }
        }
        """;

    [Theory]
    [InlineData("Aware", "null!, null, null!, default(T)!, default(T?), null!, default(TNotNull)!, null, null, default(global::System.DateTime)")]
    [InlineData("Oblivious", "null!, default(T)!, null!, default(TNotNull)!, null")]
    public void NullDefaultValueCompiles(string name, string expected)
    {
        var compilation = TestCompilation.Create(NullDefaultSource);
        var parameters = compilation.GetTypeByMetadataName("NullDefaults")!.GetMembers(name).OfType<IMethodSymbol>().Single().Parameters;

        Assert.Equal(expected, String.Join(", ", parameters.Select(static x => x.GetDefaultValueExpression())));

        var declarations = parameters.Select(static x => $"{x.Type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable)} {x.Name} = {x.GetDefaultValueExpression()}");
        var source = $"public static class Generated {{ public static void Method<T, TClass, TNotNull>({String.Join(", ", declarations)}) where TClass : class where TNotNull : notnull {{ }} }}";
        Assert.Empty(TestCompilation.GetProblems(TestCompilation.AddSource(compilation, source)));
    }

    [Fact]
    public void DefaultValueExpressionsCompile()
    {
        var compilation = TestCompilation.Create(DefaultSource);
        var method = compilation.GetTypeByMetadataName("Defaults")!.GetMembers("M").OfType<IMethodSymbol>().Single();
        var arguments = method.Parameters.Select(static x => x.GetDefaultValueExpression() ?? "0");
        var source = $"public static class Caller {{ public static void Call() => global::Defaults.M({String.Join(", ", arguments)}); }}";

        Assert.Empty(TestCompilation.GetProblems(TestCompilation.AddSource(compilation, source)));
    }
}
