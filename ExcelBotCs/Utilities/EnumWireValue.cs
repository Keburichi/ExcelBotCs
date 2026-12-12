using System.Reflection;
using System.Text.Json.Serialization;

namespace ExcelBotCs.Utilities;

/// <summary>
///     The text an enum value is stored and sent as: its <see cref="JsonStringEnumMemberNameAttribute" /> name, or the
///     member name when it has none. The JSON converter and <see cref="Database.WireValueEnumSerializer{TEnum}" />
///     both use it, so the database, the API and the spec share one vocabulary ("in-pool", "weekly_increment").
/// </summary>
public static class EnumWireValue
{
    public static string ToWireValue<TEnum>(this TEnum value) where TEnum : struct, Enum
    {
        return Names<TEnum>.ByValue.TryGetValue(value, out var name) ? name : value.ToString();
    }

    /// <summary>Parses a wire value; unknown text and numbers are rejected rather than mapped to a value.</summary>
    public static bool TryParseWireValue<TEnum>(string? text, out TEnum value) where TEnum : struct, Enum
    {
        if (text is not null && Names<TEnum>.ByName.TryGetValue(text, out value))
            return true;

        value = default;
        return false;
    }

    /// <summary>Every wire value of <typeparamref name="TEnum" />, in declaration order.</summary>
    public static IReadOnlyList<string> All<TEnum>() where TEnum : struct, Enum
    {
        return Names<TEnum>.InOrder;
    }

    private static class Names<TEnum> where TEnum : struct, Enum
    {
        public static readonly IReadOnlyDictionary<TEnum, string> ByValue = Enum.GetValues<TEnum>()
            .ToDictionary(value => value, NameOf);

        public static readonly IReadOnlyDictionary<string, TEnum> ByName = ByValue
            .ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

        public static readonly IReadOnlyList<string> InOrder = Enum.GetValues<TEnum>().Select(NameOf).ToList();

        private static string NameOf(TEnum value)
        {
            var member = typeof(TEnum).GetField(value.ToString(), BindingFlags.Public | BindingFlags.Static);
            return member?.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? value.ToString();
        }
    }
}
