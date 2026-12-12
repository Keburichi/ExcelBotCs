using System.Text.Json;
using ExcelBotCs.Utilities;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Bson.Serialization;

namespace ExcelBotCs.Tests.Utils;

/// <summary>The round key's text is the foreign key of every lottery collection and part of the API, so it is pinned.</summary>
public class LotteryRoundKeyTests
{
    private sealed record Holder(LotteryRoundKey Key, LotteryRoundKey? Optional);

    [Theory]
    [InlineData("2026-11-10", true)]
    [InlineData("2026-02-30", false)]
    [InlineData("10.11.2026", false)]
    [InlineData("2026-11-10 ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TryParse_AcceptsOnlyARealDateInThePinnedFormat(string? text, bool expected)
    {
        LotteryRoundKey.TryParse(text, out var key).ShouldBe(expected);
        key.IsEmpty.ShouldBe(!expected);
    }

    [Fact]
    public void Keys_OrderByDate()
    {
        LotteryRoundKey[] keys = [Parse("2026-11-10"), Parse("2025-12-30"), Parse("2026-02-03")];

        keys.Order().Select(key => key.Value).ShouldBe(["2025-12-30", "2026-02-03", "2026-11-10"]);
    }

    [Fact]
    public void Json_IsThePlainText()
    {
        var json = JsonSerializer.Serialize(new Holder(Parse("2026-11-10"), null));

        json.ShouldBe("""{"Key":"2026-11-10","Optional":null}""");
        JsonSerializer.Deserialize<Holder>(json).ShouldBe(new Holder(Parse("2026-11-10"), null));
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<LotteryRoundKey>("\"next week\""));
    }

    [Fact]
    public void Bson_IsThePlainText_AndAHandEditedDocumentStaysReadable()
    {
        var document = new BsonDocument();
        using (var writer = new BsonDocumentWriter(document))
        {
            writer.WriteStartDocument();
            writer.WriteName("key");
            BsonSerializer.Serialize(writer, Parse("2026-11-10"));
            writer.WriteEndDocument();
        }

        document["key"].ShouldBe(new BsonString("2026-11-10"));

        LotteryRoundKey.FromStored("typo").TryGetLocalDate(out _).ShouldBeFalse();
    }

    private static LotteryRoundKey Parse(string text)
    {
        return LotteryRoundKey.Parse(text);
    }
}
