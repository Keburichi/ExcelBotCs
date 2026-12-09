using ExcelBotCs.Utilities;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace ExcelBotCs.Database;

/// <summary>
///     Stores an enum as its <see cref="EnumWireValue" /> text, so a document reads <c>"in-pool"</c> rather than a
///     number and queries on the field render the same text. Put it on the property with <c>[BsonSerializer]</c>.
/// </summary>
public sealed class WireValueEnumSerializer<TEnum> : SerializerBase<TEnum> where TEnum : struct, Enum
{
    public override TEnum Deserialize(BsonDeserializationContext context, BsonDeserializationArgs args)
    {
        var text = context.Reader.ReadString();
        return EnumWireValue.TryParseWireValue<TEnum>(text, out var value)
            ? value
            : throw new FormatException($"'{text}' is not a {typeof(TEnum).Name}.");
    }

    public override void Serialize(BsonSerializationContext context, BsonSerializationArgs args, TEnum value)
    {
        context.Writer.WriteString(value.ToWireValue());
    }
}

/// <summary><see cref="WireValueEnumSerializer{TEnum}" /> for an optional enum property.</summary>
public sealed class NullableWireValueEnumSerializer<TEnum> : SerializerBase<TEnum?> where TEnum : struct, Enum
{
    private readonly NullableSerializer<TEnum> _inner = new(new WireValueEnumSerializer<TEnum>());

    public override TEnum? Deserialize(BsonDeserializationContext context, BsonDeserializationArgs args)
    {
        return _inner.Deserialize(context, args);
    }

    public override void Serialize(BsonSerializationContext context, BsonSerializationArgs args, TEnum? value)
    {
        _inner.Serialize(context, args, value);
    }
}
