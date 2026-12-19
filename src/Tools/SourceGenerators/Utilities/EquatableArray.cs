using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface, Inherited = false)]
    internal sealed class CollectionBuilderAttribute(Type builderType, string methodName) : Attribute
    {
        public Type BuilderType { get; } = builderType;
        public string MethodName { get; } = methodName;
    }
}

namespace VK.Tools.SourceGenerators.Utilities
{
    /// <summary>
    /// An immutable, value-equatable array wrapper for Roslyn incremental source generator pipeline models.
    /// Prevents cache misses caused by reference-equality collections such as <see cref="List{T}"/> or raw <see cref="ImmutableArray{T}"/>.
    /// </summary>
    [CollectionBuilder(typeof(EquatableArray), nameof(EquatableArray.Create))]
    internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IReadOnlyList<T>
        where T : IEquatable<T>
    {
        public static readonly EquatableArray<T> Empty = new(ImmutableArray<T>.Empty);

        private readonly ImmutableArray<T> _array;

        public EquatableArray(ImmutableArray<T> array)
        {
            _array = array.IsDefault ? ImmutableArray<T>.Empty : array;
        }

        public ImmutableArray<T> AsImmutableArray() => _array.IsDefault ? ImmutableArray<T>.Empty : _array;

        public int Length => _array.IsDefault ? 0 : _array.Length;

        public int Count => Length;

        public bool IsDefaultOrEmpty => _array.IsDefaultOrEmpty;

        public bool IsEmpty => Length == 0;

        public T this[int index] => AsImmutableArray()[index];

        public bool Equals(EquatableArray<T> other)
        {
            var left = AsImmutableArray();
            var right = other.AsImmutableArray();

            if (left.Length != right.Length)
            {
                return false;
            }

            for (var i = 0; i < left.Length; i++)
            {
                if (!EqualityComparer<T>.Default.Equals(left[i], right[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

        public override int GetHashCode()
        {
            var arr = AsImmutableArray();
            unchecked
            {
                var hash = 17;
                for (var i = 0; i < arr.Length; i++)
                {
                    hash = (hash * 31) + (arr[i] is { } item ? EqualityComparer<T>.Default.GetHashCode(item) : 0);
                }
                return hash;
            }
        }

        public static bool operator ==(EquatableArray<T> left, EquatableArray<T> right) => left.Equals(right);

        public static bool operator !=(EquatableArray<T> left, EquatableArray<T> right) => !left.Equals(right);

        public static implicit operator EquatableArray<T>(ImmutableArray<T> array) => new(array);

        public static implicit operator EquatableArray<T>(List<T>? list) =>
            list is null ? Empty : new(list.ToImmutableArray());

        public static implicit operator EquatableArray<T>(T[]? array) =>
            array is null ? Empty : new(array.ToImmutableArray());

        public ImmutableArray<T>.Enumerator GetEnumerator() => AsImmutableArray().GetEnumerator();

        IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)AsImmutableArray()).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)AsImmutableArray()).GetEnumerator();
    }

    internal static class EquatableArray
    {
        public static EquatableArray<T> Create<T>(ReadOnlySpan<T> items)
            where T : IEquatable<T>
            => items.IsEmpty ? EquatableArray<T>.Empty : new(ImmutableArray.Create(items.ToArray()));
    }

    internal static class EquatableArrayExtensions
    {
        public static EquatableArray<T> ToEquatableArray<T>(this IEnumerable<T> source)
            where T : IEquatable<T>
            => new(source.ToImmutableArray());
    }
}
