using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ExcelBotCs.Database;
using MongoDB.Bson.Serialization.Attributes;

namespace ExcelBotCs.Utilities;

/// <summary>
///     Identifies a round by its scheduled run date in the run timezone (Europe/Berlin by default). Every lottery
///     collection uses it as the foreign key, stored and sent as the text <c>YYYY-MM-DD</c>. Text from outside becomes a
///     key only through <see cref="TryParse" /> or <see cref="Parse" />, so an unchecked string cannot be passed as one.
/// </summary>
[JsonConverter(typeof(LotteryRoundKeyJsonConverter))]
[BsonSerializer(typeof(LotteryRoundKeySerializer))]
public readonly record struct LotteryRoundKey : IComparable<LotteryRoundKey>, IComparable
{
    public const string TimezoneId = "Europe/Berlin";
    public const string Format = "yyyy-MM-dd";

    private static readonly TimeZoneInfo BerlinTimezone = TimeZoneInfo.FindSystemTimeZoneById(TimezoneId);

    private readonly string? _value;

    private LotteryRoundKey(string value)
    {
        _value = value;
    }

    /// <summary>The stored text; empty for a key that was never set.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Whether the key was never set.</summary>
    public bool IsEmpty => Value.Length == 0;

    /// <summary>
    ///     The round key for an instant: the instant's local date in Europe/Berlin. 23:30 UTC on 21 July is
    ///     01:30 on 22 July local, so it belongs to the next round. This is the archive rule; the scheduler uses
    ///     <see cref="FromLocalDate" /> with the configured run timezone's local date.
    /// </summary>
    public static LotteryRoundKey FromUtc(DateTime instantUtc)
    {
        var utc = instantUtc.Kind == DateTimeKind.Utc
            ? instantUtc
            : DateTime.SpecifyKind(instantUtc, DateTimeKind.Utc);

        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, BerlinTimezone);
        return FromLocalDate(DateOnly.FromDateTime(local));
    }

    /// <summary>The key of a local scheduled date; this pins the text every collection stores.</summary>
    public static LotteryRoundKey FromLocalDate(DateOnly localDate)
    {
        return new LotteryRoundKey(localDate.ToString(Format, CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     A key as it is stored. It is not checked, so one hand-edited document cannot make a whole list unreadable;
    ///     <see cref="TryGetLocalDate" /> tells whether it is a real date.
    /// </summary>
    public static LotteryRoundKey FromStored(string value)
    {
        return new LotteryRoundKey(value);
    }

    /// <summary>Parses a round key; <c>false</c> for anything not in the pinned format.</summary>
    public static bool TryParse(string? text, out LotteryRoundKey roundKey)
    {
        var isDate = TryParseDate(text, out var localDate);
        roundKey = isDate ? FromLocalDate(localDate) : default;
        return isDate;
    }

    /// <summary>Parses a round key that is known to be valid.</summary>
    /// <exception cref="FormatException">The text is not in the pinned format.</exception>
    public static LotteryRoundKey Parse(string text)
    {
        return TryParse(text, out var roundKey)
            ? roundKey
            : throw new FormatException($"'{text}' is not a round key in YYYY-MM-DD format.");
    }

    /// <summary>The key's local date; <c>false</c> for an unset key or a stored text that is no date.</summary>
    public bool TryGetLocalDate(out DateOnly localDate)
    {
        return TryParseDate(_value, out localDate);
    }

    /// <summary>Chronological order: fixed-width <c>YYYY-MM-DD</c> texts sort the same way as their dates.</summary>
    public int CompareTo(LotteryRoundKey other)
    {
        return string.CompareOrdinal(Value, other.Value);
    }

    int IComparable.CompareTo(object? obj)
    {
        return obj switch
        {
            null => 1,
            LotteryRoundKey other => CompareTo(other),
            _ => throw new ArgumentException($"Expected a {nameof(LotteryRoundKey)}.", nameof(obj))
        };
    }

    // An unset key equals one stored as empty text.
    public bool Equals(LotteryRoundKey other)
    {
        return string.Equals(Value, other.Value, StringComparison.Ordinal);
    }

    public override int GetHashCode()
    {
        return StringComparer.Ordinal.GetHashCode(Value);
    }

    public override string ToString()
    {
        return Value;
    }

    private static bool TryParseDate(string? text, out DateOnly localDate)
    {
        return DateOnly.TryParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out localDate);
    }
}

/// <summary>Sends a <see cref="LotteryRoundKey" /> as its text and rejects any other text on the way in.</summary>
public sealed class LotteryRoundKeyJsonConverter : JsonConverter<LotteryRoundKey>
{
    public override LotteryRoundKey Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.String && LotteryRoundKey.TryParse(reader.GetString(), out var roundKey)
            ? roundKey
            : throw new JsonException("Expected a round key in YYYY-MM-DD format.");
    }

    public override void Write(Utf8JsonWriter writer, LotteryRoundKey value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value);
    }
}
