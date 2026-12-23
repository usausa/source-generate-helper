namespace SourceGenerateHelper.Tests;

using System.Collections.Immutable;
using System.Globalization;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

public sealed class DiagnosticInfoTests
{
    private static DiagnosticDescriptor CreateDescriptor() =>
        new("TST0001", "Title", "Message {0}", "Test", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static (CSharpSyntaxTree Tree, Location ClassLocation) CreateTreeWithClassLocation()
    {
        var tree = (CSharpSyntaxTree)CSharpSyntaxTree.ParseText(
            "public class Foo { }",
            path: "Test.cs");
        var root = tree.GetRoot();
        var classDecl = root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .First();
        return (tree, classDecl.GetLocation());
    }

    private static Location CreateExternalLocation() =>
        Location.Create("Sample.resx", new TextSpan(10, 4), new LinePositionSpan(new LinePosition(2, 3), new LinePosition(2, 7)));

    // ------------------------------------------------------------------
    // Properties
    // ------------------------------------------------------------------

    [Fact]
    public void PropertiesAreAttachedToDiagnostic()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var properties = ImmutableDictionary<string, string?>.Empty.Add("Key", "Value");
        var info = new DiagnosticInfo(descriptor, null, properties);

        // Act
        var diagnostic = info.ToDiagnostic(null);

        // Assert
        Assert.Equal("Value", diagnostic.Properties["Key"]);
    }

    [Fact]
    public void NoPropertiesResultsInEmptyDictionary()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var info = new DiagnosticInfo(descriptor, null);

        // Act
        var diagnostic = info.ToDiagnostic(null);

        // Assert
        Assert.Empty(diagnostic.Properties);
    }

    // ------------------------------------------------------------------
    // MessageArgs
    // ------------------------------------------------------------------

    [Fact]
    public void MessageArgsAreRendered()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var info = new DiagnosticInfo(descriptor, null, "abc");

        // Act
        var diagnostic = info.ToDiagnostic(null);

        // Assert
        Assert.Equal("Message abc", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    // ------------------------------------------------------------------
    // Location
    // ------------------------------------------------------------------

    [Fact]
    public void LocationIsPreserved()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var (tree, classLocation) = CreateTreeWithClassLocation();
        var info = new DiagnosticInfo(descriptor, classLocation);

        // Act
        var diagnostic = info.ToDiagnostic(null);

        // Assert
        Assert.Equal(classLocation.SourceSpan, diagnostic.Location.SourceSpan);
        Assert.Equal(tree.FilePath, diagnostic.Location.GetLineSpan().Path);
    }

    [Fact]
    public void NullLocationResultsInLocationNone()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var info = new DiagnosticInfo(descriptor, null);

        // Act
        var diagnostic = info.ToDiagnostic(null);

        // Assert
        Assert.Equal(Location.None, diagnostic.Location);
    }

    // ------------------------------------------------------------------
    // LocationInfo.CreateFrom
    // ------------------------------------------------------------------

    [Fact]
    public void CreateFromLocationNoneReturnsNull()
    {
        // Act
        var result = LocationInfo.CreateFrom(Location.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void CreateFromMetadataLocationReturnsNull()
    {
        var location = TestCompilation.Create("class Foo { }").GetSpecialType(SpecialType.System_Object).Locations[0];

        Assert.Equal(LocationKind.MetadataFile, location.Kind);
        Assert.Null(LocationInfo.CreateFrom(location));
    }

    [Fact]
    public void CreateFromExternalLocationKeepsPathAndSpans()
    {
        var info = LocationInfo.CreateFrom(CreateExternalLocation());

        Assert.Equal(new LocationInfo("Sample.resx", new TextSpan(10, 4), new LinePositionSpan(new LinePosition(2, 3), new LinePosition(2, 7))), info);
    }

    [Fact]
    public void CreateFromReturnsTheInfoMadeIntoLocation()
    {
        var info = new LocationInfo("Sample.resx", new TextSpan(10, 4), new LinePositionSpan(new LinePosition(2, 3), new LinePosition(2, 7)));

        Assert.Equal(info, LocationInfo.CreateFrom(info.ToLocation(null)));
    }

    [Fact]
    public void ExternalLocationReachesDiagnostic()
    {
        var location = CreateExternalLocation();

        Assert.Equal(location, new DiagnosticInfo(CreateDescriptor(), location, "x").ToDiagnostic(null).Location);
    }

    // ------------------------------------------------------------------
    // LocationInfo conversion
    // ------------------------------------------------------------------

    [Fact]
    public void LocationIsConvertedToLocationInfo()
    {
        var (_, classLocation) = CreateTreeWithClassLocation();
        LocationInfo? converted = classLocation;
        LocationInfo? none = Location.None;
        LocationInfo? missing = (Location?)null;

        Assert.Equal(LocationInfo.CreateFrom(classLocation), converted);
        Assert.Null(none);
        Assert.Null(missing);
    }

    [Fact]
    public void LocationAndLocationInfoMakeEqualDiagnostics()
    {
        var descriptor = CreateDescriptor();
        var (_, classLocation) = CreateTreeWithClassLocation();

        Assert.Equal(new DiagnosticInfo(descriptor, LocationInfo.CreateFrom(classLocation), "x"), new DiagnosticInfo(descriptor, classLocation, "x"));
    }

    // ------------------------------------------------------------------
    // Record equality
    // ------------------------------------------------------------------

    [Fact]
    public void SameDescriptorAndMessageArgsAreEqual()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var a = new DiagnosticInfo(descriptor, null, "x");
        var b = new DiagnosticInfo(descriptor, null, "x");

        // Act & Assert
        Assert.Equal(a, b);
    }

    [Fact]
    public void SharedPropertiesInstanceAreEqual()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var properties = ImmutableDictionary<string, string?>.Empty.Add("K", "V");
        var a = new DiagnosticInfo(descriptor, null, properties);
        var b = new DiagnosticInfo(descriptor, null, properties);

        // Act & Assert
        Assert.Equal(a, b);
    }

    [Fact]
    public void SeparatePropertiesInstancesWithSameContentAreEqual()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var propertiesA = ImmutableDictionary<string, string?>.Empty.Add("K", "V");
        var propertiesB = ImmutableDictionary<string, string?>.Empty.Add("K", "V");
        var a = new DiagnosticInfo(descriptor, null, propertiesA);
        var b = new DiagnosticInfo(descriptor, null, propertiesB);

        // Act & Assert
        Assert.Equal(a, b);
    }

    [Fact]
    public void SeparatePropertiesInstancesWithSameContentHaveSameHashCode()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var propertiesA = ImmutableDictionary<string, string?>.Empty.Add("K", "V");
        var propertiesB = ImmutableDictionary<string, string?>.Empty.Add("K", "V");
        var a = new DiagnosticInfo(descriptor, null, propertiesA);
        var b = new DiagnosticInfo(descriptor, null, propertiesB);

        // Act & Assert
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void DifferentPropertiesContentAreNotEqual()
    {
        // Arrange
        var descriptor = CreateDescriptor();
        var propertiesA = ImmutableDictionary<string, string?>.Empty.Add("K", "V1");
        var propertiesB = ImmutableDictionary<string, string?>.Empty.Add("K", "V2");
        var a = new DiagnosticInfo(descriptor, null, propertiesA);
        var b = new DiagnosticInfo(descriptor, null, propertiesB);

        // Act & Assert
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void EachDifferenceMakesDiagnosticsNotEqual()
    {
        var descriptor = CreateDescriptor();
        var (_, classLocation) = CreateTreeWithClassLocation();
        var properties = ImmutableDictionary<string, string?>.Empty.Add("K", "V");
        var info = new DiagnosticInfo(descriptor, classLocation, properties, "x");
        var withoutProperties = new DiagnosticInfo(descriptor, classLocation, properties: null, "x");

        Assert.Equal(info, new DiagnosticInfo(descriptor, classLocation, properties.SetItem("K", "V"), "x"));
        Assert.NotEqual(info, new DiagnosticInfo(new DiagnosticDescriptor("TST0002", "Title", "Message {0}", "Test", DiagnosticSeverity.Warning, isEnabledByDefault: true), classLocation, properties, "x"));
        Assert.NotEqual(info, new DiagnosticInfo(descriptor, null, properties, "x"));
        Assert.NotEqual(info, new DiagnosticInfo(descriptor, classLocation, properties, "y"));
        Assert.NotEqual(info, new DiagnosticInfo(descriptor, classLocation, properties.Add("L", null), "x"));
        Assert.NotEqual(info, new DiagnosticInfo(descriptor, classLocation, ImmutableDictionary<string, string?>.Empty.Add("L", "V"), "x"));
        Assert.NotEqual(info, withoutProperties);
        Assert.NotEqual(withoutProperties, info);
        Assert.False(info.Equals(Array.Empty<DiagnosticInfo>().FirstOrDefault()));
    }
}
