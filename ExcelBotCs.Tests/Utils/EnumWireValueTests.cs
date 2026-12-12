using System.Text.Json;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using static ExcelBotCs.Tests.Utils.TestRoundKeys;

namespace ExcelBotCs.Tests.Utils;

/// <summary>
///     The lottery enums keep the spec's text in the database and on the wire, so documents written before they were
///     enums and the web page both keep working.
/// </summary>
public class EnumWireValueTests
{
    [Theory]
    [InlineData(LotteryPrizePoolStatus.InPool, "in-pool")]
    [InlineData(LotteryPrizePoolStatus.Awarded, "awarded")]
    public void ToWireValue_UsesTheSpecName(LotteryPrizePoolStatus status, string expected)
    {
        status.ToWireValue().ShouldBe(expected);
        LotteryPotLedgerType.WeeklyIncrement.ToWireValue().ShouldBe("weekly_increment");
    }

    [Fact]
    public void TryParseWireValue_AcceptsOnlyTheSpecNames()
    {
        EnumWireValue.TryParseWireValue<LotteryPayoutStatus>("paid", out var paid).ShouldBeTrue();
        paid.ShouldBe(LotteryPayoutStatus.Paid);

        EnumWireValue.TryParseWireValue<LotteryPayoutStatus>("Paid", out _).ShouldBeFalse();
        EnumWireValue.TryParseWireValue<LotteryPayoutStatus>("1", out _).ShouldBeFalse();
        EnumWireValue.TryParseWireValue<LotteryPayoutStatus>(null, out _).ShouldBeFalse();
    }

    [Fact]
    public void Bson_StoresAndReadsTheSpecText()
    {
        var prize = new LotteryPrize { Name = "Chaotic Mount", Status = LotteryPrizePoolStatus.InPool };

        var document = prize.ToBsonDocument();

        document["Status"].AsString.ShouldBe("in-pool");
        BsonSerializer.Deserialize<LotteryPrize>(document).Status.ShouldBe(LotteryPrizePoolStatus.InPool);
    }

    [Fact]
    public void Bson_ReadsAMissingFailedStepAsNull()
    {
        var round = new LotteryRound { RoundKey = Key("2026-11-10"), FailedStep = null };

        var document = round.ToBsonDocument();

        document["FailedStep"].IsBsonNull.ShouldBeTrue();
        BsonSerializer.Deserialize<LotteryRound>(document).FailedStep.ShouldBeNull();
    }

    [Fact]
    public void Json_WritesTheSpecText()
    {
        JsonSerializer.Serialize(LotteryRoundStatus.Drawn).ShouldBe("\"drawn\"");
        JsonSerializer.Serialize(LotteryPrizePoolStatus.InPool).ShouldBe("\"in-pool\"");
    }
}
