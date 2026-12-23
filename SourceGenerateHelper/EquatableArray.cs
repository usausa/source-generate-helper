namespace SourceGenerateHelper;

using System;
using System.Collections.Generic;

internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IReadOnlyList<T>
{
#pragma warning disable IDE0051
    public static readonly EquatableArray<T> Empty = [with([])];
#pragma warning restore IDE0051

    private readonly T[]? array;

    public EquatableArray(T[] array)
    {
        this.array = array;
    }

    public EquatableArray(IEnumerable<T> source)
    {
        array = [.. source];
    }

    private T[] Values => array ?? [];

    public int Count => Values.Length;

    public T this[int index] => Values[index];

    public ReadOnlySpan<T> AsSpan() => Values;

    public Enumerator GetEnumerator() => new(Values);

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IReadOnlyList<T>)Values).GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => Values.GetEnumerator();

    public static implicit operator T[](EquatableArray<T> value) => value.Values;

    public static implicit operator EquatableArray<T>(T[] value) => [with(value)];

    public bool Equals(EquatableArray<T> other)
    {
        var values = array;
        var otherValues = other.array;
        if (ReferenceEquals(values, otherValues))
        {
            return true;
        }

        if ((values is null) || (otherValues is null))
        {
            return (values ?? otherValues)!.Length == 0;
        }

        if (values.Length != otherValues.Length)
        {
            return false;
        }

        var comparer = EqualityComparer<T>.Default;
        for (var i = 0; i < values.Length; i++)
        {
            if (!comparer.Equals(values[i], otherValues[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => (obj is EquatableArray<T> other) && Equals(other);

    public override int GetHashCode()
    {
        var hash = 17;
        var values = array;
        if (values is null)
        {
            return hash;
        }

        if (default(T) is null)
        {
            // ReSharper disable once LoopCanBeConvertedToQuery
            foreach (var item in values)
            {
                hash = unchecked((hash * 31) + (item is null ? 0 : item.GetHashCode()));
            }
            return hash;
        }

        var comparer = EqualityComparer<T>.Default;
        // ReSharper disable once LoopCanBeConvertedToQuery
        foreach (var item in values)
        {
            hash = unchecked((hash * 31) + comparer.GetHashCode(item));
        }
        return hash;
    }

    public static bool operator ==(EquatableArray<T> left, EquatableArray<T> right) => left.Equals(right);

    public static bool operator !=(EquatableArray<T> left, EquatableArray<T> right) => !left.Equals(right);

    public struct Enumerator : IEquatable<Enumerator>
    {
        private readonly T[] values;

        private int index;

        internal Enumerator(T[] values)
        {
            this.values = values;
            index = -1;
        }

        public readonly T Current => values[index];

        public bool MoveNext() => ++index < values.Length;

        public readonly bool Equals(Enumerator other) =>
            ReferenceEquals(values, other.values) && (index == other.index);

        public override readonly bool Equals(object? obj) => (obj is Enumerator other) && Equals(other);

        public override readonly int GetHashCode() =>
            unchecked((values.GetHashCode() * 31) + index);

        public static bool operator ==(Enumerator left, Enumerator right) => left.Equals(right);

        public static bool operator !=(Enumerator left, Enumerator right) => !left.Equals(right);
    }
}
