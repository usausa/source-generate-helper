namespace SourceGenerateHelper.Tests;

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
    [InlineData("ILeaf", "ILeaf.Name, ILeaf.Replaced, IRoot.Id, IOther.Count")]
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
    public void HasFullyQualifiedMetadataNameComparesNames(string metadataName, string name, bool expected)
    {
        var compilation = TestCompilation.Create(NameSource);

        Assert.Equal(expected, compilation.GetTypeByMetadataName(metadataName).HasFullyQualifiedMetadataName(name));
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
            private class Hidden { public class Inner { } }
            protected class Inherited { }
            internal class Shared { }

            private Shared FieldOfInternal;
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
    public void CanBeNamedWithinTellsTypeOfReferencedAssembly(string name, bool visible, bool expected)
    {
        var library = TestCompilation.Create(
            (visible ? "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"TestAssembly\")]\n" : string.Empty) +
            "public class Shown { } internal class Shared { } file class Local { }");
        using var stream = new MemoryStream();
        Assert.True(library.WithAssemblyName("Library").Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success);
        var reference = MetadataReference.CreateFromImage(stream.ToArray());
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
            compilation.CreateErrorTypeSymbol(null, "Missing", 0),
            compilation.CreatePointerTypeSymbol(intType),
            compilation.CreateFunctionPointerTypeSymbol(intType, RefKind.None, [], []),
            list.Construct(compilation.CreateErrorTypeSymbol(null, "Missing", 0)),
            compilation.CreateArrayTypeSymbol(compilation.CreateAnonymousTypeSymbol([intType], ["Value"]))
        ];

        Assert.DoesNotContain(types, x => x.CanBeNamedWithin(compilation.Assembly, compilation));
        Assert.True(list.ConstructUnboundGenericType().CanBeNamedWithin(compilation.Assembly, compilation));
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

    [Fact]
    public void FindAttributeByMetadataName()
    {
        Assert.NotNull(GetMarked("Warn").FindAttribute("System.ObsoleteAttribute"));
        Assert.True(GetMarked("Plain").HasAttribute("System.CLSCompliantAttribute"));
        Assert.False(GetMarked("Plain").HasAttribute("System.ObsoleteAttribute"));
        Assert.Null(GetMarked("Plain").FindAttribute("Other.CLSCompliantAttribute"));
    }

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
