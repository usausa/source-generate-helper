namespace SourceGenerateHelper.Tests;

using System.Text;

using Microsoft.CodeAnalysis.Diagnostics;

public sealed class AnalyzerConfigExtensionsTests
{
    private enum Color
    {
        Green,
        Blue
    }

    [Flags]
    private enum Styles
    {
        None = 0,
        Bold = 1,
        Italic = 2
    }

    private sealed class FakeOptions(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            if (values.TryGetValue(key, out var found))
            {
                value = found;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }

    private static FakeOptions Options(string key, string value) =>
        new(new Dictionary<string, string> { [$"build_property.{key}"] = value });

    // ------------------------------------------------------------------
    // GetBuildProperty
    // ------------------------------------------------------------------

    [Fact]
    public void GetBuildPropertyString()
    {
        Assert.Equal("abc", Options("Key", "abc").GetBuildProperty<string>("Key"));
        Assert.Equal(string.Empty, Options("Key", string.Empty).GetBuildProperty<string>("Key"));
    }

    [Fact]
    public void GetBuildPropertyInt()
    {
        Assert.Equal(123, Options("Key", "123").GetBuildProperty<int>("Key"));
    }

    [Fact]
    public void GetBuildPropertyBool()
    {
        Assert.True(Options("Key", "true").GetBuildProperty<bool>("Key"));
        Assert.True(Options("Key", "True").GetBuildProperty<bool>("Key"));
        Assert.True(Options("Key", " true ").GetBuildProperty<bool>("Key"));
        Assert.False(Options("Key", "false").GetBuildProperty<bool>("Key"));
        Assert.True(Options("Key", "true").GetBuildProperty<bool?>("Key"));
    }

    [Fact]
    public void GetBuildPropertyEnum()
    {
        Assert.Equal(Color.Blue, Options("Key", "Blue").GetBuildProperty<Color>("Key"));
    }

    [Fact]
    public void GetBuildPropertyEnumIgnoreCase()
    {
        Assert.Equal(Color.Green, Options("Key", "green").GetBuildProperty<Color>("Key"));
    }

    [Fact]
    public void GetBuildPropertyNullableIntWithValue()
    {
        var value = Options("Key", "5").GetBuildProperty<int?>("Key");

        Assert.Equal(5, value);
    }

    [Fact]
    public void GetBuildPropertyNullableIntMissingKeyReturnsNull()
    {
        var value = Options("Key", "5").GetBuildProperty<int?>("Other");

        Assert.False(value.HasValue);
    }

    [Fact]
    public void GetBuildPropertyEmptyStringNonStringReturnsDefault()
    {
        Assert.Equal(0, Options("Key", string.Empty).GetBuildProperty<int>("Key"));
    }

    [Fact]
    public void GetBuildPropertyMissingKeyReturnsDefault()
    {
        Assert.Equal(0, Options("Key", "1").GetBuildProperty<int>("Other"));
    }

    [Fact]
    public void GetBuildPropertyInvalidThrowsInvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Options("Key", "abc").GetBuildProperty<int>("Key"));

        Assert.Contains("Key", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GetBuildPropertyInvalidThrowsForEachReason()
    {
        Assert.IsType<FormatException>(Assert.Throws<InvalidOperationException>(() => Options("Key", "abc").GetBuildProperty<int>("Key")).InnerException);
        Assert.IsType<FormatException>(Assert.Throws<InvalidOperationException>(() => Options("Key", "1").GetBuildProperty<bool>("Key")).InnerException);
        Assert.IsType<OverflowException>(Assert.Throws<InvalidOperationException>(() => Options("Key", "99999999999").GetBuildProperty<int>("Key")).InnerException);
        Assert.IsType<InvalidCastException>(Assert.Throws<InvalidOperationException>(() => Options("Key", "abc").GetBuildProperty<Guid>("Key")).InnerException);
        Assert.IsType<ArgumentException>(Assert.Throws<InvalidOperationException>(() => Options("Key", "Red").GetBuildProperty<Color>("Key")).InnerException);
        Assert.IsType<FormatException>(Assert.Throws<InvalidOperationException>(() => Options("Key", "99").GetBuildProperty<Color>("Key")).InnerException);
    }

    [Fact]
    public void GetBuildPropertyDecimalPoint()
    {
        Assert.Equal(1.5f, Options("Key", "1.5").GetBuildProperty<float>("Key"));
        Assert.Equal(-1.5e3d, Options("Key", "-1.5e3").GetBuildProperty<double>("Key"));
        Assert.Equal(1.50m, Options("Key", "1.50").GetBuildProperty<decimal>("Key"));
    }

    [Fact]
    public void GetBuildPropertyEnumByNumberOrFlags()
    {
        Assert.Equal(Color.Blue, Options("Key", "1").GetBuildProperty<Color>("Key"));
        Assert.Equal(Color.Blue, Options("Key", " Blue").GetBuildProperty<Color>("Key"));
        Assert.Equal(Styles.Bold | Styles.Italic, Options("Key", "Bold, Italic").GetBuildProperty<Styles>("Key"));
        Assert.Equal(Styles.Bold | Styles.Italic, Options("Key", "3").GetBuildProperty<Styles>("Key"));
    }

    // ------------------------------------------------------------------
    // TryGetBuildProperty
    // ------------------------------------------------------------------

    [Fact]
    public void TryGetBuildPropertySuccess()
    {
        var result = Options("Key", "123").TryGetBuildProperty<int>("Key", out var value);

        Assert.True(result);
        Assert.Equal(123, value);
    }

    [Fact]
    public void TryGetBuildPropertyInvalidReturnsFalse()
    {
        var result = Options("Key", "abc").TryGetBuildProperty<int>("Key", out var value);

        Assert.False(result);
        Assert.Equal(0, value);
    }

    [Fact]
    public void TryGetBuildPropertyInvalidReturnsFalseForEachReason()
    {
        Assert.False(Options("Key", "99999999999").TryGetBuildProperty<int>("Key", out _));
        Assert.False(Options("Key", "abc").TryGetBuildProperty<Guid>("Key", out _));
        Assert.False(Options("Key", "Red").TryGetBuildProperty<Color>("Key", out _));
    }

    [Fact]
    public void TryGetBuildPropertyMissingKeyReturnsFalse()
    {
        var result = Options("Key", "1").TryGetBuildProperty<int>("Other", out _);

        Assert.False(result);
    }

    [Fact]
    public void TryGetBuildPropertyString()
    {
        Assert.True(Options("Key", "abc").TryGetBuildProperty<string>("Key", out var value));
        Assert.Equal("abc", value);
        Assert.True(Options("Key", string.Empty).TryGetBuildProperty<string>("Key", out var empty));
        Assert.Equal(string.Empty, empty);
        Assert.False(Options("Key", "abc").TryGetBuildProperty<string>("Other", out var missing));
        Assert.Null(missing);
    }

    [Fact]
    public void TryGetBuildPropertyInfersString()
    {
        Assert.True(Options("Key", "abc").TryGetBuildProperty("Key", out string? value));
        Assert.Equal("abc", value);
    }

    [Theory]
    [InlineData("99")]
    [InlineData("Red")]
    [InlineData("Green, Blue")]
    public void TryGetBuildPropertyEnumNotMemberReturnsFalse(string text)
    {
        Assert.False(Options("Key", text).TryGetBuildProperty<Color>("Key", out _));
        Assert.False(Options("Key", text).TryGetBuildProperty<Color?>("Key", out _));
    }

    [Fact]
    public void TryGetBuildPropertyDecimalCommaReturnsFalse()
    {
        Assert.False(Options("Key", "1,5").TryGetBuildProperty<float>("Key", out _));
        Assert.False(Options("Key", "1,5").TryGetBuildProperty<double>("Key", out _));
        Assert.False(Options("Key", "1,5").TryGetBuildProperty<decimal>("Key", out _));
    }

    [Theory]
    [InlineData("true", true, true, null)]
    [InlineData("False", true, false, null)]
    [InlineData("1", false, false, "1")]
    [InlineData("enable", false, false, "enable")]
    [InlineData("", false, false, null)]
    public void TryGetBuildPropertyBool(string text, bool expected, bool expectedValue, string? expectedInvalidValue)
    {
        Assert.Equal(expected, Options("Key", text).TryGetBuildProperty<bool>("Key", out var value, out var invalidValue));
        Assert.Equal(expectedValue, value);
        Assert.Equal(expectedInvalidValue, invalidValue);
    }

    [Theory]
    [InlineData("Key", "123", true, 123, null)]
    [InlineData("Key", "abc", false, 0, "abc")]
    [InlineData("Key", "", false, 0, null)]
    [InlineData("Other", "123", false, 0, null)]
    public void TryGetBuildPropertyReturnsInvalidValue(string key, string text, bool expected, int expectedValue, string? expectedInvalidValue)
    {
        Assert.Equal(expected, Options("Key", text).TryGetBuildProperty<int>(key, out var value, out var invalidValue));
        Assert.Equal(expectedValue, value);
        Assert.Equal(expectedInvalidValue, invalidValue);
    }

    [Fact]
    public void TryGetBuildPropertyStringHasNoInvalidValue()
    {
        Assert.True(Options("Key", "abc").TryGetBuildProperty<string>("Key", out var value, out var invalidValue));
        Assert.Equal("abc", value);
        Assert.Null(invalidValue);
        Assert.False(Options("Key", "abc").TryGetBuildProperty<string>("Other", out _, out var missingInvalidValue));
        Assert.Null(missingInvalidValue);
    }

    // ------------------------------------------------------------------
    // GetBase64BuildProperty
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("abc")]
    [InlineData("a\r\nb;c,d=e#f")]
    [InlineData("\u65E5\u672C\u8A9E \uD83D\uDE00")]
    [InlineData("")]
    public void GetBase64BuildPropertyReturnsText(string text)
    {
        Assert.Equal(text, Options("Key", Convert.ToBase64String(Encoding.UTF8.GetBytes(text))).GetBase64BuildProperty("Key"));
    }

    [Fact]
    public void GetBase64BuildPropertyOfMissingKeyIsNull()
    {
        Assert.Null(Options("Key", "YQ==").GetBase64BuildProperty("Other"));
    }

    [Fact]
    public void GetBase64BuildPropertyOfOtherTextThrows()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Options("Key", "a b?").GetBase64BuildProperty("Key"));

        Assert.Contains("'Key'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'a b?'", exception.Message, StringComparison.Ordinal);
        Assert.IsType<FormatException>(exception.InnerException);
    }
}
