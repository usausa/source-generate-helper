namespace SourceGenerateHelper;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

[DebuggerDisplay("{ToString(),nq}")]
internal sealed class SourceBuilder : IDisposable
{
    private const int MaxCacheLength = 65536;

    private static readonly string[] Indents = [.. Enumerable.Range(0, 16).Select(static x => new string(' ', x * 4))];

    private static StringBuilder? cache;

    private StringBuilder buffer;

    private int indentLevel;

    private string indent = string.Empty;

    public int Length
    {
        get => buffer.Length;
        set => buffer.Length = value;
    }

    public int IndentLevel
    {
        get => indentLevel;
        set
        {
            indentLevel = value;
            indent = (value >= 0) && (value < Indents.Length) ? Indents[value] : new string(' ', value * 4);
        }
    }

    public SourceBuilder(int size = 8192)
    {
        buffer = Interlocked.Exchange(ref cache, null) ?? new StringBuilder(size);
    }

    public void Dispose()
    {
        if (buffer is { Capacity: <= MaxCacheLength })
        {
            buffer.Clear();
            Volatile.Write(ref cache, buffer);
        }

        buffer = null!;
    }

    public override string ToString() => buffer.ToString();

    // ------------------------------------------------------------
    // Clear
    // ------------------------------------------------------------

    public void Clear()
    {
        buffer.Clear();
        indentLevel = 0;
        indent = string.Empty;
    }

    // ------------------------------------------------------------
    // Basic
    // ------------------------------------------------------------

    public SourceBuilder NewLine()
    {
        buffer.Append("\r\n");
        return this;
    }

    public SourceBuilder Indent()
    {
        buffer.Append(indent);
        return this;
    }

    public SourceBuilder Append(string value)
    {
        buffer.Append(value);
        return this;
    }

    public SourceBuilder Append(char value)
    {
        buffer.Append(value);
        return this;
    }

    public SourceBuilder Append(bool value)
    {
        buffer.Append(value ? "true" : "false");
        return this;
    }

    public SourceBuilder Append(int value)
    {
        buffer.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public SourceBuilder Append<T>(T? value) =>
        value switch
        {
            null => this,
            string text => Append(text),
            char c => Append(c),
            bool flag => Append(flag),
            IFormattable formattable => Append(formattable.ToString(null, CultureInfo.InvariantCulture)),
            _ => Append(value.ToString())
        };

    public SourceBuilder AppendFormat(string format, params object[] args)
    {
        buffer.AppendFormat(CultureInfo.InvariantCulture, format, args);
        return this;
    }

    public SourceBuilder AppendJoin<T>(IEnumerable<T> source, string separator)
    {
        var appended = false;
        foreach (var value in source)
        {
            Append(value);
            buffer.Append(separator);
            appended = true;
        }

        if (appended)
        {
            buffer.Length -= separator.Length;
        }
        return this;
    }
}
