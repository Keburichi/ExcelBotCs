using ExcelBotCs.Utilities;

namespace ExcelBotCs.Tests.Utils;

/// <summary>Shorthand for round keys in tests: <c>using static</c> it and write <c>Key("2026-11-10")</c>.</summary>
public static class TestRoundKeys
{
    public static LotteryRoundKey Key(string roundKey)
    {
        return LotteryRoundKey.Parse(roundKey);
    }
}
