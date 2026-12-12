using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Utilities;
using MongoDB.Bson;
using static ExcelBotCs.Tests.Utils.TestRoundKeys;

namespace ExcelBotCs.Tests.Utils;

public class KeysetCursorTests
{
    private static readonly LotteryWinnerPageAnchor Anchor =
        new(Key("2026-03-10"), new DateTime(2026, 3, 10, 18, 0, 0, 123, DateTimeKind.Utc).AddTicks(4567),
            ObjectId.GenerateNewId().ToString());

    [Fact]
    public void Encode_ThenTryRead_RoundTripsTheAnchorToTheTick()
    {
        var cursor = KeysetCursor.Encode(Anchor);

        cursor.ShouldNotContain("=");
        cursor.ShouldNotContain("+");
        cursor.ShouldNotContain("/");
        KeysetCursor.TryRead<LotteryWinnerPageAnchor>(cursor, out var decoded, a => a.IsUsable()).ShouldBeTrue();
        decoded.ShouldBe(Anchor);
        decoded!.DateCreatedUtc.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryRead_WithoutACursor_IsTheFirstPage(string? cursor)
    {
        KeysetCursor.TryRead<LotteryWinnerPageAnchor>(cursor, out var anchor).ShouldBeTrue();
        anchor.ShouldBeNull();
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("%%%")]
    [InlineData("bnVsbA")] // base64url of the JSON literal null
    public void TryRead_WithSomethingThisEndpointDidNotIssue_IsRejected(string cursor)
    {
        KeysetCursor.TryRead<LotteryWinnerPageAnchor>(cursor, out var anchor).ShouldBeFalse();
        anchor.ShouldBeNull();
    }

    [Fact]
    public void TryRead_WithAWellFormedButUnusableAnchor_IsRejected()
    {
        // A malformed id would otherwise reach the ObjectId filter and make the driver throw (a 500, not a 400).
        var cursor = KeysetCursor.Encode(Anchor with { Id = "not-an-object-id" });

        KeysetCursor.TryRead<LotteryWinnerPageAnchor>(cursor, out _, a => a.IsUsable()).ShouldBeFalse();
    }

    [Fact]
    public void ToPage_UsesTheExtraRowOnlyToSignalAnotherPage()
    {
        var rows = new[] { 1, 2, 3 };

        var full = KeysetCursor.ToPage(rows, 2, row => new { Last = row });
        full.Items.ShouldBe([1, 2]);
        full.NextCursor.ShouldNotBeNull();

        var last = KeysetCursor.ToPage(rows, 3, row => new { Last = row });
        last.Items.ShouldBe([1, 2, 3]);
        last.NextCursor.ShouldBeNull();
    }
}
