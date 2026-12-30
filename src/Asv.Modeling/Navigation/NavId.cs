using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace Asv.Modeling;

/// <summary>
/// Represents a single segment identifier in a <see cref="NavPath"/>, consisting of a
/// case-insensitive <see cref="TypeId"/> and optional <see cref="NavArgs"/>.
/// </summary>
public readonly partial struct NavId : IEquatable<NavId>
{
    /// <summary>
    /// The character separating <see cref="TypeId"/> from <see cref="Args"/> (<c>?</c>).
    /// </summary>
    public const char Separator = '?';

    /// <summary>
    /// Gets an empty <see cref="NavId"/> (<see langword="default"/>), whose <see cref="TypeId"/> is <see langword="null"/>.
    /// </summary>
    public static NavId Empty => default;

    private const string TypeIdRegexString = "^[a-zA-Z0-9\\._\\-]+$";

    [GeneratedRegex(TypeIdRegexString, RegexOptions.Compiled)]
    private static partial Regex CreateTypeIdRegex();

    private static readonly Regex TypeIdRegex = CreateTypeIdRegex();

    #region Generation

    private static readonly JsonSerializerOptions StableJsonOptions = new()
    {
        WriteIndented = false,
    };

    private const string AllowedCharacters =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-.";

    /// <summary>
    /// Generates a random string consisting only of characters allowed in <see cref="TypeId"/>.
    /// </summary>
    /// <param name="length">The desired string length.</param>
    /// <param name="random">Optional random generator; uses cryptographic randomness when <see langword="null"/>.</param>
    /// <returns>
    /// A random string of valid <see cref="TypeId"/> characters, or <see cref="string.Empty"/> when <paramref name="length"/> is 0.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    public static string GenerateRandomAsString(int length = 16, Random? random = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        if (length == 0)
        {
            return string.Empty;
        }

        return string.Create(
            length,
            random,
            static (span, rng) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    var index =
                        rng == null
                            ? RandomNumberGenerator.GetInt32(AllowedCharacters.Length)
                            : rng.Next(AllowedCharacters.Length);
                    span[i] = AllowedCharacters[index];
                }
            }
        );
    }

    /// <summary>
    /// Creates a deterministic <see cref="NavId"/> by hashing <paramref name="value1"/>.
    /// </summary>
    /// <typeparam name="T1">The input value type.</typeparam>
    /// <param name="value1">The value to hash.</param>
    /// <returns>A deterministic <see cref="NavId"/>.</returns>
    public static NavId GenerateByHash<T1>(T1 value1)
    {
        return new NavId(GenerateByHashAsString(value1), default);
    }

    /// <summary>
    /// Creates a deterministic <see cref="NavId"/> by hashing two values.
    /// </summary>
    /// <typeparam name="T1">The first value type.</typeparam>
    /// <typeparam name="T2">The second value type.</typeparam>
    /// <param name="value1">The first value to hash.</param>
    /// <param name="value2">The second value to hash.</param>
    /// <returns>A deterministic <see cref="NavId"/>.</returns>
    public static NavId GenerateByHash<T1, T2>(T1 value1, T2 value2)
    {
        return new NavId(GenerateByHashAsString(value1, value2), default);
    }

    /// <summary>
    /// Creates a deterministic <see cref="NavId"/> by hashing three values.
    /// </summary>
    /// <typeparam name="T1">The first value type.</typeparam>
    /// <typeparam name="T2">The second value type.</typeparam>
    /// <typeparam name="T3">The third value type.</typeparam>
    /// <param name="value1">The first value to hash.</param>
    /// <param name="value2">The second value to hash.</param>
    /// <param name="value3">The third value to hash.</param>
    /// <returns>A deterministic <see cref="NavId"/>.</returns>
    public static NavId GenerateByHash<T1, T2, T3>(T1 value1, T2 value2, T3 value3)
    {
        return new NavId(GenerateByHashAsString(value1, value2, value3), default);
    }

    /// <summary>
    /// Creates a deterministic <see cref="NavId"/> by hashing four values.
    /// </summary>
    /// <typeparam name="T1">The first value type.</typeparam>
    /// <typeparam name="T2">The second value type.</typeparam>
    /// <typeparam name="T3">The third value type.</typeparam>
    /// <typeparam name="T4">The fourth value type.</typeparam>
    /// <param name="value1">The first value to hash.</param>
    /// <param name="value2">The second value to hash.</param>
    /// <param name="value3">The third value to hash.</param>
    /// <param name="value4">The fourth value to hash.</param>
    /// <returns>A deterministic <see cref="NavId"/>.</returns>
    public static NavId GenerateByHash<T1, T2, T3, T4>(T1 value1, T2 value2, T3 value3, T4 value4)
    {
        return new NavId(GenerateByHashAsString(value1, value2, value3, value4), default);
    }

    /// <summary>
    /// Creates a deterministic <see cref="NavId"/> by hashing five values.
    /// </summary>
    /// <typeparam name="T1">The first value type.</typeparam>
    /// <typeparam name="T2">The second value type.</typeparam>
    /// <typeparam name="T3">The third value type.</typeparam>
    /// <typeparam name="T4">The fourth value type.</typeparam>
    /// <typeparam name="T5">The fifth value type.</typeparam>
    /// <param name="value1">The first value to hash.</param>
    /// <param name="value2">The second value to hash.</param>
    /// <param name="value3">The third value to hash.</param>
    /// <param name="value4">The fourth value to hash.</param>
    /// <param name="value5">The fifth value to hash.</param>
    /// <returns>A deterministic <see cref="NavId"/>.</returns>
    public static NavId GenerateByHash<T1, T2, T3, T4, T5>(
        T1 value1,
        T2 value2,
        T3 value3,
        T4 value4,
        T5 value5
    )
    {
        return new NavId(GenerateByHashAsString(value1, value2, value3, value4, value5), default);
    }

    /// <summary>
    /// Generates a deterministic lowercase hex SHA-256 string by hashing <paramref name="value1"/>.
    /// </summary>
    /// <typeparam name="T1">The input value type.</typeparam>
    /// <param name="value1">The value to hash.</param>
    /// <returns>A deterministic valid <see cref="TypeId"/> string.</returns>
    public static string GenerateByHashAsString<T1>(T1 value1)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendValue(hash, value1);
        return ToStableTypeId(hash.GetHashAndReset());
    }

    /// <summary>
    /// Generates a deterministic lowercase hex SHA-256 string by hashing two values.
    /// </summary>
    /// <typeparam name="T1">The first value type.</typeparam>
    /// <typeparam name="T2">The second value type.</typeparam>
    /// <param name="value1">The first value to hash.</param>
    /// <param name="value2">The second value to hash.</param>
    /// <returns>A deterministic valid <see cref="TypeId"/> string.</returns>
    public static string GenerateByHashAsString<T1, T2>(T1 value1, T2 value2)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendValue(hash, value1);
        AppendValue(hash, value2);
        return ToStableTypeId(hash.GetHashAndReset());
    }

    /// <summary>
    /// Generates a deterministic lowercase hex SHA-256 string by hashing three values.
    /// </summary>
    /// <typeparam name="T1">The first value type.</typeparam>
    /// <typeparam name="T2">The second value type.</typeparam>
    /// <typeparam name="T3">The third value type.</typeparam>
    /// <param name="value1">The first value to hash.</param>
    /// <param name="value2">The second value to hash.</param>
    /// <param name="value3">The third value to hash.</param>
    /// <returns>A deterministic valid <see cref="TypeId"/> string.</returns>
    public static string GenerateByHashAsString<T1, T2, T3>(T1 value1, T2 value2, T3 value3)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendValue(hash, value1);
        AppendValue(hash, value2);
        AppendValue(hash, value3);
        return ToStableTypeId(hash.GetHashAndReset());
    }

    /// <summary>
    /// Generates a deterministic lowercase hex SHA-256 string by hashing four values.
    /// </summary>
    /// <typeparam name="T1">The first value type.</typeparam>
    /// <typeparam name="T2">The second value type.</typeparam>
    /// <typeparam name="T3">The third value type.</typeparam>
    /// <typeparam name="T4">The fourth value type.</typeparam>
    /// <param name="value1">The first value to hash.</param>
    /// <param name="value2">The second value to hash.</param>
    /// <param name="value3">The third value to hash.</param>
    /// <param name="value4">The fourth value to hash.</param>
    /// <returns>A deterministic valid <see cref="TypeId"/> string.</returns>
    public static string GenerateByHashAsString<T1, T2, T3, T4>(
        T1 value1,
        T2 value2,
        T3 value3,
        T4 value4
    )
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendValue(hash, value1);
        AppendValue(hash, value2);
        AppendValue(hash, value3);
        AppendValue(hash, value4);
        return ToStableTypeId(hash.GetHashAndReset());
    }

    /// <summary>
    /// Generates a deterministic lowercase hex SHA-256 string by hashing five values.
    /// </summary>
    /// <typeparam name="T1">The first value type.</typeparam>
    /// <typeparam name="T2">The second value type.</typeparam>
    /// <typeparam name="T3">The third value type.</typeparam>
    /// <typeparam name="T4">The fourth value type.</typeparam>
    /// <typeparam name="T5">The fifth value type.</typeparam>
    /// <param name="value1">The first value to hash.</param>
    /// <param name="value2">The second value to hash.</param>
    /// <param name="value3">The third value to hash.</param>
    /// <param name="value4">The fourth value to hash.</param>
    /// <param name="value5">The fifth value to hash.</param>
    /// <returns>A deterministic valid <see cref="TypeId"/> string.</returns>
    public static string GenerateByHashAsString<T1, T2, T3, T4, T5>(
        T1 value1,
        T2 value2,
        T3 value3,
        T4 value4,
        T5 value5
    )
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendValue(hash, value1);
        AppendValue(hash, value2);
        AppendValue(hash, value3);
        AppendValue(hash, value4);
        AppendValue(hash, value5);
        return ToStableTypeId(hash.GetHashAndReset());
    }

    private static void AppendValue<T>(IncrementalHash hash, T value)
    {
        if (value == null)
        {
            hash.AppendData([0]);
            return;
        }

        hash.AppendData([1]);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, StableJsonOptions);
        Span<byte> lengthBytes = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(lengthBytes, bytes.Length);
        hash.AppendData(lengthBytes);
        hash.AppendData(bytes);
    }

    #endregion

    /// <summary>
    /// Initializes a new instance of <see cref="NavId"/> from a validated <paramref name="typeId"/> and <paramref name="args"/>.
    /// </summary>
    /// <param name="typeId">The segment type identifier (letters, digits, <c>.</c>, <c>_</c>, and <c>-</c>).</param>
    /// <param name="args">The navigation arguments (pass <see cref="NavArgs.Empty"/> or <see langword="default"/> when none are needed).</param>
    /// <exception cref="ArgumentException"><paramref name="typeId"/> is <see langword="null"/>, empty, whitespace, or contains invalid characters.</exception>
    public NavId(string typeId, NavArgs args)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeId);
        if (!TypeIdRegex.IsMatch(typeId))
        {
            throw new ArgumentException(
                $"{nameof(typeId)} must match regex '{TypeIdRegexString}'. Got: '{typeId}'",
                nameof(typeId)
            );
        }

        TypeId = typeId;
        Args = args;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="NavId"/> by parsing <c>typeId</c> or <c>typeId?args</c>.
    /// </summary>
    /// <param name="value">The formatted navigation identifier string.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see langword="null"/>, empty, whitespace, or contains an invalid type ID or arguments.</exception>
    public NavId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        var separatorIndex = value.IndexOf(Separator);
        if (separatorIndex < 0)
        {
            this = new NavId(HttpUtility.UrlDecode(value), default);
            return;
        }

        var typeId = HttpUtility.UrlDecode(value[..separatorIndex]);
        var args =
            separatorIndex == value.Length - 1
                ? default
                : NavArgs.Parse(value[(separatorIndex + 1)..]);
        this = new NavId(typeId, args);
    }

    /// <summary>
    /// Parses a formatted <see cref="NavId"/> string.
    /// </summary>
    /// <param name="value">The formatted navigation identifier string.</param>
    /// <returns>The parsed <see cref="NavId"/>.</returns>
    public static NavId Parse(string value) => new(value);

    /// <summary>
    /// Gets the segment type identifier (compared case-insensitively).
    /// </summary>
    public string TypeId { get; } = string.Empty;

    /// <summary>
    /// Gets the optional navigation arguments associated with this segment.
    /// </summary>
    public NavArgs Args { get; }

    /// <inheritdoc />
    public bool Equals(NavId other) =>
        string.Equals(TypeId, other.TypeId, StringComparison.OrdinalIgnoreCase)
        && Args.Equals(other.Args);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is NavId other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(TypeId, StringComparer.OrdinalIgnoreCase);
        hash.Add(Args);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two <see cref="NavId"/> values are equal.
    /// </summary>
    public static bool operator ==(NavId left, NavId right) => left.Equals(right);

    /// <summary>
    /// Determines whether two <see cref="NavId"/> values are not equal.
    /// </summary>
    public static bool operator !=(NavId left, NavId right) => !left.Equals(right);

    /// <inheritdoc />
    public override string ToString()
    {
        var encodedTypeId = HttpUtility.UrlEncode(TypeId);
        return Args.IsEmpty ? encodedTypeId : $"{encodedTypeId}{Separator}{Args}";
    }

    private static string ToStableTypeId(byte[] hash)
    {
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
