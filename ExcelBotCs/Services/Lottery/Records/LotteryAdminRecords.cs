using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Services.Lottery.Records;

/// <summary>
///     One audit row of <c>lottery_settings_history</c> as the admin page shows it: who changed which fields at
///     which version. <see cref="Fields" /> is the changed property names, so the overview can say "latest: RunTime".
/// </summary>
public sealed record LotterySettingsChange(int Version, DateTime ChangedAtUtc, ulong? ActorDiscordId,
    IReadOnlyList<string> Fields);

/// <summary>
///     The admin Overview read model (#114): the round engine's snapshot plus the three needs-attention counts, the
///     effective settings and the newest settings change. Everything the page shows comes from here so the page never
///     has to stitch several endpoints together.
/// </summary>
public sealed record LotteryAdminStatusResult(
    LotteryAutomationStatus Automation,
    LotteryEffectiveSettings Settings,
    LotteryStatusSnapshot Snapshot,
    int PendingPayouts,
    int PoolPrizes,
    int OptedIn,
    int EligibleReminders,
    LotterySettingsChange? LastSettingsChange);

/// <summary>One submitted pot movement, still unvalidated: the texts are what the form sent.</summary>
public sealed record LotteryPotCorrectionInput(long Amount, string? Direction, string? Type, string? CustomType,
    string? Reason, string? IdempotencyKey);

/// <summary>
///     The two directions an admin pot correction may take (spec §8: <c>post /pot {amount, reason, direction}</c>).
///     The API sends a positive amount plus a direction instead of a signed number so a minus sign cannot be lost in a
///     form field and silently invert the correction.
/// </summary>
public static class LotteryPotCorrectionDirection
{
    public const string Increase = "increase";
    public const string Decrease = "decrease";

    public static readonly IReadOnlyList<string> All = [Increase, Decrease];

    public static bool IsKnown(string? direction)
    {
        return direction?.Trim().ToLowerInvariant() is Increase or Decrease;
    }

    /// <summary>The signed amount for a direction, or <c>null</c> when the direction is not one of the two.</summary>
    public static long? Signed(long amount, string? direction)
    {
        if (amount <= 0) return null;

        return direction?.Trim().ToLowerInvariant() switch
        {
            Increase => amount,
            Decrease => -amount,
            _ => null
        };
    }
}

/// <summary>
///     One page of the admin ledger, newest first. <see cref="CursorError" /> is set when the caller sent a cursor this
///     endpoint never issued, which the controller answers with a typed 400 rather than silently starting over.
/// </summary>
public sealed record LotteryLedgerPageResult(
    IReadOnlyList<LotteryPotLedgerEntry> Items,
    string? NextCursor,
    string? CursorError = null)
{
    public bool InvalidCursor => CursorError is not null;
}

/// <summary>
///     One winner as the admin payouts table shows it (spec §5.9 "Pot &amp; payouts"). <see cref="Items" /> is the
///     winner's <c>BonusItems</c> — the same list the public history card shows — so an assigned pool prize appears in
///     both places from one write.
/// </summary>
public sealed record LotteryPayoutRow(
    string Id,
    LotteryRoundKey RoundKey,
    ulong? DiscordId,
    string DisplayName,
    int Guess,
    long GilPrize,
    IReadOnlyList<string> Items,
    LotteryPayoutStatus PayoutStatus,
    ulong? PayoutActorDiscordId,
    DateTime? PayoutAt,
    string? PayoutNote);

/// <summary>
///     The payout table page. <see cref="PendingCount" /> is the collection-wide pending number the Overview's
///     needs-attention card shows, not the page count. <see cref="StatusError" /> is a typed 400 for an unknown filter.
/// </summary>
public sealed record LotteryPayoutPageResult(
    IReadOnlyList<LotteryPayoutRow> Items,
    string? NextCursor,
    int PendingCount,
    string? StatusError = null,
    string? CursorError = null)
{
    public bool InvalidStatus => StatusError is not null;

    public bool InvalidCursor => CursorError is not null;
}

/// <summary>The admin prize pool: every item, and the two counts that drive the pot summary and the pool card.</summary>
public sealed record LotteryPrizePoolResult(
    IReadOnlyList<LotteryPrize> Items,
    int InPoolCount,
    int AwardedCount);

/// <summary>
///     One member who has reminders turned on, for the Schedule &amp; reminders tab (spec §5.9). Opt-in is by Discord id
///     and survives leaving the FC, so <see cref="IsCurrentMember" /> and <see cref="IsEligible" /> say whether the
///     reminder would actually ping them: only a current member with an unused guess is eligible (§5.7).
/// </summary>
public sealed record LotteryOptInRow(
    ulong DiscordId,
    string? DisplayName,
    bool IsCurrentMember,
    bool IsEligible,
    DateTime OptedInAtUtc);

/// <summary>The opt-in list with the raw opted-in count and the eligible audience size.</summary>
public sealed record LotteryOptInsResult(
    IReadOnlyList<LotteryOptInRow> Items,
    int OptedIn,
    int Eligible);
