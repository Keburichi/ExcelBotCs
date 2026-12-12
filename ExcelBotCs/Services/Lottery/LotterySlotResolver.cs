using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Services.Lottery;

/// <summary>
///     Maps the weekly slots of the schedule to the rounds that own them. A rescheduled round takes the date it moved
///     to as its key but still owns the slot it came from, so that slot never gets a second draw (spec §5.1
///     "Reschedule: move one round").
/// </summary>
public static class LotterySlotResolver
{
    /// <summary>
    ///     The round the next draw belongs to: the most recent due slot while its round has not run, otherwise the first
    ///     later slot whose round has not. A moved round is returned at its new date.
    /// </summary>
    public static Task<LotteryScheduleSlot> ResolveUpcomingSlotAsync(this ILotteryRoundRepository rounds,
        LotterySchedule schedule, DateTimeOffset now)
    {
        return rounds.FirstOpenSlotAsync(schedule, schedule.MostRecentDueSlot(now));
    }

    /// <summary>The next run strictly after <paramref name="now" />, moved rounds included.</summary>
    public static async Task<LotteryScheduleSlot> ResolveNextSlotAsync(this ILotteryRoundRepository rounds,
        LotterySchedule schedule, DateTimeOffset now)
    {
        var slot = await rounds.FirstOpenSlotAsync(schedule, schedule.NextSlotAfter(now));

        // A round moved later may run before the next regular slot although its own slot has already passed.
        var scheduled = await rounds.GetNextScheduledAsync(now.UtcDateTime);
        return scheduled is not null && (scheduled.ScheduledAt < slot.ScheduledAtUtc || slot.ScheduledAtUtc <= now.UtcDateTime)
            ? LotteryRoundPlanner.SlotOf(schedule, scheduled)
            : slot;
    }

    private static async Task<LotteryScheduleSlot> FirstOpenSlotAsync(this ILotteryRoundRepository rounds,
        LotterySchedule schedule, LotteryScheduleSlot slot)
    {
        while (true)
        {
            var round = await rounds.GetBySlotAsync(slot.RoundKey);
            if (round is null) return slot;
            if (round.Status == LotteryRoundStatus.Scheduled) return LotteryRoundPlanner.SlotOf(schedule, round);

            slot = schedule.NextSlotAfter(new DateTimeOffset(slot.ScheduledAtUtc, TimeSpan.Zero));
        }
    }
}
