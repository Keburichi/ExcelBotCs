using ExcelBotCs.Utilities;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace ExcelBotCs.Database;

/// <summary>Stores a <see cref="LotteryRoundKey" /> as its <c>YYYY-MM-DD</c> text.</summary>
public sealed class LotteryRoundKeySerializer : StructSerializerBase<LotteryRoundKey>
{
    public override LotteryRoundKey Deserialize(BsonDeserializationContext context, BsonDeserializationArgs args)
    {
        return LotteryRoundKey.FromStored(context.Reader.ReadString());
    }

    public override void Serialize(BsonSerializationContext context, BsonSerializationArgs args, LotteryRoundKey value)
    {
        context.Writer.WriteString(value.Value);
    }
}
