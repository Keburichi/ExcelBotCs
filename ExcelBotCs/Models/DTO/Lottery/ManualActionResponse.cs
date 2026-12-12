using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The typed outcome of a manual round action. <see cref="Disposition" /> is the engine's disposition verbatim, so
///     the page can tell "ran" from "already-run", "blocked" and "nothing-due" without reading the message.
/// </summary>
public sealed record ManualActionResponse(
    string Disposition,
    bool Success,
    string Message,
    LotteryRoundKey? RoundKey,
    long? Pot);
