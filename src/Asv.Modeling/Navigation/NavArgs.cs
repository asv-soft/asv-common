using System.Collections;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace Asv.Modeling;

/// <summary>
/// Represents an ordered collection of key/value arguments attached to a <see cref="NavId"/>.
/// Stored values are unencoded; values are URL-encoded by <see cref="ToString"/> and decoded by <see cref="Parse"/>.
/// Keys and values are compared case-sensitively (<see cref="StringComparison.Ordinal"/>) and in order.
/// </summary>
public readonly partial struct NavArgs
    : IEquatable<NavArgs>,
        IEnumerable<KeyValuePair<string, string?>>
{
    /// <summary>
    /// The character separating a key from its value (<c>=</c>).
    /// </summary>
    public const char ArgSeparator = '=';

    /// <summary>
    /// The character separating key/value pairs (<c>&amp;</c>).
    /// </summary>
    public const char KeyValueSeparator = '&';

    /// <summary>
    /// The regular expression that every argument key must match.
    /// </summary>
    public const string ArgKeyRegexString = "^[a-zA-Z0-9_-]+$";

    /// <summary>
    /// Gets an empty <see cref="NavArgs"/> instance.
    /// </summary>
    public static NavArgs Empty => default;

    [GeneratedRegex(ArgKeyRegexString, RegexOptions.Compiled)]
    private static partial Regex CreateArgKeyRegex();

    private static readonly Regex ArgKeyRegex = CreateArgKeyRegex();

    private readonly KeyValuePair<string, string?>[]? _items;

    /// <summary>
    /// Initializes a new instance of <see cref="NavArgs"/> from key/value pairs.
    /// </summary>
    /// <param name="args">The ordered key/value arguments.</param>
    public NavArgs(params KeyValuePair<string, string?>[] args)
    {
        _items = args is { Length: > 0 } ? Normalize(args) : null;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="NavArgs"/> from key/value tuples.
    /// </summary>
    /// <param name="args">The ordered key/value argument tuples.</param>
    public NavArgs(params (string Key, string? Value)[] args)
    {
        if (args.Length == 0)
        {
            _items = null;
            return;
        }

        var result = new KeyValuePair<string, string?>[args.Length];
        for (var i = 0; i < args.Length; i++)
        {
            ValidateKey(args[i].Key);
            result[i] = new KeyValuePair<string, string?>(args[i].Key, args[i].Value);
        }

        _items = result;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="NavArgs"/> from an enumerable of key/value pairs.
    /// </summary>
    /// <param name="args">The ordered key/value arguments.</param>
    public NavArgs(params IEnumerable<KeyValuePair<string, string?>> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        _items = Normalize(args).ToArray();
        if (_items.Length == 0)
        {
            _items = null;
        }
    }

    /// <summary>
    /// Gets the number of key/value arguments.
    /// </summary>
    public int Count => _items?.Length ?? 0;

    /// <summary>
    /// Gets a value indicating whether this instance contains no arguments.
    /// </summary>
    public bool IsEmpty => Count == 0;

    /// <summary>
    /// Gets the key/value argument at the specified zero-based index.
    /// </summary>
    /// <param name="index">The zero-based argument index.</param>
    /// <returns>The key/value pair at <paramref name="index"/>.</returns>
    public KeyValuePair<string, string?> this[int index] => (_items ?? [])[index];

    /// <summary>
    /// Gets the first argument value matching <paramref name="key"/> using ordinal comparison,
    /// or <see langword="null"/> if not found.
    /// </summary>
    /// <param name="key">The argument key to look up.</param>
    /// <returns>The matching argument value, or <see langword="null"/> if absent.</returns>
    public string? this[string key]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(key);
            if (_items == null)
            {
                return null;
            }

            for (var i = 0; i < _items.Length; i++)
            {
                var item = _items[i];
                if (string.Equals(item.Key, key, StringComparison.Ordinal))
                {
                    return item.Value;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Parses a query-formatted argument string (<c>key1=val1&amp;key2=val2</c>) with URL-decoded values.
    /// </summary>
    /// <param name="value">The formatted argument string, or <see langword="null"/>/whitespace for <see cref="Empty"/>.</param>
    /// <returns>The parsed <see cref="NavArgs"/>.</returns>
    /// <exception cref="ArgumentException">An argument segment is malformed or its key does not match <see cref="ArgKeyRegexString"/>.</exception>
    public static NavArgs Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return default;
        }

        var parts = value.Split(KeyValueSeparator, StringSplitOptions.RemoveEmptyEntries);
        var result = new KeyValuePair<string, string?>[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var separatorIndex = part.IndexOf(ArgSeparator);
            if (separatorIndex == -1)
            {
                throw new ArgumentException(
                    $"Argument '{part}' must be in 'key{ArgSeparator}UrlEncode(value)' format.",
                    nameof(value)
                );
            }

            var key = part[..separatorIndex];
            ValidateKey(key);
            var encodedValue = part[(separatorIndex + 1)..];
            result[i] = new KeyValuePair<string, string?>(key, HttpUtility.UrlDecode(encodedValue));
        }

        return new NavArgs(result);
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
                sb.Append(KeyValueSeparator);
            }

            var item = _items![i];
            sb.Append(item.Key);
            sb.Append(ArgSeparator);
            sb.Append(HttpUtility.UrlEncode(item.Value ?? string.Empty));
        }

        return sb.ToString();
    }

    /// <inheritdoc />
    public bool Equals(NavArgs other)
    {
        if (Count != other.Count)
        {
            return false;
        }

        for (var i = 0; i < Count; i++)
        {
            var left = _items![i];
            var right = other._items![i];
            if (!string.Equals(left.Key, right.Key, StringComparison.Ordinal))
            {
                return false;
            }

            if (!string.Equals(left.Value, right.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is NavArgs other && Equals(other);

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
            hash.Add(item.Key, StringComparer.Ordinal);
            hash.Add(item.Value, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two <see cref="NavArgs"/> values are equal.
    /// </summary>
    public static bool operator ==(NavArgs left, NavArgs right) => left.Equals(right);

    /// <summary>
    /// Determines whether two <see cref="NavArgs"/> values are not equal.
    /// </summary>
    public static bool operator !=(NavArgs left, NavArgs right) => !left.Equals(right);

    /// <summary>
    /// Explicitly parses a string into <see cref="NavArgs"/> using <see cref="Parse"/>.
    /// </summary>
    /// <param name="value">The formatted argument string.</param>
    public static explicit operator NavArgs(string? value) => Parse(value);

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, string?>> GetEnumerator() =>
        (
            (_items ?? Array.Empty<KeyValuePair<string, string?>>())
            as IEnumerable<KeyValuePair<string, string?>>
        ).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static IEnumerable<KeyValuePair<string, string?>> Normalize(
        IEnumerable<KeyValuePair<string, string?>> args
    )
    {
        foreach (var item in args)
        {
            ValidateKey(item.Key);
            yield return new KeyValuePair<string, string?>(item.Key, item.Value);
        }
    }

    private static KeyValuePair<string, string?>[] Normalize(KeyValuePair<string, string?>[] args)
    {
        var result = new KeyValuePair<string, string?>[args.Length];
        for (var i = 0; i < args.Length; i++)
        {
            ValidateKey(args[i].Key);
            result[i] = new KeyValuePair<string, string?>(args[i].Key, args[i].Value);
        }

        return result;
    }

    private static void ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (!ArgKeyRegex.IsMatch(key))
        {
            throw new ArgumentException(
                $"{nameof(key)} must match regex '{ArgKeyRegexString}'.",
                nameof(key)
            );
        }
    }
}
