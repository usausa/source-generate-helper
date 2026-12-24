namespace SourceGenerateHelper;

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

using Microsoft.CodeAnalysis.Diagnostics;

internal static class AnalyzerConfigExtensions
{
    private static readonly CultureInfo Culture = new(String.Empty) { NumberFormat = { NumberGroupSeparator = String.Empty } };

    public static T? GetBuildProperty<T>(this AnalyzerConfigOptions options, string key)
    {
        if (!options.TryGetValue($"build_property.{key}", out var value))
        {
            return default;
        }

        if (typeof(T) == typeof(string))
        {
            return Unsafe.As<string, T>(ref value);
        }

        if (String.IsNullOrEmpty(value))
        {
            return default;
        }

        try
        {
            return ConvertValue<T>(value);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            throw new InvalidOperationException($"AnalyzerConfig value for key '{key}' could not be converted to type '{typeof(T)}'. Value: '{value}'.", ex);
        }
    }

    public static bool TryGetBuildProperty<T>(this AnalyzerConfigOptions options, string key, [MaybeNullWhen(false)] out T value)
    {
        if (!options.TryGetValue($"build_property.{key}", out var raw))
        {
            value = default;
            return false;
        }

        if (typeof(T) == typeof(string))
        {
            value = Unsafe.As<string, T>(ref raw);
            return true;
        }

        if (String.IsNullOrEmpty(raw))
        {
            value = default;
            return false;
        }

        try
        {
            value = ConvertValue<T>(raw);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            value = default;
            return false;
        }
    }

    public static bool TryGetBuildProperty<T>(this AnalyzerConfigOptions options, string key, [MaybeNullWhen(false)] out T value, out string? invalidValue)
    {
        invalidValue = null;
        if (options.TryGetBuildProperty(key, out value))
        {
            return true;
        }

        if ((typeof(T) != typeof(string)) &&
            options.TryGetValue($"build_property.{key}", out var raw) &&
            !String.IsNullOrEmpty(raw))
        {
            invalidValue = raw;
        }

        return false;
    }

    public static string? GetBase64BuildProperty(this AnalyzerConfigOptions options, string key)
    {
        var value = options.GetBuildProperty<string>(key);
        if (String.IsNullOrEmpty(value))
        {
            return value;
        }

        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"AnalyzerConfig value for key '{key}' could not be converted from Base64. Value: '{value}'.", ex);
        }
    }

    private static T ConvertValue<T>(string value)
    {
        if (typeof(T) == typeof(bool))
        {
            var flag = Boolean.Parse(value);
            return Unsafe.As<bool, T>(ref flag);
        }

        var type = typeof(T).IsEnum ? typeof(T) : Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (!type.IsEnum)
        {
            return (T)Convert.ChangeType(value, type, Culture);
        }

        var parsed = Enum.Parse(type, value, ignoreCase: true);
        if (((value.IndexOf(',') >= 0) || (!Char.IsLetter(value[0]) && !Enum.IsDefined(type, parsed))) &&
            !type.IsDefined(typeof(FlagsAttribute), false))
        {
            throw new FormatException($"'{value}' is not a member of '{type}'.");
        }

        return (T)parsed;
    }
}
