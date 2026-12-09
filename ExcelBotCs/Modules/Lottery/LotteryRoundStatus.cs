using System.Text.Json.Serialization;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>
///     The state of a <see cref="LotteryRound" />. Stored and sent as the spec's lower-case names, so the database,
///     the JSON API and the spec use the same vocabulary.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<LotteryRoundStatus>))]
public enum LotteryRoundStatus
{
    [JsonStringEnumMemberName("scheduled")] Scheduled,
    [JsonStringEnumMemberName("drawing")] Drawing,
    [JsonStringEnumMemberName("drawn")] Drawn,
    [JsonStringEnumMemberName("announced")] Announced,
    [JsonStringEnumMemberName("completed")] Completed,
    [JsonStringEnumMemberName("skipped")] Skipped,
    [JsonStringEnumMemberName("failed")] Failed,
    [JsonStringEnumMemberName("voided")] Voided
}

public static class LotteryRoundStatusExtensions
{
    /// <summary>
    ///     A round in one of these statuses is unfinished: the next scheduled round must not run until an admin retries
    ///     or voids it (spec §5.10). <see cref="LotteryRoundStatus.Failed" /> is included even though it never retries
    ///     on its own.
    /// </summary>
    public static bool BlocksTheSchedule(this LotteryRoundStatus status)
    {
        return status is LotteryRoundStatus.Drawing or LotteryRoundStatus.Drawn or LotteryRoundStatus.Announced
            or LotteryRoundStatus.Failed;
    }

    /// <summary>The statuses the scheduler resumes by itself: a claimed draw, a pending announcement and its cleanup.</summary>
    public static bool CanResumeAutomatically(this LotteryRoundStatus status)
    {
        return status is LotteryRoundStatus.Drawing or LotteryRoundStatus.Drawn or LotteryRoundStatus.Announced;
    }

    /// <summary>
    ///     Guessing is refused only while the draw freezes the guess set (spec §5.1 "no separate guess lock"). Once the
    ///     entries are frozen a new guess belongs to the next round: the cleanup flush removes only the frozen guesses.
    /// </summary>
    public static bool BlocksGuessing(this LotteryRoundStatus status)
    {
        return status is LotteryRoundStatus.Drawing;
    }
}
