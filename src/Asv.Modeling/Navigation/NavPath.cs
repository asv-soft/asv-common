using System.Collections;
using System.Text;

namespace Asv.Modeling;

/// <summary>
/// Represents an ordered sequence of <see cref="NavId"/> segments addressing a node in a navigation tree.
/// </summary>
public readonly struct NavPath : IEquatable<NavPath>, IEnumerable<NavId>
{
    /// <summary>
    /// The character separating <see cref="NavId"/> segments (<c>/</c>).
    /// </summary>
    public const char Separator = '/';

    private readonly NavId[]? _items;

    /// <summary>
    /// Initializes a new instance of <see cref="NavPath"/> from an array of segments.
    /// </summary>
    /// <param name="items">The ordered navigation path segments.</param>
    public NavPath(params NavId[] items)
    {
        _items = items is { Length: > 0 } ? items.ToArray() : null;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="NavPath"/> from a sequence of segments.
    /// </summary>
    /// <param name="items">The ordered navigation path segments.</param>
    public NavPath(IEnumerable<NavId> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = items.ToArray();
        if (_items.Length == 0)
        {
            _items = null;
        }
    }

    /// <summary>
    /// Gets the number of segments in the path.
    /// </summary>
    public int Count => _items?.Length ?? 0;

    /// <summary>
    /// Gets a value indicating whether the path contains no segments.
    /// </summary>
    public bool IsEmpty => Count == 0;

    /// <summary>
    /// Gets the <see cref="NavId"/> segment at the specified zero-based index.
    /// </summary>
    /// <param name="index">The zero-based segment index.</param>
    /// <returns>The <see cref="NavId"/> segment at <paramref name="index"/>.</returns>
    public NavId this[int index] => (_items ?? Array.Empty<NavId>())[index];

    /// <summary>
    /// Parses a slash-delimited navigation path string.
    /// </summary>
    /// <param name="value">The formatted path string, or <see langword="null"/>/whitespace for an empty path.</param>
    /// <returns>The parsed <see cref="NavPath"/>.</returns>
    public static NavPath Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return default;
        }

        var parts = value.Split(Separator, StringSplitOptions.RemoveEmptyEntries);
        var items = new NavId[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            items[i] = new NavId(parts[i]);
        }

        return new NavPath(items);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        if (IsEmpty)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        for (var i = 0; i < Count; i++)
        {
            if (i > 0)
            {
                sb.Append(Separator);
            }

            sb.Append(_items![i]);
        }

        return sb.ToString();
    }

    /// <inheritdoc />
    public bool Equals(NavPath other)
    {
        if (Count != other.Count)
        {
            return false;
        }

        for (var i = 0; i < Count; i++)
        {
            if (_items![i] != other._items![i])
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is NavPath other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        if (_items == null)
        {
            return hash.ToHashCode();
        }

        foreach (var item in _items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two <see cref="NavPath"/> values are equal.
    /// </summary>
    public static bool operator ==(NavPath left, NavPath right) => left.Equals(right);

    /// <summary>
    /// Determines whether two <see cref="NavPath"/> values are not equal.
    /// </summary>
    public static bool operator !=(NavPath left, NavPath right) => !left.Equals(right);

    /// <inheritdoc />
    public IEnumerator<NavId> GetEnumerator() =>
        ((_items ?? Array.Empty<NavId>()) as IEnumerable<NavId>).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
