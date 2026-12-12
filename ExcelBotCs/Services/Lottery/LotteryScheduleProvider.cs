using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Services.Lottery.Interfaces;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Services.Lottery;

public class LotteryScheduleProvider : ILotteryScheduleProvider
{
    private readonly ILotteryRoundRepository _rounds;
    private readonly ILotterySettingsService _settings;
    private readonly TimeProvider _time;

    public LotteryScheduleProvider(ILotterySettingsService settings, ILotteryRoundRepository rounds,
        TimeProvider time)
    {
        _settings = settings;
        _rounds = rounds;
        _time = time;
    }

    public async Task<LotterySchedule> GetScheduleAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settings.GetEffectiveAsync(cancellationToken);
        return LotterySchedule.CreateFrom(settings);
    }

    public async Task<LotteryScheduleSlot> GetNextSlotAsync(CancellationToken cancellationToken = default)
    {
        var schedule = await GetScheduleAsync(cancellationToken);
        return await _rounds.ResolveNextSlotAsync(schedule, _time.GetUtcNow());
    }

    public async Task<LotteryRoundKey> GetCurrentRoundKeyAsync(CancellationToken cancellationToken = default)
    {
        var schedule = await GetScheduleAsync(cancellationToken);
        return (await _rounds.ResolveUpcomingSlotAsync(schedule, _time.GetUtcNow())).RoundKey;
    }
}
